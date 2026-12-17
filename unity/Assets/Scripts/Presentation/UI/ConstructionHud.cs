using System;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        // Header, transient notices, minimap and order dock stay usable even
        // at the minimum 690 × 390 safe area. No button lives under the map.
        private float RowHeight => Mathf.Min(66f, (_height - 216f) / 3);
        private Rect PaneRect(float height)
        {
            float width = Mathf.Min(545, _width - 181);
            return new Rect(Bootstrap.LeftHanded ? 7 : _width - width - 7, _height - 65 - height, width, height);
        }

        private void Stamp(Rect r, string text, Color ink)
        {
            Fill(r, ink, 6);
            Border(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), Scroll);
            Text(r, text, 16, Paper);
        }

        // OrdersArt is a 4 × 3 atlas numbered from its upper left. Reserve
        // three percent around each cell so sampling never picks up a seam.
        private bool Portrait(Rect r, string kind)
        {
            // The original atlas has no ship portraits. Use the naval seal instead
            // of borrowing a soldier's portrait for either a ship or its yard.
            if (kind == "gunboat" || kind == "shipyard")
            {
                Stamp(r, kind == "gunboat" ? "舰" : "船", Pine);
                return true;
            }
            if (Bootstrap.OrdersArt == null) return false;
            string role = GetCard(State, kind)?.BaseKind ?? kind;
            int id = role switch {
                "builder" => 0, "guard" => 1, "pike" => 2, "bow" => 3,
                "cavalry" or "lightHorse" or "courier" or "scout" => 4, "breaker" or "ram" => 5, "crossbow" => 3,
                "base" => 7, "camp" => 8, "mine" => 9, "tower" => 10, "workshop" => 11,
                _ => 6
            };
            var uv = new Rect((id % 4 + .03f) / 4, (2 - id / 4 + .03f) / 3, .94f / 4, .94f / 3);
            Fill(r, Ink);
            GUI.DrawTextureWithTexCoords(r, Bootstrap.OrdersArt, uv);
            Border(r, Stroke);
            return true;
        }

        private void DrawSites()
        {
            const int size = 6;
            float row = RowHeight;
            int pages = Math.Max(1, (BuildableKinds.Length + size - 1) / size);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int first = _page * size;
            Rect pane = PaneRect(57 + 3 * row);
            Plate(pane);
            Stamp(new Rect(pane.x + 10, pane.y + 8, 36, 36), "造", Seal);
            string hint = _siteHint.HasValue ? "点选建筑，可再调整地块" : _builders?.Length > 0 ?
                $"已选 {_builders.Length} 名工匠 · 点建筑再选址" : Lords ? "就近指派农民施工" : "选择建筑，点地选址";
            Text(new Rect(pane.x + 55, pane.y + 6, pane.width - 276, 42), hint, 13, Paper, TextAnchor.MiddleLeft);
            Button(new Rect(pane.xMax - 64, pane.y + 6, 57, 42), "close", "关闭");
            if (_page > 0) Button(new Rect(pane.xMax - 212, pane.y + 6, 47, 42), "prev", "上页");
            Text(new Rect(pane.xMax - 165, pane.y + 6, 48, 42), $"{_page + 1}/{pages}", 12, Paper);
            if (_page + 1 < pages) Button(new Rect(pane.xMax - 117, pane.y + 6, 47, 42), "next", "下页");

            float cell = (pane.width - 10) / 2;
            for (int i = 0; i < size && first + i < BuildableKinds.Length; i++)
            {
                string kind = BuildableKinds[first + i];
                var card = Cost[kind];
                var r = new Rect(pane.x + 8 + i % 2 * cell, pane.y + 53 + i / 2 * row, cell - 6, row - 5);
                string key = "build/" + kind;
                _buttons.Add((r, key));
                string required = SiteRequirement(card);
                bool available = required == "";
                bool down = _motion == Motion.Hud && _pressed == key && r.Contains(_at);
                Fill(r, down ? Accent : available ? Scroll : Muted, 8);
                Fill(new Rect(r.x + 7, r.yMax - 3, r.width - 14, 2), Stroke);
                var icon = new Rect(r.x + 6, r.center.y - 20, 40, 40);
                string title = SiteName(kind);
                if ((kind != "camp" && kind != "tower" && kind != "mine" && kind != "workshop") || !Portrait(icon, kind))
                    Stamp(icon, title.Substring(0, 1), available ? Seal : Slate);
                float x = r.x + 52, width = r.width - 59;
                string purpose = kind == "mine" ? (Lords ? "靠近可见林地或矿脉" : "限矿位，外矿需驻军") : SitePurpose(kind);
                if (kind is "wall" or "palisade") purpose = "拖动连建 · 双方均不可穿越";
                if (kind == "gate") purpose = "仅己方通行 · 可锁闭";
                Text(new Rect(x, r.y + 1, width, 25), title, 14, Ink, TextAnchor.MiddleLeft);
                Text(new Rect(x, r.y + 1, width, 25), $"物{card.FoodCost}  金{MetalFor(kind)}  {card.TrainSeconds}秒",
                    11, Slate, TextAnchor.MiddleRight);
                Text(new Rect(x, r.center.y - 2, width, 23), available ? purpose : required, 12,
                    available ? Pine : Seal, TextAnchor.MiddleLeft);
            }
        }

        private void DrawDemolition()
        {
            var b = _building;
            if (b == null) return;
            // Keep the confirming tap above the last row of facility actions,
            // so a fast double tap on the original button cannot remove a site.
            var pane = PaneRect(119);
            pane.y -= 68;
            Plate(pane);
            string title = $"拆除{SiteName(b.Kind)}？   ({b.Pos.X:0}, {b.Pos.Y:0})";
            Text(new Rect(pane.x, pane.y + 6, pane.width, 26), title, 16, Paper);
            Text(new Rect(pane.x, pane.y + 33, pane.width, 24), "拆除后无法恢复，也不返还物资和金属", 13, Danger);
            Button(new Rect(pane.center.x - 158, pane.y + 62, 148, 46), "facility", "保留建筑", true);
            Button(new Rect(pane.center.x + 10, pane.y + 62, 148, 46), "confirmDemolish", "确认拆除",
                false, b.Queue.Count > 0 ? "请先清空生产队列" : null, b.Queue.Count > 0);
        }

        private void DrawBuildDock(float left, float right, float y)
        {
            Plate(new Rect(left, y - 3, right - left, 51));
            Button(new Rect(right - 55, y, 52, 45), "close", "取消");
            Button(new Rect(right - 145, y, 85, 45), "done", "确认建造", PreviewValid, "长按继续建", !PreviewValid);
            Button(new Rect(right - 212, y, 62, 45), "reselect", "换建筑");
            Button(new Rect(right - 277, y, 60, 45), "rotate", _lineStart.HasValue ? "换转角" : "旋转",
                false, _lineStart.HasValue ? (_quarterTurns % 2 == 0 ? "先横后纵" : "先纵后横") : $"{_quarterTurns * 90}°");
            float x = left + 12, w = right - x - 283;
            var card = Cost[_blueprint];
            int count = _hasPlot ? PreviewCount : 1;
            int metal = count == 0 ? 0 : MetalFor(_blueprint) + (count - 1) * card.MetalCost;
            string quantity = LinearSite ? $" ×{count}" : "";
            string summary = count == 0 ? SiteName(_blueprint) + " · 无法放置" :
                $"{SiteName(_blueprint)}{quantity}  物资{card.FoodCost * count}  金属{metal}";
            if (_hasPlot && w >= 310) summary += $"   ({_plot.X:0},{_plot.Y:0})";
            string help = _hasPlot && !PreviewValid ? _siteError :
                _enclosesFort ? "将合围封路，建议留门" :
                _lineStart.HasValue ? "拖动终点调整 · 点地改单段" :
                LinearSite ? "点地单建 · 拖动连建 · 双指移图" :
                !_hasPlot ? (RequiresMine ? "点地图上的矿点" : "点地面选址") :
                "可建造 · 点空地改址或拖动建筑";
            var hintColor = _enclosesFort ? Accent : !_hasPlot ? Muted : PreviewValid ? Jade : Danger;
            int size = Mathf.Clamp((int)(w / Math.Max(1, help.Length)), 10, 13);
            Text(new Rect(x, y, w, 23), summary, 14, Accent, TextAnchor.MiddleLeft);
            Text(new Rect(x, y + 22, w, 22), help, size, hintColor, TextAnchor.MiddleLeft);
        }

        private void BatchSelector(Rect pane, float row)
        {
            float x = pane.x + 10, y = pane.y + 53, h = row - 5;
            bool ships = _building?.Kind == "shipyard";
            string unit = ships ? " 艘" : " 人";
            Text(new Rect(x, y, 76, h / 2), ships ? "造船数量" : "招募数量", 14, Paper);
            Text(new Rect(x, y + h / 2, 76, h / 2), "长按看战术", 12, Muted);
            x += 78;
            Button(new Rect(x, y, 45, h), "less", "−", false, null, _batch <= 1);
            Text(new Rect(x + 45, y, 45, h), _batch.ToString(), 19, Accent);
            Button(new Rect(x + 90, y, 45, h), "more", "＋", false, null, _batch >= BatchSize);
            x += 147;
            Button(new Rect(x, y, 47, h), "once", "1" + unit, _batch == 1);
            Button(new Rect(x + 52, y, 47, h), "five", "5" + unit, _batch == 5);
            Button(new Rect(x + 104, y, 47, h), "ten", "10" + unit, _batch == 10);
            Button(new Rect(x + 156, y, 47, h), "bulk", "＋10", false, null, _batch >= BatchSize);
            x += 208;
            Text(new Rect(x, y, pane.xMax - x - 4, h / 2), $"在役{_recruitForecast.Active}/分", 11, Paper);
            Text(new Rect(x, y + h / 2, pane.xMax - x - 4, h / 2), $"队列{_recruitForecast.Queued}/分", 11, Muted);
        }

        private void RecruitButton(Option item, Rect r)
        {
            _buttons.Add((r, item.Key));
            bool down = _motion == Motion.Hud && _pressed == item.Key && r.Contains(_at);
            Fill(r, down ? Accent : item.Muted ? Slate : Scroll, 8);
            bool dim = item.Muted && !down;
            var card = GetCard(State, item.Key.Substring("train/".Length));
            var tactic = RecruitAdvice(card, State.Config.Era).Tactic;
            int batch = _recruitForecast.BatchCost(card, _batch);
            int net = _recruitForecast.NetAfter(card, _batch);
            float line = (r.height - 2) / 3;
            var icon = new Rect(r.x + 4, r.y + 1, line, line);
            if (!Portrait(icon, card.Kind)) Stamp(icon, "募", dim ? Ink : Seal);
            Text(new Rect(icon.xMax + 3, icon.y, r.width - line - 60, line), item.Title, 12, dim ? Paper : Ink, TextAnchor.MiddleLeft);
            Text(new Rect(r.xMax - 52, icon.y, 47, line), tactic, 11, dim ? Jade : Pine, TextAnchor.MiddleRight);
            Text(new Rect(r.x + 2, icon.yMax, r.width - 4, line), item.Hint, 11, dim ? Muted : Ink);
            Text(new Rect(r.x + 2, icon.yMax + line, r.width - 4, line), $"本批耗{batch} 预计净{net:+0;-0;0}/分",
                11, net < 0 ? (dim ? Danger : Seal) : (dim ? Jade : Pine));
        }

        private static void Progress(Rect area, SimProduction q)
        {
            float portion = Mathf.Clamp01((float)(1 - q.WorkSeconds / Math.Max(.001, q.TotalSeconds)));
            Fill(area, Stroke);
            Fill(new Rect(area.x, area.y, area.width * portion, area.height), q.Blocked ? Danger : Jade);
        }

        private void QueueButton(SimBuilding b, Rect r)
        {
            if (b.Queue.Count == 0)
            {
                Button(r, "queue", "队列 · 空闲");
                return;
            }
            var head = b.Queue[0];
            Button(r, "queue", "队列 " + b.Queue.Count, false,
                NameOf(head.Kind) + (head.Blocked ? " · 受阻" : " " + TimeLeft(head.LeftSeconds)));
            Progress(new Rect(r.x + 4, r.yMax - 4, r.width - 8, 3), head);
        }

        private void DrawQueue(SimBuilding b)
        {
            const int size = 3;
            bool ships = b.Kind == "shipyard";
            int n = b.Queue.Count;
            int pages = Math.Max(1, (n + size - 1) / size);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int first = _page * size;
            float row = RowHeight;
            var pane = PaneRect(57 + size * row);
            Plate(pane);
            Button(new Rect(pane.x + 7, pane.y + 5, 60, 42), "facility", "返回");
            Text(new Rect(pane.x + 76, pane.y + 5, pane.width - 287, 42), SiteName(b.Kind) + (ships ? " · 造船队列 " : " · 招募队列 ") + n,
                15, Accent, TextAnchor.MiddleLeft);
            float end = pane.xMax - 6;
            Button(new Rect(end - 57, pane.y + 5, 57, 42), "close", "关闭");
            if (pages > 1)
            {
                if (_page > 0) Button(new Rect(end - 206, pane.y + 5, 47, 42), "prev", "上页");
                Text(new Rect(end - 160, pane.y + 5, 52, 42), $"{_page + 1}/{pages}", 12, Paper);
                if (_page + 1 < pages) Button(new Rect(end - 109, pane.y + 5, 47, 42), "next", "下页");
            }
            if (n == 0)
            {
                Text(new Rect(pane.x, pane.center.y - 30, pane.width, 32), ships ? "当前没有排队的舰船" : "当前没有排队的招募", 16, Paper);
                Button(new Rect(pane.center.x - 73, pane.center.y + 12, 146, 48), "facility", ships ? "选择舰船" : "选择兵种", true);
                return;
            }
            // Only materialize the visible page, including in long-running campaigns.
            for (int i = first; i < Math.Min(first + size, n); i++)
            {
                var q = b.Queue[i];
                var r = new Rect(pane.x + 7, pane.y + 53 + (i - first) * row, pane.width - 14, row - 5);
                Fill(r, Slate, 6);
                string id = i + "/" + q.Id;
                string status = i != 0 ? "等候 · " + TimeLeft(q.LeftSeconds) :
                    q.Blocked ? (ships ? "泊位受阻" : "出口受阻") : (ships ? "造船中 · " : "招募中 · ") + TimeLeft(q.LeftSeconds);
                float right = r.xMax;
                Button(new Rect(right - 86, r.y, 86, r.height), "cancel/" + id, ships ? "取消造船" : "取消招募", false, i == 0 ? "返还一半" : "全额返还");
                right -= 90;
                if (i > 1)
                {
                    Button(new Rect(right - 56, r.y, 56, r.height), "prioritize/" + id, "提前", false, "下一位");
                    right -= 60;
                }
                if (b.Kind == "camp" && State.Config.Era == Era.Industry)
                {
                    for (int index = 2; index >= 0; index -= 2)
                    {
                        string wait = DispatchHint(State, PlayerSide, index);
                        string target = State.Points[index].Name;
                        Button(new Rect(right - 74, r.y, 74, r.height), (index == 0 ? "north/" : "south/") + id,
                            target, q.Site == index, q.Site == index ? "已调度" : wait == "" ? "可调度" : wait, wait != "");
                        right -= 78;
                    }
                }
                float x = r.x + (Portrait(new Rect(r.x + 6, r.center.y - 21, 38, 38), q.Kind) ? 53 : 12);
                Text(new Rect(x, r.y + 2, right - x - 2, 24), $"{i + 1}    {NameOf(q.Kind)}", 14, Paper, TextAnchor.MiddleLeft);
                Text(new Rect(x, r.y + 24, right - x - 2, 22), status, 13, q.Blocked ? Danger : i == 0 ? Jade : Muted, TextAnchor.MiddleLeft);
                if (i == 0) Progress(new Rect(r.x + 10, r.yMax - 5, right - r.x - 20, 3), q);
            }
        }
    }
}
