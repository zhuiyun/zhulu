using UnityEngine;
namespace Zhulu.Presentation
{
    // Smooth saturation above -2.5 dBFS. No allocation or Unity calls on the DSP thread.
    public sealed class SoundLimiter : MonoBehaviour
    {
        void OnAudioFilterRead(float[] data,int channels)
        {
            for(int i=0;i<data.Length;i++)
            {
                float x=data[i],a=x<0?-x:x;
                if(float.IsNaN(a)||float.IsInfinity(a)){data[i]=0;continue;}
                if(a<=.75f)continue;
                float d=a-.75f;
                data[i]=(x<0?-1:1)*(.75f+.24f*d/(d+.24f));
            }
        }
    }
}
