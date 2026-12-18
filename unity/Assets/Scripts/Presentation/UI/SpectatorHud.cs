using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private struct ObservedForce
        {
            public int Soldiers, Builders, Ships, Mounted, Ranged, Structures, Fighting;
            public string Headquarters;
            public int Total => Soldiers + Builders + Ships;
        }

        private ObservedForce ObserveForce(int side)
        {
            var force = new ObservedForce { Headquarters = "未侦察" };
            foreach (var u in State.Units)
            {
                if (u.Side != side || !DisplayUnit(u)) continue;
                if (u.Engaged) force.Fighting++;
                if (u.Role == UnitRole.Boat) force.Ships++;
                else if (Worker(u)) force.Builders++;
                else
                {
                    force.Soldiers++;
                    if (u.Role == UnitRole.Cavalry) force.Mounted++;
                    if (u.Role == UnitRole.Bow) force.Ranged++;
                }
            }
            foreach (var b in State.Buildings)
            {
                if (b.Side != side || !DisplayBuilding(b)) continue;
                force.Structures++;
                if (b.Kind == "base") force.Headquarters = Math.Ceiling(b.Hp * 100 / Math.Max(1, b.MaxHp)) + "%";
            }
            return force;
        }

        private string BankName(int side)
        {
            string faction = State.Players[side].Faction;
            return (side == 0 ? "西岸 " : "东岸 ") + faction;
        }

        private void WatchButton(Rect r, string key, string title, int tone=0, bool selected=false,
            bool muted=false, int icon=-1)
        {
            _buttons.Add((r,key));
            bool down=_motion==Motion.Hud && _pressed==key && r.Contains(_at);
            float shift=ChibiTheme.Jewel(r,down,selected ? 1 : tone,muted,selected);
            if(icon>=0) ChibiTheme.Icon(new Rect(r.center.x-13,r.center.y-14+shift,26,26),icon);
            if(title.Length==0) return;
            var label=new Rect(r.x,r.y+shift-1,r.width,r.height);
            if(!muted) Text(new Rect(label.x,label.y+1,label.width,label.height),title,13,Ink);
            Text(label,title,13,muted ? Muted : ChibiTheme.Porcelain);
        }

        private void DrawBank(Rect rect, int side, ObservedForce force)
        {
            string count=(Bootstrap.SpectatorOmniscient ? " " : " 可见")+force.Total;
            WatchButton(rect,side==0 ? "watchWest" : "watchEast",BankName(side)+count,
                side==0 ? 2 : 0,_watchSide==side);
            Fill(new Rect(rect.x+10,rect.yMax-8,rect.width-20,2),Team(side),1);
        }

        private void DrawWatchHeader(ObservedForce west, ObservedForce east)
        {
            var mode = State.Config.Mode;
            string goal = mode switch
            {
                MatchMode.Points => State.Tick < 1800 ? "三津争夺 · 3 分钟后计分" : "三津争夺 · 先到 420 分",
                MatchMode.Trade => "护送商队 · 集齐 8 票",
                MatchMode.Base => "破城决胜",
                MatchMode.Quick => "快速遭遇",
                MatchMode.Siege => State.Config.Defender == 0 ? "攻城之战 · 西岸守城" : "攻城之战 · 东岸守城",
                MatchMode.Survival => $"无尽坚守 · 第 {State.Tick / 900 + 1} 波",
                _ => "开疆立国"
            };
            if (FordGameHost.IsGrandBattle(State.Config))
                goal = (Bootstrap.SpectatorOmniscient ? "大会战 · 交战 " : "可见交战 ") + (west.Fighting + east.Fighting);
            int limit = FordGameHost.DurationSeconds(mode);
            long elapsed = State.Tick / 10;
            long time = limit > 0 ? Math.Max(0, limit - elapsed) : elapsed;
            string status = !Bootstrap.SpectatorPlaying ? "暂停" : Bootstrap.CanControlSpectatorTime
                ? $"{Bootstrap.TimeScale}×" : "联机";
            WatchButton(new Rect(7,5,41,39),"menu","",icon:9);
            WatchButton(new Rect(_width-60,5,53,39),"watchStats",_watchStats ? "收起" : "统计",selected:_watchStats);
            float mid=_width*.5f;
            DrawBank(new Rect(mid-191,5,114,37),0,west);
            DrawBank(new Rect(mid+77,5,114,37),1,east);
            Fill(new Rect(mid-74,5,148,37),new Color32(20,37,43,200),14);
            Text(new Rect(mid-73,5,146,18),goal,11,ChibiTheme.Porcelain);
            Text(new Rect(mid-73,22,146,19),$"{status}   {time / 60:00}:{time % 60:00}",13,ChibiTheme.Porcelain);
        }

        private void DrawForceDetails(Rect r, int side, ObservedForce f)
        {
            bool own = Bootstrap.SpectatorOmniscient || side == PlayerSide;
            var player = State.Players[side];
            Plate(r);
            void Line(int index, string label) =>
                Text(new Rect(r.x + 14, r.y + 13 + index * 24, r.width - 28, 23), label, 13, Ink, TextAnchor.MiddleLeft);
            Fill(new Rect(r.x + 14, r.y + 14, 6, 17), Team(side), 3);
            Text(new Rect(r.x, r.y + 10, r.width, 25), BankName(side), 16, Ink);
            string score=State.Config.Mode==MatchMode.Trade ? "商票 "+State.Score[side] :
                State.Config.Mode==MatchMode.Points || State.Config.Mode==MatchMode.Quick ? "积分 "+State.Score[side] : "";
            Line(1, $"主城 {f.Headquarters}   可见建筑 {f.Structures}   {score}");
            Line(2, $"可见陆军 {f.Soldiers}    农民 {f.Builders}    舰船 {f.Ships}");
            Line(3, $"其中骑兵 {f.Mounted}    弓兵 {f.Ranged}");
            if (own)
            {
                Line(4, $"物资 {Math.Floor(player.Food)}    金属 {Math.Floor(player.Metal)}");
                Line(5, $"主城等级 {player.Level}    欠粮 {player.SupplyDebt}");
            }
            else Line(4, "对方库存与补给未公开");
        }

        private void DrawWatchFeed()
        {
            int count = 0;
            float x = _width/2 - 259;
            int limit = FordGameHost.IsGrandBattle(State.Config) ? 1 : 3;
            for (int i = State.Events.Count - 1; i >= 0 && count < limit; i--)
            {
                var ev = State.Events[i];
                if (State.Tick - ev.Tick > 300) break;
                if (!Host.SpectatorEventVisible(ev, Bootstrap.SpectatorPerspective)) continue;
                string message = HanStyle.Text(ev.Text);
                if (message.Length > 9) message = message.Substring(0, 8) + "…";
                string source = ev.Side == 0 ? "西岸" : ev.Side == 1 ? "东岸" : "战报";
                WatchButton(new Rect(x+count*174,_height/2+72,170,37),"event/"+ev.Id,source+" · "+message);
                count++;
            }
        }

        private void DrawWatchDock()
        {
            float x=Bootstrap.LeftHanded ? 7 : _width-229;
            float y=_height-46;
            string view=Bootstrap.SpectatorOmniscient ? "全图" : PlayerSide==0 ? "西岸" : "东岸";
            string camera=!_directing ? "导播" : _watchSide==0 ? "跟西" : _watchSide==1 ? "跟东" : "自动";
            WatchButton(new Rect(x,y,53,39),"watchAuto",camera,selected:_directing);
            WatchButton(new Rect(x+56,y,53,39),"watchView",view,muted:!Bootstrap.CanSwitchPerspective);
            WatchButton(new Rect(x+112,y,53,39),"watchMap","全景",2);
            WatchButton(new Rect(x+168,y,53,39),"watchHide","净屏",2);
            if (_watchStats) return;
            var unit=WatchedUnit();
            var building=WatchedBuilding();
            string detail=null;
            if (Time.unscaledTime < _noticeUntil) detail=_notice;
            else if (unit!=null || building!=null)
            {
                int side=unit?.Side ?? building.Side;
                detail=(side==0 ? "西岸 " : side==1 ? "东岸 " : "中立 ") +
                    (unit!=null ? unit.Name : SiteName(building.Kind)) +
                    (_follow>=0 ? " 跟随 " : " ") +
                    $"{Math.Ceiling(unit?.Hp ?? building.Hp)}/{Math.Ceiling(unit?.MaxHp ?? building.MaxHp)}";
            }
            if (string.IsNullOrEmpty(detail)) return;
            float start=Bootstrap.LeftHanded ? 235 : 126;
            float width=Mathf.Min(240,_width-361);
            float center=Mathf.Clamp(_width/2,start+width/2,_width-(Bootstrap.LeftHanded ? 126 : 235)-width/2);
            var tag=new Rect(center-width/2,y+7,width,26);
            Fill(tag,new Color32(20,37,43,200),12);
            Text(tag,detail,12,ChibiTheme.Porcelain);
        }

        private void DrawSpectatorHud()
        {
            if (_cleanScreen) return;
            DrawWorld();
            // Inspection markers are presentation-only. No inspected object joins
            // the active command selection, even when it belongs to the viewed side.
            Vec2? inspected = WatchedUnit()?.Pos ?? WatchedBuilding()?.Pos;
            if (inspected.HasValue && Project(inspected.Value, out var at))
            {
                Border(new Rect(at.x - 14, at.y - 14, 28, 28), Ink, 3);
                Border(new Rect(at.x - 13, at.y - 13, 26, 26), ChibiTheme.Cream, 2);
            }
            var west = ObserveForce(0);
            var east = ObserveForce(1);
            DrawWatchHeader(west, east);
            DrawMini();
            DrawWatchDock();
            if (_watchStats)
            {
                float y = _height/2 - 104;
                DrawForceDetails(new Rect(_width / 2 - 261, y, 256, 168), 0, west);
                DrawForceDetails(new Rect(_width / 2 + 5, y, 256, 168), 1, east);
                DrawWatchFeed();
            }
        }
    }
}
