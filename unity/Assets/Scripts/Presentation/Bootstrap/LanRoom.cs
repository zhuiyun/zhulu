using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        [Serializable]
        private sealed class RoomSetup
        {
            public MatchConfig Room;
            public int Audience;
        }

        private string ReadyMessage => "R" + _watchRule;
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
                    _room.LayoutVersion=FordGameHost.CurrentLayoutVersion;
                    if(!FordGameHost.ValidRoom(_room) || _plannedWatch<WatchClosed || _plannedWatch>1)
                        throw new ArgumentException("请重新选择对战方案");
                }
                _link=new LanLink(server,server ? "" : _ip.Trim(),_pin);
                if(server && _plannedWatch!=WatchClosed) OpenAudience(_plannedWatch,_room);
                _notice="";
                _page=Page.Lobby;
            }
            catch(Exception ex) { CloseNetwork(); ResetWatch(); _notice=ex.Message; }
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
                _otherReady=false;
                if(_link.Server) _link.Send("M"+JsonUtility.ToJson(new RoomSetup { Room=_room, Audience=_watchRule }));
                if(_ready) _link.Send(ReadyMessage);
                if(_started && _link.Server) SendSnapshot();
            }
            for(int i=0;i<16 && _link.Read(out var raw);i++)
            {
                // Readiness explicitly accepts this room's spectator rule.
                if(_room!=null && raw==ReadyMessage) { _otherReady=true; continue; }
                if(raw=="V" && !_link.Server && _started) { _watchRule=WatchClosed; continue; }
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
                        var setup=JsonUtility.FromJson<RoomSetup>(raw.Substring(1));
                        var config=setup?.Room;
                        if(!FordGameHost.ValidRoom(config) || setup.Audience<WatchClosed || setup.Audience>1 ||
                            _room!=null && (!FordGameHost.SameRoom(_room,config) ||
                                _watchRule!=setup.Audience && setup.Audience!=WatchClosed))
                        {
                            _notice="房间设置不一致，请重新加入";
                            continue;
                        }
                        _room=config;
                        _watchRule=setup.Audience;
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
                    _aiSetup=false;
                    _plannedWatch=WatchClosed;
                    Reroll();
                    _page=Page.Setup;
                    _notice="";
                    return;
                }
                Txt(x,215,365,34,"房主的 IPv4 地址");
                Txt(x+375,215,220,34,"六位房间码");
                _ip=Field(x,252,357,_ip,15);
                _pin=Field(x+375,252,225,_pin,6);
                if(Btn(x,323,292,48,"加入参战")) Connect(false);
                if(Btn(x+308,323,292,48,"仅观战",true)) { EnterWatchMenu(); return; }
                Txt(x,376,650,32,"双方使用同版本。对局不加密，玩家断线时暂停并重连。",15);
            }
            else
            {
                Txt(x,120,650,46,(_link.Server ? _addresses : _ip)+"     房间码 "+_pin,22);
                Txt(x,167,650,44,_link.Status);
                string audience=WatchRuleName(_watchRule);
                if(Broadcasting) audience+=_watchLink.Online ?
                    $"    观战码 {_watchPin}    观众 {_watchLink.Count}/{SpectatorLink.Capacity}" : "    "+_watchLink.Status;
                if(_room!=null) Txt(x,390,650,42,"观战权限  ·  "+audience,17);
                if(_room!=null)
                {
                    bool assault=_room.Mode==MatchMode.Siege || _room.Mode==MatchMode.Survival;
                    string flank(int side) => !assault ? "" : _room.Defender==side ? " · 守方" : " · 攻方";
                    string troops=_room.Mode==MatchMode.Lords ? "各 4 名农民" : $"每方 {_room.InitialArmy} 人";
                    if(_room.Mode==MatchMode.Siege) troops+="  ·  攻方增援 2 人";
                    else if(_room.Mode==MatchMode.Survival) troops+="  ·  攻方每 90 秒增援";
                    Txt(x,218,640,36,$"{Modes[(int)_room.Mode]}  ·  {Maps[(int)_room.Map]}  ·  {Eras[(int)_room.Era]}");
                    Txt(x,255,640,36,$"西岸房主  {_room.Factions[0]}{flank(0)}      东岸访客  {_room.Factions[1]}{flank(1)}",17);
                    Txt(x,292,640,36,$"{troops}    种子 {_room.Seed}",16);
                    string status=_ready ? "已准备，等待对手" : _otherReady ? "对方已准备  ·  准备开局" : "准备开局";
                    if(!_ready && _watchRule!=WatchClosed) status="同意"+WatchRuleName(_watchRule)+"观战，准备开局";
                    if(_link.Online && Btn(x,334,600,50,status,true))
                    {
                        _ready=true;
                        _link.Send(ReadyMessage);
                    }
                }
            }
        }
    }
}
