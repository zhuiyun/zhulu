using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Presentation
{
    // All RNG and time here are local. Do not advance Unity or simulation RNG for audio.
    public sealed class Soundscape : MonoBehaviour
    {
        public static Action<string,string,float> PlaybackProbe;
        static Soundscape current;
        readonly WorldSounds world = new WorldSounds();
        readonly System.Random random = new System.Random();
        readonly Dictionary<string,float> expires = new Dictionary<string,float>();
        readonly Dictionary<string,int> sequence = new Dictionary<string,int>();
        readonly Dictionary<string,AudioClip> clips = new Dictionary<string,AudioClip>();
        readonly Queue<string> recent = new Queue<string>();
        readonly HashSet<string> missing = new HashSet<string>();
        const string Root="ZhuluAudio/";
        sealed class Slot
        {
            public AudioSource source;
            public string bus, key;
            public int rank;
            public float started, gain, target, lease, pan, fade;
            public void Clear()
            {
                if(source!=null){source.Stop();source.clip=null;}
                bus=key=null; gain=target=lease=pan=0;
            }
        }
        readonly Slot[] pool=new Slot[44];
        bool suspended, focused=true, inWorld, musicHeld;
        int playingTrack, candidate;
        float changed, battleUntil, nextSting;
        static float Now=>Time.unscaledTime;
        public static bool Active=>current!=null;
        static bool Muted=>SoundPrefs.Enabled("mute")||SoundPrefs.Get("master")<=0;
        bool Silent=>suspended||!focused||Muted;
        void Awake()
        {
            current=this;
            var listener=UnityEngine.Object.FindFirstObjectByType<AudioListener>();
            if(listener==null)listener=(Camera.main!=null?Camera.main.gameObject:gameObject).AddComponent<AudioListener>();
            if(listener.GetComponent<SoundLimiter>()==null)listener.gameObject.AddComponent<SoundLimiter>();
            for(int i=0;i<pool.Length;i++)pool[i]=new Slot();
        }
        internal void Scene(Zhulu.Simulation.RealmState realm,WorldAtlasView atlas,int track,bool holdMusic=false)
        {
            bool active=realm!=null && atlas!=null && !Silent;
            musicHeld=!active && holdMusic && !Silent;
            if(inWorld&&!active)
            {
                world.Reset();
                if(musicHeld) StopWorldLoopsOnly();
                else StopField();
            }
            inWorld=active;
            if(Silent)return;
            if(active)world.Sync(realm,atlas);
            else if(track>0)Score(track);
            else if(track==0 && !musicHeld && playingTrack!=0)StopField();
        }
        void StopWorldLoopsOnly()
        {
            foreach(var s in pool)if(s.bus!=null&&s.bus!="ui"&&s.bus!="music"&&s.bus!="accent")s.Clear();
        }
        static float Level(string bus)
        {
            if(bus=="accent")bus="music";
            if(Muted || ((bus=="voice"||bus=="report")&&!SoundPrefs.Enabled(bus)))return 0;
            return SoundPrefs.Get("master")*SoundPrefs.Get(bus);
        }
        bool Permit(string key,float delay)
        {
            if(expires.TryGetValue(key,out float end)&&Now<end)return false;
            expires[key]=Now+delay;
            return true;
        }
        int Pick(string key,int n)
        {
            if(n<=1)return 0;
            int k=random.Next(n);
            if(sequence.TryGetValue(key,out int prev)&&k==prev)k=(k+1)%n;
            sequence[key]=k; return k;
        }
        AudioClip Load(string path)
        {
            if(clips.TryGetValue(path,out var clip))return clip;
            if(missing.Contains(path))return null;
            clip=Resources.Load<AudioClip>(path);
            if(clip==null){missing.Add(path);Debug.LogError("Missing sound "+path);return null;}
            clips.Add(path,clip);recent.Enqueue(path);
            int tries=recent.Count;
            while(recent.Count>64 && tries-->0)
            {
                var key=recent.Dequeue();var old=clips[key];bool busy=false;
                foreach(var slot in pool)if(slot.bus!=null&&slot.source.clip==old){busy=true;break;}
                if(busy){recent.Enqueue(key);continue;}
                clips.Remove(key); Resources.UnloadAsset(old);
            }
            return clip;
        }
        static int Cap(string bus,bool eco)=>bus switch{
            "music"=>2, "voice" or "report"=>eco?1:2, "ui"=>eco?2:4,
            "combat"=>eco?8:16, "march"=>eco?4:8, _=>eco?3:6
        };
        static string Family(string bus)=>bus switch{
            "accent"=>"ui","report"=>"voice","weather"=>"environment","work"=>"build",_=>bus
        };
        Slot Allocate(string bus,int rank)
        {
            int count=0,total=0;
            Slot free=null,weak=null,global=null;
            foreach(var s in pool)
            {
                if(s.bus==null){free??=s;continue;}
                total++;
                if(global==null||Weaker(s,global))global=s;
                if(Family(s.bus)!=Family(bus))continue;
                count++;
                if(weak==null||Weaker(s,weak))weak=s;
            }
            bool eco=SoundPrefs.Enabled("economy");
            Slot pick=count>=Cap(Family(bus),eco)?weak:total>=(eco?23:44)?global:free;
            if(pick==null||pick.bus!=null&&pick.rank>rank)return null;
            if(pick.source==null)
            {
                pick.source=gameObject.AddComponent<AudioSource>();
                pick.source.playOnAwake=false; pick.source.spatialBlend=0;
            }
            pick.Clear();return pick;
        }
        static bool Weaker(Slot a,Slot b)=>a.rank<b.rank||a.rank==b.rank&&a.started<b.started;
        void StartClip(string key,string path,string bus,float gain,float pan,int rank,bool loop=false,float fade=0)
        {
            float level=Level(bus);
            if(Silent||level<=0||gain<=0)return;
            var clip=Load(path); if(clip==null)return;
            var slot=Allocate(bus,rank); if(slot==null)return;
            slot.key=key;slot.bus=bus;slot.started=Now;slot.rank=rank;
            slot.target=Mathf.Clamp01(gain);slot.gain=fade>0?0:slot.target;
            slot.fade=fade;slot.pan=pan;slot.lease=Now+.46f;
            var a=slot.source;
            a.clip=clip;a.loop=loop;a.volume=slot.gain*level;
            a.priority=Mathf.Clamp(242-rank*2,0,255);
            a.panStereo=SoundPrefs.Enabled("spatial")?Mathf.Clamp(pan,-1,1):0;
            a.Play();
            PlaybackProbe?.Invoke(bus,path,slot.target*level);
        }
        public static void Fx(string key,float volume=1,float pan=0,string bus="combat")
            =>current?.Effect(key,volume,pan,bus,false);
        public static void Loop(string key,float volume,float pan=0,string bus="environment")
            =>current?.Effect(key,volume,pan,bus,true);
        void Effect(string key,float gain,float pan,string bus,bool loop)
        {
            if(Silent||gain<=.001f||string.IsNullOrEmpty(key)||Level(bus)<=0)return;
            if(loop)foreach(var s in pool)if(s.bus==bus&&s.key==key&&s.source.loop)
            {
                s.lease=Now+.46f;s.target=gain;s.pan=pan;return;
            }
            float delay=bus=="ui"?.055f:bus=="combat"?.07f:.112f;
            if(!Permit(key,SoundPrefs.Enabled("reduce")?delay:delay*.45f))return;
            int rank=bus switch{"ui"=>85,"combat"=>65,"march"=>45,"build"=>40,"work"=>35,_=>25};
            if(key=="alert"||key=="collapse"||key=="built")rank=88;
            int n=SoundBank.Count(key);
            if(n<=0){if(missing.Add(key))Debug.LogError("Unknown sound key "+key);return;}
            StartClip(key,Root+"Sfx/"+key+Pick(key,n),bus,gain,pan,rank,loop,loop?.32f:0);
        }
        public static void Say(string role,int id,string evt,float pan=0,float volume=1,bool chatter=false)
            =>current?.Speak(role,id,evt,pan,volume,chatter);
        void Speak(string role,int id,string evt,float pan,float gain,bool chatter)
        {
            bool report=role=="announcer", idle=chatter||evt=="idle"||evt=="rest";
            string bus=report?"report":"voice";
            if(Silent||gain<=0||Level(bus)<=0||idle&&!SoundPrefs.Enabled("idle")||
                role=="group"&&!SoundPrefs.Enabled("group"))return;
            int rank=FeaturedVoice.Priority(report,evt,chatter);
            string token=role+"/"+evt;
            // A short tactical call takes precedence over an idle punchline.
            // Reports and units share the same speech space, but retain their
            // own user volume settings and spectator permissions.
            foreach(var s in pool)
                if((s.bus=="voice"||s.bus=="report") && s.source.isPlaying &&
                    !FeaturedVoice.CanInterrupt(rank,s.rank))return;
            // A worker can comment on grain while harvesting and use the same
            // bank to confirm a new order. Keep one rotation but separate cooldowns.
            if(!Permit(FeaturedVoice.CooldownKey(token,chatter),report?6:idle?12:rank==90?.7f:1.6f))return;
            int seq=sequence.TryGetValue(token,out int prev)?prev+1:random.Next(1000);
            string path=FeaturedVoice.PathFor(role,id,evt,seq,SoundPrefs.Enabled("comic"));
            if(path==null)return;
            sequence[token]=seq;
            foreach(var s in pool)if(s.bus=="voice"||s.bus=="report")s.Clear();
            StartClip(token,path,bus,gain,pan,rank);
        }
        // A deliberate preview is independent of gameplay cooldowns and
        // chatter preferences. It cannot suppress the next actual warning.
        public static void Audition(string role,int id,string evt)
        {
            if(current==null || current.Silent)return;
            string bus=role=="announcer"?"report":"voice";
            if(Level(bus)<=0)return;
            string token="preview/"+role+"/"+evt;
            current.sequence.TryGetValue(token,out int index);
            string path=FeaturedVoice.PathFor(role,id,evt,index,SoundPrefs.Enabled("comic"));
            if(path==null)return;
            current.sequence[token]=index+1;
            foreach(var s in current.pool)if(s.bus=="voice"||s.bus=="report")s.Clear();
            current.StartClip("preview",path,bus,1,0,10);
        }
        public static void Score(int track)=>current?.Choose(track);
        void Choose(int track)
        {
            if(Silent||Level("music")<=0||track<1||track>12)return;
            if(!SoundPrefs.Enabled("music")&&track>1&&track<12)track=4;
            if(track>=9&&track<=11)battleUntil=Now+15;
            if(playingTrack>=9&&playingTrack<=11&&track>=2&&track<9&&Now<battleUntil)return;
            if(candidate!=track){candidate=track;changed=Now;}
            if(track==playingTrack)return;
            bool urgent=track>=9||track==1||playingTrack==0||playingTrack==1;
            if(!urgent&&Now-changed<2.5f)return;
            float fade=urgent?1.35f:5f;
            foreach(var s in pool)if(s.bus=="music"&&s.source.loop){s.target=0;s.fade=fade;}
            int old=playingTrack;
            playingTrack=track;
            StartClip("score",Root+"Music/"+track.ToString("00"),"music",.76f,0,98,true,fade);
            if(old!=0 && track>1)Sting(track switch{
                3=>2,6=>4,7=>5,8=>7,9=>8,10=>9,11=>10,12=>16,_=>old>=9?15:0});
        }
        public static void Sting(int index)
        {
            var c=current;if(c==null||index<1||index>16||Now<c.nextSting)return;
            c.nextSting=Now+5;
            c.StartClip("sting",Root+"Music/st"+index.ToString("00"),"accent",.6f,0,80);
        }
        void LateUpdate()
        {
            if(Silent){if(playingTrack!=0||inWorld)StopField();foreach(var s in pool)if(s.bus!=null)s.Clear();return;}
            float duck=1, ambDuck=1;
            foreach(var s in pool)if(s.bus=="report"){duck=.5f;ambDuck=.72f;}else if(s.bus=="voice")duck=Mathf.Min(duck,.68f);
            if(musicHeld) duck=Mathf.Min(duck,.48f);
            int live=0;
            foreach(var s in pool)
            {
                if(s.bus==null)continue;
                var a=s.source;
                if((!a.isPlaying && Now-s.started>.25f)||Level(s.bus)<=0)
                { if(s.key=="score"&&s.target>0)playingTrack=0;s.Clear();continue; }
                if(a.loop&&s.bus!="music"&&s.lease<Now)s.target=0;
                if(s.fade>0)s.gain=Mathf.MoveTowards(s.gain,s.target,Time.unscaledDeltaTime/s.fade);
                if(s.gain<=0&&s.target<=0){s.Clear();continue;}
                a.panStereo=Mathf.MoveTowards(a.panStereo,SoundPrefs.Enabled("spatial")?Mathf.Clamp(s.pan,-1,1):0,Time.unscaledDeltaTime*6);
                float busDuck=s.bus=="music"?duck:(s.bus=="environment"||s.bus=="weather"||s.bus=="combat")?ambDuck:1f;
                a.volume=Mathf.MoveTowards(a.volume,s.gain*Level(s.bus)*busDuck,Time.unscaledDeltaTime*4);
                live++;
            }
            if(SoundPrefs.Enabled("economy")&&live>23)while(live-->23)
            {
                Slot weak=null;foreach(var s in pool)if(s.bus!=null&&(weak==null||Weaker(s,weak)))weak=s;
                weak?.Clear();
            }
        }
        void StopField()
        {
            foreach(var s in pool)if(s.bus!=null&&s.bus!="ui")s.Clear();
            expires.Clear();playingTrack=candidate=0;battleUntil=nextSting=0;
        }
        void Suspend(){world.Reset();inWorld=false;StopField();foreach(var s in pool)if(s.bus!=null)s.Clear();}
        void OnApplicationPause(bool p){suspended=p;if(p)Suspend();}
        void OnApplicationFocus(bool f){focused=f;if(!f)Suspend();}
        void OnDisable(){Suspend();}
        void OnDestroy(){if(current==this)current=null;foreach(var clip in clips.Values)if(clip!=null)Resources.UnloadAsset(clip);clips.Clear();recent.Clear();}
    }
}
