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

        static string Budget(PlayerState p, UnitCard c, bool pay, int discount = 0, int count = 1)
        {
            int food = c.FoodCost * count;
            // A salvage credit applies to the first foundation only.
            int metal = Math.Max(0, c.MetalCost - discount) + c.MetalCost * (count - 1);
            if (p.Level < c.RequiredLevel) return $"需要{c.RequiredLevel}级基地";
            if (p.Food < food) return $"还差{Math.Ceiling(food - p.Food)}物资";
            if (p.Metal < metal) return $"还差{Math.Ceiling(metal - p.Metal)}金属";
            if (pay) { p.Food -= food; p.Metal -= metal; }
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

        public string PreviewBuild(int side, string kind, Vec2 pos, int[] unitIds = null) =>
            CheckEconomy(side, new SimCommand { Type = CommandType.Build, Kind = kind,
                Points = new[] {pos}, UnitIds = unitIds, Append = unitIds?.Length > 0 });

        public string PreviewTrain(int side, string buildingId, string kind, int count = 1) =>
            CheckEconomy(side, new SimCommand { Type = CommandType.Train, Kind = kind,
                BuildingId = buildingId, Count = count });

        static double TrainingWork(SimBuilding b, UnitCard card, PlayerState p) =>
            card.TrainSeconds * (p.Branch == "drill" && b.Kind == "camp" ? .85 : 1);

        public double TrainingSeconds(SimBuilding b, UnitCard card) =>
            TrainingWork(b, card, State.Players[b.Side]) / TrainingRate(b);

        string EconomyError(int side, SimCommand cmd, out SimBuilding home)
        {
            home = null;
            if (cmd == null || side < 0 || side > 1 || State == null || State.Winner != -2 || State.Config.Front)
                return "当前战局无法经营";
            home = EconomyHome(side);
            return home == null ? "主基地已失守" : "";
        }

        string EconomyAction(int side, SimCommand cmd, bool apply)
        {
            string error = EconomyError(side, cmd, out var home);
            if (error != "") return error;
            var p = State.Players[side];
            string key = cmd.Kind;
            bool target = cmd.Points != null && cmd.Points.Length > 0;
            switch (cmd.Type)
            {
                case CommandType.Gather:
                    return GatherCommand(side, cmd, apply);
                case CommandType.Build:
                    return BuildCommand(p, cmd, apply, out _, out _);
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
                    if (key != "guild" && key != "relay") return "请选择商会或驿运";
                    if (p.Charter == key) return "已签订此合约";
                    if (p.CharterReady > State.Tick) return $"还需{(p.CharterReady - State.Tick + 9) / 10}秒才能转约";
                    if (apply)
                    {
                        p.GuildPending |= p.Charter == "guild" && p.GuildNext <= State.Tick;
                        p.Charter = key;
                        p.CharterReady = State.Tick + 900;
                        p.GuildNext = key == "guild" ? State.Tick + GuildIntervalTicks : 0;
                    }
                    return "";
            }

            SimBuilding b = null;
            foreach (var candidate in State.Buildings)
                if (candidate.Side == side && candidate.Id == cmd.BuildingId && candidate.Hp > 0) b = candidate;
            if (b == null) return "请选择己方建筑";
            int slot = cmd.Slot;
            if ((cmd.Type == CommandType.Cancel || cmd.Type == CommandType.Dispatch ||
                cmd.Type == CommandType.Prioritize) && cmd.OrderId != 0)
            {
                slot = b.Queue.FindIndex(item => item.Id == cmd.OrderId);
                if (slot < 0) return "订单已失效";
            }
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
                else if (b == home && p.UpgradeSeconds > 0 && (slot < 0 || b.Queue.Count == 0))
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
                    if (slot < 0 || slot >= b.Queue.Count) return "订单已失效";
                    if (apply)
                    {
                        var q = b.Queue[slot];
                        Refund(p, q.FoodPaid, q.MetalPaid, slot == 0);
                        b.Queue.RemoveAt(slot);
                    }
                }
                return "";
            }

            if (!b.Ready) return "建筑尚未完工";
            if (cmd.Type == CommandType.SetGate)
            {
                if (b.Kind != "gate") return "请选择己方城门";
                if (apply && b.GateLocked != cmd.GateLocked)
                {
                    b.GateLocked = cmd.GateLocked;
                    Emit(side, "gate", b.GateLocked ? "城门已上锁" : "城门已恢复自动通行", b.Pos);
                }
                return "";
            }
            if (cmd.Type == CommandType.Demolish)
            {
                if (b.Kind == "base") return "不能拆除主基地";
                if (b.Queue.Count != 0) return "请先清空生产队列";
                if (apply)
                {
                    // Deliberate demolition never awards a refund, wreck or kill.
                    FinishSite(b);
                    State.Buildings.Remove(b);
                    Emit(side, "demolished", Cost[b.Kind].Name(State.Config.Era) + "已拆除", b.Pos);
                }
                return "";
            }
            if (cmd.Type == CommandType.Prioritize)
            {
                if (slot < 0 || slot >= b.Queue.Count) return "订单已失效";
                if (slot < 2) return "已在最前";
                if (apply)
                {
                    var pending = b.Queue[slot];
                    b.Queue.RemoveAt(slot);
                    b.Queue.Insert(1, pending);
                }
                return "";
            }
            if (cmd.Type == CommandType.Improve)
            {
                var improvement = ImprovementCost(b.Kind);
                if (improvement == null) return "该建筑不能加固";
                if (b.Level >= 3) return "已加固至最高等级";
                error = Budget(p, improvement, apply);
                if (error != "" || !apply) return error;
                b.Level++;
                double added = Cost[b.Kind].MaxHp * .25;
                b.MaxHp += added;
                b.Hp += added;
                Emit(side, "upgraded", $"{Cost[b.Kind].KingdomName}升至{b.Level}级", b.Pos);
                return "";
            }
            if (cmd.Type == CommandType.Rally)
            {
                if (b.Kind != "camp" && b.Kind != "workshop" && b.Kind != "archery" && b.Kind != "stable" &&
                    b.Kind != "smith" && b.Kind != "dock" && b.Kind != "shipyard" && !(GatheringMode && b == home))
                    return "请选择生产建筑";
                if (target)
                {
                    Vec2 rally = cmd.Points[0];
                    var role = b.Kind == "shipyard" ? UnitRole.Boat :
                        b.Kind is "workshop" or "smith" or "dock" ? UnitRole.Cart : UnitRole.Guard;
                    if (!FordMapSim.IsValid(rally) || !Map.CanWalk(rally.X, rally.Y, role, State.Tick))
                        return role == UnitRole.Boat ? "艨艟只能在水上集结" : "此处无法集结";
                    if (role == UnitRole.Boat && (!Berth(b.Side,b.Pos,false,out var start) ||
                        !Map.SailSlot(start,rally).Equals(rally)))
                        return "请选择与船厂相通的水域";
                }
                if (apply)
                {
                    b.HasRally = target;
                    if (target) b.Rally = cmd.Points[0];
                }
                return "";
            }
            if (cmd.Type == CommandType.Dispatch)
            {
                if (b.Kind != "camp") return "仅营地可调度";
                if (slot < 0 || slot >= b.Queue.Count) return "订单已失效";
                error = DispatchHint(State, side, cmd.TargetId);
                if (error != "") return error;
                if (apply)
                {
                    var order = b.Queue[slot];
                    order.Site = cmd.TargetId;
                    if (OpenStation(side, 2 - cmd.TargetId) &&
                        State.Units.Exists(u => u.Side == side && u.Hp > 0 && u.Kind == "banner")) order.Backup = 2 - cmd.TargetId;
                    int post = 0;
                    foreach (var relay in State.Buildings)
                        if (relay.Side == side && relay.Kind == "relayPost" && relay.Ready && relay.Hp > 0)
                            post = Math.Max(post, relay.Level);
                    p.DispatchReady = State.Tick + 750 - post * 100;
                }
                return "";
            }
            if (cmd.Type != CommandType.Train) return "未知经营指令";
            var card = GetCard(State, key);
            if (!Available(State, side, card)) return "本势力无法招募此队";
            if (!CanTrain(b.Kind, card)) return "请在" + Cost[card.Building].KingdomName + "招募";
            if (b.Kind == "shipyard" && !Berth(side,b.Pos,false,out _)) return "船厂附近没有可用水路";
            if (cmd.Count < 0 || cmd.Count > BatchSize) return $"每次请选择 1 至 {BatchSize} 人";
            int quantity = cmd.Count == 0 ? 1 : cmd.Count;
            error = Budget(p, card, apply, count: quantity);
            if (!apply || error != "") return error;
            QueueTraining(b, card, p, quantity);
            return "";
        }

        void QueueTraining(SimBuilding b, UnitCard card, PlayerState p, int quantity, int reliefGroup = 0)
        {
            double seconds = TrainingWork(b, card, p);
            double wallTime = seconds / TrainingRate(b);
            // Charge the batch atomically, but preserve individual cancellation,
            // rally and railway delivery semantics for each order.
            for (int i = 0; i < quantity; i++)
                b.Queue.Add(new SimProduction {
                    Id = b.NextProductionId++, Kind = card.Kind, ReliefGroup = reliefGroup,
                    FoodPaid = card.FoodCost, MetalPaid = card.MetalCost,
                    TotalSeconds = seconds, WorkSeconds = seconds, LeftSeconds = wallTime
                });
        }

        bool OpenStation(int side, int index) => ControlsStation(State, side, index);

        // Older saves and the AI may omit a position. Prefer the original
        // settlement layout, then look in expanding rings using the same rules.
        bool FindAutomaticSite(int side, string kind, int turns, out Vec2 pos)
        {
            foreach (var pad in Plots(side, kind == "mine"))
                if (SiteError(side, kind, pad, turns) == "") { pos = pad; return true; }
            if (GatheringMode || kind != "mine")
            {
                var center = Home(side);
                for (int r = 3; r <= 12; r++)
                for (int x = r; x >= -r; x--)
                for (int y = -r; y <= r; y++)
                {
                    if (Math.Abs(x) != r && Math.Abs(y) != r) continue;
                    var trial = new Vec2(center.X + (side == 0 ? x : -x), center.Y + y);
                    if (SiteError(side, kind, trial, turns) == "") { pos = trial; return true; }
                }
            }
            pos = default;
            return false;
        }

        static bool Barrier(string kind) => kind is "wall" or "gate" or "palisade" or "stakes";
        static bool Overlap(Vec2 pos, string kind, SimBuilding other) =>
            Vec2.Distance(pos, other.Pos) < BuildRadius(kind) + BuildRadius(other.Kind) +
                (Barrier(kind) && Barrier(other.Kind) ? 0 : .5);

        string SiteError(int side, string kind, Vec2 pos, int turns = 0)
        {
            double radius = BuildRadius(kind);
            if (pos.X < radius || pos.X > FordMapSim.Width - 1 - radius ||
                pos.Y < radius || pos.Y > FordMapSim.Height - 1 - radius) return "请离地图边缘至少两格";
            if (!IsVisible(side, pos)) return "先派队伍开拓视野";

            // Non-gathering matches have two actual ore deposits, not a
            // harvesting economy. The outer deposit is on the trade road.
            bool fixedMine = kind == "mine" && !GatheringMode;
            bool secured = true;
            if (fixedMine)
            {
                var deposits = Plots(side, true);
                if (!pos.Equals(deposits[0]) && !pos.Equals(deposits[1])) return "采集站需要建在矿位上";
                secured = pos.Equals(deposits[0]);
            }

            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                if (x*x + y*y > radius * radius) continue;
                var tile = new Vec2(pos.X + x, pos.Y + y);
                if (!fixedMine && !IsVisible(side, tile)) return "请照亮整个地基";
                var land = Map.TerrainAt(tile.X, tile.Y, State.Tick);
                if (land != TerrainType.Plain && !(land == TerrainType.Road && (fixedMine || Barrier(kind) || kind == "trap")) &&
                    !(land == TerrainType.Mud && (kind == "dock" || kind == "shipyard")))
                    return "地基需在平地上，请避开道路、水面和林地";
            }
            if ((kind == "dock" || kind == "shipyard") && !Berth(side, pos, true, out _))
                return "需在四格内找到可见的下水点";

            foreach (var b in State.Buildings)
            {
                if (b.Hp <= 0 || b.Side != side && !IsVisible(side, b.Pos)) continue;
                if (Overlap(pos, kind, b)) return "与已有建筑太近，请留出通道";
                // The piers extend over neighboring wall ends. Two gatehouses need
                // at least three cells between their centers to avoid intersecting.
                if (kind == "gate" && b.Kind == "gate" && Vec2.Distance(pos, b.Pos) < 3)
                    return "两座城门中心至少相隔3格";
                if (b.Side == side && (kind == "gate" && BlocksDoor(pos, turns, b.Kind, b.Pos) ||
                    b.Kind == "gate" && BlocksDoor(b.Pos, b.QuarterTurns, kind, pos)))
                    return "请留出城门通道，或旋转城门";
            }
            foreach (var camp in State.Camps)
                if (!camp.Cleared && Vec2.Distance(pos, camp.Pos) < radius + 2 && IsVisible(side, camp.Pos))
                    return "请远离野外营地";
            foreach (var point in State.Points)
                if (Vec2.Distance(pos, point.Pos) < radius + 2) return "请留出据点占领区";

            bool resource = false;
            foreach (var node in State.Resources)
            {
                if (node.Left <= 0 || !IsVisible(side, node.Pos)) continue;
                double distance = Vec2.Distance(pos, node.Pos);
                if (distance < radius + .85) return "请留出采集空间";
                resource |= distance <= 6 && (kind == "mine" || kind == "ore" && node.Kind == "ore" ||
                    kind == "lumber" && node.Kind == "wood");
            }
            if (kind == "mine" && GatheringMode && !resource) return "采集站需靠近可见的林地或矿脉";
            if (kind == "lumber" && GatheringMode && !resource) return "伐木场需靠近可见林地";
            if (kind == "ore" && GatheringMode && !resource) return "铁矿场需靠近可见矿脉";

            foreach (var unit in State.Units)
            {
                if (unit.Hp <= 0 || Vec2.Distance(pos, unit.Pos) > 3) continue;
                if (unit.Side == side) secured = true;
                else if (IsVisible(side, unit.Pos)) return "附近还有敌方队伍";
            }
            return secured ? "" : "外矿需要己方队伍驻守";
        }
    }
}
