using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // A watch session never joins the player transport. A receiver restores a
    // presentation snapshot but never advances that simulation or submits orders.
    public sealed partial class BattleBootstrap
    {
        private const int WatchClosed = -2, WatchAll = -1;
        private enum WatchRole { None, LocalAI, Remote, Campaign }
        private WatchRole _watchRole;
        private SpectatorLink _watchLink;
        private int _watchRule = WatchClosed, _plannedWatch = WatchClosed;
        private int _watchCount, _sentCount = -1;
        private bool _sentPlaying, _remotePlaying, _aiSetup;
        private string _watchPin = "", _watchId;
        private MatchConfig _watchRoom;
        private long _watchTick = -2;
        private double _publishAfter;

        public bool IsSpectating => _watchRole != WatchRole.None;
        public bool IsLocalSpectator => _watchRole == WatchRole.LocalAI;
        private bool RemoteViewer => _watchRole == WatchRole.Remote;
        private bool Broadcasting => !RemoteViewer && _watchLink != null;
        private bool WatchDisconnected => RemoteViewer && _watchLink?.Online != true;
        public bool CanControlSpectatorTime => IsLocalSpectator && !Broadcasting;
        public bool CanSwitchPerspective => IsLocalSpectator || RemoteViewer && _watchRule == WatchAll;
        public int SpectatorPerspective { get; private set; } = WatchAll;
        public bool SpectatorOmniscient => IsSpectating && SpectatorPerspective == WatchAll;
        public bool SpectatorPlaying => IsSpectating && !_background && Host?.State.Winner == -2 &&
            (RemoteViewer ? !WatchDisconnected && _remotePlaying : Running);

        [Serializable]
        private sealed class WatchFrame
        {
            public string Session;
            public int Policy, Count;
            public bool Started, Playing;
            public SimState State;
        }

        public void SetSpectatorPerspective(int perspective)
        {
            if (!IsSpectating || perspective < WatchAll || perspective > 1 ||
                !CanSwitchPerspective && perspective != _watchRule) return;
            SpectatorPerspective = perspective;
            // PlayerSide is also an array index in the presentation layer.
            PlayerSide = _input.PlayerSide = Math.Max(0, perspective);
        }

        private void BeginAiWatch(MatchConfig config, bool share)
        {
            if (!FordGameHost.ValidSpectatorRoom(config) || config.AiMask != 3)
            { _notice = "请重新选择 AI 对战方案"; return; }
            _aiSetup = false;
            _watchRole = WatchRole.LocalAI;
            SetSpectatorPerspective(WatchAll);
            StartMatch(config, 0);
            if (share) OpenAudience(WatchAll, config);
        }

        private void OpenAudience(int policy, MatchConfig config, string bindAddress = "")
        {
            if (policy < WatchAll || policy > 1 || _watchLink != null) return;
            _watchRule = policy;
            _watchRoom = config;
            _watchId = Guid.NewGuid().ToString("N");
            _addresses = LanLink.Addresses();
            do { _watchPin = UnityEngine.Random.Range(100000, 1000000).ToString(); }
            while (_watchPin == _pin);
            _watchLink = new SpectatorLink(true, bindAddress, _watchPin);
            _sentCount = -1;
            _watchTick = -2;
            _publishAfter = 0;
        }

        private void JoinAudience()
        {
            try
            {
                _watchLink = new SpectatorLink(false, _ip.Trim(), _watchPin);
                _watchRole = WatchRole.Remote;
                _watchRule = WatchClosed;
                _page = Page.WatchLobby;
                _notice = "";
            }
            catch (ArgumentException ex) { _notice = ex.Message; }
        }

        private void CloseAudience()
        {
            _watchLink?.Dispose();
            _watchLink = null;
            _watchRule = WatchClosed;
            _watchPin = "";
            _watchRoom = null;
            _watchId = null;
            _watchCount = 0;
            _remotePlaying = false;
        }

        private void ResetWatch()
        {
            CloseAudience();
            _watchRole = WatchRole.None;
            _plannedWatch = WatchClosed;
            SpectatorPerspective = WatchAll;
            _aiSetup = false;
        }

        partial void ReadAtlas(string data,ref bool accepted);
        private void PublishWatch()
        {
            if (!Broadcasting || _realm?.LinkedWorld==true) return;
            int count = _watchLink.Count;
            long tick = Host?.State.Tick ?? -1;
            bool live = Running && Host?.State.Winner == -2;
            bool changed = count != _sentCount || _sentPlaying != live;
            bool final = Host != null && Host.State.Winner != -2;
            // No projection or JSON allocation on idle player-only frames. The
            // terminal frame is retained for observers reconnecting at settlement.
            if (!changed && (tick == _watchTick || !final &&
                (count == 0 || Time.realtimeSinceStartupAsDouble < _publishAfter))) return;
            var frame = new WatchFrame {
                Session = _watchId, Policy = _watchRule, Count = count,
                Started = Host != null, Playing = live,
                State = Host == null ? new SimState { Config = _watchRoom } : Host.SpectatorView(_watchRule)
            };
            _watchLink.Publish(JsonUtility.ToJson(frame));
            _sentCount = count;
            _sentPlaying = live;
            _watchTick = tick;
            _publishAfter = Time.realtimeSinceStartupAsDouble + .2;
        }

        private bool AcceptWatch(WatchFrame frame)
        {
            if (frame?.State?.Config == null || !Guid.TryParseExact(frame.Session, "N", out _) ||
                frame.Policy < WatchAll || frame.Policy > 1 || frame.Count < 0 || frame.Count > SpectatorLink.Capacity ||
                !FordGameHost.ValidSpectatorRoom(frame.State.Config) ||
                _watchId != null && (frame.Session != _watchId || frame.Policy != _watchRule ||
                    !FordGameHost.SameSpectatorRoom(_watchRoom, frame.State.Config))) return false;

            var state = frame.State;
            if (!frame.Started)
            {
                if (Host != null || frame.Playing || state.Tick != 0) return false;
            }
            else if (!FordGameHost.ValidSpectatorView(state, state.Config, Host?.State.Tick ?? 0, frame.Policy) ||
                frame.Playing && state.Winner != -2 ||
                Host != null && Host.State.Winner != -2 &&
                (state.Tick != Host.State.Tick || state.Winner != Host.State.Winner)) return false;

            if (_watchId == null)
            {
                _watchId = frame.Session;
                _watchRoom = state.Config;
                _watchRule = frame.Policy;
                SetSpectatorPerspective(frame.Policy);
            }
            _watchCount = frame.Count;
            _remotePlaying = frame.Playing;
            _notice = "";
            if (!frame.Started) return true;
            if (Host == null)
            {
                var renderer = new FordGameHost();
                renderer.Restore(state);
                OpenBattle(renderer, PlayerSide);
            }
            else Host.Restore(state);
            if (state.Winner != -2) _page = Page.Result;
            return true;
        }

        private void ReceiveWatch()
        {
            string data = _watchLink.Latest();
            if (data == null) return;
            try
            {
                bool accepted=false;
                ReadAtlas(data,ref accepted);
                if(accepted)return;
                var frame = JsonUtility.FromJson<WatchFrame>(data);
                // An empty room can retain a stale idle frame. Publishing a
                // positive seat count forces a fresh one on the next host update.
                if (frame?.Count == 0 || AcceptWatch(frame)) return;
            }
            catch (ArgumentException) { }
            _notice = "观战数据不匹配，请重新加入";
        }
    }
}
