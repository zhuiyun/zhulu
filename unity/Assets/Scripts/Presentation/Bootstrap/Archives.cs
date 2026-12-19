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
        public bool World, Front, ShowWorld, Halted, QuickPaused;
        public long Background;
        public double Debt, Remainder, WorldFraction;
        public float Rate;
        public RealmState Realm;
        public SimState Battle;
    }

    public sealed partial class BattleBootstrap
    {
        // Keep pre-campaign files intact, including other worlds that shared
        // the old manual, daily and autosave rings.
        private const string CampaignPrefix="campaign", LatestKey="zl.campaign.latest";
        private string Prefix => InRealm ? CampaignPrefix : "practice";
        private int _slotTab;
        private readonly string[] _titles=new string[7];
        private readonly string[] _readKeys=new string[7];
        private static bool DailySlot(string key) => key.StartsWith(CampaignPrefix+"D",StringComparison.Ordinal) ||
            key.StartsWith("worldD",StringComparison.Ordinal);
        private static bool Campaign(RealmState realm) => realm!=null && realm.Sandbox &&
            realm.WorldIndex==RealmState.CampaignWorld;

        private bool WriteSlot(string key,int autoIndex=-1)
        {
            if(_commandDrill || IsSpectating || IsNetworked || (InRealm ? !Campaign(_realm) : Host==null)) return false;
            bool automatic=autoIndex>=0;
            try
            {
                var data=new SaveGame {
                    Side=PlayerSide, ShowWorld=_page==Page.World || (!Active && _resume==Page.World),
                    World=InRealm, Front=InRealm && _realm.InBattle, Realm=_realm, Battle=Host?.State,
                    Rate=TimeScale, Halted=Paused || _suspendCatchUp, QuickPaused=automatic && _quickSleeping,
                    Debt=automatic ? _debt : 0, Remainder=DailySlot(key) ? 0 : Math.Max(0,_accumulator),
                    WorldFraction=_worldFraction, Background=automatic ? _sleepStart : 0
                };
                string context=InRealm
                    ? $"{_realm.Local.Name} · {RealmState.WorldNames[RealmState.CampaignWorld]} · {_realm.Time/3600}时{_realm.Time/60%60}分"
                    : $"{Host.State.Tick/600:00}:{Host.State.Tick/10%60:00}";
                _store.Write(key,DateTime.Now.ToString("MM-dd HH:mm")+"    "+context,JsonUtility.ToJson(data));
                if(automatic)
                {
                    PlayerPrefs.SetString(InRealm ? LatestKey : "zl.practice.latest",key);
                    PlayerPrefs.SetInt(Prefix+".next",(autoIndex+1)%3);
                    PlayerPrefs.Save();
                }
                return true;
            }
            catch(Exception e) { _notice="保存失败 · "+e.Message; return false; }
        }

        private bool AutoSave()
        {
            if (_commandDrill || IsSpectating || IsNetworked) return false;
            _autoAt=Time.realtimeSinceStartup+90;
            int n=PlayerPrefs.GetInt(Prefix+".next",0)%3;
            return WriteSlot(Prefix+"A"+n,n);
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

        private void ContinueCampaign()
        {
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
                    if(CampaignTitle(key)=="") continue;
                    LoadSlot(key,true);
                    return;
                }
            }
            _notice="还没有万里山河的自动存档";
        }

        private void LoadSlot(string key,bool resume=false)
        {
            try
            {
                var data=JsonUtility.FromJson<SaveGame>(_store.Read(key));
                // The title is only an index. Check the decoded snapshot before
                // restoring a battle or leaving the player's current session.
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
            if(realm!=null) LoadOpenPlots(realm);
            if(data.World && (realm?.Cells==null || realm.Powers==null || !realm.ValidWorld() ||
                realm.InBattle!=data.Front || realm.Player<0 || realm.Player>=realm.Powers.Count))
                throw new InvalidDataException("缺少全境数据");
            FordGameHost host=null;
            if(!data.World || data.Front)
            {
                if(data.Battle?.Config==null || data.Battle.Players?.Length!=2 || data.Battle.Units==null || data.Battle.Buildings==null || data.Battle.Config.Front!=data.Front || data.Battle.Version!=1 ||
                    data.Battle.Config.AiMask==0) throw new InvalidDataException("无法读取战局");
                if(!Enum.IsDefined(typeof(MatchMode),data.Battle.Config.Mode) ||
                   !Enum.IsDefined(typeof(MapKind),data.Battle.Config.Map) ||
                   !Enum.IsDefined(typeof(Era),data.Battle.Config.Era) || data.Battle.Config.LayoutVersion<0 || data.Battle.Config.LayoutVersion>FordGameHost.CurrentLayoutVersion) throw new InvalidDataException("不支持此地图版本");
                if(data.Battle.Points?.Count!=3 || data.Battle.Players[0]==null || data.Battle.Players[1]==null)
                    throw new InvalidDataException("缺少据点或阵营");
                if(data.Version==1)
                {
                    data.Battle.Config.LayoutVersion=0;
                    foreach(var p in data.Battle.Points) p.FlagSide=-1;
                }
                if(data.Front)
                {
                    // An older daily checkpoint may have already advanced the
                    // realm clock for the last tick, but not applied its result.
                    // Preserve actual survivors from unfinished legacy fronts without reopening the old map.
                    realm.ResolveFront(data.Battle,data.Battle.Winner==-2);
                    data.Remainder+=data.WorldFraction+(data.Battle.Tick%10)*FordGameHost.StepSeconds;
                    data.Front=false;
                }
                else
                {
                    host=new FordGameHost();
                    host.Restore(data.Battle);
                }
            }
            Leave();
            _realm=realm;
            if (_realm != null) _realm.EnableDirectControl();
            if(host!=null) OpenBattle(host,data.Side);
            if(data.World && (host==null || data.ShowWorld)) _page=Page.World;
            if(host?.State.Winner>=-1 && !data.World) _page=Page.Result;
            Paused=data.Halted;
            TimeScale=1;
            _autoAt=Time.realtimeSinceStartup+90;
            // Older day snapshots could capture the remainder of an entire replay slice.
            _debt=daily || QuickPauses || !Active ? 0 : data.Debt;
            _worldFraction=data.Front ? data.WorldFraction : 0;
            _accumulator=daily ? 0 : data.Remainder;
            _suspendCatchUp=Paused && _debt>0;
            if(_suspendCatchUp) Paused=false;
            bool returning=resume && Active && !daily && !data.Halted;
            if(returning && QuickPauses && (data.QuickPaused || data.Background!=0 || data.Debt>0))
                ReportRecovery(QuickPauseMessage);
            else if(returning && data.Background!=0) AddAbsence(data.Background);
            if(_debt>0) OfferRecoveryChoice();
            if(resume && (data.Background!=0 || data.QuickPaused || QuickPauses && data.Debt>0)) AutoSave();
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
