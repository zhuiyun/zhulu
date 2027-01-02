using System;
using System.IO;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    [Serializable]
    internal sealed class SaveGame
    {
        public int Version=2, Side;
        public bool World, Front, Halted;
        public long Background;
        public double Debt, Remainder, WorldFraction;
        public float Rate;
        public RealmState Realm;
        public LegacyFront Battle;
    }

    public sealed partial class RealmBootstrap
    {
        // Keep pre-campaign files intact, including other worlds that shared
        // the old manual, daily and autosave rings.
        private const string CampaignPrefix="campaign", LatestKey="zl.campaign.latest";
        private string Prefix => CampaignPrefix;
        private int _slotTab;
        private readonly string[] _titles=new string[7];
        private readonly string[] _readKeys=new string[7];
        private static bool DailySlot(string key) => key.StartsWith(CampaignPrefix+"D",StringComparison.Ordinal) ||
            key.StartsWith("worldD",StringComparison.Ordinal);
        private static bool Campaign(RealmState realm) => realm!=null && realm.Sandbox &&
            realm.WorldIndex==RealmState.CampaignWorld;

        private bool WriteSlot(string key,int autoIndex=-1,bool asyncDisk=false)
        {
            if(IsSpectating || IsNetworked || !Campaign(_realm)) return false;
            bool automatic=autoIndex>=0;
            try
            {
                var data=new SaveGame {
                    Side=0,
                    World=true, Realm=_realm,
                    Rate=TimeScale, Halted=Paused || _suspendCatchUp,
                    Debt=automatic ? _debt : 0, Remainder=DailySlot(key) ? 0 : Math.Max(0,_accumulator),
                    Background=automatic ? _sleepStart : 0
                };
                string context=$"{_realm.Local.Name} · {RealmState.WorldNames[RealmState.CampaignWorld]} · {_realm.Time/3600}时{_realm.Time/60%60}分";
                string stamp=DateTime.Now.ToString("MM-dd HH:mm")+"    "+context;
                string json=JsonUtility.ToJson(data);
                if(asyncDisk) _store.WriteAsync(key,stamp,json);
                else _store.Write(key,stamp,json);
                if(automatic)
                {
                    _homeSave=null;
                    PlayerPrefs.SetString(LatestKey,key);
                    PlayerPrefs.SetInt(Prefix+".next",(autoIndex+1)%3);
                    if(!asyncDisk) PlayerPrefs.Save();
                }
                return true;
            }
            catch(Exception e) { _notice="保存失败 · "+e.Message; return false; }
        }

        private bool AutoSave(bool asyncDisk=false)
        {
            if (IsSpectating || IsNetworked) return false;
            _autoAt=Time.realtimeSinceStartup+90;
            int n=PlayerPrefs.GetInt(Prefix+".next",0)%3;
            return WriteSlot(Prefix+"A"+n,n,asyncDisk);
        }

        private void StageSave(RealmState realm) => WriteSlot(CampaignPrefix+"D"+((realm.CalendarSeconds/86400-1)%7));

        // Old titles end with “ · 地图名 · 游戏时间”. Inspect the last field
        // separator so a custom name containing the map name cannot spoof it.
        private string CampaignTitle(string key)
        {
            string title=_store.Title(key);
            int end=title.LastIndexOf(" · ",StringComparison.Ordinal);
            return end>0 && title.Substring(0,end).EndsWith(" · "+RealmState.WorldNames[RealmState.CampaignWorld],
                StringComparison.Ordinal) ? title : "";
        }

        // Resolve the actual campaign ring once on entering the home screen.
        // Reading full save files during every repaint would stall the menu.
        private string _homeSave,_homeStamp;
        private void FindCampaign()
        {
            _homeSave=_homeStamp="";
            // A previous build's latest pointer may refer to a different mode.
            // Search only the campaign and legacy world autosave rings.
            foreach(string prefix in new[]{CampaignPrefix,"world"})
            {
                string latest=PlayerPrefs.GetString(prefix==CampaignPrefix ? LatestKey : "zl.latest","");
                int next=PlayerPrefs.GetInt(prefix+".next",0)%3;
                for(int i=0;i<3;i++)
                    if(latest==prefix+"A"+i) next=i+1;
                for(int i=0;i<3;i++)
                {
                    string key=prefix+"A"+((next+2-i)%3);
                    string title=CampaignTitle(key);
                    if(title=="")continue;
                    _homeSave=key;
                    _homeStamp=title;
                    return;
                }
            }
        }

        private void ContinueCampaign()
        {
            FindCampaign();
            if(_homeSave!="") LoadSlot(_homeSave,true);
            else _notice="还没有万里山河的自动存档";
        }

        private void LoadSlot(string key,bool resume=false)
        {
            try
            {
                var data=JsonUtility.FromJson<SaveGame>(_store.Read(key));
                // The title is only an index. Check the decoded snapshot before
                // replacing the player's current session.
                if(data==null || !data.World || !Campaign(data.Realm))
                    throw new InvalidDataException("仅支持万里山河存档，原存档已保留");
                RestoreSnapshot(data,DailySlot(key),resume);
            }
            catch(Exception ex) { _notice="读档失败 · "+ex.Message; }
        }

        private void RestoreSnapshot(SaveGame data,bool daily,bool resume)
        {
            if(data==null || data.Version<1 || data.Version>2 || data.Side<0 || data.Side>1) throw new InvalidDataException("存档版本不匹配");
            if(double.IsNaN(data.Debt) || double.IsInfinity(data.Debt) || data.Debt<0 ||
               float.IsNaN(data.Rate) || float.IsInfinity(data.Rate) || data.Rate<0 || data.Rate>120 ||
                double.IsNaN(data.WorldFraction) || data.WorldFraction<0 || data.WorldFraction>=1 ||
                double.IsNaN(data.Remainder) || double.IsInfinity(data.Remainder) || data.Remainder<0)
                throw new InvalidDataException("存档时间无效");
            RealmState realm=data.World ? data.Realm : null;
            realm?.RestoreCampaignRoster();
            if(realm!=null) LoadOpenPlots(realm);
            if(data.World && (realm?.Cells==null || realm.Powers==null || !realm.ValidWorld() ||
                realm.HasLegacyFront!=data.Front || realm.Player<0 || realm.Player>=realm.Powers.Count))
                throw new InvalidDataException("缺少全境数据");
            if(!Campaign(realm))throw new InvalidDataException("仅支持万里山河存档");
            if(data.Front)
            {
                realm.MigrateFront(data.Battle);
                data.Remainder+=data.WorldFraction+(data.Battle.Tick%10)*.1;
                data.Front=false;
                data.Battle=null;
            }
            Leave();
            _realm=realm;
            _realm.RestorePowerNames();
            _realm.EnableDirectControl();
            _page=Page.World;
            Paused=data.Halted;
            TimeScale=1;
            _autoAt=Time.realtimeSinceStartup+90;
            // Older day snapshots could capture the remainder of an entire replay slice.
            _debt=daily || !Active ? 0 : data.Debt;
            _accumulator=daily ? 0 : data.Remainder;
            _suspendCatchUp=Paused && _debt>0;
            if(_suspendCatchUp) Paused=false;
            bool returning=resume && Active && !daily && !data.Halted;
            if(returning && data.Background!=0) AddAbsence(data.Background);
            if(_debt>0) OfferRecoveryChoice();
            if(resume && data.Background!=0) AutoSave();
        }

        private string SlotKey(int i,string prefix=CampaignPrefix) => prefix+"MAD"[_slotTab]+i;
        private int SlotCount => _slotTab==2 ? 7 : _slotTab==0 ? 5 : 3;
        private void RefreshTitles()
        {
            for(int i=0;i<SlotCount;i++)
            {
                _readKeys[i]=SlotKey(i);
                _titles[i]=CampaignTitle(_readKeys[i]);
                if(_titles[i]!="") continue;
                _readKeys[i]=SlotKey(i,"world");
                _titles[i]=CampaignTitle(_readKeys[i]);
            }
        }

        private void Slots()
        {
            if(IsSpectating || IsNetworked) return;
            _previous=_page;
            _page=Page.Slots;
            _slotTab=0;
            _notice="";
            RefreshTitles();
        }

        private void DrawSlots()
        {
            if(Btn(30,16,105,40,"返回")) { _page=_previous; _notice=""; }
            Txt(158,16,155,40,"万里山河",18);
            string[] types={"手动存档","自动存档","每日结算"};
            for(int i=0;i<types.Length;i++)
                if(Btn(330+i*149,16,142,40,types[i],selected:i==_slotTab)) { _slotTab=i; _notice=""; RefreshTitles(); }
            float h=Math.Min(54,(H-112)/SlotCount);
            for(int i=0;i<SlotCount;i++)
            {
                float y=75+i*h;
                ChibiTheme.Info(new Rect(32,y,W-64,h-4));
                Txt(53,y,W-340,h-4,"0"+(i+1)+"      "+(_titles[i]=="" ? "空白" : _titles[i]));
                if(_previous==Page.Pause && _slotTab==0 && Btn(W-269,y+2,108,h-10,"保存"))
                {
                    if(WriteSlot(SlotKey(i))) _notice="已保存到 "+(i+1)+" 号位";
                    RefreshTitles();
                }
                if(Btn(W-149,y+2,108,h-10,"读取",true,disabled:_titles[i]=="")) { LoadSlot(_readKeys[i]); return; }
            }
        }
    }
}
