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

        private void DrawBank(Rect rect, int side, ObservedForce force)
        {
            var mode = State.Config.Mode;
            string measure = mode == MatchMode.Trade ? "商票 " + State.Score[side] :
                mode == MatchMode.Points || mode == MatchMode.Quick ? "积分 " + State.Score[side] :
                "主城 " + force.Headquarters;
            var face = Button(rect, side == 0 ? "watchWest" : "watchEast", BankName(side),
                hint: measure + " · 可见 " + force.Total, selected: _watchSide == side);
            Fill(new Rect(face.x + 6, face.y + 11, 4, 19), Team(side), 2);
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
            string status = !Bootstrap.SpectatorPlaying ? "已暂停" : Bootstrap.CanControlSpectatorTime
                ? $"AI 观战 {Bootstrap.TimeScale}×" : "联机观战";
            string clock = (limit > 0 ? "剩余 " : "已过 ") + $"{time / 60:00}:{time % 60:00}";
            Plate(new Rect(6, 5, _width - 12, 50));
            HeaderButton(10, 57, "menu", "菜单", 9);
            Button(new Rect(_width - 67, 8, 57, 42), "watchStats", "统计", selected: _watchStats);
            float bank = Mathf.Min(201, (_width - 350) * .5f);
            DrawBank(new Rect(72, 8, bank, 42), 0, west);
            DrawBank(new Rect(_width - 72 - bank, 8, bank, 42), 1, east);
            float x = 75 + bank;
            Text(new Rect(x, 6, _width - 2 * x, 23), goal, 14, Ink);
            Text(new Rect(x, 27, _width - 2 * x, 24), status + " · " + clock, 13, Accent);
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
            Line(1, $"主城 {f.Headquarters}    可见建筑 {f.Structures}");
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
            float x = Bootstrap.LeftHanded ? 8 : _width - 188;
            int limit = FordGameHost.IsGrandBattle(State.Config) ? 1 : 3;
            for (int i = State.Events.Count - 1; i >= 0 && count < limit; i--)
            {
                var ev = State.Events[i];
                if (State.Tick - ev.Tick > 300) break;
                if (!Host.SpectatorEventVisible(ev, Bootstrap.SpectatorPerspective)) continue;
                string message = HanStyle.Text(ev.Text);
                if (message.Length > 12) message = message.Substring(0, 11) + "…";
                string source = ev.Side == 0 ? "西岸" : ev.Side == 1 ? "东岸" : "战报";
                long t = ev.Tick / 10;
                Button(new Rect(x, 64 + count * 47, 180, 42), "event/" + ev.Id, message, false,
                    $"{source} · {t / 60:00}:{t % 60:00}   定位");
                count++;
            }
        }

        private void DrawWatchDock()
        {
            float left = Bootstrap.LeftHanded ? 7 : 166;
            float right = _width - (Bootstrap.LeftHanded ? 166 : 7);
            float y = _height - 55;
            Plate(new Rect(left, y - 3, right - left, 51));
            float controls = right - 295;
            string perspective = Bootstrap.SpectatorOmniscient ? "全图" : PlayerSide == 0 ? "西岸" : "东岸";
            string camera = !_directing ? "自动导播" : _watchSide == 0 ? "导播·西" : _watchSide == 1 ? "导播·东" : "导播中";
            Button(new Rect(controls, y, 80, 43), "watchAuto", camera, selected: _directing);
            Button(new Rect(controls + 84, y, 80, 43), "watchView",
                (Bootstrap.CanSwitchPerspective ? "视野·" : "锁定·") + perspective, muted: !Bootstrap.CanSwitchPerspective);
            Button(new Rect(controls + 168, y, 59, 43), "watchMap", "全景");
            Button(new Rect(controls + 231, y, 59, 43), "watchHide", "净屏");
            var unit = WatchedUnit();
            var building = WatchedBuilding();
            string title = _directing ? "拖动地图切换自由镜头" : "自由镜头 · 双击单位跟随";
            string detail = "点队名定位 · 长按关注该队";
            if (unit != null || building != null)
            {
                int side = unit?.Side ?? building.Side;
                if (Portrait(new Rect(left + 5, y + 2, 38, 38), unit?.Kind ?? building.Kind)) left += 44;
                title = (side == 0 ? "西岸 " : side == 1 ? "东岸 " : "中立 ") +
                    (unit != null ? unit.Name : SiteName(building.Kind));
                detail = (unit == null ? "耐久 " : _follow >= 0 ? "跟随中 " : "生命 ") +
                    $"{Math.Ceiling(unit?.Hp ?? building.Hp)}/{Math.Ceiling(unit?.MaxHp ?? building.MaxHp)}";
            }
            if (Time.unscaledTime < _noticeUntil) detail = _notice;
            Text(new Rect(left + 3, y, controls - left - 6, 23), title, 13, Ink);
            Text(new Rect(left + 3, y + 21, controls - left - 6, 22), detail, 12, Accent);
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
                float y = (_height - 206) / 2;
                DrawForceDetails(new Rect(_width / 2 - 261, y, 256, 168), 0, west);
                DrawForceDetails(new Rect(_width / 2 + 5, y, 256, 168), 1, east);
            }
            else DrawWatchFeed();
        }
    }
}
