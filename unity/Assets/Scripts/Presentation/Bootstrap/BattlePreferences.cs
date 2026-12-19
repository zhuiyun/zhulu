using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        public bool LeftHanded { get; private set; }
        public bool DragToMarch { get; private set; }
        public bool ColorAssist { get; private set; }
        public bool Haptics { get; private set; }
        public bool TutorialEnabled { get; private set; }
        public int Quality { get; private set; }
        private float _nextPulse;
        private static readonly string[] Tiers={"自动","省电","均衡","精细"};
        private const string VehicleStyleKey="zl.industrialVehicles";

        private void LoadPreferences()
        {
            ApplySoundLevels();
            _buildingNames=PlayerPrefs.GetInt("zl.buildingNames",0)!=0;
            _alertsEnabled=PlayerPrefs.GetInt("zl.alerts",1)!=0;
            LeftHanded=PlayerPrefs.GetInt("zl.left",0)!=0;
            DragToMarch=PlayerPrefs.GetInt("zl.dragMarch",0)!=0;
            ColorAssist=PlayerPrefs.GetInt("zl.colors",0)!=0;
            TutorialEnabled=PlayerPrefs.GetInt("zl.learn",1)!=0;
            Haptics=PlayerPrefs.GetInt("zl.touch",0)!=0;
            Quality=Mathf.Clamp(PlayerPrefs.GetInt("zl.quality",0),0,3);
            HanStyle.IndustrialVehicles=PlayerPrefs.GetInt(VehicleStyleKey,0)!=0;
            ApplyDetail();
        }

        // Keep existing actors and their labels in sync for the whole match.
        // This preference is local, never sent to the host or stored in a save.
        private bool CanChangeVehicleStyle => Host==null && !InRealm && !IsNetworked &&
            (_page==Page.WorldSetup || _page==Page.Setup || (_page==Page.Sound && _previous==Page.Home));

        private void DrawVehicleStyle(float x,float y,float width)
        {
            bool industrial=HanStyle.IndustrialVehicles;
            string label=industrial ? "火器载具　工业车辆" : "火器载具　国风机关";
            bool canChange=CanChangeVehicleStyle;
            if(!JewelButton(x,y,width,44,canChange ? label+"  ⇄" : label,disabled:!canChange,selected:industrial)) return;
            HanStyle.IndustrialVehicles=!industrial;
            PlayerPrefs.SetInt(VehicleStyleKey,HanStyle.IndustrialVehicles ? 1 : 0);
            PlayerPrefs.Save();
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
            if (AtmosphereRig!=null) AtmosphereRig.Detail=_detail;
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
            if(Btn(x+207,y+106,244,46,DragToMarch ? "单指拖动　拖兵行军" : "单指拖动　直接框选",selected:DragToMarch))
            {
                DragToMarch=!DragToMarch;
                PlayerPrefs.SetInt("zl.dragMarch",DragToMarch ? 1 : 0);
                PlayerPrefs.Save();
            }
            Txt(x+458,y+106,364,46,DragToMarch ? "短拖友军行军，按住再拖框选" : "双指移动镜头，选兵后点地行军",16);
            DrawVehicleStyle(x,y+159,244);
            Txt(x+258,y+159,564,44,!CanChangeVehicleStyle ? "返回首页后可切换载具外观" :
                "仅改变机关火器时代 9 种载具的外观与名称，战斗规则不变。",16);
        }
    }
}
