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
        public bool IsPlaying => _page==Page.Battle && Host!=null && !_background && _debt<=0 && (!IsNetworked || _link.Online) && !WatchDisconnected;
        public bool InRealm => _realm!=null;

        private enum Page { Home, Setup, WorldSetup, Battle, World, Pause, Slots, Help, Sound, Network, Lobby, Result, Watch, WatchLobby }
        private Page _page, _previous, _resume;
        private RealmState _realm;
        private RtsInputController _input;
        private BattleAudio _sound;
        private SlotStore _store;
        private string _notice="";
        private double _accumulator, _debt, _worldFraction;
        private bool _background, _quickSleeping, _skipResumeDelta, _commandDrill;
        private long _sleepStart;
        private double _sleepClock;
        private float _autoAt;
        private float _collapseRemaining;

        // The mobile implementation changes rendering frequency, never the game clock.
        partial void BeginMobilePower();
        partial void UpdateMobilePower(bool battleVisible);
        partial void EndMobilePower();
        partial void ClearWorldCards(bool force);

        partial void StartSoundscape();
        partial void MixSoundscape(bool activeBattle);
        private void Start()
        {
            if(CameraController==null && Camera.main!=null)
                CameraController=Camera.main.GetComponent<RtsCameraController>() ?? Camera.main.gameObject.AddComponent<RtsCameraController>();
            if(AtmosphereRig==null) AtmosphereRig=GetComponent<ZhuluAtmosphereRig>() ?? gameObject.AddComponent<ZhuluAtmosphereRig>();
            _input=GetComponent<RtsInputController>() ?? gameObject.AddComponent<RtsInputController>();
            _input.Bootstrap=this;
            _sound=gameObject.AddComponent<BattleAudio>();
            StartSoundscape();
            LoadPreferences();
            _store=new SlotStore(Path.Combine(Application.persistentDataPath,"zhulu"));
            _seedField=Seed.ToString();
            _page=Page.Home;
            BeginMobilePower();
        }

        public string Issue(SimCommand cmd)
        {
            if(IsSpectating) return "观战期间不能下令";
            if(!IsPlaying || Host.State.Winner!=-2) return "对局未开始";
            string error;
            if(IsNetworked && !_link.Online) error="正在重连";
            else if(IsNetworked && !_link.Server)
                error=_link.Send("C"+JsonUtility.ToJson(cmd)) ? "" : "网络繁忙";
            else error=Host.Submit(PlayerSide,cmd);
            _sound.CommandCue(Host.State,PlayerSide,cmd,error);
            if(string.IsNullOrEmpty(error)) Pulse();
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
            CameraController.ResetView(side,IsSpectating);
            CameraController.Focus(TerrainMeshBuilder.SimToWorld(host.Map,host.Home(side),host.State.Tick));
            if(IsSpectating) CameraController.ToggleOverview();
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
            // Fractions accrued before taking command belong to the realm, not to the new fight.
            _worldFraction=InRealm ? Math.Max(0,_accumulator) : 0;
            _accumulator=_debt=0;
            ClearRecovery();
            OpenBattle(host,side);
            if(InRealm) _realm.UpdateFront(host.State);
            if(!IsNetworked && !IsSpectating) AutoSave();
        }

        // Standalone practice never takes over a running campaign or opens a network room.
        private void BeginCommandDrill()
        {
            if (InRealm || IsNetworked || IsSpectating || _background) return;
            if (_commandDrill ? _page!=Page.Pause : _page!=Page.Help || _previous!=Page.Home || Host!=null) return;
            var host=new FordGameHost();
            host.CreateCommandDrill();
            _commandDrill=true;
            Paused=true;
            _worldFraction=_accumulator=_debt=0;
            ClearRecovery();
            OpenBattle(host,0);
            var lead=host.State.Groups.Find(g=>g.Side==0 && g.Slot==0);
            var shield=host.State.Units.Find(u=>lead?.Ids!=null && Array.IndexOf(lead.Ids,u.Id)>=0);
            if(shield!=null) CameraController.Focus(TerrainMeshBuilder.SimToWorld(host.Map,shield.Pos,host.State.Tick));
            _input.ShowReport("演练已暂停 · 点 1 队拖走伤兵，2 队定点射击，3 队分兵。点右上角「继续」开战。");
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
            _accumulator+=_worldFraction+(Host.State.Tick%10)*FordGameHost.StepSeconds;
            _worldFraction=0;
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
            ReleaseWorldView();
            ClearRecovery();
            _commandDrill=_quickSleeping=_skipResumeDelta=false;
            _sleepStart=0;
            CloseNetwork();
            ResetWatch();
            ClearScene();
            _realm=null;
            Host=null;
            Paused=false;
            TimeScale=1;
            _worldFraction=_accumulator=_debt=0;
            _notice="";
            _page=Page.Home;
            Resources.UnloadUnusedAssets();
        }

        private bool Active => _page==Page.Battle || _page==Page.World;
        private bool Running => !RemoteViewer && (IsNetworked
            ? _link.Server && _link.Online && _started && Host!=null && Host.State.Winner==-2
            : (Active || IsLocalSpectator && Broadcasting && Host?.State.Winner == -2) && !Paused && !_suspendCatchUp);

        private void Update()
        {
            if(_background) return;
            bool wasBattle = _page == Page.Battle && _debt <= 0;
            ClearWorldCards(false);
            // A short detour into the pause/settings screen keeps the current tiles.
            // Do not keep the atlas alongside an active tactical 3D view.
            if(_worldView!=null && (!InRealm || _page==Page.Battle)) ReleaseWorldView();
            if(IsNetworked) PumpNetwork();
            else if(RemoteViewer) ReceiveWatch();
            if(Running && !WaitingForRecoveryChoice)
            {
                bool grand = IsLocalSpectator && FordGameHost.IsGrandBattle(Host?.State.Config);
                float rate=IsNetworked || Broadcasting || grand || _realm?.InBattle==true ? 1 : TimeScale;
                if(_debt<=0)
                {
                    if(!_skipResumeDelta) _accumulator+=Time.unscaledDeltaTime*rate;
                    // A slow device may lag the wall clock. Never skip a simulation
                    // tick or let one large AI frame cause an unbounded catch-up loop.
                    if(grand) _accumulator=Math.Min(_accumulator,2*FordGameHost.StepSeconds);
                }
                else
                {
                    if(!_catchingUp) BeginRecovery();
                    double slice=Math.Min(_debt,Host!=null ? (Host.State.Units.Count>150 ? .5 : 2) : 3600);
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
                            if(Host.State.Winner!=-2)
                            {
                                // At midnight the day slot must include the transfer of
                                // territory and survivors, not a finished but open front.
                                bool saveDay=false;
                                _realm.Advance(1,_=>saveDay=true);
                                FinishFront(false);
                                if(saveDay) StageSave(_realm);
                                break;
                            }
                            _realm.Advance(1,StageSave);
                        }
                        if(Host.State.Winner==-2) continue;
                        if(InRealm) FinishFront(false);
                        else
                        {
                            _page=Page.Result;
                            _debt=_accumulator=0;
                            if(IsNetworked) SendSnapshot();
                            else if(!IsSpectating && !_catchingUp) AutoSave();
                        }
                        break;
                    }
                }
                if(InRealm && Host==null && _accumulator+1e-9>=1)
                {
                    long seconds=(long)(_accumulator+1e-9);
                    _accumulator=Math.Max(0,_accumulator-seconds);
                    _realm.Advance(seconds,StageSave);
                    if (_realm.DirectControl && !_realm.InBattle && !_realm.WatchWorld)
                    {
                        var pawn = _realm.ReadyPawnBattle();
                        if (pawn != null)
                        {
                            _notice = _realm.OpenPawnBattle(pawn.Id, out var battle);
                            if (_notice == "") StartMatch(battle, 0);
                        }
                    }
                }
                if(_catchingUp && _debt<=0) EndRecovery();
                if(!_commandDrill && !IsNetworked && !IsSpectating && Active && Time.realtimeSinceStartup>=_autoAt) AutoSave();
            }
            if(Broadcasting) PublishWatch();
            _skipResumeDelta=false;
            // The last strike ends the simulation immediately. Keep only the visible
            // playfield alive briefly so destroying a main hall still has an impact.
            if (_page != Page.Result) _collapseRemaining = 0;
            else if (wasBattle && Host != null && Host.State.Ruins.Exists(r => r.Kind == "base" &&
                r.Tick == Host.State.Tick && (SpectatorOmniscient || !IsSpectating && r.Side == PlayerSide || Host.IsVisible(PlayerSide, r.Pos))))
                _collapseRemaining = 2f;
            else if (_collapseRemaining > 0) _collapseRemaining -= Time.unscaledDeltaTime;
            bool show=(_page==Page.Battle && _debt<=0 && !WaitingForRecoveryChoice) || _collapseRemaining>0;
            if(_scene!=null)
            {
                if(_scene.activeSelf!=show) _scene.SetActive(show);
                if(show) SyncScene();
            }
            UpdateMobilePower(show);
            var center=CameraController==null ? new Vec2(42,25) : TerrainMeshBuilder.WorldToSim(CameraController.Pivot);
            bool activeBattle=IsPlaying && (IsSpectating ? SpectatorPlaying : !Paused);
            MixSoundscape(activeBattle);
            _sound.Sync(Host,PlayerSide,activeBattle,center,IsSpectating,SpectatorOmniscient);
        }

        private void OnApplicationPause(bool background)
        {
            if(_background==background || _store==null) return;
            _background=background;
            if(background)
            {
                if(_scene!=null && _scene.activeSelf) _scene.SetActive(false);
                UpdateMobilePower(false);
            }
            if (_commandDrill)
            {
                if (!background) _skipResumeDelta=true;
                return;
            }
            _watchLink?.Suspend(background);
            if(IsSpectating)
            {
                // Spectators neither accrue offline debt nor touch the current save.
                if(!background) { _skipResumeDelta=true; _sentCount=-1; }
                return;
            }
            if(IsNetworked)
            {
                // The host can already be online on the first frame after waking.
                if(!background) _skipResumeDelta=true;
                _link.Suspend(background);
                return;
            }
            if(background)
            {
                _quickSleeping=Running && QuickPauses;
                _sleepStart=Running && !_quickSleeping ? DateTime.UtcNow.Ticks : 0;
                _sleepClock=Time.realtimeSinceStartupAsDouble;
                if(Active || Host!=null || InRealm) AutoSave();
            }
            else if(_quickSleeping || _sleepStart>0)
            {
                // The first foreground frame can still include the time spent asleep.
                _skipResumeDelta=true;
                if(_quickSleeping) ReportRecovery(QuickPauseMessage);
                else
                {
                    AddAbsence(_sleepStart,Time.realtimeSinceStartupAsDouble-_sleepClock);
                    OfferRecoveryChoice();
                }
                _quickSleeping=false;
                _sleepStart=0;
                AutoSave();
            }
        }

        private void OnApplicationQuit()
        {
            _sleepStart=0;
            _quickSleeping=false;
            if(!IsSpectating && !IsNetworked && _store!=null && (InRealm || Host?.State.Winner==-2)) AutoSave();
            CloseNetwork();
            ResetWatch();
        }

        private void OnDestroy()
        {
            EndMobilePower();
            ClearWorldCards(true);
            ReleaseWorldView();
            CloseNetwork();
            ResetWatch();
            ClearScene();
        }
    }
}
