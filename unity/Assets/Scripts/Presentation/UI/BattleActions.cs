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
        private string FormationName => _formation switch
        {
            FormationKind.Line => "横阵", FormationKind.Column => "纵队", FormationKind.Compact => "密集", _ => "自动"
        };
        private static string TechName(string key) => key switch
        {
            "craft" => "工艺", "march" => "行军", "care" => "医护", _ => "科技"
        };
        private string SiteName(string key) => Cost.TryGetValue(key, out var c) ? c.Name(State.Config.Era) : "建筑";
        private string NameOf(string kind) => GetCard(State, kind)?.Name(State.Config.Era) ?? kind;
        private static string TimeLeft(double seconds) => Math.Max(0, Math.Ceiling(seconds)) + "秒";
        private string PriceText(UnitCard c) => $"物{c.FoodCost}  金{c.MetalCost}  {c.TrainSeconds}秒";

        private void Open(Panel panel)
        {
            EndPlan();
            _panel = panel;
            _noticeUntil = 0;
        }

        private void RemovePin()
        {
            if (_hasPlot) _hasPlot = false;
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
                case "done": if (_plan == Plan.Build) ConfirmBuild(); else FinishPins(); return;
                case "next": _page++; return;
                case "prev": _page = Math.Max(0, _page - 1); return;
                case "orders": Open(Panel.Orders); return;
                case "sites": OpenSites(); return;
                case "reselect": OpenSites(_hasPlot ? _plot : (Vec2?)null); return;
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
                case "formation": _formation = (FormationKind)(((int)_formation + 1) % 4); return;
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
            if (_building == null) return;
            if (verb == "train") { Recruit(arg); return; }
            var cmd = new SimCommand { BuildingId = _building.Id, Kind = arg };
            string label;
            switch (verb)
            {
                case "tech": cmd.Type = CommandType.Research; label = "开始研究" + TechName(arg); break;
                case "charter": cmd.Type = CommandType.Charter; label = "已签订合约"; break;
                case "upgrade": cmd.Type = CommandType.Upgrade; label = "正在升级基地"; break;
                case "north":
                case "south":
                case "cancel":
                    // A queue may advance between finger-down and the host tick.
                    string[] token = arg.Split('/');
                    if (!int.TryParse(token[0], out cmd.Slot)) return;
                    if (token.Length > 1 && !int.TryParse(token[1], out cmd.OrderId)) return;
                    cmd.Kind = null;
                    if (verb == "cancel")
                    {
                        cmd.Type = CommandType.Cancel;
                        label = "已提交取消";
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
            public readonly bool Muted;
            public Option(string key, string title, string hint, bool muted)
            {
                Key = key;
                Title = title;
                Hint = hint;
                Muted = muted;
            }
        }
        private readonly List<Option> _options = new List<Option>();
        private void Item(string key, string title, string hint = null, bool muted = false)
            => _options.Add(new Option(key, title, hint, muted));

        private void PriceItem(string key, string name, UnitCard c)
            => Item(key, name, PriceText(c), Local.Food < c.FoodCost || Local.Metal < c.MetalCost);

        private void OfferRecruits(SimBuilding building)
        {
            foreach (var pair in Catalog)
            {
                var card = GetCard(State, pair.Key);
                if (!Available(State, PlayerSide, card) || card.Building != building.Kind) continue;
                string label = card.Name(State.Config.Era) + "×" + _batch + " 耗" + card.Upkeep(State.Config.Era);
                string info = $"物{card.FoodCost * _batch} 金{card.MetalCost * _batch}";
                bool locked = Local.Level < card.RequiredLevel;
                info += locked ? $" 需{card.RequiredLevel}级" : " " + TimeLeft(Host.TrainingSeconds(building, card)) + "/人";
                Item("train/" + card.Kind, label, info,
                    locked || Local.Food < card.FoodCost * _batch || Local.Metal < card.MetalCost * _batch);
            }
        }

        // Rebuild from authoritative state, including the era/faction overrides and changing queue.
        private string ListOptions()
        {
            _options.Clear();
            if (_panel == Panel.Orders)
            {
                Item("stop", "停止");
                Item("advance", "进攻移动");
                Item("guard", "驻守");
                Item("patrol", "巡逻", "指定往返地点");
                Item("path", "行军", "最多六个途经点");
                Item("line", "画线列阵");
                Item("formation", "阵型 · " + FormationName, "点击切换");
                Item("focus", "集火");
                Item("escort", "护卫友军");
                Item("face", "调整朝向");
                Item("station", "进驻据点");
                Item("return", "回营");
                Item("follow", "镜头跟随");
                Item("troops", "全选部队");
                Item("clear", "取消选择");
                if (!State.Config.Front && (!Lords || HasWorker())) Item("sites", "建造");
                return $"军令  ·  {_selected.Count} 人";
            }
            if (_building == null) return "建筑已失守";
            var b = _building;
            if (_panel == Panel.Science)
            {
                foreach (string key in TechKeys)
                {
                    string hint = Local.Techs.Contains(key) ? "已掌握" : Local.ResearchSeconds > 0 && Local.ResearchKind == key
                        ? "剩余 " + TimeLeft(Local.ResearchSeconds) : Local.Plans > 0 ? "图纸 × 1" : PriceText(Cost["research"]);
                    Item("tech/" + key, TechName(key), hint, Local.Techs.Contains(key) || Local.ResearchSeconds > 0);
                }
                Item("facility", "返回");
                return $"研究  ·  {Local.Techs.Count}/{Local.Level}  图纸 {Local.Plans}";
            }
            string title = SiteName(b.Kind) + $"  ·  {Math.Ceiling(b.Hp)}/{Math.Ceiling(b.MaxHp)}";
            if (!b.Ready)
            {
                Item("cancel/0", "取消施工", "返还一半物资");
                return SiteName(b.Kind) + (b.Paused ? "  ·  停工" : "  ·  剩余 " + TimeLeft(b.LeftSeconds));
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
                    PriceItem("upgrade/expand", "升级 · 开拓", Cost["upgrade"]);
                    PriceItem("upgrade/drill", "升级 · 整备", Cost["upgrade"]);
                }
                else if (Local.Level == 2) PriceItem("upgrade/" + Local.Branch, "三级基地", Cost["upgrade3"]);
                if (State.Config.Mode == MatchMode.Trade)
                {
                    Item("charter/guild", "商会", Local.Charter == "guild" ? "已签约" : "签订合约");
                    Item("charter/relay", "驿站", Local.Charter == "relay" ? "已签约" : "签订合约");
                }
            }
            if (Lords && b.Kind == "workshop") Item("science", "研究");
            if (Production(b))
            {
                Item("rally", "设集结点");
                if (b.HasRally) Item("clearRally", "清除集结点");
            }
            if (_options.Count == 0) { Item("sites", "建造"); Item("home", "主基地"); }
            return title;
        }
        private static readonly string[] SiteKeys = { "camp", "mine", "workshop", "tower" };
        private static readonly string[] TechKeys = { "craft", "march", "care" };
    }
}
