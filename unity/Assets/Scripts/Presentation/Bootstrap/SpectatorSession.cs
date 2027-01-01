using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // A watch session never joins the player transport. A receiver restores a
    // presentation snapshot but never advances that simulation or submits orders.
    public sealed partial class RealmBootstrap
    {
        private const int WatchClosed = -2, WatchAll = -1;
        private enum WatchRole { None, Remote, Campaign }
        private WatchRole _watchRole;
        private SpectatorLink _watchLink;
        private int _watchRule = WatchClosed, _plannedWatch = WatchClosed;
        private int _watchCount;
        private string _watchPin="";
        private AtlasRoom _watchRoom;
        public bool IsSpectating => _watchRole!=WatchRole.None;
        private bool RemoteViewer => _watchRole==WatchRole.Remote;
        private bool Broadcasting => !RemoteViewer && _watchLink!=null;
        private bool WatchDisconnected => RemoteViewer && _watchLink?.Online!=true;

        private void OpenAudience(int policy, AtlasRoom config, string bindAddress = "")
        {
            if (policy != WatchAll || _watchLink != null) return;
            _watchRule = policy;
            _watchRoom = config;
            _addresses = LanLink.Addresses();
            do { _watchPin = UnityEngine.Random.Range(100000, 1000000).ToString(); }
            while (_watchPin == _pin);
            _watchLink = new SpectatorLink(true, bindAddress, _watchPin);
        }

        private void JoinAudience()
        {
            try
            {
                _watchLink = new SpectatorLink(false, _ip.Trim(), _watchPin);
                StopDiscovery();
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
            _watchCount = 0;
        }

        private void ResetWatch()
        {
            CloseAudience();
            _watchRole = WatchRole.None;
            _plannedWatch = WatchClosed;
        }

        partial void ReadAtlas(string data,ref bool accepted);
        private void ReceiveWatch()
        {
            string data = _watchLink.Latest();
            if (data == null) return;
            try
            {
                bool accepted=false;
                ReadAtlas(data,ref accepted);
                if(accepted)return;
            }
            catch (ArgumentException ex) { Debug.LogWarning("[Zhulu Watch] 观战快照解析失败: " + ex.Message); }
            _notice = "观战数据不匹配，请重新加入";
        }
    }
}
