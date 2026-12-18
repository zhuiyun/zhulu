using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private LanLink _link;
        private int _epoch;
        private bool _started,_ready,_otherReady;
        private MatchConfig _room;
        private long _lastPublished;
        private float _nextSnapshot;

        private void CloseNetwork()
        {
            _link?.Dispose();
            _link=null;
            _epoch=0;
            _started=_ready=_otherReady=false;
            _room=null;
            _lastPublished=-1;
            _nextSnapshot=0;
        }

        private void SendSnapshot()
        {
            if(!_link.Server || Host==null) return;
            _link.Publish(JsonUtility.ToJson(Host.GuestView()));
            _lastPublished=Host.State.Tick;
            _nextSnapshot=Time.unscaledTime+0.15f;
        }

        private void PumpNetwork()
        {
            if(!_link.Online) return;
            if(_link.Epoch!=_epoch)
            {
                _epoch=_link.Epoch;
                _otherReady=false;
                if(_link.Server) _link.Send("M"+JsonUtility.ToJson(_room));
                if(_ready) _link.Send("R");
                if(_started && _link.Server) SendSnapshot();
            }
            for(int i=0;i<16 && _link.Read(out var raw);i++)
            {
                if(raw=="R") { _otherReady=true; continue; }
                if(string.IsNullOrEmpty(raw) || raw.Length<2) continue;
                try
                {
                    if(_link.Server && _started && raw[0]=='C' && Host.State.Winner==-2)
                    {
                        string error=Host.SubmitGuest(JsonUtility.FromJson<SimCommand>(raw.Substring(1)));
                        if(!string.IsNullOrEmpty(error)) _link.Send("E"+error);
                    }
                    if(!_link.Server && raw[0]=='M')
                    {
                        var config=JsonUtility.FromJson<MatchConfig>(raw.Substring(1));
                        if(!FordGameHost.ValidRoom(config) || (_room!=null && !FordGameHost.SameRoom(_room,config)))
                        {
                            _notice="房间设置不一致，请重新加入";
                            continue;
                        }
                        _room=config;
                    }
                    if(!_link.Server && raw[0]=='E' && Host!=null && raw.Length<=256)
                        Host.Emit(1,"rejected",raw.Substring(1),Host.Home(1));
                }
                catch(ArgumentException) { _notice="忽略无效消息"; }
            }
            if(_link.Server)
            {
                if(!_started && _ready && _otherReady)
                {
                    _started=true;
                    StartMatch(_room,0);
                }
                if(_started && Host.State.Tick!=_lastPublished && Time.unscaledTime>=_nextSnapshot) SendSnapshot();
            }
            else
            {
                string packet=_link.Latest();
                if(packet==null || !_ready || _room==null) return;
                try
                {
                    var state=JsonUtility.FromJson<SimState>(packet);
                    if(!FordGameHost.ValidGuestView(state,_room,_started ? Host.State.Tick : 0))
                    {
                        _notice="同步数据不匹配，等待下一次同步";
                        return;
                    }
                    _notice="";
                    if(!_started)
                    {
                        var host=new FordGameHost();
                        host.Restore(state);
                        OpenBattle(host,1);
                        _started=true;
                    }
                    else Host.Restore(state);
                    if(state.Winner!=-2) _page=Page.Result;
                }
                catch(ArgumentException) { _notice="等待下一次同步"; }
            }
        }
    }
}
