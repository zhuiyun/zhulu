using System;
using System.IO;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    [Serializable]
    internal sealed class SaveGame
    {
        public int Version=1, Side;
        public bool World, Front, ShowWorld, Halted;
        public long Background;
        public double Debt, Remainder;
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

        private bool WriteSlot(string key,bool automatic=false)
        {
            if(IsNetworked || (!InRealm && Host==null)) return false;
            try
            {
                var data=new SaveGame {
                    Side=PlayerSide, ShowWorld=_page==Page.World || (!Active && _resume==Page.World),
                    World=InRealm, Front=InRealm && _realm.InBattle, Realm=_realm, Battle=Host?.State,
                    Rate=TimeScale, Halted=Paused, Debt=_debt, Remainder=Math.Max(0,_accumulator),
                    Background=automatic ? _sleepStart : 0
                };
                string context=InRealm ? $"{_realm.Local.Name} · {_realm.Cells.Count} 地区 · {_realm.Time/3600}时{_realm.Time/60%60}分"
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
                if(data==null || data.Version!=1 || data.Side<0 || data.Side>1) throw new InvalidDataException("存档版本不匹配");
                RealmState realm=data.World ? data.Realm : null;
                if(data.World && (realm?.Cells==null || Array.IndexOf(RealmState.Sizes,realm.Cells.Count)<0 ||
                    realm.InBattle!=data.Front || realm.Player<0 || realm.Player>=realm.Powers.Count))
                    throw new InvalidDataException("缺少全境数据");
                FordGameHost host=null;
                if(!data.World || data.Front)
                {
                    if(data.Battle?.Config==null || data.Battle.Config.Front!=data.Front || data.Battle.Version!=1 ||
                        data.Battle.Config.AiMask==0) throw new InvalidDataException("无法读取战局");
                    host=new FordGameHost();
                    host.Restore(data.Battle);
                }
                Leave();
                _realm=realm;
                if(host!=null) OpenBattle(host,data.Side);
                if(data.World && (host==null || data.ShowWorld)) _page=Page.World;
                if(host?.State.Winner>=-1 && !data.World) _page=Page.Result;
                Paused=data.Halted;
                TimeScale=data.Front ? 1 : Mathf.Max(1,data.Rate);
                _autoAt=Time.realtimeSinceStartup+90;
                _debt=data.Debt;
                _accumulator=data.Remainder;
                if(resume && !Paused && data.Background>0)
                    _debt+=Math.Max(0,(DateTime.UtcNow.Ticks-data.Background)/(double)TimeSpan.TicksPerSecond);
                _sleepStart=0;
                if(resume && data.Background>0) AutoSave();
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
            if(IsNetworked) return;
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
