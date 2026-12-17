using System;
using System.IO;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap : MonoBehaviour
    {
        public MapKind Map = MapKind.Valley;
        public Era Era = Era.Kingdom;
        public MatchMode Mode = MatchMode.Lords;
        public uint Seed = 2718;
        public int InitialArmy = 12;
        public float TimeScale = 1f;
        private bool _paused;
        public bool Paused
        {
            get => _paused;
            set
            {
                _paused=value;
                _realm?.Pause(value);
            }
        }
        public ArtCatalog Catalog;
        public RtsCameraController CameraController;
        public ZhuluAtmosphereRig AtmosphereRig;
        public FordGameHost Host { get; private set; }
        public int PlayerSide { get; private set; }
        public bool IsNetworked => _link!=null;
        public bool IsPlaying => _page==Page.Battle && Host!=null && !_background && _debt<1 && (!IsNetworked || _link.Online);
        public bool InRealm => _realm!=null;

        private enum Page { Home, Setup, WorldSetup, Battle, World, Pause, Slots, Help, Sound, Network, Lobby, Result }
        private Page _page, _previous, _resume;
        private RealmState _realm;
        private RtsInputController _input;
        private BattleAudio _sound;
        private SlotStore _store;
        private string _notice="";
        private double _accumulator, _debt;
        private bool _background;
        private long _sleepStart;
        private float _autoAt;

        private void Start()
        {
            if(CameraController==null && Camera.main!=null)
                CameraController=Camera.main.GetComponent<RtsCameraController>() ?? Camera.main.gameObject.AddComponent<RtsCameraController>();
            if(AtmosphereRig==null) AtmosphereRig=GetComponent<ZhuluAtmosphereRig>() ?? gameObject.AddComponent<ZhuluAtmosphereRig>();
            _input=GetComponent<RtsInputController>() ?? gameObject.AddComponent<RtsInputController>();
            _input.Bootstrap=this;
            _sound=gameObject.AddComponent<BattleAudio>();
            _store=new SlotStore(Path.Combine(Application.persistentDataPath,"zhulu"));
            _seedField=Seed.ToString();
            _armyIndex=Math.Max(0,Array.IndexOf(Army,InitialArmy));
            _page=Page.Home;
        }

        public string Issue(SimCommand cmd)
        {
            if(!IsPlaying || Host.State.Winner!=-2) return "对局未开始";
            string error;
            if(IsNetworked && !_link.Online) error="正在重连";
            else if(IsNetworked && !_link.Server)
                error=_link.Send("C"+JsonUtility.ToJson(cmd)) ? "" : "网络繁忙";
            else error=Host.Submit(PlayerSide,cmd);
            _sound.Cue(!string.IsNullOrEmpty(error) ? "reject" : cmd.Type==CommandType.Dispatch ? "dispatch"
                : cmd.Type==CommandType.Group ? "group" : "order");
            return error;
        }

        public void ShowMenu()
        {
            if(_page!=Page.Battle && _page!=Page.World) return;
            _resume=_page;
            _page=Page.Pause;
            _notice="";
        }

        private void OpenBattle(FordGameHost host,int side)
        {
            ClearScene();
            Host=host;
            PlayerSide=side;
            _input.PlayerSide=side;
            _input.ResetBattle();
            _sound.ResetMatch();
            CameraController.ResetView(side);
            CameraController.Focus(TerrainMeshBuilder.SimToWorld(host.Map,host.Home(side),host.State.Tick));
            TimeScale=1;
            _page=Page.Battle;
            _notice="";
            _autoAt=Time.realtimeSinceStartup+90;
            CreateScene();
        }

        private void StartMatch(MatchConfig config,int side)
        {
            var host=new FordGameHost();
            host.CreateMatch(config);
            Paused=false;
            _accumulator=_debt=0;
            OpenBattle(host,side);
            if(InRealm) _realm.UpdateFront(host.State);
            if(!IsNetworked) AutoSave();
        }

        private void EnterFront(int from,int to,int count)
        {
            _notice=_realm.TakeOver(from,to,count,out var config);
            if(_notice=="") StartMatch(config,0);
        }

        public void ReturnToRealm()
        {
            if(InRealm) { _page=Page.World; _notice=""; }
        }

        private void ViewFront()
        {
            if(_realm?.InBattle==true && Host!=null) _page=Page.Battle;
        }

        private void WithdrawFront() => FinishFront(true);

        private void FinishFront(bool withdraw)
        {
            if(Host==null || _realm?.InBattle!=true) return;
            _realm.ResolveFront(Host.State,withdraw);
            _notice=_realm.News[_realm.News.Count-1];
            ClearScene();
            Host=null;
            if(_page==Page.Battle) _page=Page.World;
            else _resume=Page.World;
            AutoSave();
        }

        private void Leave()
        {
            CloseNetwork();
            ClearScene();
            _realm=null;
            Host=null;
            Paused=false;
            TimeScale=1;
            _accumulator=_debt=0;
            _notice="";
            _page=Page.Home;
        }

        private bool Active => _page==Page.Battle || _page==Page.World;
        private bool Running => IsNetworked
            ? _link.Server && _link.Online && _started && Host!=null && Host.State.Winner==-2
            : Active && !Paused;

        private void Update()
        {
            if(_background) return;
            if(IsNetworked) PumpNetwork();
            if(Running)
            {
                float rate=IsNetworked || _realm?.InBattle==true ? 1 : TimeScale;
                if(_debt<=0) _accumulator+=Time.unscaledDeltaTime*rate;
                else
                {
                    double slice=Math.Min(_debt,Host!=null ? 2 : 21600);
                    _debt-=slice;
                    _accumulator+=slice;
                }
                if(Host!=null)
                {
                    while(_accumulator+1e-9>=FordGameHost.StepSeconds && Host!=null)
                    {
                        Host.Step();
                        _accumulator-=FordGameHost.StepSeconds;
                        if(InRealm && Host.State.Tick%10==0)
                        {
                            _realm.UpdateFront(Host.State);
                            _realm.Advance(1,StageSave);
                        }
                        if(Host.State.Winner==-2) continue;
                        if(InRealm) FinishFront(false);
                        else
                        {
                            _page=Page.Result;
                            _debt=_accumulator=0;
                            if(IsNetworked) SendSnapshot();
                        }
                        break;
                    }
                }
                if(InRealm && Host==null && _accumulator>=1)
                {
                    long seconds=(long)_accumulator;
                    _accumulator-=seconds;
                    _realm.Advance(seconds,StageSave);
                }
                if(!IsNetworked && Active && Time.realtimeSinceStartup>=_autoAt) AutoSave();
            }
            if(_scene!=null)
            {
                bool show=_page!=Page.World && _page!=Page.Home && _debt<1;
                if(_scene.activeSelf!=show) _scene.SetActive(show);
                if(show) SyncScene();
            }
            var center=CameraController==null ? new Vec2(42,25) : TerrainMeshBuilder.WorldToSim(CameraController.Pivot);
            _sound.Sync(Host,PlayerSide,IsPlaying && !Paused,center);
        }

        private void OnApplicationPause(bool background)
        {
            if(_background==background || _store==null) return;
            _background=background;
            if(IsNetworked) { _link.Suspend(background); return; }
            if(background)
            {
                _sleepStart=Running ? DateTime.UtcNow.Ticks : 0;
                if(Active || Host!=null || InRealm) AutoSave();
            }
            else if(_sleepStart>0)
            {
                _debt+=Math.Max(0,(DateTime.UtcNow.Ticks-_sleepStart)/(double)TimeSpan.TicksPerSecond);
                _sleepStart=0;
                AutoSave();
            }
        }

        private void OnApplicationQuit()
        {
            _sleepStart=0;
            if(!IsNetworked && _store!=null && (InRealm || Host?.State.Winner==-2)) AutoSave();
            CloseNetwork();
        }

        private void OnDestroy()
        {
            CloseNetwork();
            ClearScene();
        }
    }
}
