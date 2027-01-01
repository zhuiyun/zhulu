using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        public bool LeftHanded { get; private set; }
        public bool ColorAssist { get; private set; }
        public bool Haptics { get; private set; }
        public bool TutorialEnabled { get; private set; }
        public int Quality { get; private set; }
        private float _nextPulse;
        private static readonly string[] Tiers={"自动","省电","均衡","精细"};

        private void LoadPreferences()
        {
#if UNITY_STANDALONE_OSX
            _invertZoom=PlayerPrefs.GetInt("zl.desktop.invertZoom",0)!=0;
            _dragBox=PlayerPrefs.GetInt("zl.desktop.dragBox",0)!=0;
#endif
            _buildingNames=PlayerPrefs.GetInt("zl.buildingNames",0)!=0;
            _alertsEnabled=PlayerPrefs.GetInt("zl.alerts",1)!=0;
            LeftHanded=PlayerPrefs.GetInt("zl.left",0)!=0;
            // Dragging has always panned this map. Never reinterpret a saved
            // preference from the older battle controls as an order or a box.
            _touchDragBox=PlayerPrefs.GetInt("zl.world.dragBox",0)!=0;
            ColorAssist=PlayerPrefs.GetInt("zl.colors",0)!=0;
            TutorialEnabled=PlayerPrefs.GetInt("zl.learn",1)!=0;
            Haptics=PlayerPrefs.GetInt("zl.touch",0)!=0;
            Quality=Mathf.Clamp(PlayerPrefs.GetInt("zl.quality",0),0,3);
            ApplyDetail();
        }

        public void FinishTutorial()
        {
            TutorialEnabled=false;
            PlayerPrefs.SetInt("zl.learn",0);
            PlayerPrefs.Save();
        }

        private void Pulse()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if(!Haptics || Time.unscaledTime<_nextPulse) return;
            _nextPulse=Time.unscaledTime+.3f;
#if UNITY_ANDROID
            try
            {
                using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var current=player.GetStatic<AndroidJavaObject>("currentActivity");
                current?.Call("runOnUiThread",new AndroidJavaRunnable(() =>
                {
                    try
                    {
                        using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                        using var activity=unity.GetStatic<AndroidJavaObject>("currentActivity");
                        using var window=activity?.Call<AndroidJavaObject>("getWindow");
                        using var view=window?.Call<AndroidJavaObject>("getDecorView");
                        using var feedback=new AndroidJavaClass("android.view.HapticFeedbackConstants");
                        view?.Call<bool>("performHapticFeedback",feedback.GetStatic<int>("VIRTUAL_KEY"));
                    }
                    catch(AndroidJavaException) { /* The activity may already have stopped. */ }
                }));
            }
            catch(AndroidJavaException) { Haptics=false; }
#else
            Handheld.Vibrate();
#endif
#endif
        }

        private int _detail=2;
        private void ApplyDetail()
        {
            _detail = Quality==0 ? (SystemInfo.systemMemorySize < 3900 ? 1 :
                SystemInfo.systemMemorySize < 7500 ? 2 : 3) : Quality;
            QualitySettings.shadowDistance=_detail==1 ? 18 : _detail==2 ? 44 : 78;
            QualitySettings.lodBias=_detail==1 ? .55f : _detail==2 ? 1 : 1.45f;
        }

        void ToggleTouchSelection()
        {
            _touchDragBox=!_touchDragBox;
            PlayerPrefs.SetInt("zl.world.dragBox",_touchDragBox?1:0);
            PlayerPrefs.Save();
            CancelAtlasInput();
        }

        private void DrawPreferences(float x,float y)
        {
            bool Toggle(float dx,string label,string key,bool value)
            {
                if(!Btn(x+dx,y,201,46,label+(value ? "　开" : "　关"),selected:value)) return value;
                PlayerPrefs.SetInt(key,value ? 0 : 1);
                PlayerPrefs.Save();
                return !value;
            }
            LeftHanded=Toggle(0,"左手布局","zl.left",LeftHanded);
            ColorAssist=Toggle(207,"色觉辅助","zl.colors",ColorAssist);
            Haptics=Toggle(414,"操作震动","zl.touch",Haptics);
            TutorialEnabled=Toggle(621,"新手指引","zl.learn",TutorialEnabled);
            Txt(x,y+53,104,45,"画面细节",18);
            for(int i=0;i<Tiers.Length;i++)
                if(Btn(x+108+i*178,y+53,172,45,Tiers[i],selected:Quality==i))
                {
                    Quality=i;
                    PlayerPrefs.SetInt("zl.quality",Quality);
                    PlayerPrefs.Save();
                    ApplyDetail();
                }
            if(Btn(x,y+106,201,46,"试听军令")) VoiceSample();
            if(Btn(x+207,y+106,244,46,_touchDragBox?"单指拖动　框选":"单指拖动　平移",selected:_touchDragBox))
                ToggleTouchSelection();
            Txt(x+458,y+106,364,46,_touchDragBox?"双指平移，选兵后点地行军":"点框选再拖动，选兵后点地行军",16);
        }
    }
}
