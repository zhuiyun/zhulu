using System;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        bool ControlsTown(int side, int index) => State.Config.Mode == MatchMode.Trade &&
            index < State.Points.Count && State.Points[index].Active == side && !State.Points[index].Contested;

        double TrainingRate(SimBuilding b) => b.Kind != "base" && ControlsTown(b.Side, 1) ? 1.25 : 1.0;

        void StepEconomy()
        {
            if (GatheringMode) ResolveCamps();
            foreach (var p in State.Players)
            {
                var home = EconomyHome(p.Side);
                if (home == null) continue;
                CollectIncome(p, home);
                for (int index = 0; index < State.Buildings.Count; index++)
                {
                    var b = State.Buildings[index];
                    if (b.Side != p.Side || b.Hp <= 0 || b.Ready) continue;
                    // A hidden enemy site is not queried when previewing a build.
                    // Refund the later order if that site is subsequently revealed.
                    if (RevealedConflict(b, index))
                    {
                        Refund(p, Cost[b.Kind].FoodCost, b.PaidMetal, false);
                        FinishSite(b);
                        State.Buildings.RemoveAt(index--);
                        Emit(p.Side, "blocked", "发现相邻建筑，已取消施工并全额退还", b.Pos);
                        continue;
                    }
                    Construct(b);
                }
                if (GatheringMode)
                    foreach (var u in State.Units)
                        if (u.Side == p.Side && u.Hp > 0 && u.Work == "gather") Harvest(p, u);

                foreach (var b in State.Buildings)
                {
                    if (b.Side != p.Side || b.Hp <= 0 || !b.Ready) continue;
                    if (b.Hp < b.MaxHp) RepairSite(p, b);
                    if (b.Queue.Count > 0) Produce(b);
                }
                foreach (var u in State.Units)
                {
                    if (u.Side != p.Side || u.Hp <= 0) continue;
                    if (u.Kind == "porter" || u.Kind == "merchant") Deliver(p, u, home.Pos);
                    if (State.Config.Era == Era.Industry && Laborer(u)) RepairMachine(p, u);
                }
            }
        }

        bool RevealedConflict(SimBuilding site, int index)
        {
            for (int i = 0; i < index; i++)
            {
                var b = State.Buildings[i];
                if (b.Side != site.Side && b.Hp > 0 && Overlap(site.Pos, site.Kind, b) && IsVisible(site.Side, b.Pos))
                    return true;
            }
            return false;
        }

        void OnEconomyBuildingLost(SimBuilding b)
        {
            var p = State.Players[b.Side];
            for (int i = 0; i < b.Queue.Count; i++)
            {
                var q = b.Queue[i];
                Refund(p, q.FoodPaid, q.MetalPaid, i == 0);
            }
            b.Queue.Clear();
            if (!b.Ready) FinishSite(b);
            else if (State.Config.Era == Era.Industry && b.Kind != "base")
            {
                p.Wrecks.RemoveAll(w => w.Pos.Equals(b.Pos));
                p.Wrecks.Add(new SimWreck { Kind = b.Kind, Pos = b.Pos });
            }
        }

        void CollectIncome(PlayerState p, SimBuilding home)
        {
            // Keep separate integer remainders for income and deployed-unit upkeep.
            // One minute is 600 ticks. Paid queues are not deployed units.
            int side = p.Side;
            if (GatheringMode) { p.FoodCarry += 12; p.MetalCarry += 2; }
            else
            {
                p.FoodCarry += 60 + (ControlsTown(side, 0) ? 40 : 0);
                p.MetalCarry += 20 + (ControlsTown(side, 2) ? 12 : 0);
                foreach (var b in State.Buildings)
                {
                    if (b.Side != side || !b.Ready || b.Hp <= 0 || b.Kind != "mine") continue;
                    p.FoodCarry += p.Branch == "expand" ? 50 : 40;
                    p.MetalCarry += 10;
                }
            }
            p.Food += p.FoodCarry / 600;
            p.Metal += p.MetalCarry / 600;
            p.FoodCarry %= 600;
            p.MetalCarry %= 600;
            p.SupplyCarry += TotalUpkeepPerMinute(State, side);
            if (p.SupplyCarry >= 600)
            {
                int reserve = GatheringMode ? CostOfRecovery(side) : 0;
                p.Food -= Math.Min(Math.Max(0, p.Food - reserve), p.SupplyCarry / 600);
                p.SupplyCarry %= 600;
            }
            if (p.GuildPending || (p.Charter == "guild" && p.GuildNext > 0 && State.Tick >= p.GuildNext))
            {
                p.Food += 20;
                p.Metal += 5;
                p.GuildPending = false;
                if (p.Charter == "guild") p.GuildNext = State.Tick + 300;
                Emit(side, "guild", "商会分红 · 物资 +20 金属 +5", home.Pos);
            }
            if (p.CreditMetal != 0 && State.Tick >= p.CreditUntil) { p.CreditKind = ""; p.CreditMetal = 0; }
            if (p.UpgradeSeconds > 0 && (p.UpgradeSeconds -= StepSeconds) < 1e-7)
            {
                p.UpgradeSeconds = 0;
                p.Level++;
                p.Branch = p.UpgradeBranch;
                p.UpgradeBranch = "";
                Emit(side, "upgraded", $"主基地升至{p.Level}级", home.Pos);
            }
            if (p.ResearchSeconds > 0 && (p.ResearchSeconds -= StepSeconds) < 1e-7)
            {
                p.ResearchSeconds = 0;
                p.Techs.Add(p.ResearchKind);
                string title = p.ResearchKind == "craft" ? "军械" : p.ResearchKind == "march" ? "驿道" : "医馆";
                p.ResearchKind = "";
                Emit(side, "upgraded", title + "研究完成", home.Pos);
            }
        }

        int CostOfRecovery(int side)
        {
            foreach (var u in State.Units)
                if (u.Side == side && u.Hp > 0 && Laborer(u)) return 0;
            return GetCard(State, "builder").FoodCost;
        }

        bool CanHelp(SimUnit u) => u.Hp > 0 && Laborer(u) && !u.Engaged && u.Route.Count == 0 &&
            u.Waypoints.Count == 0 && string.IsNullOrEmpty(u.Work) && u.HelpingTick != State.Tick;

        SimUnit FindHelper(SimBuilding b)
        {
            foreach (var u in State.Units)
                if (u.Side == b.Side && CanHelp(u) && Vec2.Distance(u.Pos, b.Pos) <= 3)
                {
                    u.HelpingTick = State.Tick;
                    return u;
                }
            return null;
        }

        void Construct(SimBuilding b)
        {
            if ((GatheringMode || b.WorkerId != 0) && !SiteWorking(b)) return;
            var helper = GatheringMode ? null : b.WorkerId == 0 ? FindHelper(b) : State.Units.Find(u => u.Id == b.WorkerId);
            double rate = helper == null ? 1 : helper.Kind == "mason" && State.Config.Era == Era.Kingdom ? 1.4 : 1.25;
            var c = Cost[b.Kind];
            b.LeftSeconds -= StepSeconds * rate;
            b.Progress = 1 - b.LeftSeconds / c.TrainSeconds;
            if (b.LeftSeconds > 1e-7) return;
            b.Ready = true;
            b.LeftSeconds = 0;
            b.Progress = 1;
            FinishSite(b);
            Emit(b.Side, "built", c.KingdomName + "建成", b.Pos);
        }

        void RepairSite(PlayerState p, SimBuilding b)
        {
            var helper = FindHelper(b);
            if (helper == null) { b.RepairTicks = 0; return; }
            if (p.Food < 1 || ++b.RepairTicks < 10) return;
            b.RepairTicks = 0;
            p.Food--;
            b.Hp = Math.Min(b.MaxHp, b.Hp + (helper.Kind == "mason" && State.Config.Era == Era.Industry ? 4 : 5));
        }

        void RepairMachine(PlayerState p, SimUnit worker)
        {
            if (CanHelp(worker))
            {
                foreach (var u in State.Units)
                {
                    if (u.Side != p.Side || u.Hp <= 0 || u.Hp >= u.MaxHp || u.Role != UnitRole.Cart ||
                        u.Engaged || u.TechnicianTick == State.Tick || Vec2.Distance(u.Pos, worker.Pos) > 3) continue;
                    u.TechnicianTick = worker.HelpingTick = State.Tick;
                    if (++worker.MachineTicks >= 10 && p.Food >= 1)
                    {
                        p.Food--;
                        worker.MachineTicks = 0;
                        u.Hp = Math.Min(u.MaxHp, u.Hp + (worker.Kind == "mason" ? 6.25 : 5));
                    }
                    return;
                }
            }
            worker.MachineTicks = 0;
        }

        void Deliver(PlayerState p, SimUnit u, Vec2 home)
        {
            bool merchant = u.Kind == "merchant";
            if (State.Config.Era == Era.Industry)
            {
                if (merchant && p.CreditMetal > 0) return;
                for (int i = 0; i < p.Wrecks.Count; i++)
                {
                    var w = p.Wrecks[i];
                    if (Vec2.Distance(u.Pos, w.Pos) > 3) continue;
                    p.Wrecks.RemoveAt(i);
                    int metal = Cost[w.Kind].MetalCost / 2;
                    if (merchant) { p.CreditKind = w.Kind; p.CreditMetal = metal; p.CreditUntil = State.Tick + 600; }
                    else p.Metal += metal;
                    Emit(p.Side, "cargo", merchant ? $"重建{Cost[w.Kind].KingdomName}可抵{metal}金属" : $"回收金属 +{metal}", u.Pos);
                    return;
                }
                return;
            }
            bool atHome = Vec2.Distance(home, u.Pos) <= 3;
            bool atTown = false;
            if (merchant)
                foreach (var point in State.Points)
                    if (point.Active == p.Side && Vec2.Distance(point.Pos, u.Pos) <= 3) atTown = true;
            if (atHome || atTown)
            {
                if (u.Cargo == 0) return;
                int amount = atHome ? u.Cargo : u.Cargo * 7 / 10;
                p.Food += amount;
                u.Cargo = 0;
                Emit(p.Side, "cargo", $"货包送达 · 物资 +{amount}", u.Pos);
            }
            else if (u.Cargo == 0)
            {
                foreach (var b in State.Buildings)
                {
                    if (b.Side != p.Side || b.Hp <= 0 || !b.Ready || b.Kind != "mine" ||
                        b.CargoReady > State.Tick || Vec2.Distance(b.Pos, u.Pos) > 2.5) continue;
                    b.CargoReady = State.Tick + 150;
                    u.Cargo = 20;
                    break;
                }
            }
        }

        bool ProductionExit(Vec2 origin, int side, UnitRole role, out Vec2 pos, double start = 2.5)
        {
            // Spread consecutive recruits around the building rather than
            // indefinitely blocking the sixth one when no rally is selected.
            // Check the whole approach so a recruit cannot appear beyond a river.
            for (double r = start; r <= 7.5; r += 1.25)
            {
                int slots = (int)(Math.PI * 2 * r / 1.25);
                for (int i = 0; i < slots; i++)
                {
                    int step = (i + 1) / 2 * (i % 2 == 0 ? 1 : -1);
                    double angle = Math.PI * 2 * step / slots;
                    var point = new Vec2(origin.X + (side == 0 ? 1 : -1) * r * Math.Cos(angle),
                        origin.Y + r * Math.Sin(angle));
                    if (!Map.WalkSegment(origin, point, role, State.Tick)) continue;
                    bool free = true;
                    foreach (var u in State.Units)
                        if (u.Hp > 0 && Vec2.Distance(point, u.Pos) <= 1.1) { free = false; break; }
                    if (!free) continue;
                    foreach (var b in State.Buildings)
                        if (b.Hp > 0 && Vec2.Distance(point, b.Pos) <= BuildRadius(b.Kind) + .4) { free = false; break; }
                    if (free) { pos = point; return true; }
                }
            }
            pos = default;
            return false;
        }

        void Produce(SimBuilding b)
        {
            var q = b.Queue[0];
            double rate = TrainingRate(b);
            q.WorkSeconds = Math.Max(0, q.WorkSeconds - StepSeconds * rate);
            q.LeftSeconds = q.WorkSeconds / rate;
            if (q.WorkSeconds > 1e-7) return;
            var c = GetCard(State, q.Kind);
            var role = c.Role(State.Config.Era);
            Vec2 exit = default;
            int site = -1;
            if (OpenStation(b.Side, q.Site) && ProductionExit(State.Points[q.Site].Pos, b.Side, role, out exit))
                site = q.Site;
            else if (OpenStation(b.Side, q.Backup) && ProductionExit(State.Points[q.Backup].Pos, b.Side, role, out exit))
                site = q.Backup;
            if (site < 0 && !ProductionExit(b.Pos, b.Side, role, out exit, Math.Max(2.5, BuildRadius(b.Kind) + .7)))
            {
                if (!q.Blocked) Emit(b.Side, "blocked", "出口受阻，等待空位", b.Pos);
                q.Blocked = true;
                return;
            }
            b.Queue.RemoveAt(0);
            var u = SpawnUnit(b.Side, q.Kind, exit);
            if (b.HasRally) OrderMove(b.Side, new [] {u.Id}, b.Rally);
            string note = site >= 0 ? " · " + State.Points[site].Name + "交付" : q.Site >= 0 ? " · 改回原营地" : "";
            Emit(b.Side, "trained", c.Name(State.Config.Era) + "就绪" + note, exit);
        }
    }
}
