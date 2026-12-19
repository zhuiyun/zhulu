// Only compiled for a pull-request APK. Records the actual listener bus, without
// opening a microphone, replacing clips or synthesizing any additional cues.
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Zhulu.Presentation
{
    public sealed class WorldAudioProbe : MonoBehaviour
    {
        sealed class Capture
        {
            internal readonly string Name;
            internal readonly float[] Pcm;
            internal int Channels;
            internal volatile int Count;
            internal Capture(string name,int hz)
            {
                Name=name;
                Pcm=new float[hz*2*14];
            }
        }
        readonly StringBuilder log=new StringBuilder("window\tclock\tframe\tbus\tgain\tasset\n");
        string dir;
        int rate;
        volatile Capture active;
        float nextPicture;

        public static WorldAudioProbe Attach()
        {
            var listener=Object.FindFirstObjectByType<AudioListener>();
            if(!listener || !listener.isActiveAndEnabled)
            {
                Debug.LogError("MAP_FAIL missing audio listener");
                return null;
            }
            var recorder=listener.gameObject.AddComponent<WorldAudioProbe>();
            recorder.dir=Path.Combine(Application.persistentDataPath,"mix");
            Directory.CreateDirectory(recorder.dir);
            recorder.rate=AudioSettings.outputSampleRate;
            Soundscape.PlaybackProbe+=recorder.OnPlay;
            Debug.Log($"MIX_ATTACH sampleRate={recorder.rate} mode={AudioSettings.speakerMode}");
            return recorder;
        }

        public void StartTake(string name)
        {
            active=new Capture(name,rate);
            nextPicture=0;
        }

        void OnPlay(string bus,string path,float volume)
        {
            var clip=active;
            log.Append(clip?.Name??"between").Append('\t')
                .Append(Time.realtimeSinceStartup.ToString("F3",CultureInfo.InvariantCulture)).Append('\t')
                .Append(Time.frameCount).Append('\t').Append(bus).Append('\t')
                .Append(volume.ToString("R",CultureInfo.InvariantCulture)).Append('\t').AppendLine(path);
        }

        // No Unity API, I/O, locks, allocation or gain changes on the mixer
        // thread. Count publishes a completed, immutable prefix of the buffer.
        void OnAudioFilterRead(float[] data,int channels)
        {
            var clip=active;
            if(clip==null || channels<1) return;
            int start=clip.Count;
            if(start==0) clip.Channels=channels;
            if(clip.Channels!=channels) return;
            int n=System.Math.Min(data.Length,clip.Pcm.Length-start);
            if(n<=0) return;
            System.Array.Copy(data,0,clip.Pcm,start,n);
            clip.Count=start+n;
        }

        public void Picture()
        {
            var clip=active;
            int n=clip.Count;
            if(n==0 || n>=clip.Pcm.Length || n<nextPicture) return;
            // Timestamp the rendered frame against this same PCM stream. This
            // keeps A/V aligned even on SwiftShader's very uneven frame pacing.
            nextPicture=n+rate*clip.Channels*.16f;
            var old=RenderTexture.active;
            var frame=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=null;
                frame.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
                frame.Apply(false,false);
                File.WriteAllBytes(Path.Combine(dir,$"{clip.Name}-{n}.jpg"),frame.EncodeToJPG(82));
            }
            finally {RenderTexture.active=old;Destroy(frame);}
        }

        public void FinishTake()
        {
            var clip=active;
            active=null;
            int n=clip.Count;
            string path=Path.Combine(dir,$"{clip.Name}-{rate}-{clip.Channels}.f32");
            using(var file=File.Create(path))
            {
                byte[] block=new byte[32768];
                for(int i=0;i<n*4;i+=block.Length)
                {
                    int bytes=System.Math.Min(block.Length,n*4-i);
                    System.Buffer.BlockCopy(clip.Pcm,i,block,0,bytes);
                    file.Write(block,0,bytes);
                }
            }
            File.WriteAllText(Path.Combine(dir,"events.tsv"),log.ToString());
            Debug.Log($"MIX_TAKE {clip.Name} channels={clip.Channels} samples={n}");
        }

        public void Detach() => Soundscape.PlaybackProbe-=OnPlay;
    }
}
