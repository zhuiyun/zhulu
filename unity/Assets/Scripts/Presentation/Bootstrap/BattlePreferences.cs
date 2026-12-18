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
        private int _personality;
        private bool _switchDefender;
        private float _nextPulse;
        private static readonly string[] Doctrines={"随机","强攻","固守","兴业","游骑","控点","护运","均衡"};
        private static readonly string[] Tiers={"自动","省电","均衡","精细"};
        private int DefendingSide => (Mode==MatchMode.Survival ? (_hosting ? 0 : _side) : 1)^(_switchDefender ? 1 : 0);
        private const string VehicleStyleKey="zl.industrialVehicles";

        private void LoadPreferences()
        {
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
            (_page==Page.Setup || _page==Page.WorldSetup || (_page==Page.Sound && _previous==Page.Home));

        private void DrawVehicleStyle(float x,float y,float width)
        {
            bool industrial=HanStyle.IndustrialVehicles;
            string label=industrial ? "火器载具　工业车辆" : "火器载具　国风机关";
            if(!CanChangeVehicleStyle)
            {
                Txt(x,y,width,44,label,17);
                return;
            }
            if(!Btn(x,y,width,44,label+"  ⇄",industrial)) return;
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
                if(!Btn(x+dx,y,201,46,label+(value ? "　开" : "　关"),value)) return value;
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
                if(Btn(x+108+i*178,y+53,172,45,Tiers[i],Quality==i))
                {
                    Quality=i;
                    PlayerPrefs.SetInt("zl.quality",Quality);
                    PlayerPrefs.Save();
                    ApplyDetail();
                }
            if(Btn(x,y+106,201,46,"试听军令")) _sound.Cue("order");
            if(Btn(x+207,y+106,244,46,DragToMarch ? "单指拖动　拖兵行军" : "单指拖动　直接框选",DragToMarch))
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

        private void DrawBattleSetup(float x,float y)
        {
            for(int i=0;i<Modes.Length;i++)
                if(Btn(x+i*120,y,115,44,Modes[i],(int)Mode==i))
                {
                    Mode=(MatchMode)i;
                    _switchDefender=false;
                }
            for(int i=0;i<Maps.Length;i++)
                if(MapChoice(x+i%6*140,y+50+i/6*50,i)) Map=(MapKind)i;
            float row=y+151;
            if(_aiSetup)
            {
                Txt(x,row,196,43,"西岸 AI    对    东岸 AI",16);
                if(Btn(x+199,row,246,43,_shareAi ? "局域网共享 · 全图" : "仅本机观看",_shareAi))
                    _shareAi=!_shareAi;
            }
            else
            {
                Txt(x,row,322,43,"己方与对手 · 按出生岸分配",16);
                if(!_hosting && Btn(x+329,row,118,43,"交换出生岸")) _side=1-_side;
            }
            if(Mode==MatchMode.Lords) Txt(x+463,row,195,43,"双方各 4 名农民");
            else if(Btn(x+453,row,196,43,"初始兵力  "+Army[_armyIndex]+" 人 / 方")) _armyIndex=(_armyIndex+1)%Army.Length;
            if(Mode==MatchMode.Siege || Mode==MatchMode.Survival)
            {
                if(Btn(x+655,row,179,43,DefendingSide==0 ? "西岸守城 ⇄" : "东岸守城 ⇄")) _switchDefender=!_switchDefender;
            }
            else if(!_hosting && Btn(x+655,row,179,43,(_aiSetup ? "双方方略  " : "敌军方略  ")+Doctrines[_personality]))
                _personality=(_personality+1)%Doctrines.Length;
            Txt(x,y+196,838,27,Objectives[(int)Mode],15);
            int n=Army[_armyIndex];
            bool attacker=Mode==MatchMode.Siege && DefendingSide!=(_hosting ? 0 : _side);
            int income=FordEconomySim.OpeningIncome(Era,n,attacker);
            int demand=FordEconomySim.OpeningUpkeep(Era,n,attacker);
            string force=attacker ? "攻方含两台器械" : Mode==MatchMode.Siege ? "守方" : "基础阵容";
            string budget=Mode==MatchMode.Lords ? "基础物资 +12 / 分　·　农民自动采集　·　农民自给" :
                $"{force}　物资 {FordEconomySim.OpeningFood(Era,n,attacker)}　收入 +{income} / 分　军需 −{demand} / 分　净额 {income-demand:+0;-0;0} / 分";
            Label(new Rect(x,y+222,838,29), budget,15,Gold,TextAnchor.MiddleLeft);
        }
    }
}
