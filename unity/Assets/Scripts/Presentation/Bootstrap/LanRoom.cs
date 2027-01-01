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
        private string[] _hostAddresses;
        private int _hostIndex;
        private bool _setupFromWatch;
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
                    _hostAddresses=_addresses.Split(new[]{"   "},StringSplitOptions.RemoveEmptyEntries);
                    _hostIndex=0;
                    _room=new AtlasRoom{Seed=Seed};
                    _atlasId=Guid.NewGuid().ToString("N");
                }
                _link=new LanLink(server,server ? "" : _ip.Trim(),_pin);
                if(server)_beacon=new LanBeacon(true,"万里山河");
                if(server && _plannedWatch!=WatchClosed) OpenAudience(_plannedWatch,_room);
                _notice="";
                _page=Page.Lobby;
            }
            catch(Exception ex) { CloseNetwork(); ResetWatch(); _notice=ex.Message; }
        }

        private void CloseNetwork()
        {
            StopDiscovery();
            _link?.Dispose();
            _link=null;
            _epoch=0;
            _started=_ready=_otherReady=false;
            _room=null;_atlasId=null;_outbox.Clear();_hostAddresses=null;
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

        // Keep address discovery and typed values separate from a connected room.
        // Changing the role does not reuse a player's PIN for a spectator.
        void OpenRoomBrowser()
        {
            _pin=_watchPin=_notice="";
            _page=Page.Network;
        }

        void SetupRoom()
        {
            _setupFromWatch=_page==Page.Watch;
            _plannedWatch=WatchClosed;
            RerollWorld();
            _page=Page.Setup;
            _notice="";
        }

        void StopDiscovery()
        {
            _beacon?.Dispose();
            _beacon=null;
        }

        void CloseWaitingRoom()
        {
            if(_page==Page.WatchLobby)
            {
                CloseAudience();
                _watchRole=WatchRole.None;
                _page=Page.Watch;
            }
            else
            {
                bool host=_link?.Server==true;
                CloseNetwork();
                CloseAudience();
                if(host)_pin="";
                _page=host?Page.Setup:Page.Network;
            }
            _notice="";
        }

        Rect RoomPanel(string title,float height)
        {
            const float width=506;
            var r=new Rect((W-width)*.5f,(H-height)*.5f,width,height);
            ChibiTheme.Panel(new Rect(r.x-18,r.y-12,width+36,height+24));
            SheetTitle(new Rect(r.x,r.y,width,40),title);
            return r;
        }

        // The same fields stay under the pointer while a room appears or the
        // player changes tabs. A discovery result only fills in the address.
        void DrawNetworkEntry()
        {
            bool watch=_page==Page.Watch;
            bool direct=watch && _previous==Page.WorldSetup;
            var r=RoomPanel(direct?"局域网观战":"局域网",354);
            float x=r.x,y=r.y,w=r.width;
            if(direct)
                ResourceText(new Rect(x,y+47,w,38),"观战码由房主提供，与参战码不同",16,ChibiTheme.Muted);
            else
            {
                if(Tab(new Rect(x+48,y+43,197,43),"加入参战",!watch) && watch){MenuBack();return;}
                if(Tab(new Rect(x+261,y+43,197,43),"加入观战",watch) && !watch){OpenSub(Page.Watch);return;}
            }
            ResourceText(new Rect(x+5,y+92,300,32),"房主的 IPv4 地址",16,Ink,true);
            ResourceText(new Rect(x+329,y+92,172,32),watch?"六位观战码":"六位房间码",16,Ink,true);
            _ip=Field(x,y+126,310,_ip,15);
            if(watch)_watchPin=Field(x+324,y+126,182,_watchPin,6);
            else _pin=Field(x+324,y+126,182,_pin,6);
            _beacon??=new LanBeacon(false);
            var found=_beacon.Discovered();
            if(found.Count==0)
                ResourceText(new Rect(x,y+181,w,45),"正在找房间，也可以直接填写地址",15,ChibiTheme.Muted);
            else
            {
                ResourceText(new Rect(x+4,y+181,89,45),"点按填入",15,ChibiTheme.Muted,true);
                int count=Math.Min(found.Count,2);
                float width=(w-99)/count;
                for(int i=0;i<count;i++)
                {
                    string address=found[i].Ip;
                    if(JewelButton(x+99+i*width,y+182,width-4,43,address,selected:_ip==address))
                    { _ip=address;_notice=""; }
                }
            }
            ChibiTheme.Fill(new Rect(x,y+234,w,1),ChibiTheme.Rule,0);
            ResourceText(new Rect(x,y+236,w,48),"请在可信的同一 Wi-Fi 使用相同版本，对局未加密",15,ChibiTheme.Muted);
            if(JewelButton(x,y+291,112,50,"返回")){MenuBack();return;}
            if(!direct && ActionItem(new Rect(x+120,y+291,154,50),"创建房间",UiMark.Flag))
            {SetupRoom();return;}
            float join=direct?122:284;
            bool missing=string.IsNullOrWhiteSpace(_ip)||(watch?_watchPin:_pin).Length!=6;
            if(JewelButton(x+join,y+291,w-join,50,watch?"加入观战":"加入参战",true,missing,
                icon:(int)(watch?UiMark.Watch:UiMark.Network)))
            {
                if(watch)JoinAudience();else Connect(false);
            }
        }

        private void DrawNetwork()
        {
            if(_page==Page.Network){DrawNetworkEntry();return;}
            var r=RoomPanel(_link.Server?"房主大厅":"双人对战",330);
            float x=r.x,y=r.y,w=r.width;
            bool multi=_link.Server && _hostAddresses?.Length>1;
            string ip=multi?_hostAddresses[_hostIndex]:_link.Server?_addresses:_ip;
            ResourceText(new Rect(x,y+47,314,28),"房主地址",15,ChibiTheme.Muted);
            ResourceText(new Rect(x+318,y+47,188,28),"房间码",15,ChibiTheme.Muted);
            ResourceText(new Rect(x,y+75,multi?236:314,40),ip,20,Ink);
            if(multi && JewelButton(x+239,y+75,72,40,$"{_hostIndex+1} / {_hostAddresses.Length}"))
                _hostIndex=(_hostIndex+1)%_hostAddresses.Length;
            ResourceText(new Rect(x+318,y+75,188,40),_pin,24,ChibiTheme.Pine);
            ChibiTheme.Fill(new Rect(x,y+124,w,1),ChibiTheme.Rule,0);
            bool retry=_link.Server && !_link.Online && _link.Epoch>0;
            ResourceText(new Rect(x,y+133,retry?w-182:w,42),_link.Status,18,Ink);
            if(retry && JewelButton(x+w-175,y+133,175,42,"允许新设备加入"))_link.ResetGuestSlot();
            if(_room!=null)
            {
                ResourceText(new Rect(x,y+175,w,42),$"万里山河 · 2 名玩家与 70 家势力 · 种子 {_room.Seed}",16,ChibiTheme.Muted);
                string audience="观战权限 · "+WatchRuleName(_watchRule);
                if(Broadcasting)audience=_watchLink.Online?
                    $"观战码  {_watchPin}    ·    观众 {_watchLink.Count}/{SpectatorLink.Capacity}":_watchLink.Status;
                ResourceText(new Rect(x,y+217,w,36),audience,16,ChibiTheme.Pine);
            }
            if(JewelButton(x,y+269,134,50,"离开房间")){MenuBack();return;}
            string status=!_link.Online||_room==null?"等待连接":_ready?"已准备，等待对手":
                _watchRule!=WatchClosed?"同意开放全图观战并准备":_otherReady?"对方已准备 · 准备开局":"准备开局";
            if(JewelButton(x+145,y+269,w-145,50,status,true,_ready||!_link.Online||_room==null))
            {
                _ready=true;
                _link.Send(ReadyMessage);
            }
        }
    }
}
