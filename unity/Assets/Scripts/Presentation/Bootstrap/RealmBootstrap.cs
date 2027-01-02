using System;
using System.IO;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap : MonoBehaviour
    {
        public uint Seed = 2718;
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
        public bool IsNetworked => _link!=null;
        public bool InRealm => _realm!=null;

        private enum Page { Home, Setup, WorldSetup, World, Pause, Slots, Help, Sound, Network, Lobby, Watch, WatchLobby }
        private Page _page, _previous, _resume;
        private RealmState _realm;
        private SlotStore _store;
        private string _notice="";
        private double _accumulator, _debt;
        private bool _background, _skipResumeDelta;
        private long _sleepStart;
        private double _sleepClock;
        private float _autoAt;

        // The mobile implementation changes rendering frequency, never the game clock.
        partial void BeginMobilePower();
        partial void UpdateMobilePower(bool worldRunning);
        partial void EndMobilePower();
        partial void ClearWorldCards(bool force);

        partial void StartSoundscape();
        partial void MixSoundscape();
        private void Start()
        {
            StartSoundscape();
            LoadPreferences();
            _store=new SlotStore(Path.Combine(Application.persistentDataPath,"zhulu"));
            _seedField=Seed.ToString();
            _page=Page.Home;
            BeginMobilePower();
        }

        public void ShowMenu()
        {
            if(_page!=Page.World) return;
            _resume=_page;
            _page=Page.Pause;
            _notice="";
        }

        private void Leave()
        {
            _homeSave=null;
            ReleaseWorldView();
            ClearRecovery();
            _skipResumeDelta=false;
            _sleepStart=0;
            CloseNetwork();
            ResetWatch();
            _realm=null;
            Paused=false;
            TimeScale=1;
            _accumulator=_debt=0;
            _notice="";
            _manualOutcome=_retireConfirm=false;
            _page=Page.Home;
            Resources.UnloadUnusedAssets();
        }

        private bool Active => _page==Page.World;
        private bool Running => InRealm && !RemoteViewer && !Paused && !_suspendCatchUp &&
            (IsNetworked ? _link.Server && _link.Online && _started : Active);

        private void Update()
        {
            if(_background) return;
#if UNITY_STANDALONE_OSX
            if(_desktopAway && !IsNetworked && !RemoteViewer)return;
#endif
            ClearWorldCards(false);
            if(_worldView!=null && !InRealm)ReleaseWorldView();
            if(IsNetworked) PumpNetwork();
            else if(RemoteViewer) ReceiveWatch();
            if(Running && !WaitingForRecoveryChoice)
            {
                float rate=IsNetworked ? 1 : TimeScale;
                if(_debt<=0)
                {
                    if(!_skipResumeDelta) _accumulator+=Time.unscaledDeltaTime*rate;
                }
                else
                {
                    if(!_catchingUp) BeginRecovery();
                    double slice=Math.Min(_debt,3600);
                    _debt-=slice;
                    _accumulator+=slice;
                }
                if(_accumulator+1e-9>=1)
                {
                    long seconds=(long)(_accumulator+1e-9);
                    _accumulator=Math.Max(0,_accumulator-seconds);
                    if(IsNetworked)_realm.Advance(seconds);else _realm.Advance(seconds,StageSave);
                    if(!_realm.Empire && _realm.DirectControl) _realm.JoinFieldBattles();
                }
                if(_catchingUp && _debt<=0) EndRecovery();
                if(!IsNetworked && !IsSpectating && Active && Time.realtimeSinceStartup>=_autoAt) AutoSave();
            }
            if((RemoteViewer || IsNetworked && !_link.Server) && InRealm && !Paused)
                _accumulator=Math.Min(.99,_accumulator+Time.unscaledDeltaTime);
            _skipResumeDelta=false;
            UpdateMobilePower(Running);
            MixSoundscape();
        }

        private void OnApplicationPause(bool background)
        {
            if(_background==background || _store==null) return;
            _background=background;
#if UNITY_ANDROID && !UNITY_EDITOR
            if(background)EndPhoneEdit(false);
#endif
            if(background)UpdateMobilePower(false);
            _watchLink?.Suspend(background);
            if(IsSpectating)
            {
                // Spectators neither accrue offline debt nor touch the current save.
                if(!background) { _skipResumeDelta=true; }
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
                _sleepStart=Running ? DateTime.UtcNow.Ticks : 0;
                _sleepClock=Time.realtimeSinceStartupAsDouble;
                if(InRealm) AutoSave(true);
            }
            else if(_sleepStart>0)
            {
                // The first foreground frame can still include the time spent asleep.
                _skipResumeDelta=true;
                AddAbsence(_sleepStart,Time.realtimeSinceStartupAsDouble-_sleepClock);
                OfferRecoveryChoice();
                _sleepStart=0;
                AutoSave(true);
            }
        }

        private void OnApplicationQuit()
        {
            _sleepStart=0;
            if(!IsSpectating && !IsNetworked && _store!=null && InRealm) AutoSave();
            CloseNetwork();
            ResetWatch();
        }

        private void OnDestroy()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            EndPhoneEdit(false);
#endif
            EndMobilePower();
            ClearWorldCards(true);
            ReleaseWorldView();
            ReleaseEmpireTextures();
            ChibiTheme.Release();
            ChibiActionIcons.Release();
            CloseNetwork();
            ResetWatch();
        }
    }
}
