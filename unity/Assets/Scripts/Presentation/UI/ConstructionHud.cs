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
            return new Rect(_width - width - 7, _height - 65 - height, width, height);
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
            if (Bootstrap.OrdersArt == null) return false;
            string role = GetCard(State, kind)?.BaseKind ?? kind;
            int id = role switch {
                "builder" => 0, "guard" => 1, "pike" => 2, "bow" => 3,
                "cavalry" or "courier" or "scout" => 4, "breaker" => 5,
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
            float row = RowHeight * 1.5f;
            Rect pane = PaneRect(57 + 2 * row);
            Plate(pane);
            Stamp(new Rect(pane.x + 10, pane.y + 8, 36, 36), "造", Seal);
            Text(new Rect(pane.x + 55, pane.y + 6, 80, 42), "建造", 18, Accent, TextAnchor.MiddleLeft);
            string hint = _siteHint.HasValue ? "已选地块，可再调整" : Lords && !HasWorker() ? "就近指派农民施工" : "选择建筑，点地选址";
            Text(new Rect(pane.x + 110, pane.y + 6, pane.width - 190, 42), hint, 13, Paper, TextAnchor.MiddleLeft);
            Button(new Rect(pane.xMax - 64, pane.y + 6, 57, 42), "close", "关闭");

            float cell = (pane.width - 10) / 2;
            for (int i = 0; i < SiteKeys.Length; i++)
            {
                string kind = SiteKeys[i];
                var card = Cost[kind];
                var r = new Rect(pane.x + 8 + i % 2 * cell, pane.y + 53 + i / 2 * row, cell - 6, row - 6);
                string key = "build/" + kind;
                _buttons.Add((r, key));
                string required = SiteRequirement(card);
                bool available = required == "";
                bool down = _motion == Motion.Hud && _pressed == key && r.Contains(_at);
                Fill(r, down ? Accent : available ? Scroll : Muted, 8);
                Fill(new Rect(r.x + 7, r.yMax - 3, r.width - 14, 2), Stroke);
                var icon = new Rect(r.x + 9, r.center.y - 30, 60, 60);
                if (!Portrait(icon, kind))
                    Stamp(icon, kind == "camp" ? "兵" : kind == "mine" ? "仓" : kind == "tower" ? "守" : "工", available ? Seal : Slate);
                float x = r.x + 78, width = r.width - 85;
                string purpose = kind switch {
                    "camp" => "招募步兵与弓手",
                    "tower" => "守备与瞭望",
                    "mine" => Lords ? "靠近可见林地或矿脉" : "限矿位，外矿需驻军",
                    _ => "招募骑兵与器械"
                };
                if (!available) purpose = required;
                Text(new Rect(x, r.y + 3, width, 26), SiteName(kind), 16, Ink, TextAnchor.MiddleLeft);
                Text(new Rect(x, r.y + 3, width, 26), card.TrainSeconds + "秒", 13, Slate, TextAnchor.MiddleRight);
                Text(new Rect(x, r.center.y - 12, width, 24), $"物资 {card.FoodCost}   金属 {MetalFor(kind)}", 13, Ink, TextAnchor.MiddleLeft);
                Text(new Rect(x, r.yMax - 26, width, 22), purpose, 13, available ? Pine : Seal, TextAnchor.MiddleLeft);
            }
        }

        private void DrawBuildDock(float left, float right, float y)
        {
            Plate(new Rect(left, y - 3, right - left, 51));
            Button(new Rect(right - 65, y, 62, 45), "close", "取消");
            Button(new Rect(right - 162, y, 92, 45), "done", "确认建造", PreviewValid, null, !PreviewValid);
            Button(new Rect(right - 239, y, 72, 45), "reselect", "换建筑");
            float x = left + 12, w = right - x - 245;
            var card = Cost[_blueprint];
            string summary = $"{SiteName(_blueprint)}   物资 {card.FoodCost}   金属 {MetalFor(_blueprint)}";
            if (_hasPlot) summary += $"   ({_plot.X:0},{_plot.Y:0})";
            string help = !_hasPlot ? (RequiresMine ? "点地图上的矿点" : "点地面选址") :
                !PreviewValid ? _siteError : "可建造 · 点空地改址或拖动建筑";
            Text(new Rect(x, y, w, 23), summary, 14, Accent, TextAnchor.MiddleLeft);
            Text(new Rect(x, y + 22, w, 22), help, 13, !_hasPlot ? Muted : PreviewValid ? Jade : Danger, TextAnchor.MiddleLeft);
        }

        private void BatchSelector(Rect pane, float row)
        {
            float x = pane.x + 10, y = pane.y + 53, h = row - 5;
            Text(new Rect(x, y, 76, h), "招募数量", 14, Paper);
            x += 78;
            Button(new Rect(x, y, 45, h), "less", "−", false, null, _batch <= 1);
            Text(new Rect(x + 45, y, 45, h), _batch.ToString(), 19, Accent);
            Button(new Rect(x + 90, y, 45, h), "more", "＋", false, null, _batch >= BatchSize);
            x += 147;
            Button(new Rect(x, y, 47, h), "once", "1 人", _batch == 1);
            Button(new Rect(x + 52, y, 47, h), "five", "5 人", _batch == 5);
            Button(new Rect(x + 104, y, 47, h), "ten", "10 人", _batch == 10);
            Button(new Rect(x + 156, y, 47, h), "bulk", "＋10", false, null, _batch >= BatchSize);
            x += 208;
            Text(new Rect(x, y, pane.xMax - x - 4, h / 2), "点兵种", 12, Jade);
            Text(new Rect(x, y + h / 2, pane.xMax - x - 4, h / 2), "加入队列", 12, Jade);
        }

        private void RecruitButton(Option item, Rect r)
        {
            _buttons.Add((r, item.Key));
            bool down = _motion == Motion.Hud && _pressed == item.Key && r.Contains(_at);
            Fill(r, down ? Accent : item.Muted ? Slate : Scroll, 8);
            bool dim = item.Muted && !down;
            var icon = new Rect(r.x + 5, r.center.y - 20, 40, 40);
            if (!Portrait(icon, item.Key.Substring("train/".Length))) Stamp(icon, "募", dim ? Ink : Seal);
            Text(new Rect(r.x + 47, r.y + 2, r.width - 49, r.height / 2), item.Title, item.Title.Length > 10 ? 12 : 14, dim ? Paper : Ink);
            Text(new Rect(r.x + 47, r.center.y, r.width - 49, r.height / 2 - 1), item.Hint, item.Hint.Length > 15 ? 11 : 12, dim ? Muted : Pine);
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
            int n = b.Queue.Count;
            int pages = Math.Max(1, (n + size - 1) / size);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int first = _page * size;
            float row = RowHeight;
            var pane = PaneRect(57 + size * row);
            Plate(pane);
            Button(new Rect(pane.x + 7, pane.y + 5, 60, 42), "facility", "返回");
            Text(new Rect(pane.x + 76, pane.y + 5, pane.width - 287, 42), SiteName(b.Kind) + " · 招募队列 " + n,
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
                Text(new Rect(pane.x, pane.center.y - 30, pane.width, 32), "当前没有排队的招募", 16, Paper);
                Button(new Rect(pane.center.x - 73, pane.center.y + 12, 146, 48), "facility", "选择兵种", true);
                return;
            }
            // Only materialize the visible page, including in long-running campaigns.
            for (int i = first; i < Math.Min(first + size, n); i++)
            {
                var q = b.Queue[i];
                var r = new Rect(pane.x + 7, pane.y + 53 + (i - first) * row, pane.width - 14, row - 5);
                Fill(r, Slate, 6);
                string id = i + "/" + q.Id;
                string status = i == 0 ? (q.Blocked ? "出口受阻" : "招募中 · " + TimeLeft(q.LeftSeconds)) : "等候 · " + TimeLeft(q.LeftSeconds);
                float right = r.xMax;
                Button(new Rect(right - 106, r.y, 106, r.height), "cancel/" + id, "取消招募", false, i == 0 ? "返还一半" : "全额返还");
                right -= 110;
                if (b.Kind == "camp" && State.Config.Era == Era.Industry)
                {
                    string wait = Local.Level < 2 ? "主城二级" : State.Tick < 3600 ? "六分钟通车" :
                        Local.DispatchReady > State.Tick ? TimeLeft((Local.DispatchReady - State.Tick) / 10.0) : "需控车站";
                    Button(new Rect(right - 151, r.y, 73, r.height), "north/" + id, "调北站", q.Site == 0, q.Site == 0 ? "已调度" : wait);
                    Button(new Rect(right - 74, r.y, 73, r.height), "south/" + id, "调南站", q.Site == 2, q.Site == 2 ? "已调度" : wait);
                    right -= 155;
                }
                float x = r.x + (Portrait(new Rect(r.x + 6, r.center.y - 21, 38, 38), q.Kind) ? 53 : 12);
                Text(new Rect(x, r.y + 2, right - x - 2, 24), $"{i + 1}    {NameOf(q.Kind)}", 14, Paper, TextAnchor.MiddleLeft);
                Text(new Rect(x, r.y + 24, right - x - 2, 22), status, 13, q.Blocked ? Danger : i == 0 ? Jade : Muted, TextAnchor.MiddleLeft);
                if (i == 0) Progress(new Rect(r.x + 10, r.yMax - 5, right - r.x - 20, 3), q);
            }
        }
    }
}
