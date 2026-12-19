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
        private static readonly Color Ink = ChibiTheme.Ink;
        private static readonly Color Accent = ChibiTheme.Gold;
        private static readonly Color Muted = ChibiTheme.Muted;
        private static readonly Color Jade = ChibiTheme.Pine;
        private static readonly Color Danger = ChibiTheme.Danger;
        private GUIStyle _textStyle;
        private long _budgetTick = -1;
        private int _income, _buildingsIncome, _stationsIncome, _guildIncome, _upkeep, _transport, _guildReserve;

        // Guild income is averaged in the ledger but only credited on the dividend tick.
        private int GuildReserve()
        {
            if (_guildIncome <= 0 || Local.GuildPending) return 0;
            int reserve = 0;
            // Income and upkeep round independently. The dividend arrives before that tick's bill.
            long until = Math.Min(GuildIntervalTicks, Local.GuildNext - State.Tick);
            for (int i = 1; i < until; i++)
            {
                int due = (Local.SupplyCarry + i * _upkeep) / 600;
                int income = (Local.FoodCarry + i * (_income - _guildIncome)) / 600;
                reserve = Math.Max(reserve, due - income);
            }
            return reserve;
        }

        private void RefreshBudget()
        {
            if (_budgetTick == State.Tick) return;
            _budgetTick = State.Tick;
            _income = PassiveFoodPerMinute(State, PlayerSide, out _buildingsIncome, out _stationsIncome, out _guildIncome);
            _upkeep = TotalUpkeepPerMinute(State, PlayerSide, out _transport);
            _guildReserve = GuildReserve();
        }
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
            ChibiTheme.SetFace(_textStyle, size, small: GameSkin.Body);
            _textStyle.normal.textColor = color;
            GUI.Label(r, HanStyle.Text(text), _textStyle);
        }

        private void Plate(Rect r)
        {
            _buttons.Add((r, "-"));
            ChibiTheme.Panel(r);
        }

        // Keep the hit area fixed, even while its content moves. Muted actions still
        // receive input so the player can ask why, or hold a recruit to view tactics.
        // padX, padTop and padBottom only grow the hit area, never the face. Callers size them from
        // the gap to the neighbouring control so two hit areas never overlap.
        private Rect ButtonFace(Rect r, string key, bool active = false, bool muted = false,
            bool warm = false, bool selected = false, float padX = 0, float padTop = 0, float padBottom = 0)
        {
            _buttons.Add((new Rect(r.x - padX, r.y - padTop, r.width + 2 * padX, r.height + padTop + padBottom), key));
            bool down = _motion == Motion.Hud && _pressed == key && r.Contains(_at);
            float offset = ChibiTheme.Control(r, active, down, muted, warm, selected);
            return new Rect(r.x, r.y + offset, r.width, r.height - 2);
        }

        private Rect Button(Rect r, string key, string title, bool active = false, string hint = null,
            bool muted = false, bool warm = false, bool selected = false,
            float padX = 0, float padTop = 0, float padBottom = 0)
        {
            active |= selected || warm;
            r = ButtonFace(r, key, active, muted, warm, selected, padX, padTop, padBottom);
            var primary = warm && !muted ? ChibiTheme.Porcelain : ChibiTheme.Caption(active, muted);
            if (hint == null) Text(r, title, 14, primary);
            else
            {
                Text(new Rect(r.x, r.y + 1, r.width, r.height * .54f), title, title.Length >= 9 ? 12 : 14, primary);
                Text(new Rect(r.x, r.y + r.height * .51f, r.width, r.height * .43f), hint, 12, active || muted ? primary : Muted);
            }
            return r;
        }

        private void OnGUI()
        {
            if (!Active || _scale <= 0 || Event.current.type != EventType.Repaint || Host != _oldHost) return;
            // Input must rebuild its geometry before repainting after a resize.
            if (_safe != ScreenLayout.Current || _screenRevision != ScreenLayout.Revision) return;
            _buttons.Clear();
            _textStyle ??= new GUIStyle(GUI.skin.label)
            {
                wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0),
                richText = false
            };
            _textStyle.font = GameSkin.Font;
            _textStyle.fontStyle = Bootstrap.IsSpectating ? FontStyle.Bold : FontStyle.Normal;
            Matrix4x4 old = GUI.matrix;
            Color original = GUI.color;
            GUI.color = Color.white;
            GUI.matrix = Matrix4x4.TRS(new Vector3(_safe.x, Screen.height - _safe.yMax, 0),
                Quaternion.identity, new Vector3(_scale, _scale, 1));
            try
            {
                if (Bootstrap.IsSpectating) { DrawSpectatorHud(); return; }
                DrawWorld();
                DrawTactics();
                DrawHeader();
                DrawMini(); // Shown only with a unit, building or temporary menu.
                DrawDock();
                DrawDeckFronts();
                DrawDeckGesture();
                if (_panel != Panel.None) DrawPanel();
                DrawMessages();
            }
            finally
            {
                GUI.matrix = old;
                GUI.color = original;
            }
        }

        private void HeaderButton(float x, float width, string key, string title, int icon,
            bool active = false, bool selected = false)
        {
            var face = ButtonFace(new Rect(x, 8, width, 42), key, active || selected, selected: selected,
                padX: 2, padTop: 8, padBottom: 4);
            ChibiTheme.Icon(new Rect(face.center.x - 14, face.y - 1, 28, 28), icon);
            Text(new Rect(x, face.y + 25, width, 17), title, 12, ChibiTheme.Caption(active || selected));
        }

        private void DrawHeader()
        {
            Plate(new Rect(6, 5, _width - 12, 48));
            HeaderButton(9, 53, "menu", "菜单", 9);
            float end = _width - 9;
            if (!Bootstrap.IsNetworked)
            {
                HeaderButton(end - 55, 55, "pause", Bootstrap.Paused ? "继续" : "暂停",
                    Bootstrap.Paused ? 14 : 7, selected: Bootstrap.Paused);
                if (Bootstrap.InRealm) HeaderButton(end - 106, 47, "realm", "全境", 12);
                else if (!State.Config.Front) HeaderButton(end - 106, 47, "sites", "建造", 10,
                    active: true, selected: _panel == Panel.Site || _plan == Plan.Build);
                else HeaderButton(end - 106, 47, "home", "主城", 6);
                end -= 110;
            }
            else
            {
                Text(new Rect(end - 60, 8, 60, 42), "局域网", 13, Jade);
                end -= 60;
            }
            var mode = State.Config.Front ? MatchMode.Points : State.Config.Mode;
            int duration = FordGameHost.DurationSeconds(mode);
            long elapsed = State.Tick / 10;
            long seconds = duration == 0 ? elapsed : Math.Max(0, duration - elapsed);
            string clock = seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
                : $"{seconds / 60:00}:{seconds % 60:00}";
            Stat(end - 85, 85, duration == 0 ? "坚守时间" : "剩余时间", clock, Ink);
            end -= 88;
            string score = $"{State.Score[PlayerSide]} · {State.Score[1 - PlayerSide]}";
            string goal = mode == MatchMode.Quick && elapsed < 60 ? $"计分前 {60 - elapsed}秒" :
                mode == MatchMode.Trade ? "商票" : "积分";
            if (mode == MatchMode.Survival || mode == MatchMode.Siege)
            {
                goal = State.Config.Defender == PlayerSide ? "守卫主城" : "攻破主城";
                score = mode == MatchMode.Survival ? $"第{elapsed / 90 + 1}波 {90 - elapsed % 90}秒" : "攻城战";
            }
            else if (mode == MatchMode.Lords || mode == MatchMode.Base)
            {
                goal = "敌我态势";
                score = mode == MatchMode.Lords ? $"清剿 {Local.Cleared}" : "破城决胜";
            }
            Stat(end - 84, 84, goal, score, Accent);
            end -= 84;
            float x = 67;
            if (!State.Config.Front)
            {
                HeaderButton(x, 62, "home", $"主城 {Local.Level}", 6);
                x += 66;
                RefreshBudget();
                int balance = _income - _upkeep;
                var ledger = ButtonFace(new Rect(x, 8, end - x, 42), "supplies", padTop: 8, padBottom: 12);
                float unit = (ledger.width - 32) / 5;
                Text(new Rect(ledger.xMax - 32, ledger.y, 30, ledger.height), "账簿", 12, Jade);
                Stat(x, unit, "物资", Math.Floor(Local.Food).ToString(), Ink, ledger.y);
                Stat(x + unit, unit, "金属", Math.Floor(Local.Metal).ToString(), Accent, ledger.y);
                Stat(x + unit * 2, unit, "收/需·分", $"{_income}/{_upkeep}", Muted, ledger.y);
                bool shortfall = Local.Food < _guildReserve || balance < 0 && Local.Food <= Host.CostOfRecovery(PlayerSide);
                Stat(x + unit * 3, unit, Local.SupplyDebt > 0 ? "欠粮·净" : shortfall ? "缺粮风险" : "净/分",
                    balance.ToString("+0;-0;0"), balance < 0 || Local.SupplyDebt > 0 || shortfall ? Danger : Jade, ledger.y);
                Stat(x + unit * 4, unit, "兵力", _living.Count.ToString(), Jade, ledger.y);
            }
            else Text(new Rect(x, 8, end - x, 42), $"{Local.Faction}   ·   边境会战   ·   {ForceSize(_living.Count, _ships)}", 15, Ink);
        }

        private void Stat(float x, float width, string title, string value, Color color, float y = 8)
        {
            Text(new Rect(x, y, width, 17), title, 12, Muted);
            int size = value.Length > 8 ? 12 : value.Length > 5 ? 12 : 16;
            if (width < 84 && value.Length > 0)
                size = Mathf.Clamp((int)((width - 2) / (.6f * value.Length)), 12, size);
            Text(new Rect(x, y + 14, width, 26), value, size, color);
        }

        private string PlanHint()
        {
            return _plan switch
            {
                Plan.Fronts => "点地面分兵 · 预览后派出",
                Plan.Tactics => TacticsHint(),
                Plan.Wounded => "点安全位置 · 只撤已选伤兵",
                Plan.PinFire => "点可见敌人 · 只射击不追击",
                Plan.Volley => "点撤退地点 · 确认射击人数",
                Plan.PickOne => "点重叠的友军 · 按血量挑选",
                Plan.Path when _pathTarget != null => $"路点 {_pins.Count} · 末尾集火",
                Plan.Advance => "点地面 · 进攻移动",
                Plan.Line => "拖出一条阵线",
                Plan.Path => $"逐点行军   {_pins.Count}/{MaxPins}",
                Plan.Patrol => $"巡逻地点   {_pins.Count}/{MaxPins}",
                Plan.Escort => "点其他友军 · 护卫",
                Plan.Station => "点可见据点 · 进驻",
                Plan.Focus => "点可见敌军 · 集火",
                Plan.Face => "点地面指定朝向",
                Plan.Rally => _building?.Kind == "shipyard" ? "点同一河道的水面设置集结点" : "点地面设置集结点",
                _ => ""
            };
        }

        private void DrawDock()
        {
            if (_selected.Count == 0 && _plan == Plan.Direct && _panel == Panel.None && !ShowDeck) { DrawDeckFlag(); return; }
            // Visual height 56. The cells add 16/20 more of hit area, about 84x80 virtual units.
            float y = _height - 62;
            float left = Bootstrap.LeftHanded ? 7 : 164;
            float right = _width - (Bootstrap.LeftHanded ? 164 : 7);
            if (_plan == Plan.Build) { DrawBuildDock(left, right, y); return; }
            if (_plan != Plan.Direct)
            {
                Plate(new Rect(left, y - 3, right - left, 59));
                Button(new Rect(right - 66, y, 63, 53), "close", "取消", padX: 1.5f, padTop: 14, padBottom: 9);
                right -= 69;
                if (_plan == Plan.Patrol || _plan == Plan.Path)
                {
                    Button(new Rect(right - 72, y, 68, 53), "done", "出发", true, padX: 1.5f, padTop: 14, padBottom: 9);
                    Button(new Rect(right - 144, y, 68, 53), "back", "退一步", padX: 1.5f, padTop: 14, padBottom: 9);
                    right -= 148;
                }
                Text(new Rect(left, y, right - left, 56), PlanHint(), 14, Accent);
                return;
            }
            DrawCommandDeck(left, right, y);
        }

        private void DrawSelection(float left, float right, float y)
        {
            // Resolve taps by stable unit ID so a casualty cannot redirect a tap.
            int slots = Math.Max(1, Math.Min(10, (int)((right - left - 100) / 45)));
            int pages = (_selected.Count + slots - 1) / slots;
            _portraitPage = Mathf.Clamp(_portraitPage, 0, pages - 1);
            int first = _portraitPage * slots;
            int n = Math.Min(slots, _selected.Count - first);
            float width = n * 45 + 6 + (pages > 1 ? 90 : 0);
            float x = Bootstrap.LeftHanded ? right - width : left;
            Plate(new Rect(x, y - 55, width, 51));
            x += 5;
            if (pages > 1)
            {
                if (_portraitPage > 0) Button(new Rect(x, y - 51, 41, 42), "prevUnits", "上页");
                x += 45;
            }
            for (int i = 0; i < n; i++, x += 45)
            {
                var u = Find(_selected[first + i]);
                if (u == null) continue;
                var area = ButtonFace(new Rect(x, y - 51, 41, 41), "unit/" + u.Id);
                var face = new Rect(area.x + 6, area.y + 2, 29, 29);
                if (!Portrait(face, u.Kind)) Stamp(face, u.Name.Substring(0, 1));
                float ratio = Mathf.Clamp01((float)(u.Hp / Math.Max(1, u.MaxHp)));
                Fill(new Rect(face.x, area.yMax - 7, face.width, 3), Ink, 1);
                Fill(new Rect(face.x, area.yMax - 7, face.width * ratio, 3), ratio < .35f ? Danger : Jade, 1);
            }
            if (_portraitPage + 1 < pages)
                Button(new Rect(x, y - 51, 41, 42), "nextUnits", "下页");
        }

        private void DrawSupplies()
        {
            var pane = PaneRect(230);
            Plate(pane);
            float x = pane.x + 15;
            float w = pane.width - 30;
            Text(new Rect(x, pane.y + 6, w - 69, 42), "军需账簿", 17, Accent, TextAnchor.MiddleLeft);
            Button(new Rect(pane.xMax - 66, pane.y + 5, 57, 42), "close", "关闭");
            RefreshBudget();
            int net = _income - _upkeep;
            int siege = SiegeSupplyPerMinute(State, PlayerSide);
            int basic = _income - _buildingsIncome - _stationsIncome - _guildIncome - siege;
            string extra = siege > 0 ? $"攻城补给 {siege}" : $"商会均值 {_guildIncome}";
            int recovery = Host.CostOfRecovery(PlayerSide);
            double available = Math.Max(0, Local.Food - recovery);
            double supply = SupplyEfficiency(Local);
            string estimate = available < _guildReserve ? "下次分红前可能欠粮" :
                net >= 0 ? "预计收入覆盖军需" : available < 1 ? "可用军粮不足" :
                "按净支出约 " + TimeLeft(60 * available / -net) + " 耗尽";
            if (Local.SupplyDebt > 0) estimate = $"欠付 {Local.SupplyDebt} 物资 · 补给效率 {supply:P0}";
            string warning = Local.SupplyDebt == 0 ? (supply < 1 ? $"补给恢复中 {supply:P0}" : "无欠粮") :
                Local.SupplyTicks <= SupplyGraceTicks ? $"宽限剩余 {TimeLeft((SupplyGraceTicks + 1 - Local.SupplyTicks) * FordGameHost.StepSeconds)}" :
                Local.DesertionTicks > 0 ? "军心不稳 · 有逃兵风险" : "急需补给";
            Text(new Rect(x, pane.y + 49, w, 26), $"物资 {Math.Floor(Local.Food)}    金属 {Math.Floor(Local.Metal)}    在役 {ForceSize(_living.Count, _ships)}",
                14, Ink, TextAnchor.MiddleLeft);
            Text(new Rect(x, pane.y + 76, w, 26), $"每分钟    收入 {_income}    军需 {_upkeep}    净收支 {net:+0;-0;0}", 14,
                net < 0 ? Danger : Jade, TextAnchor.MiddleLeft);
            Text(new Rect(x, pane.y + 103, w, 25), $"收入     主城 {basic}    产业 {_buildingsIncome}    据点 {_stationsIncome}    {extra}",
                13, Muted, TextAnchor.MiddleLeft);
            Text(new Rect(x, pane.y + 128, w, 25), $"军需     在役 {_upkeep - _transport}    远征运输 {_transport}    前线粮仓和驿馆可减免运输",
                13, Muted, TextAnchor.MiddleLeft);
            Text(new Rect(x, pane.y + 155, w, 26), estimate + "    " + warning, 13,
                Local.SupplyDebt > 0 || available < _guildReserve || net < 0 ? Danger : Ink, TextAnchor.MiddleLeft);
            string note = _guildIncome > 0 ? $"商会将在 {TimeLeft((Local.GuildNext-State.Tick)*FordGameHost.StepSeconds)} 后发放 {GuildDividendFood} 物资，建议预留 {_guildReserve} 物资。" :
                recovery > 0 ? $"预留 {recovery} 物资重募农民，军需可用 {Math.Floor(available)} 物资。采集等额外收支另计。" :
                siege > 0 ? "攻城补给仅覆盖开局援军器械的基础军需，器械损失后停止。" :
                "采集、货包、建造、修理与招募等收支另计。";
            Text(new Rect(x, pane.y + 186, w, 25), note, 12, Muted, TextAnchor.MiddleLeft);
        }

        private void DrawPanel()
        {
            if (_panel == Panel.Demolish) { DrawDemolition(); return; }
            if (_panel == Panel.Supplies) { DrawSupplies(); return; }
            if (_panel == Panel.Site) { DrawSites(); return; }
            if (_panel == Panel.Queue && _building != null) { DrawQueue(_building); return; }
            string title = ListOptions();
            bool recruits = _panel == Panel.Facility && Production(_building);
            bool picking = _panel == Panel.Deck && _deckPage == DeckPage.Candidates;
            int size = recruits ? 6 : picking ? CandidatePageSize : 9;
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
            float titleWidth = right - titleX - 2;
            int split = title.IndexOf(" · ", StringComparison.Ordinal);
            if (titleWidth < 150 && split > 0)
            {
                Text(new Rect(titleX, pane.y + 5, titleWidth, 22), title.Substring(0, split), 13, Accent, TextAnchor.MiddleLeft);
                Text(new Rect(titleX, pane.y + 27, titleWidth, 20), title.Substring(split + 3), 12, Ink, TextAnchor.MiddleLeft);
            }
            else Text(new Rect(titleX, pane.y + 5, titleWidth, 42), title, titleWidth < 180 ? 13 : 15, Accent, TextAnchor.MiddleLeft);
            float cell = (pane.width - 10) / 3;
            for (int i = 0; i < count; i++)
            {
                var item = _options[first + i];
                var rect = new Rect(pane.x + 7 + i % 3 * cell, pane.y + 53 + (i / 3 + (recruits ? 1 : 0)) * row, cell - 4, row - 5);
                if (item.Key.StartsWith("train/", StringComparison.Ordinal)) RecruitButton(item, rect);
                else if (picking && Find(_deckIds[first+i]) is SimUnit person)
                {
                    var face = ButtonFace(rect, item.Key);
                    float side = Mathf.Min(36, face.height - 6);
                    var icon = new Rect(face.x + 4, face.y + 3, side, side);
                    if (!Portrait(icon, person.Kind)) Stamp(icon, person.Name.Substring(0, 1));
                    float x = icon.xMax + 2, w = face.xMax - x - 2;
                    Text(new Rect(x, face.y, w, face.height * .52f), item.Title, 12, Ink);
                    Text(new Rect(x, face.y + face.height * .5f, w, face.height * .46f),
                        item.Hint, 11, Injured(person) ? Danger : Jade);
                }
                else Button(rect, item.Key, item.Title, hint: item.Hint, muted: item.Muted, selected: item.Selected);
            }
        }

        private void DrawMessages()
        {
            float t = Time.unscaledTime;
            int waiting = 0;
            if (Bootstrap.Paused)
                foreach (var order in State.PendingOrders) if (order.Side == PlayerSide) waiting++;
            if (_panel == Panel.None && _plan != Plan.Build && (waiting != 0 || State.Tick <= _undoThrough))
                Button(new Rect(Bootstrap.LeftHanded ? 7 : _width - 73, 59, 66, 43), "undo", "撤销", padX: 7, padTop: 4, padBottom: 20);
            string msg = t < _noticeUntil ? _notice : null;
            if (string.IsNullOrEmpty(msg) && Bootstrap.Paused && (waiting>0 || t>=_reportUntil)) msg = $"已暂停 · {waiting} 条待执行";
            if (_motion == Motion.Pending && BoxArmed)
                msg = Held < .42f ? "已就绪 · 拖动框选" :
                    CanOpenSites(out _) ? "拖动框选 · 松手建造" :
                    _origin >= 0 || _selected.Count > 0 ? "拖动框选 · 松手查看军令" : "已就绪 · 拖动框选";
            if (string.IsNullOrEmpty(msg) && _panel == Panel.None && t < _reportUntil && !string.IsNullOrEmpty(_report))
            {
                int limit = (int)((_width - 190) / 14);
                int first = Math.Min(limit, _report.Length);
                int second = Math.Min(limit, _report.Length - first);
                float wReport = Math.Min(_width - 165, 28 + first * 14);
                var notice = new Rect((_width - wReport) / 2, 58, wReport, second > 0 ? 52 : 31);
                Fill(notice, ChibiTheme.SeaGlass, 12);
                Text(new Rect(notice.x, 60, notice.width, 26), _report.Substring(0, first), 14, Ink);
                if (second > 0) Text(new Rect(notice.x, 83, notice.width, 23), _report.Substring(first, second), 14, Accent);
                return;
            }
            if (string.IsNullOrEmpty(msg) && _panel == Panel.None && State.Events.Count > 0)
            {
                // An opponent's private event must never erase a local warning.
                int priority = -1;
                for (int i = State.Events.Count - 1; i >= 0; i--)
                {
                    var e = State.Events[i];
                    if (State.Tick - e.Tick >= 20) break;
                    if (e.Side >= 0 && e.Side != PlayerSide) continue;
                    int severity = e.Code switch {
                        "lost" or "snare" or "supply" => 3,
                        "blocked" or "rejected" or "wave" => 2,
                        "capture" or "flag" => 1, _ => 0
                    };
                    if (severity <= priority) continue;
                    msg = e.Text;
                    priority = severity;
                }
            }
            if (string.IsNullOrEmpty(msg) && Teaching && _panel == Panel.None && _plan == Plan.Direct &&
                _motion != Motion.Mini && _motion != Motion.Move && _motion != Motion.Box && _motion != Motion.Pan)
            {
                string task = (_lessons & 1) == 0 ? (Bootstrap.DragToMarch ? "点选己方角色，或按住再拖动框选" : "点选己方角色，或单指拖动框选") :
                    (_lessons & 2) == 0 ? "选中部队后点一块空地移动" :
                    (_lessons & 4) == 0 ? (Lords ? "点主城，选数量后点农民加入队列" : "点己方兵营，选择数量并招募士兵") :
                    "选中部队，长按下方空队卡保存";
                var lesson = new Rect(_width / 2 - 202, 58, 404, 48);
                Plate(lesson);
                Text(new Rect(lesson.x + 6, 58, 322, 48), "演练 · " + task, 13, Ink);
                Button(new Rect(lesson.xMax - 67, 61, 61, 42), "skipTutorial", "跳过", padX: 2, padTop: 21, padBottom: 21);
                return;
            }
            if (string.IsNullOrEmpty(msg)) return;
            float w = Mathf.Clamp(msg.Length * 14f + 25, 112, _width - 165);
            var rect = new Rect((_width - w) / 2, 58, w, 31);
            Fill(rect, ChibiTheme.SeaGlass, 12);
            Text(rect, msg, 14, Ink);
        }
    }
}
