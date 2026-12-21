using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        [Serializable] private sealed class AtlasRoom { public uint Seed; }
        [Serializable]
        private sealed class RoomSetup
        {
            public AtlasRoom Room;
            public int Audience;
            public string Session;
        }

        private string _atlasId;
        private string ReadyMessage => "R100" + _watchRule;
        private readonly System.Collections.Generic.List<RealmState.AtlasOrder> _outbox=new System.Collections.Generic.List<RealmState.AtlasOrder>();
        [Serializable] sealed class AtlasFrame
        {
            public string Session;
            public RealmState State;
            public int Viewers;
            public bool Hold;
        }
        private LanLink _link;
        private LanBeacon _beacon;
        private int _epoch;
        private bool _started,_ready,_otherReady;
        private string _ip="", _pin="", _addresses="";
        private AtlasRoom _room;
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
                    _room=new AtlasRoom{Seed=Seed};
                    _atlasId=Guid.NewGuid().ToString("N");
                }
                _link=new LanLink(server,server ? "" : _ip.Trim(),_pin);
                _beacon?.Dispose();
                _beacon=server ? new LanBeacon(true,"万里山河") : null;
                if(server && _plannedWatch!=WatchClosed) OpenAudience(_plannedWatch,_room);
                _notice="";
                _page=Page.Lobby;
            }
            catch(Exception ex) { CloseNetwork(); ResetWatch(); _notice=ex.Message; }
        }

        private void CloseNetwork()
        {
            _beacon?.Dispose();
            _beacon=null;
            _link?.Dispose();
            _link=null;
            _epoch=0;
            _started=_ready=_otherReady=false;
            _room=null;_atlasId=null;_outbox.Clear();
            _lastPublished=-1;
            _nextSnapshot=0;
        }

        private void SendSnapshot()
        {
            if(!_link.Server || !_started || _realm==null)return;
            var data="Z01"+JsonUtility.ToJson(new AtlasFrame{Session=_atlasId,State=_realm,
                Viewers=_watchLink?.Count??0,Hold=Paused||!_link.Online});
            _link.Publish(data);
            if(Broadcasting && _watchLink.Count>0)_watchLink.Publish(data);
            _lastPublished=_realm.Time;_nextSnapshot=Time.unscaledTime+.45f;
        }

        partial void ReadAtlas(string data,ref bool accepted)
        {
            if(!data.StartsWith("Z01",StringComparison.Ordinal))return;
            accepted=true;
            if(RemoteViewer)ApplyAtlas(data,true);
        }

        void ApplyAtlas(string data,bool observer)
        {
            try
            {
                if(data==null || !data.StartsWith("Z01",StringComparison.Ordinal))return;
                var packet=JsonUtility.FromJson<AtlasFrame>(data.Substring(3));
                var world=packet?.State;
                if(world==null || !world.LinkedWorld || !world.LivingWorld || world.HasLegacyFront ||
                    world.WorldIndex!=RealmState.CampaignWorld || world.Player!=0 || world.Peer!=1 ||
                    world.PeerPawns==null || !Guid.TryParseExact(packet.Session,"N",out _) ||
                    (_atlasId!=null && _atlasId!=packet.Session) ||
                    (_realm!=null && (_realm.Seed!=world.Seed || world.Time<_realm.Time)))return;
                if(_realm==null)LoadOpenPlots(world);
                else world.CopyTerrain(_realm);
                if(!world.ValidWorld())throw new ArgumentException();
                if(!observer)
                {
                    world.SwapSeat();
                    if(!world.ValidWorld())throw new ArgumentException();
                    world.Forward=_outbox.Add;
                }
                world.RestorePowerNames();
                world.WatchWorld=observer;
                bool first=_realm==null;
                if(!first && world.Time!=_realm.Time)_accumulator=0;
                _atlasId=packet.Session;
                _realm=world;
                _paused=packet.Hold;
                if(first)
                {
                    _page=Page.World;_notice="";_accumulator=0;TimeScale=1;
                    _watchSideIndex=world.Player;
                    _started=!observer;
                }
                else
                {
                    if(_following!=null)_following=world.Jobs.Find(j=>j.Side==_following.Side&&j.To==_following.To&&j.Kind=="move");
                    if(_worldView!=null){_worldView.RefreshLinkedWorld(world);_viewingRealm=world;}
                }
                if(observer){_watchRule=WatchAll;_watchCount=packet.Viewers;}
            }
            catch(Exception ex){Debug.LogWarning("[Zhulu LAN] 地图同步失败: "+ex.Message);_notice="地图同步失败，等待下一帧";}
        }

        void PumpNetwork()
        {
            if(!_link.Online){_outbox.Clear();if(_started)CancelAtlasInput();return;}
            if(_link.Epoch!=_epoch)
            {
                _epoch=_link.Epoch;_otherReady=false;
                if(_link.Server)_link.Send("M"+JsonUtility.ToJson(new RoomSetup{Room=_room,Audience=_watchRule,Session=_atlasId}));
                if(_ready)_link.Send(ReadyMessage);
                if(_started && _link.Server) SendSnapshot();
            }
            for(int i=0;i<16 && _link.Read(out var raw);i++)
            {
                if(_room!=null && raw==ReadyMessage){_otherReady=true;continue;}
                if(string.IsNullOrEmpty(raw)||raw.Length<2)continue;
                try
                {
                    if(_link.Server && _started && raw[0]=='O')
                    {
                        var order=JsonUtility.FromJson<RealmState.AtlasOrder>(raw.Substring(1));
                        string error=_realm.SubmitPeer(order);
                        if(!string.IsNullOrEmpty(error))_link.Send("E"+error);
                        _lastPublished=-1;
                    }
                    if(!_link.Server && raw[0]=='M')
                    {
                        var setup=JsonUtility.FromJson<RoomSetup>(raw.Substring(1));
                        if(setup?.Room==null || !Guid.TryParseExact(setup.Session,"N",out _) ||
                           (_atlasId!=null && _atlasId!=setup.Session) ||
                           (setup.Audience!=WatchAll && setup.Audience!=WatchClosed))
                        { _notice="请使用同版本房间";continue; }
                        _room=setup.Room;_watchRule=setup.Audience;_atlasId=setup.Session;
                    }
                    if(!_link.Server && raw[0]=='E' && raw.Length<=256)_notice=raw.Substring(1);
                }
                catch(Exception ex){Debug.LogWarning("[Zhulu LAN] 忽略无效房间消息: "+ex.Message);_notice="忽略无效房间消息";}
            }
            if(_link.Server)
            {
                if(!_started && _ready && _otherReady)
                {
                    Seed=_room.Seed;_difficulty=1;
                    _watchOpening=false;_worldName="房主";
                    if(!StartWorld()){_ready=false;return;}
                    _realm.StartLink();
                    _realm.Powers[_realm.Peer].Name="访客";
                    _started=true;_page=Page.World;_accumulator=0;
                }
                if(_started && Time.unscaledTime>=_nextSnapshot)SendSnapshot();
            }
            else
            {
                foreach(var item in _outbox)
                {
                    if(item.Op=="move" && item.Route==null)item.Route=_realm.Pawn(item.Id)?.Route;
                    if(!_link.Send("O"+JsonUtility.ToJson(item)))_notice="网络繁忙，请重新下令";
                }
                _outbox.Clear();
                string packet=_link.Latest();
                if(packet!=null && _ready && _room!=null) ApplyAtlas(packet,false);
            }
        }

        private void DrawNetwork()
        {
            float x=W/2-310;
            if(Btn(28,20,108,42,"返回")) { Leave(); return; }
            Txt(x,55,630,52,"局域网对战   /   同一可信 Wi-Fi",28);
            if(_page==Page.Network)
            {
                if(Btn(x,134,600,56,"万里山河 · 在本机开房",true))
                {


                    _plannedWatch=WatchClosed;
                    RerollWorld();
                    _page=Page.Setup;
                    _notice="";
                    return;
                }
                Txt(x,215,365,34,"房主的 IPv4 地址");
                Txt(x+375,215,220,34,"六位房间码");
                _ip=Field(x,252,357,_ip,15);
                _pin=Field(x+375,252,225,_pin,6);
                if(Btn(x,323,292,48,"加入参战")) Connect(false);
                if(Btn(x+308,323,292,48,"仅观战",true)) { _watchOpening=true; _page=Page.Watch;return; }
                _beacon??=new LanBeacon(false);
                var found=_beacon.Discovered();
                if(found.Count>0)
                {
                    Txt(x,374,600,26,"发现同 Wi-Fi 房间（点击填入 IP）：",14);
                    int count=Math.Min(found.Count,2);
                    for(int i=0;i<count;i++)
                        if(Btn(x+i*306,402,294,40,found[i].Label+" · "+found[i].Ip,true))
                        { _ip=found[i].Ip; _notice="已填入房主 IP，请输入六位房间码"; }
                }
                else Txt(x,376,650,32,"双方使用同版本。对局不加密，玩家断线时暂停并重连。",15);
            }
            else
            {
                Txt(x,120,650,46,(_link.Server ? _addresses : _ip)+"     房间码 "+_pin,22);
                Txt(x,167,430,44,_link.Status);
                if(_link.Server && !_link.Online && _link.Epoch>0 && Btn(x+436,168,164,40,"允许新设备加入"))
                    _link.ResetGuestSlot();
                string audience=WatchRuleName(_watchRule);
                if(Broadcasting) audience+=_watchLink.Online ?
                    $"    观战码 {_watchPin}    观众 {_watchLink.Count}/{SpectatorLink.Capacity}" : "    "+_watchLink.Status;
                if(_room!=null) Txt(x,390,650,42,"观战权限  ·  "+audience,17);
                if(_room!=null)
                {
                    Txt(x,218,640,36,"万里山河  ·  2400 × 1600  ·  72 家势力");
                    Txt(x,255,640,36,"两名玩家独立发展，共用地图、天气和战况",17);
                    Txt(x,292,640,36,$"地图种子 {_room.Seed}",16);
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
