using System;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        bool GatheringMode => State.Config.Mode == MatchMode.Lords;
        static bool Laborer(SimUnit u) => u.Kind == "builder" || u.Kind == "mason";

        SimBuilding EconomyHome(int side)
        {
            foreach (var b in State.Buildings)
                if (b.Side == side && b.Hp > 0 && b.Kind == "base") return b;
            return null;
        }

        static string Budget(PlayerState p, UnitCard c, bool pay, int discount = 0)
        {
            int metal = Math.Max(0, c.MetalCost - discount);
            if (p.Level < c.RequiredLevel) return $"需要{c.RequiredLevel}级基地";
            if (p.Food < c.FoodCost) return $"还差{Math.Ceiling(c.FoodCost - p.Food)}物资";
            if (p.Metal < metal) return $"还差{Math.Ceiling(metal - p.Metal)}金属";
            if (pay) { p.Food -= c.FoodCost; p.Metal -= metal; }
            return "";
        }

        static void Refund(PlayerState p, int food, int metal, bool active)
        {
            p.Food += active ? food / 2 : food;
            p.Metal += active ? metal / 2 : metal;
        }

        // Validation has no effects. Repeat at execution because another order may
        // have spent the same resources, changed occupancy or killed the worker.
        string CheckEconomy(int side, SimCommand cmd) => EconomyAction(side, cmd, false);
        string ExecuteEconomy(int side, SimCommand cmd) => EconomyAction(side, cmd, true);

        string EconomyAction(int side, SimCommand cmd, bool apply)
        {
            if (cmd == null || side < 0 || side > 1 || State.Config.Front) return "当前战局无法经营";
            var home = EconomyHome(side);
            if (home == null) return "主基地已失守";
            var p = State.Players[side];
            string key = cmd.Kind;
            bool target = cmd.Points != null && cmd.Points.Length > 0;
            string error;
            switch (cmd.Type)
            {
                case CommandType.Gather:
                    return GatherCommand(side, cmd, apply);
                case CommandType.Build:
                    return BuildCommand(p, cmd, apply);
                case CommandType.Research:
                    if (!GatheringMode) return "开疆立国可研究科技";
                    if (key != "craft" && key != "march" && key != "care") return "请选择科技";
                    if (p.Techs.Contains(key)) return "已完成研究";
                    if (p.ResearchSeconds > 0) return "正在研究";
                    if (p.Techs.Count >= p.Level) return "升级基地可继续研究";
                    var tech = Cost["research"];
                    if (p.Plans <= 0)
                    {
                        error = Budget(p, tech, apply);
                        if (error != "") return error;
                    }
                    else if (apply) p.Plans--;
                    if (apply) { p.ResearchKind = key; p.ResearchSeconds = tech.TrainSeconds; }
                    return "";
                case CommandType.Upgrade:
                    if (p.UpgradeSeconds > 0) return "基地正在升级";
                    if (p.Level >= 3) return "已经达到最高等级";
                    if (p.Level == 1 && key != "expand" && key != "drill") return "请选择开拓或整备";
                    var upgrade = Cost[p.Level == 1 ? "upgrade" : "upgrade3"];
                    error = Budget(p, upgrade, apply);
                    if (error != "" || !apply) return error;
                    p.UpgradeBranch = p.Level == 1 ? key : p.Branch;
                    p.UpgradeSeconds = upgrade.TrainSeconds;
                    return "";
                case CommandType.Charter:
                    if (State.Config.Mode != MatchMode.Trade) return "仅商路模式可以签约";
                    if (!string.IsNullOrEmpty(cmd.BuildingId) && cmd.BuildingId != home.Id) return "请选择己方基地";
                    if (key != "guild" && key != "relay") return "请选择商会或驿站";
                    if (p.Charter == key) return "已签订此合约";
                    if (p.CharterReady > State.Tick) return $"还需{(p.CharterReady - State.Tick + 9) / 10}秒才能转约";
                    if (apply)
                    {
                        p.GuildPending |= p.Charter == "guild" && p.GuildNext <= State.Tick;
                        p.Charter = key;
                        p.CharterReady = State.Tick + 900;
                        p.GuildNext = key == "guild" ? State.Tick + 300 : 0;
                    }
                    return "";
            }

            SimBuilding b = null;
            foreach (var candidate in State.Buildings)
                if (candidate.Side == side && candidate.Id == cmd.BuildingId && candidate.Hp > 0) b = candidate;
            if (b == null) return "请选择己方建筑";
            if (cmd.Type == CommandType.Cancel)
            {
                if (!b.Ready)
                {
                    if (apply)
                    {
                        Refund(p, Cost[b.Kind].FoodCost, b.PaidMetal, true);
                        FinishSite(b);
                        State.Buildings.Remove(b);
                    }
                }
                else if (b == home && p.UpgradeSeconds > 0 && (cmd.Slot < 0 || b.Queue.Count == 0))
                {
                    if (apply)
                    {
                        var c = Cost[p.Level == 1 ? "upgrade" : "upgrade3"];
                        Refund(p, c.FoodCost, c.MetalCost, true);
                        p.UpgradeSeconds = 0;
                        p.UpgradeBranch = "";
                    }
                }
                else
                {
                    if (cmd.Slot < 0 || cmd.Slot >= b.Queue.Count) return "订单已失效";
                    if (apply)
                    {
                        var q = b.Queue[cmd.Slot];
                        Refund(p, q.FoodPaid, q.MetalPaid, cmd.Slot == 0);
                        b.Queue.RemoveAt(cmd.Slot);
                    }
                }
                return "";
            }

            if (!b.Ready) return "建筑尚未完工";
            if (cmd.Type == CommandType.Rally)
            {
                if (b.Kind != "camp" && b.Kind != "workshop" && !(GatheringMode && b == home)) return "请选择生产建筑";
                if (target && (!FordMapSim.IsValid(cmd.Points[0]) ||
                    !Map.CanWalk(cmd.Points[0].X, cmd.Points[0].Y, b.Kind == "workshop" ? UnitRole.Cart : UnitRole.Guard, State.Tick)))
                    return "此处无法集结";
                if (apply)
                {
                    b.HasRally = target;
                    if (target) b.Rally = cmd.Points[0];
                }
                return "";
            }
            if (cmd.Type == CommandType.Dispatch)
            {
                if (State.Config.Era != Era.Industry || b.Kind != "camp") return "仅工业时代营地可调度";
                if (p.Level < 2) return "需要二级基地";
                if (cmd.Slot < 0 || cmd.Slot >= b.Queue.Count) return "订单已失效";
                if (State.Tick < 3600) return "铁路尚未开通";
                if (!OpenStation(side, cmd.TargetId)) return "需要已控制的通车站";
                if (State.Tick < p.DispatchReady) return "调度尚未冷却";
                foreach (var building in State.Buildings)
                    if (building.Side == side && building.Hp > 0 && building.Queue.Exists(q => q.Site >= 0)) return "已有调度单";
                if (apply)
                {
                    var order = b.Queue[cmd.Slot];
                    order.Site = cmd.TargetId;
                    if (OpenStation(side, 2 - cmd.TargetId) &&
                        State.Units.Exists(u => u.Side == side && u.Hp > 0 && u.Kind == "banner")) order.Backup = 2 - cmd.TargetId;
                    p.DispatchReady = State.Tick + 750;
                }
                return "";
            }
            if (cmd.Type != CommandType.Train) return "未知经营指令";
            var card = GetCard(State, key);
            if (!Available(State, side, card)) return "本势力无法招募此队";
            if (card.Building != b.Kind) return "请在" + Cost[card.Building].KingdomName + "招募";
            if (b.Queue.Count >= 3) return "此处已有三项训练在排队";
            error = Budget(p, card, apply);
            if (!apply || error != "") return error;
            double seconds = card.TrainSeconds * (p.Branch == "drill" && b.Kind == "camp" ? .85 : 1);
            b.Queue.Add(new SimProduction {
                Kind = key, FoodPaid = card.FoodCost, MetalPaid = card.MetalCost,
                TotalSeconds = seconds, WorkSeconds = seconds, LeftSeconds = seconds / TrainingRate(b)
            });
            return "";
        }

        bool OpenStation(int side, int index)
        {
            if ((index != 0 && index != 2) || State.Points.Count <= index) return false;
            var point = State.Points[index];
            return point.Owner == side && point.Active == side && !point.Contested;
        }

        string BuildCommand(PlayerState p, SimCommand cmd, bool apply)
        {
            string kind = cmd.Kind;
            if (kind != "mine" && kind != "camp" && kind != "tower" && kind != "workshop") return "请选择可建造的建筑";
            var c = Cost[kind];
            int count = 0, same = 0;
            foreach (var b in State.Buildings)
                if (b.Side == p.Side && b.Hp > 0) { count++; if (b.Kind == kind) same++; }
            if (GatheringMode && count >= 9) return "本方已有九座建筑";
            if ((kind == "tower" || kind == "mine") && same >= 2) return "最多两座" + c.KingdomName;
            int credit = p.CreditKind == kind && State.Tick < p.CreditUntil ? p.CreditMetal : 0;
            string error = Budget(p, c, false, credit);
            if (error != "") return error;
            bool placed = cmd.Points != null && cmd.Points.Length > 0;
            var pos = placed ? cmd.Points[0] : default;
            if (placed && !FordMapSim.IsValid(pos)) return "选址超出地图";
            SimUnit worker = null;
            if (GatheringMode && placed)
            {
                pos = new Vec2(Math.Floor(pos.X + .5), Math.Floor(pos.Y + .5));
                error = FreeSiteError(p.Side, kind, pos);
                if (error != "") return error;
            }
            else
            {
                var slots = Plots(p.Side, kind == "mine");
                double best = placed ? 4.01 : double.MaxValue;
                int chosen = -1;
                for (int i = 0; i < slots.Length; i++)
                {
                    var point = slots[i];
                    double distance = placed ? Vec2.Distance(point, pos) : i;
                    if (distance >= best) continue;
                    bool busy = false;
                    foreach (var b in State.Buildings)
                        if (b.Hp > 0 && Vec2.Distance(b.Pos, point) < 4 && (b.Side == p.Side || IsVisible(p.Side, b.Pos))) busy = true;
                    if (busy) continue;
                    if (kind == "mine")
                    {
                        bool secured = i == 0;
                        foreach (var u in State.Units)
                        {
                            if (u.Hp <= 0 || Vec2.Distance(u.Pos, point) > 3) continue;
                            if (u.Side == p.Side) secured = true;
                            else if (IsVisible(p.Side, u.Pos)) busy = true;
                        }
                        if (!secured || busy) continue;
                    }
                    chosen = i;
                    best = distance;
                }
                if (chosen < 0) return kind == "mine" ? "请选择空矿位，外矿需要己方队伍驻守" : "请选择己方空地格";
                pos = slots[chosen];
            }
            if (GatheringMode)
            {
                worker = BuilderFor(p.Side, pos, cmd.UnitIds, null);
                if (worker == null) return "没有可到达此处的平民";
            }
            if (!apply) return "";
            Budget(p, c, true, credit);
            if (credit > 0) { p.CreditKind = ""; p.CreditMetal = 0; }
            var site = new SimBuilding {
                Id = "b" + State.NextBuildingId++, Pos = pos, Side = p.Side, Kind = kind,
                Hp = c.MaxHp, MaxHp = c.MaxHp, LeftSeconds = c.TrainSeconds, PaidMetal = c.MetalCost - credit
            };
            State.Buildings.Add(site);
            if (worker != null) AssignWorker(worker, site);
            return "";
        }

        string FreeSiteError(int side, string kind, Vec2 pos)
        {
            if (pos.X < 2 || pos.X > 82 || pos.Y < 2 || pos.Y > 48) return "请离地图边缘至少两格";
            if (!IsVisible(side, pos)) return "先派队伍开拓视野";
            if (Map.TerrainAt(pos.X, pos.Y, State.Tick) != TerrainType.Plain) return "请选择干燥平地，避开道路和桥面";
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    if (!Map.CanWalk(pos.X + x, pos.Y + y, UnitRole.Cart, State.Tick)) return "请远离水边或断崖";
            foreach (var b in State.Buildings)
                if (b.Hp > 0 && Vec2.Distance(pos, b.Pos) < 4 && (b.Side == side || IsVisible(side, b.Pos))) return "距其他建筑至少4格";
            foreach (var camp in State.Camps)
                if (Vec2.Distance(pos, camp.Pos) < 4) return "距野外营地至少4格";
            bool resource = false;
            foreach (var node in State.Resources)
            {
                if (node.Left <= 0) continue;
                double distance = Vec2.Distance(pos, node.Pos);
                if (distance < 2.5) return "距资源点至少2.5格";
                resource |= distance <= 6;
            }
            if (kind == "mine" && !resource) return "采集站需靠近林地或矿脉";
            foreach (var u in State.Units)
                if (u.Side != side && u.Hp > 0 && Vec2.Distance(pos, u.Pos) <= 3 && IsVisible(side, u.Pos))
                    return "附近还有敌方队伍";
            return "";
        }
    }
}
