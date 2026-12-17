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
            int metal = Math.Max(0, c.MetalCost - discount) * count;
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
                Points = new[] {pos}, UnitIds = unitIds });

        public string PreviewTrain(int side, string buildingId, string kind, int count = 1) =>
            CheckEconomy(side, new SimCommand { Type = CommandType.Train, Kind = kind,
                BuildingId = buildingId, Count = count });

        static double TrainingWork(SimBuilding b, UnitCard card, PlayerState p) =>
            card.TrainSeconds * (p.Branch == "drill" && b.Kind == "camp" ? .85 : 1);

        public double TrainingSeconds(SimBuilding b, UnitCard card) =>
            TrainingWork(b, card, State.Players[b.Side]) / TrainingRate(b);

        string EconomyAction(int side, SimCommand cmd, bool apply)
        {
            if (cmd == null || side < 0 || side > 1 || State == null || State.Winner != -2 || State.Config.Front)
                return "当前战局无法经营";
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
            int slot = cmd.Slot;
            if ((cmd.Type == CommandType.Cancel || cmd.Type == CommandType.Dispatch) && cmd.OrderId != 0)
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
                if (slot < 0 || slot >= b.Queue.Count) return "订单已失效";
                if (State.Tick < 3600) return "铁路尚未开通";
                if (!OpenStation(side, cmd.TargetId)) return "需要已控制的通车站";
                if (State.Tick < p.DispatchReady) return "调度尚未冷却";
                foreach (var building in State.Buildings)
                    if (building.Side == side && building.Hp > 0 && building.Queue.Exists(q => q.Site >= 0)) return "已有调度单";
                if (apply)
                {
                    var order = b.Queue[slot];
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
            if (cmd.Count < 0 || cmd.Count > BatchSize) return $"每次请选择 1 至 {BatchSize} 人";
            int quantity = cmd.Count == 0 ? 1 : cmd.Count;
            error = Budget(p, card, apply, count: quantity);
            if (!apply || error != "") return error;
            double seconds = TrainingWork(b, card, p);
            double wallTime = seconds / TrainingRate(b);
            // Charge the batch atomically, but preserve individual cancellation,
            // rally and railway delivery semantics for each order.
            for (int i = 0; i < quantity; i++)
                b.Queue.Add(new SimProduction {
                    Id = b.NextProductionId++, Kind = key, FoodPaid = card.FoodCost, MetalPaid = card.MetalCost,
                    TotalSeconds = seconds, WorkSeconds = seconds, LeftSeconds = wallTime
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
            var card = Cost[kind];
            int credit = p.CreditKind == kind && State.Tick < p.CreditUntil ? p.CreditMetal : 0;
            string error = Budget(p, card, false, credit);
            if (error != "") return error;

            Vec2 pos;
            if (cmd.Points != null && cmd.Points.Length > 0)
            {
                if (cmd.Points.Length != 1 || !FordMapSim.IsValid(cmd.Points[0])) return "选址超出地图";
                // Never silently substitute a nearby preset pad for a manual order.
                pos = SnapSite(cmd.Points[0]);
                error = SiteError(p.Side, kind, pos);
                if (error != "") return error;
            }
            else if (!FindAutomaticSite(p.Side, kind, out pos))
                return "暂无合适空地，试试开拓视野或手动选址";

            SimUnit worker = null;
            if (GatheringMode || cmd.UnitIds?.Length > 0)
            {
                worker = BuilderFor(p.Side, pos, cmd.UnitIds, null);
                if (worker == null) return "请选择能抵达此处且未在施工的农民";
            }
            if (!apply) return "";
            Budget(p, card, true, credit);
            if (credit > 0) { p.CreditKind = ""; p.CreditMetal = 0; }
            var site = new SimBuilding {
                Id = "b" + State.NextBuildingId++, Pos = pos, Side = p.Side, Kind = kind,
                Hp = card.MaxHp, MaxHp = card.MaxHp, LeftSeconds = card.TrainSeconds,
                PaidMetal = Math.Max(0, card.MetalCost - credit)
            };
            State.Buildings.Add(site);
            if (worker != null) AssignWorker(worker, site);
            return "";
        }

        // Older saves and the AI may omit a position. Prefer the original
        // settlement layout, then look in expanding rings using the same rules.
        bool FindAutomaticSite(int side, string kind, out Vec2 pos)
        {
            foreach (var pad in Plots(side, kind == "mine"))
                if (SiteError(side, kind, pad) == "") { pos = pad; return true; }
            if (GatheringMode || kind != "mine")
            {
                var center = Home(side);
                for (int r = 3; r <= 12; r++)
                for (int x = r; x >= -r; x--)
                for (int y = -r; y <= r; y++)
                {
                    if (Math.Abs(x) != r && Math.Abs(y) != r) continue;
                    var trial = new Vec2(center.X + (side == 0 ? x : -x), center.Y + y);
                    if (SiteError(side, kind, trial) == "") { pos = trial; return true; }
                }
            }
            pos = default;
            return false;
        }

        static bool Overlap(Vec2 pos, string kind, SimBuilding other) =>
            Vec2.Distance(pos, other.Pos) < BuildRadius(kind) + BuildRadius(other.Kind) + .5;

        string SiteError(int side, string kind, Vec2 pos)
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
                if (land != TerrainType.Plain && !(fixedMine && land == TerrainType.Road))
                    return "地基需在平地上，请避开道路、水面和林地";
            }

            foreach (var b in State.Buildings)
                if (b.Hp > 0 && (b.Side == side || IsVisible(side, b.Pos)) && Overlap(pos, kind, b))
                    return "与已有建筑太近，请留出通道";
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
                resource |= distance <= 6;
            }
            if (kind == "mine" && GatheringMode && !resource) return "采集站需靠近可见的林地或矿脉";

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
