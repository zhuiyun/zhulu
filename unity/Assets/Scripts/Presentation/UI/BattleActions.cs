using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private bool Lords => State.Config.Mode == MatchMode.Lords && !State.Config.Front;
        private static bool Worker(SimUnit u) => u.Kind == "builder" || u.Kind == "mason";
        private static readonly string[] Formations =
            { "鱼鳞阵", "横阵", "纵队", "方阵", "雁行阵", "锥形阵", "疏散阵", "圆阵" };
        private static readonly string[] FormationTips =
            { "盾枪在前，弓医在后", "展开正面阵线", "适合桥梁与狭路", "密集布防",
              "双翼包抄", "集中突破", "拉开间距", "保护中军" };
        private string FormationName => Formations[(int)_formation];
        private static string TechName(string key) => key switch
        {
            "craft" => "军械", "march" => "驿道", "care" => "医馆", _ => "科技"
        };
        private string SiteName(string key) => Cost.TryGetValue(key, out var c) ? c.Name(State.Config.Era) : "建筑";
        private string NameOf(string kind) => GetCard(State, kind)?.Name(State.Config.Era) ?? kind;
        private static string TimeLeft(double seconds) => Math.Max(0, Math.Ceiling(seconds)) + "秒";
        private string PriceText(UnitCard c) => $"物{c.FoodCost}  金{c.MetalCost}" +
            (c.TrainSeconds > 0 ? $"  {c.TrainSeconds}秒" : "  即时");

        private void Open(Panel panel)
        {
            EndPlan();
            _panel = panel;
            _noticeUntil = 0;
        }

        private void RemovePin()
        {
            if (_pathTarget != null) _pathTarget = null;
            else if (_hasPlot) ClearPlot();
            else if (_pins.Count > 0) _pins.RemoveAt(_pins.Count - 1);
        }

        private void Home()
        {
            foreach (var b in State.Buildings)
                if (b.Kind == "base" && b.Hp > 0 && b.Side == PlayerSide)
                {
                    Rig.Focus(World(b.Pos), 46f);
                    InspectBuilding(b);
                    return;
                }
            Notice("基地已失守");
        }

        private void TogglePause()
        {
            if (!Bootstrap.IsNetworked) Bootstrap.Paused = !Bootstrap.Paused;
        }

        private void OnButton(string key, bool held)
        {
            if (key == null || key == "-") return;
            if (Bootstrap.IsSpectating) { SpectatorButton(key, held); return; }
            if (DeckButton(key, held)) return;
            switch (key)
            {
                case "menu": Bootstrap.ShowMenu(); return;
                case "speed":
                    if (!Bootstrap.IsNetworked && !Bootstrap.InRealm)
                        Bootstrap.TimeScale = Bootstrap.TimeScale >= 4 ? 1f : Bootstrap.TimeScale >= 2 ? 4f : 2f;
                    return;
                case "pause": TogglePause(); return;
                case "home": Home(); return;
                case "realm": EndPlan(); Bootstrap.ReturnToRealm(); return;
                case "overview": _follow = -1; Rig.ToggleOverview(); return;
                case "close": EndPlan(); return;
                case "back": RemovePin(); return;
                case "clear": EndPlan(); _selected.Clear(); _noticeUntil = 0; return;
                case "done": if (_plan == Plan.Build) ConfirmBuild(held); else FinishPins(); return;
                case "next": _page++; return;
                case "prev": _page = Math.Max(0, _page - 1); return;
                case "orders": Open(Panel.Orders); return;
                case "supplies": Open(Panel.Supplies); return;
                case "skipTutorial": Bootstrap.FinishTutorial(); return;
                case "prevUnits": _portraitPage = Math.Max(0, _portraitPage - 1); return;
                case "nextUnits": _portraitPage++; return;
                case "sites": OpenSites(); return;
                case "reselect": OpenSites(_hasPlot ? _plot : (Vec2?)null); return;
                case "rotate": RotateSite(); return;
                case "lockGate": SetGate(true); return;
                case "unlockGate": SetGate(false); return;
                case "demolish": Demolish(false); return;
                case "confirmDemolish": Demolish(true); return;
                case "science": Open(Panel.Science); return;
                case "facility": Open(Panel.Facility); return;
                case "queue": Open(Panel.Queue); return;
                case "less": ChangeBatch(_batch - (held ? 5 : 1)); return;
                case "more": ChangeBatch(_batch + (held ? 5 : 1)); return;
                case "once": ChangeBatch(1); return;
                case "five": ChangeBatch(5); return;
                case "ten": ChangeBatch(10); return;
                case "bulk": ChangeBatch(_batch + 10); return;
                case "troops": SelectAllArmy(); _noticeUntil = 0; return;
                case "boats": case "land":
                    var keep = new HashSet<int>();
                    foreach (var u in State.Units)
                        if (Friendly(u) && (u.Role == UnitRole.Boat) == (key == "boats")) keep.Add(u.Id);
                    _selected.RemoveAll(id => !keep.Contains(id));
                    EndPlan();
                    if (_selected.Count > 0) SelectedCue();
                    return;
                case "g1": case "g2": case "g3": UseGroup(key[1] - '1', held); return;
                case "line": SetPlan(Plan.Line); return;
                case "path": SetPlan(Plan.Path); return;
                case "patrol": SetPlan(Plan.Patrol); return;
                case "advance": SetPlan(Plan.Advance); return;
                case "escort": SetPlan(Plan.Escort); return;
                case "station": SetPlan(Plan.Station); return;
                case "focus": SetPlan(Plan.Focus); return;
                case "face": SetPlan(Plan.Face); return;
                case "follow":
                    EndPlan();
                    if (_selected.Count > 0) _follow = _selected[0];
                    return;
                case "formation": Open(Panel.Formation); return;
                case "improve":
                    if (_building != null)
                        Send(new SimCommand { Type = CommandType.Improve, BuildingId = _building.Id }, "已下令改建");
                    return;
                case "undo": Send(new SimCommand { Type = CommandType.Undo }, "已撤销军令"); return;
                case "stop": Send(new SimCommand { Type = CommandType.Stop }, "停止行动", true); return;
                case "guard": Send(new SimCommand { Type = CommandType.Guard }, "原地驻守", true); return;
                case "return": Send(new SimCommand { Type = CommandType.Return }, "回营", true); return;
                case "rally": SetPlan(Plan.Rally); return;
                case "clearRally":
                    if (_building != null)
                        Send(new SimCommand { Type = CommandType.Rally, BuildingId = _building.Id }, "已取消集结点");
                    return;
            }
            int split = key.IndexOf('/');
            if (split < 0) return;
            string arg = key.Substring(split + 1);
            string verb = key.Substring(0, split);
            if (verb == "build") { StartSite(arg); return; }
            if (verb == "unit" && int.TryParse(arg, out int selectedId))
            {
                var u = Find(selectedId);
                if (u == null || !_selected.Contains(selectedId)) return;
                if (!held) Choose(u, false, false);
                else
                {
                    _selected.Remove(selectedId);
                    if (_follow == selectedId) _follow = -1;
                }
                return;
            }
            if (verb == "form" && int.TryParse(arg, out int index) && index >= 0 && index < Formations.Length)
            {
                _formation = (FormationKind)index;
                EndPlan();
                Notice(FormationName + " · 点地面列阵");
                return;
            }
            if (_building == null) return;
            if (verb == "train")
            {
                if (!held) Recruit(arg);
                else if (GetCard(State, arg) is UnitCard card)
                {
                    Notice(RecruitAdvice(card, State.Config.Era).Detail);
                    _noticeUntil = Time.unscaledTime + 4.5f;
                }
                return;
            }
            var cmd = new SimCommand { BuildingId = _building.Id, Kind = arg };
            string label;
            switch (verb)
            {
                case "tech": cmd.Type = CommandType.Research; label = "开始研究" + TechName(arg); break;
                case "charter": cmd.Type = CommandType.Charter; label = "已签订合约"; break;
                case "upgrade": cmd.Type = CommandType.Upgrade; label = "正在升级基地"; break;
                case "north":
                case "south":
                case "prioritize":
                case "cancel":
                    // A queue may advance between finger-down and the host tick.
                    string[] token = arg.Split('/');
                    if (!int.TryParse(token[0], out cmd.Slot)) return;
                    if (token.Length > 1 && !int.TryParse(token[1], out cmd.OrderId)) return;
                    cmd.Kind = null;
                    if (verb != "north" && verb != "south")
                    {
                        cmd.Type = verb == "cancel" ? CommandType.Cancel : CommandType.Prioritize;
                        label = verb == "cancel" ? "已提交取消" : "已申请优先招募";
                    }
                    else
                    {
                        cmd.TargetId = verb == "north" ? 0 : 2;
                        cmd.Type = CommandType.Dispatch;
                        label = "已提交调度";
                    }
                    break;
                default: return;
            }
            Send(cmd, label);
        }

        private readonly struct Option
        {
            public readonly string Key, Title, Hint;
            public readonly bool Muted, Selected;
            public Option(string key, string title, string hint, bool muted, bool selected)
            {
                Key = key;
                Title = title;
                Hint = hint;
                Muted = muted;
                Selected = selected;
            }
        }
        private readonly List<Option> _options = new List<Option>();
        private void Item(string key, string title, string hint = null, bool muted = false, bool selected = false)
            => _options.Add(new Option(key, title, hint, muted, selected));

        private void PriceItem(string key, string name, UnitCard c)
            => Item(key, name, PriceText(c), Local.Food < c.FoodCost || Local.Metal < c.MetalCost);

        private RecruitmentForecast _recruitForecast;
        private SimBuilding _forecastProducer;
        private long _forecastTick;

        private void OfferRecruits(SimBuilding building)
        {
            // A long production queue is scanned once per tick, not per card or repaint.
            if (_forecastProducer != building || _forecastTick != State.Tick)
            {
                RefreshBudget();
                _recruitForecast = new RecruitmentForecast(State, building, _income, _upkeep);
                _forecastProducer = building;
                _forecastTick = State.Tick;
            }
            foreach (var pair in Catalog)
            {
                var card = GetCard(State, pair.Key);
                if (!Available(State, PlayerSide, card) || !CanTrain(building.Kind, card)) continue;
                string label = card.Name(State.Config.Era) + "×" + _batch;
                string info = $"物{card.FoodCost * _batch} 金{card.MetalCost * _batch}";
                bool locked = Local.Level < card.RequiredLevel;
                if (locked) info += $" 需主城{card.RequiredLevel}级";
                else
                {
                    info += " " + TimeLeft(Host.TrainingSeconds(building, card));
                    if (building.Kind != "base" && building.Level < 3)
                        info += " 升后" + TimeLeft(Host.ImprovedTrainingSeconds(building, card));
                    else info += building.Kind == "shipyard" ? "/艘" : "/人";
                }
                Item("train/" + card.Kind, label, info,
                    locked || Local.Food < card.FoodCost * _batch || Local.Metal < card.MetalCost * _batch);
            }
        }

        // Rebuild from authoritative state, including the era/faction overrides and changing queue.
        private string ListOptions()
        {
            _options.Clear();
            if (_panel == Panel.Deck) return DeckOptions();
            if (_panel == Panel.Supply) return SupplyOptions();
            if (_panel == Panel.Fronts) return FrontOptions();
            if (_panel == Panel.Tactics) return TacticsOptions();
            if (_panel == Panel.Formation)
            {
                for (int i = 0; i < Formations.Length; i++)
                {
                    bool current = (int)_formation == i;
                    Item("form/" + i, current ? "当前 · " + Formations[i] : Formations[i], FormationTips[i], selected: current);
                }
                Item("orders", "返回军令");
                return "列阵 · 选择后点地面";
            }
            if (_panel == Panel.Orders)
            {
                Item("stop", "停止");
                Item("return", "回营", "绕开敌军，不还击");
                Item("patrol", "巡逻", "指定往返地点");
                Item("advance", "进攻移动", "沿途主动交战");
                int boats = SelectedBoats();
                Item("station", "进驻据点", boats == 0 ? null : "须陆军占领");
                Item("guard", "驻守");
                Item("formation", "阵型 · " + FormationName, "选择阵型");
                Item("line", "画线列阵");
                Item("deck/menu", "指挥", "分兵 · 补给 · 协同");
                Item("focus", "集火");
                Item("path", "行军", "最多十二个途经点");
                Item("escort", "护卫友军");
                Item("face", "调整朝向");
                Item("follow", "镜头跟随");
                Item("troops", "全选部队");
                Item("clear", "取消选择");
                Item("deck/pick", "混战挑人");
                Item("deck/teams", "管理编队");
                Item("front/save", "收藏视角");
                if (!State.Config.Front && (!Lords || HasWorker())) Item("sites", "建造");
                if (boats > 0 && boats < _selected.Count)
                {
                    Item("boats", "只选水师", boats + " 艘");
                    Item("land", "只选陆军", (_selected.Count - boats) + " 人");
                }
                return "军令  ·  " + ForceSize(_selected.Count, boats);
            }
            if (_building == null) return "建筑已失守";
            var b = _building;
            if (_panel == Panel.Science)
            {
                foreach (string key in TechKeys)
                {
                    string hint = Local.Techs.Contains(key) ? "已掌握" : Local.ResearchSeconds > 0 && Local.ResearchKind == key
                        ? "剩余 " + TimeLeft(Local.ResearchSeconds) : Local.Plans > 0 ? "图纸 × 1" : PriceText(Cost["research"]);
                    bool needsUpgrade = Local.Techs.Count >= Local.Level && !Local.Techs.Contains(key);
                    Item("tech/" + key, TechName(key), needsUpgrade ? "升级主城解锁" : hint,
                        Local.Techs.Contains(key) || Local.ResearchSeconds > 0 || needsUpgrade);
                }
                Item("facility", "返回");
                return $"研究  ·  {Local.Techs.Count}/{Local.Level}  图纸 {Local.Plans}";
            }
            string title = SiteName(b.Kind) + (_selectedFacilities.Count>1 ? " · 已选 "+_selectedFacilities.Count+" 座" : $"  ·  {Math.Ceiling(b.Hp)}/{Math.Ceiling(b.MaxHp)}");
            if (!b.Ready)
            {
                Item("cancel/0", "取消施工", "返还一半物资");
                return SiteName(b.Kind) + (b.Paused ? "  ·  停工" : "  ·  剩余 " + TimeLeft(b.LeftSeconds));
            }
            if (b.Side == PlayerSide && b.Kind == "gate")
            {
                if (b.GateLocked) Item("unlockGate", "允许己方通行", "当前锁闭 · 所有部队禁行");
                else Item("lockGate", "锁闭城门", "当前仅己方可通行");
            }
            if (Production(b)) OfferRecruits(b);
            if (b.Kind == "base")
            {
                title = "主城 " + Local.Level + " 级" + (Local.Branch == "expand" ? " · 开拓" : Local.Branch == "drill" ? " · 整备" : "");
                Item("sites", "建造");
                if (Lords) Item("science", "研究", Local.ResearchSeconds > 0
                    ? TechName(Local.ResearchKind) + " " + TimeLeft(Local.ResearchSeconds) : $"已掌握 {Local.Techs.Count}/{Local.Level}");
                if (Local.UpgradeSeconds > 0) Item("cancel/-1", "取消升级", "剩余 " + TimeLeft(Local.UpgradeSeconds));
                else if (Local.Level == 1)
                {
                    PriceItem("upgrade/expand", Lords ? "开拓·采集站交付+25%" : "开拓·每站+10物资/分", Cost["upgrade"]);
                    PriceItem("upgrade/drill", "整备·攻+8% 兵营耗时-15%", Cost["upgrade"]);
                }
                else if (Local.Level == 2)
                {
                    string upgradeTitle = Local.Branch == "expand" ? "三级主城·保留开拓" :
                        Local.Branch == "drill" ? "三级主城·保留整备" : "升至三级主城";
                    PriceItem("upgrade/" + Local.Branch, upgradeTitle, Cost["upgrade3"]);
                }
                if (State.Config.Mode == MatchMode.Trade)
                {
                    bool locked = Local.CharterReady > State.Tick;
                    string hint = locked ? TimeLeft((Local.CharterReady - State.Tick) / 10.0) + "后可转约" : "签订合约";
                    Item("charter/guild", "商会", Local.Charter == "guild" ? "已签约" : hint, locked || Local.Charter == "guild");
                    Item("charter/relay", "驿运", Local.Charter == "relay" ? "已签约" : hint, locked || Local.Charter == "relay");
                }
            }
            if (b.Kind != "base" && b.Kind != "trap")
            {
                title = SiteName(b.Kind) + $" {b.Level}级 · {Math.Ceiling(b.Hp)}/{Math.Ceiling(b.MaxHp)}";
                if (b.Level < 3 && ImprovementCost(b.Kind) is UnitCard upgrade)
                {
                    PriceItem("improve", $"升{b.Level+1}级 {Host.ImprovementBenefit(b)}", upgrade);
                }
            }
            if (Lords && b.Kind == "workshop") Item("science", "研究");
            if (Production(b))
            {
                Item("rally", b.Kind == "shipyard" ? "设水上集结点" : "设集结点");
                if (b.HasRally) Item("clearRally", "清除集结点");
            }
            if (_options.Count == 0) { Item("sites", "建造"); Item("home", "主基地"); }
            if (b.Side == PlayerSide && b.Kind != "base")
                Item("demolish", "拆除建筑", b.Queue.Count > 0 ? "请先清空生产队列" : "不返还物资和金属", b.Queue.Count > 0);
            return title;
        }
        private static readonly string[] TechKeys = { "craft", "march", "care" };
    }
}
