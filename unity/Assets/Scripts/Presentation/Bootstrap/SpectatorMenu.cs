using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        private void DrawRoomSetup()
        {
            var r=RoomPanel("创建房间",302);
            float x=r.x,y=r.y,w=r.width;
            ResourceText(new Rect(x,y+46,w,31),"万里山河 · 2 名玩家与 70 家势力同图对战",16,ChibiTheme.Muted);
            ResourceText(new Rect(x+2,y+88,92,46),"地图种子",16,Ink,true);
            _seedField=Field(x+98,y+88,295,_seedField,10);
            if(JewelButton(x+403,y+88,103,46,"重抽"))RerollWorld();
            if(ToggleItem(new Rect(x,y+146,w,46),"允许全图观战",_plannedWatch==WatchAll))
                _plannedWatch=_plannedWatch==WatchClosed?WatchAll:WatchClosed;
            bool valid=uint.TryParse(_seedField,out uint seed);
            string tip=_plannedWatch==WatchAll?"开房后生成独立观战码，双方同意后开局":"仅两人参战，断线时暂停并等待重连";
            ResourceText(new Rect(x,y+193,w,33),valid?tip:"种子应在 0 到 4294967295 之间",15,valid?ChibiTheme.Muted:ChibiTheme.Danger);
            if(JewelButton(x,y+239,144,50,"返回")){MenuBack();return;}
            if(JewelButton(x+155,y+239,w-155,50,"创建房间",true,!valid,icon:(int)UiMark.Network))
            {Seed=seed;Connect(true);}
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
            if(_page==Page.Watch){DrawNetworkEntry();return;}
            var r=RoomPanel("等待观战",222);
            ResourceText(new Rect(r.x,r.y+51,r.width,38),_watchLink.Status,18,Ink);
            string tip=_watchRoom==null?"等待房主发送房间信息，请确认版本与观战码":
                $"观众 {_watchCount}/{SpectatorLink.Capacity} · 双方准备后自动进入全图观战";
            ResourceText(new Rect(r.x,r.y+98,r.width,37),tip,16,ChibiTheme.Muted);
            if(JewelButton(r.x+97,r.y+154,r.width-194,52,"退出等待"))MenuBack();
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
