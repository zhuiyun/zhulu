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
        private const string LatestKey="zl.latest";
        private string Prefix => InRealm ? "world" : "battle";
        private bool _worldSlots;
        private int _slotTab;
        private readonly string[] _titles=new string[7];
        private static bool DailySlot(string key) => key.StartsWith("worldD",StringComparison.Ordinal);

        private bool WriteSlot(string key,bool automatic=false)
        {
            if(IsSpectating || IsNetworked || (!InRealm && Host==null)) return false;
            try
            {
                var data=new SaveGame {
                    Side=PlayerSide, ShowWorld=_page==Page.World || (!Active && _resume==Page.World),
                    World=InRealm, Front=InRealm && _realm.InBattle, Realm=_realm, Battle=Host?.State,
                    Rate=TimeScale, Halted=Paused || _suspendCatchUp, QuickPaused=automatic && _quickSleeping,
                    Debt=automatic ? _debt : 0, Remainder=DailySlot(key) ? 0 : Math.Max(0,_accumulator),
                    WorldFraction=_worldFraction, Background=automatic ? _sleepStart : 0
                };
                string terrain=InRealm && _realm.Sandbox ? RealmState.WorldNames[_realm.WorldIndex] :
                    InRealm ? $"{_realm.Cells.Count} 地区" : "";
                string context=InRealm ? $"{_realm.Local.Name} · {terrain} · {_realm.Time/3600}时{_realm.Time/60%60}分"
                    : $"{Modes[(int)Host.State.Config.Mode]} · {Host.State.Tick/600:00}:{Host.State.Tick/10%60:00}";
                _store.Write(key,DateTime.Now.ToString("MM-dd HH:mm")+"    "+context,JsonUtility.ToJson(data));
                if(automatic)
                {
                    PlayerPrefs.SetString(LatestKey,key);
                    PlayerPrefs.Save();
                }
                return true;
            }
            catch(Exception e) { _notice="保存失败 · "+e.Message; return false; }
        }

        private bool AutoSave()
        {
            if (IsSpectating || IsNetworked) return false;
            _autoAt=Time.realtimeSinceStartup+90;
            string counter=Prefix+".next";
            int n=PlayerPrefs.GetInt(counter,0)%3;
            PlayerPrefs.SetInt(counter,(n+1)%3);
            return WriteSlot(Prefix+"A"+n,true);
        }

        private void StageSave(RealmState realm) => WriteSlot("worldD"+((realm.Time/86400-1)%7));

        private void LoadSlot(string key,bool resume=false)
        {
            try
            {
                var data=JsonUtility.FromJson<SaveGame>(_store.Read(key));
                if(data==null || data.Version<1 || data.Version>2 || data.Side<0 || data.Side>1) throw new InvalidDataException("存档版本不匹配");
                if(double.IsNaN(data.Debt) || double.IsInfinity(data.Debt) || data.Debt<0 ||
                   float.IsNaN(data.Rate) || float.IsInfinity(data.Rate) || data.Rate<0 || data.Rate>120 ||
                    double.IsNaN(data.WorldFraction) || data.WorldFraction<0 || data.WorldFraction>=1 ||
                    double.IsNaN(data.Remainder) || double.IsInfinity(data.Remainder) || data.Remainder<0)
                    throw new InvalidDataException("存档时间无效");
                RealmState realm=data.World ? data.Realm : null;
                if (realm != null && !realm.Sandbox) throw new InvalidDataException("该存档属于已移除的格子分区模式，原存档已保留，请从三维地图开始新局");
                if(data.World && (realm?.Cells==null || realm.Powers==null || (realm.Sandbox ? !realm.ValidWorld() : Array.IndexOf(RealmState.Sizes,realm.Cells.Count)<0) ||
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
                    if(data.Front && data.Battle.Winner!=-2)
                    {
                        // An older daily checkpoint may have already advanced the
                        // realm clock for the last tick, but not applied its result.
                        realm.ResolveFront(data.Battle,false);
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
                bool daily=DailySlot(key);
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
            catch(Exception ex) { _notice="读档失败 · "+ex.Message; }
        }

        private string SlotKey(int i) => (_worldSlots ? "world" : "battle")+("MAD"[_slotTab])+i;
        private int SlotCount => _slotTab==2 ? 7 : _slotTab==0 && _worldSlots ? 5 : 3;
        private void RefreshTitles()
        {
            for(int i=0;i<SlotCount;i++) _titles[i]=_store.Title(SlotKey(i));
        }

        private void Slots()
        {
            if(IsSpectating || IsNetworked) return;
            _previous=_page;
            _worldSlots=InRealm;
            _page=Page.Slots;
            _slotTab=0;
            _notice="";
            RefreshTitles();
        }

        private void DrawSlots()
        {
            if(Btn(30,16,105,40,"返回")) { _page=_previous; _notice=""; }
            if(_previous==Page.Home && Btn(150,16,158,40,_worldSlots ? "全境  /  切换" : "遭遇  /  切换",true))
            {
                _worldSlots=!_worldSlots;
                _slotTab=0;
                RefreshTitles();
                return;
            }
            string[] types={"手动存档","自动存档","每日结算"};
            for(int i=0;i<(_worldSlots ? 3:2);i++)
                if(Btn(330+i*149,16,142,40,types[i],i==_slotTab)) { _slotTab=i; RefreshTitles(); }
            float h=Math.Min(54,(H-112)/SlotCount);
            for(int i=0;i<SlotCount;i++)
            {
                float y=75+i*h;
                Box(32,y,W-64,h-4,PanelColor);
                Txt(53,y,W-340,h-4,"0"+(i+1)+"      "+(_titles[i]=="" ? "空白" : _titles[i]));
                if(_previous==Page.Pause && _slotTab==0 && Btn(W-269,y,108,h-4,"保存"))
                {
                    if(WriteSlot(SlotKey(i))) _notice="已保存到 "+(i+1)+" 号位";
                    RefreshTitles();
                }
                if(_titles[i]!="" && Btn(W-149,y,108,h-4,"读取",true)) { LoadSlot(SlotKey(i)); return; }
            }
        }
    }
}
