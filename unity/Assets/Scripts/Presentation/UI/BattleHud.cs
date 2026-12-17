using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        // Repaint-only IMGUI. Input and hit targets share the same safe-area transform.
        private static readonly Color Ink = new Color32(49, 27, 23, 247);
        private static readonly Color Slate = new Color32(97, 54, 37, 250);
        private static readonly Color Accent = new Color32(255, 204, 100, 255);
        private static readonly Color Paper = new Color32(255, 242, 209, 255);
        private static readonly Color Muted = new Color32(221, 192, 155, 255);
        private static readonly Color Jade = new Color32(109, 237, 181, 255);
        private static readonly Color Danger = new Color32(255, 137, 109, 255);
        private static readonly Color Stroke = new Color32(229, 161, 78, 174);
        private static readonly Color Seal = new Color32(173, 48, 35, 255);
        private static readonly Color Scroll = new Color32(255, 227, 171, 255);
        private static readonly Color Pine = new Color32(30, 105, 80, 255);
        private GUIStyle _textStyle;
        private readonly List<(Rect Rect, string Key)> _buttons = new List<(Rect, string)>(48);

        private string HudHit(Vector2 p)
        {
            for (int i = _buttons.Count - 1; i >= 0; i--)
                if (_buttons[i].Rect.Contains(p)) return _buttons[i].Key;
            return null;
        }

        private static void Fill(Rect rect, Color color, float radius = 0f)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
        }

        private static void Border(Rect r, Color color, float w = 1)
        {
            Fill(new Rect(r.x, r.y, r.width, w), color);
            Fill(new Rect(r.x, r.yMax - w, r.width, w), color);
            Fill(new Rect(r.x, r.y, w, r.height), color);
            Fill(new Rect(r.xMax - w, r.y, w, r.height), color);
        }

        private void Text(Rect r, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            _textStyle.alignment = anchor;
            _textStyle.fontSize = size;
            _textStyle.normal.textColor = color;
            GUI.Label(r, HanStyle.Text(text), _textStyle);
        }

        private void Plate(Rect r)
        {
            _buttons.Add((r, "-"));
            Fill(r, Ink, 8);
            Fill(new Rect(r.x + 6, r.y, r.width - 12, 2), Stroke);
            Fill(new Rect(r.x + 6, r.yMax - 1, r.width - 12, 1), Stroke);
        }

        private void Button(Rect r, string key, string title, bool selected = false, string hint = null, bool muted = false)
        {
            _buttons.Add((r, key));
            bool down = _motion == Motion.Hud && _pressed == key && r.Contains(_at);
            Color bg = down ? Jade : selected ? Accent : muted ? Ink : key == "menu" ? Seal : Slate;
            Fill(r, bg, 7f);
            Fill(new Rect(r.x + 5, r.y + 1, r.width - 10, 1), Stroke);
            bool light = down || selected;
            var primary = light ? Ink : muted ? Muted : Paper;
            if (hint == null) Text(r, title, 14, primary);
            else
            {
                Text(new Rect(r.x, r.y + 1, r.width, r.height * .54f), title, title.Length >= 9 ? 12 : 14, primary);
                Text(new Rect(r.x, r.y + r.height * .51f, r.width, r.height * .43f), hint, 11, light ? Ink : muted ? Danger : Muted);
            }
        }

        private void OnGUI()
        {
            if (!Active || _scale <= 0 || Event.current.type != EventType.Repaint || Host != _oldHost) return;
            _buttons.Clear();
            _textStyle ??= new GUIStyle(GUI.skin.label)
            {
                wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0),
                richText = false
            };
            _textStyle.font = GameSkin.Font;
            Matrix4x4 old = GUI.matrix;
            Color original = GUI.color;
            GUI.color = Color.white;
            GUI.matrix = Matrix4x4.TRS(new Vector3(_safe.x, Screen.height - _safe.yMax, 0),
                Quaternion.identity, new Vector3(_scale, _scale, 1));
            try
            {
                DrawWorld();
                DrawHeader();
                DrawMini();
                DrawDock();
                if (_panel != Panel.None) DrawPanel();
                DrawMessages();
            }
            finally
            {
                GUI.matrix = old;
                GUI.color = original;
            }
        }

        private void DrawHeader()
        {
            Plate(new Rect(6, 5, _width - 12, 48));
            Button(new Rect(9, 8, 53, 42), "menu", "菜单");
            float end = _width - 9;
            if (!Bootstrap.IsNetworked)
            {
                Button(new Rect(end - 55, 8, 55, 42), "pause", Bootstrap.Paused ? "继续" : "暂停", Bootstrap.Paused);
                if (Bootstrap.InRealm) Button(new Rect(end - 106, 8, 47, 42), "realm", "全境");
                else Button(new Rect(end - 106, 8, 47, 42), "speed", $"{Bootstrap.TimeScale:0.#}×");
                end -= 110;
            }
            else
            {
                Text(new Rect(end - 60, 8, 60, 42), "局域网", 13, Jade);
                end -= 60;
            }
            long seconds = State.Tick / 10;
            string clock = seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
                : $"{seconds / 60:00}:{seconds % 60:00}";
            Text(new Rect(end - 85, 8, 85, 42), clock, 15, Paper);
            end -= 88;
            Text(new Rect(end - 84, 8, 84, 42), $"{State.Score[PlayerSide]}  ·  {State.Score[1 - PlayerSide]}", 15, Accent);
            end -= 84;
            float x = 67;
            if (!State.Config.Front)
            {
                Button(new Rect(x, 8, 62, 42), "home", $"主城 {Local.Level}");
                x += 66;
                float unit = (end - x) / 4;
                Stat(x, unit, "物资", Math.Floor(Local.Food).ToString(), Paper);
                Stat(x + unit, unit, "金属", Math.Floor(Local.Metal).ToString(), Accent);
                Stat(x + unit * 2, unit, "军需 / 分", TotalUpkeepPerMinute(State, PlayerSide).ToString(), Muted);
                Stat(x + unit * 3, unit, "兵力", _living.Count.ToString(), Jade);
            }
            else Text(new Rect(x, 8, end - x, 42), $"{Local.Faction}   ·   边境会战   ·   {_living.Count} 人", 15, Paper);
        }

        private void Stat(float x, float width, string title, string value, Color color)
        {
            Text(new Rect(x, 8, width, 17), title, 11, Muted);
            Text(new Rect(x, 22, width, 26), value, 16, color);
        }

        private string PlanHint()
        {
            return _plan switch
            {
                Plan.Advance => "点地面 · 进攻移动",
                Plan.Line => "拖出一条阵线",
                Plan.Path => $"逐点行军   {_pins.Count}/6",
                Plan.Patrol => $"巡逻地点   {_pins.Count}/6",
                Plan.Escort => "点其他友军 · 护卫",
                Plan.Station => "点可见据点 · 进驻",
                Plan.Focus => "点可见敌军 · 集火",
                Plan.Face => "点地面指定朝向",
                Plan.Rally => "点地面设置集结点",
                _ => ""
            };
        }

        private void DrawDock()
        {
            float y = _height - 54;
            float left = 164;
            float right = _width - 7;
            if (_plan == Plan.Build) { DrawBuildDock(left, right, y); return; }
            if (_plan != Plan.Direct)
            {
                Plate(new Rect(left, y - 3, right - left, 51));
                Button(new Rect(right - 66, y, 63, 45), "close", "取消");
                right -= 69;
                if (_plan == Plan.Patrol || _plan == Plan.Path)
                {
                    Button(new Rect(right - 72, y, 68, 45), "done", "出发", true);
                    Button(new Rect(right - 144, y, 68, 45), "back", "退一步");
                    right -= 148;
                }
                Text(new Rect(left, y, right - left, 45), PlanHint(), 14, Accent);
                return;
            }
            bool selected = _selected.Count > 0;
            bool labor = selected && HasWorker() && !State.Config.Front;
            if (labor || (!State.Config.Front && !Lords && !selected))
            {
                float width = labor ? 88 : 66;
                Button(new Rect(right - width, y, width, 45), "sites", "建造", labor);
                right -= width + 5;
            }
            Button(new Rect(right - 64, y, 64, 45), selected ? "orders" : "troops", selected ? "军令" : "全选", !labor);
            right -= 68;
            if (selected)
            {
                Button(new Rect(right - 49, y, 49, 45), "clear", "取消");
                right -= 53;
            }
            for (int i = 2; i >= 0; i--)
            {
                var r = new Rect(right - 44, y, 44, 45);
                Button(r, "g" + (i + 1), (i + 1).ToString());
                if (_groups[i].Count > 0) Fill(new Rect(r.x + 10, r.yMax - 5, 24, 2), Jade);
                right -= 48;
            }
            var box = new Rect(left, y, right - left, 45);
            Plate(box);
            if (!selected)
            {
                Text(new Rect(left, y, box.width, 23), "点选士兵 · 长按拖动框选", 13, Paper);
                Text(new Rect(left, y + 21, box.width, 22), "拖地移动镜头 · 双指缩放旋转", 11, Muted);
                return;
            }
            var u = Find(_selected[0]);
            if (u == null) return;
            string title = _selected.Count == 1 ? $"{u.Name}   {Math.Ceiling(u.Hp)}/{Math.Ceiling(u.MaxHp)}" : $"已选 {_selected.Count} 人   ·   {FormationName}";
            string detail = _follow >= 0 ? "跟随中 · 拖地解除" : "点地下令 · 长按数字编队";
            if (labor && _selected.Count > 1)
                detail = "含农民 · 可选址建造";
            else if (Lords && Worker(u))
                detail = u.Work == "gather" ? "采集 · " + (u.LoadKind == "ore" ? "矿石 " : "木材 ") + u.Load :
                    u.Work == "build" ? "施工中" : "点林地或矿脉采集";
            else if (_selected.Count == 1)
                detail = $"军需 {GetCard(State, u.Kind)?.Upkeep(State.Config.Era) ?? 0}/分   ·   双击同兵种";
            if (Portrait(new Rect(left + 4, y + 3, 39, 39), u.Kind)) left += 44;
            Text(new Rect(left, y, right - left, 23), title, 13, Jade);
            Text(new Rect(left, y + 21, right - left, 22), detail, 11, Muted);
        }

        private void DrawPanel()
        {
            if (_panel == Panel.Site) { DrawSites(); return; }
            if (_panel == Panel.Queue && _building != null) { DrawQueue(_building); return; }
            string title = ListOptions();
            bool recruits = _panel == Panel.Facility && Production(_building);
            int size = recruits ? 6 : 9;
            int pages = Math.Max(1, (_options.Count + size - 1) / size);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int first = _page * size;
            int count = Math.Min(size, _options.Count - first);
            float row = RowHeight;
            float h = 57 + ((count + 2) / 3 + (recruits ? 1 : 0)) * row;
            var pane = PaneRect(h);
            Plate(pane);
            float right = pane.xMax - 6;
            Button(new Rect(right - 56, pane.y + 5, 56, 42), "close", "关闭");
            right -= 61;
            if (pages > 1)
            {
                if (_page < pages - 1) Button(new Rect(right - 49, pane.y + 5, 49, 42), "next", "下页");
                Text(new Rect(right - 94, pane.y + 5, 45, 42), $"{_page + 1}/{pages}", 13, Muted);
                if (_page > 0) Button(new Rect(right - 143, pane.y + 5, 49, 42), "prev", "上页");
                right -= 148;
            }
            if (recruits)
            {
                right -= 136;
                QueueButton(_building, new Rect(right, pane.y + 5, 131, 42));
                BatchSelector(pane, row);
            }
            float titleX = pane.x + 13;
            if (_panel == Panel.Facility && _building != null &&
                Portrait(new Rect(pane.x + 8, pane.y + 7, 38, 38), _building.Kind))
                titleX = pane.x + 53;
            Text(new Rect(titleX, pane.y + 5, right - titleX - 2, 42), title, right - titleX < 125 ? 13 : 15,
                Accent, TextAnchor.MiddleLeft);
            float cell = (pane.width - 10) / 3;
            for (int i = 0; i < count; i++)
            {
                var item = _options[first + i];
                var rect = new Rect(pane.x + 7 + i % 3 * cell, pane.y + 53 + (i / 3 + (recruits ? 1 : 0)) * row, cell - 4, row - 5);
                if (item.Key.StartsWith("train/", StringComparison.Ordinal)) RecruitButton(item, rect);
                else Button(rect, item.Key, item.Title, false, item.Hint, item.Muted);
            }
        }

        private void DrawMessages()
        {
            float t = Time.unscaledTime;
            int waiting = 0;
            if (Bootstrap.Paused)
                foreach (var order in State.PendingOrders) if (order.Side == PlayerSide) waiting++;
            if (_panel == Panel.None && _plan != Plan.Build && (waiting != 0 || State.Tick <= _undoThrough))
                Button(new Rect(_width - 73, 59, 66, 43), "undo", "撤销");
            string msg = t < _noticeUntil ? _notice : null;
            if (string.IsNullOrEmpty(msg) && Bootstrap.Paused) msg = $"已暂停 · {waiting} 条待执行";
            if (string.IsNullOrEmpty(msg) && _motion == Motion.Pending && BoxArmed)
                msg = _origin < 0 && Lords && (HasWorker() || _selected.Count == 0) ? "拖动框选 · 松手建造" : "拖动框选 · 松手查看军令";
            if (string.IsNullOrEmpty(msg) && _panel == Panel.None && State.Events.Count > 0)
            {
                var e = State.Events[State.Events.Count - 1];
                if ((e.Side < 0 || e.Side == PlayerSide) && State.Tick - e.Tick < 20) msg = e.Text;
            }
            if (string.IsNullOrEmpty(msg)) return;
            float w = Mathf.Clamp(msg.Length * 14f + 25, 96, _width - 165);
            var rect = new Rect((_width - w) / 2, 58, w, 31);
            Fill(rect, Ink, 5);
            Text(rect, msg, 13, Paper);
        }
    }
}
