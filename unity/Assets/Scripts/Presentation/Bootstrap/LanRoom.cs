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
        private string _ip="", _pin="", _addresses="";
        private MatchConfig _room;
        private long _lastPublished;
        private float _nextSnapshot;

        private void Connect(bool server)
        {
            try
            {
                CloseNetwork();
                if(server)
                {
                    _pin=UnityEngine.Random.Range(100000,1000000).ToString();
                    _addresses=LanLink.Addresses();
                    _room=Config(0);
                }
                _link=new LanLink(server,server ? "" : _ip.Trim(),_pin);
                _notice="";
                _page=Page.Lobby;
            }
            catch(Exception ex) { _notice=ex.Message; }
        }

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
                if(_link.Server) _link.Send("M"+JsonUtility.ToJson(_room));
                if(_ready) _link.Send("R");
                if(_started && _link.Server) SendSnapshot();
            }
            for(int i=0;i<16 && _link.Read(out var raw);i++)
            {
                if(raw=="R") { _otherReady=true; continue; }
                try
                {
                    if(_link.Server && _started && raw[0]=='C' && Host.State.Winner==-2)
                    {
                        string error=Host.Submit(1,JsonUtility.FromJson<SimCommand>(raw.Substring(1)));
                        if(!string.IsNullOrEmpty(error)) _link.Send("E"+error);
                    }
                    if(!_link.Server && raw[0]=='M') _room=JsonUtility.FromJson<MatchConfig>(raw.Substring(1));
                    if(!_link.Server && raw[0]=='E' && Host!=null)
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
                if(packet==null) return;
                try
                {
                    var state=JsonUtility.FromJson<SimState>(packet);
                    if(state?.Config==null || state.Config.Front || state.Config.AiMask!=0 ||
                        state.Players?.Length!=2 || state.Units==null || state.Buildings==null) return;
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

        private void DrawNetwork()
        {
            float x=W/2-310;
            if(Btn(28,20,108,42,"返回")) { Leave(); return; }
            Txt(x,55,630,52,"局域网对战   /   同一可信 Wi-Fi",28);
            if(_page==Page.Network)
            {
                if(Btn(x,134,600,56,"在本机开房    ·    选择战场",true))
                {
                    _hosting=true;
                    Reroll();
                    _page=Page.Setup;
                    _notice="";
                }
                Txt(x,215,365,34,"房主的 IPv4 地址");
                Txt(x+375,215,220,34,"六位房间码");
                _ip=Field(x,252,357,_ip,15);
                _pin=Field(x+375,252,225,_pin,6);
                if(Btn(x,323,600,48,"加入房间")) Connect(false);
                Txt(x,376,650,32,"两台设备使用同版本。对局不加密，掉线时暂停并自动尝试重连。",15);
            }
            else
            {
                Txt(x,120,650,46,(_link.Server ? _addresses : _ip)+"     房间码 "+_pin,22);
                Txt(x,177,650,44,_link.Status);
                if(_room!=null)
                {
                    Txt(x,223,660,45,$"{Modes[(int)_room.Mode]}  ·  {Maps[(int)_room.Map]}  ·  {Eras[(int)_room.Era]}  ·  {_room.Factions[0]} / {_room.Factions[1]}");
                    Txt(x,266,600,40,"房主从西岸起步，访客从东岸起步。双方准备后开始。");
                    if(_link.Online && Btn(x,330,600,55,_ready ? "已准备，等待对手" : "准备开局",true))
                    {
                        _ready=true;
                        _link.Send("R");
                    }
                }
            }
        }
    }
}
