using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        private void DrawRoomSetup()
        {
            float x=W/2-295,y=H/2-155;
            ChibiTheme.ResourcePlate(new Rect(x-16,y-16,622,342));
            HomeCaption(new Rect(x,y,590,50),"万里山河 · 双人同图",28);
            _seedField=Field(x,y+65,390,_seedField,10);
            if(JewelButton(x+400,y+65,190,46,"重抽种子"))RerollWorld();
            if(JewelButton(x,y+130,590,50,_plannedWatch==WatchClosed?"局域网观战 · 关闭":"局域网观战 · 开放全图"))
                _plannedWatch=_plannedWatch==WatchClosed?WatchAll:WatchClosed;
            HomeCaption(new Rect(x,y+186,590,40),"两名玩家与 70 家 AI 势力共用地图，断线暂停",17);
            if(JewelButton(x,y+240,220,54,"返回"))_page=Page.Network;
            if(JewelButton(x+230,y+240,360,54,"创建房间",true))
            {
                if(!uint.TryParse(_seedField,out Seed)){_notice="请填写有效种子";return;}
                Connect(true);
            }
        }

        private static string WatchRuleName(int value) => value switch {
            WatchAll => "开放全图", _ => "关闭"
        };

        private void EnterWatchMenu()
        {

            _notice="";
            OpenCampaignSetup(true);
        }

        private void DrawWatchMenu()
        {
            float x = W/2-400, y = H/2-222;
            if (JewelButton(x,y,100,44,"返回"))
            {
                if (RemoteViewer) { CloseAudience(); _watchRole=WatchRole.None; EnterWatchMenu(); }
                else { _page=Page.WorldSetup; _notice=""; }
                return;
            }
            if(_page==Page.WatchLobby) Txt(x+119,y,415,44,"局域网观战",27);
            else HomeCaption(new Rect(x+125,y,420,44),"局域网观战",30);
            if (_page == Page.WatchLobby)
            {
                Txt(x,y+105,800,42,_watchLink.Status,23);
                if (_watchRoom != null)
                {
                    Txt(x,y+165,800,44,"万里山河 · 双人同图 · 开放全图");
                    Txt(x,y+212,800,44,$"观众 {_watchCount}/{SpectatorLink.Capacity}    等待双方准备，开战后自动进入。");
                }
                else Txt(x,y+165,800,44,"等待房主发送房间信息。请确认同一局域网、游戏版本与观战码。");
                return;
            }

            ChibiTheme.Panel(new Rect(x,y+90,800,220));
            Txt(x+23,y+113,350,32,"房主的 IPv4 地址");
            Txt(x+382,y+113,190,32,"六位观战码");
            _ip=Field(x+23,y+157,335,_ip,15);
            _watchPin=Field(x+382,y+157,183,_watchPin,6);
            if(JewelButton(x+586,y+155,190,50,"加入观战",true)) JoinAudience();
            Txt(x+23,y+235,755,36,"请使用同版本和可信 Wi-Fi。观战码与参战码不同，退出观战不影响对局。",16);
        }

        private void DrawAudienceAccess(float x, float y, float width)
        {
            string status = _watchLink.Online
                ? $"观战码  {_watchPin}   ·   观众 {_watchLink.Count}/{SpectatorLink.Capacity}"
                : _watchLink.Status;
            Txt(x,y,width-132,46,status,16);
            if (!JewelButton(x+width-126,y,126,46,"关闭观战")) return;
            CloseAudience();
            if (IsNetworked && _link.Server) _link.Send("V");
        }

    }
}
