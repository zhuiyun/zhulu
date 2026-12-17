using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        void InitEconomy()
        {
            if (State.Config.Front || !GatheringMode) return;
            for (int side = 0; side < 2; side++)
            {
                var home = Home(0);
                int inward = home.Y < 25 ? 1 : -1;
                void Node(string kind, double dx, double dy, int amount)
                {
                    var pos = new Vec2(home.X + dx, home.Y + dy * inward);
                    while (Map.TerrainAt(pos.X, pos.Y, 0) == TerrainType.Road) pos.Y += inward;
                    State.Resources.Add(new SimResource {
                        Kind = kind, Pos = Mirror(side, Map.SnapToLand(pos, UnitRole.Builder, 0)),
                        Left = amount, Id = State.Resources.Count + 1
                    });
                }
                int first = State.Resources.Count;
                Node("wood", -4, -3, 1280);
                Node("ore", -4, 3, 640);
                // Move the outlying deposits in mirrored pairs; never move the
                // starting wood or ore out of the original town's sight.
                int drift = (int)(SquadRoll(State.Config.Seed, 246) % 3) - 1;
                // Keep two columns between paired sites even if both snap to
                // the same row beside a road. Stop short of the outposts at x=17.
                Node("wood", 4 + drift, 10, 1800);
                Node("ore", 2 + drift, 12, 720);
                Node("wood", 5 + drift, 16, 2600);
                Node("ore", 3 + drift, 20, 1000);
                int worker = 0;
                foreach (var u in State.Units)
                    if (u.Side == side && Laborer(u)) StartHarvest(u, State.Resources[first + (worker++ < 3 ? 0 : 1)]);
            }
            int north = 11 + (int)(SquadRoll(State.Config.Seed, 247) % 5);
            int south = 35 + (int)(SquadRoll(State.Config.Seed, 248) % 5);
            MakeCamp(17,north,1,"西岭寨");
            MakeCamp(67,north,1,"东岭寨");
            MakeCamp(17,south,1,"落石寨");
            MakeCamp(67,south,1,"白沙寨");
            MakeCamp(42,(int)Map.Objective(0).Y,2,"雪门古驿");
            MakeCamp(42,(int)Map.Objective(1).Y,3,"千川旧府");
            MakeCamp(42,(int)Map.Objective(2).Y,2,"南岸书楼");
            // Vary raiding opportunities independently of the three scored objectives.
            // Keep the original seven IDs stable for saved orders and camp targeting.
            uint extra = SquadRoll(State.Config.Seed, 249 + (int)State.Config.Map) & 3;
            if ((extra & 1) != 0)
            {
                MakeCamp(17, 3, 1, "北邙粮台");
                MakeCamp(67, 3, 1, "北邙东仓");
            }
            if ((extra & 2) != 0)
            {
                MakeCamp(17, 47, 1, "荆南草市");
                MakeCamp(67, 47, 1, "荆南驿亭");
            }
        }

        void MakeCamp(int x, int y, int tier, string name)
        {
            var camp = new SimCamp { Id = State.Camps.Count + 1, Tier = tier, Name = name,
                Pos = Map.SnapToLand(new Vec2(x,y), UnitRole.Guard, State.Tick) };
            State.Camps.Add(camp);
            int offset = tier == 3 ? 1 : 0;
            for (int dy = -offset; dy <= offset; dy += 2)
            {
                var post = new Vec2(camp.Pos.X, camp.Pos.Y + dy);
                var u = SpawnUnit(2, tier == 3 ? "pike" : "guard", Map.SnapToLand(post, UnitRole.Guard, State.Tick));
                u.Post = u.Pos;
                u.CampId = camp.Id;
                u.Name = tier == 3 ? "旧府守卫" : "山寨守卫";
                u.MaxHp = u.Hp = tier == 1 ? 95 : tier == 2 ? 160 : 180;
            }
        }

        void ResolveCamps()
        {
            foreach (var c in State.Camps)
            {
                if (c.Cleared) continue;
                bool defended = false;
                int side = -1;
                foreach (var u in State.Units)
                {
                    if (u.CampId != c.Id) continue;
                    if (u.Hp > 0) { defended = true; break; }
                    side = u.LastHitSide;
                }
                if (defended) continue;
                c.Cleared = true;
                if (side != 0 && side != 1) continue;
                c.Winner = side;
                var p = State.Players[side];
                int food = c.Tier == 1 ? 65 : 90, metal = c.Tier == 1 ? 15 : 30;
                p.Cleared++;
                p.Food += food;
                p.Metal += metal;
                p.Plans += c.Tier - 1;
                string plans = c.Tier > 1 ? $" 图纸 +{c.Tier - 1}" : "";
                Emit(side, "cargo", $"{c.Name} · 物资 +{food} 金属 +{metal}{plans}", c.Pos);
            }
        }

        bool CanReachSite(SimUnit u, Vec2 pos) => Vec2.Distance(pos,u.Pos) <= 2 ||
            Map.WalkSegment(u.Pos,pos,u.Role,State.Tick) ||
            Map.PlanRoute(new List<Vec2>(), u.Pos, pos, u.Role, State.Tick);

        SimUnit BuilderFor(int side, Vec2 pos, int[] ids, SimBuilding site, bool append = false)
        {
            SimUnit best = null;
            double nearest = double.MaxValue;
            foreach (var u in State.Units)
            {
                if (u.Side != side || !Laborer(u) || u.Hp <= 0 || WorkInterrupted(u) || (!append && u.Work == "build")) continue;
                if (ids != null && ids.Length != 0 && Array.IndexOf(ids, u.Id) < 0) continue;
                double distance = Vec2.Distance(pos, u.Pos);
                if (site != null)
                {
                    bool idle = u.Route.Count == 0 && u.Waypoints.Count == 0 && u.TargetId < 0;
                    if (site.ReleasedId == u.Id)
                    {
                        if (u.Route.Count > 0 || Vec2.Distance(u.Pos, site.ReleasedAt) > .1) site.WorkerMoved = true;
                        if (!site.WorkerMoved || !idle || distance > 2 || u.Work == "gather") continue;
                    }
                    else if (!idle && u.Work != "gather") continue;
                }
                if (distance >= nearest) continue;
                if (!CanReachSite(u, pos)) continue;
                best = u;
                nearest = distance;
            }
            return best;
        }

        void ReleaseWorker(SimUnit u)
        {
            if (!Laborer(u)) return;
            if (u.Work == "build")
            {
                foreach (var b in State.Buildings)
                {
                    b.WaitingWorkers?.Remove(u.Id);
                    if (b.Id != u.BuildSite || b.WorkerId != u.Id) continue;
                    b.WorkerId = 0;
                    b.Paused = GatheringMode;
                    b.ReleasedId = u.Id;
                    b.ReleasedAt = u.Pos;
                    b.WorkerMoved = false;
                }
            }
            u.Work = "";
            u.BuildSite = "";
            u.ResourceId = 0;
            u.GatherTicks = 0;
            // The load stays with the worker, even after a direct move or stop.
        }

        bool WorkInterrupted(SimUnit u) => u.Engaged || State.Tick - u.LastCombatTick < 10;

        void AssignWorker(SimUnit u, SimBuilding site)
        {
            ResetOrder(u);
            if (site.WorkerId == 0) site.WorkerId = u.Id;
            site.ReleasedId = 0;
            u.Work = "build";
            u.BuildSite = site.Id;
            site.Paused = Vec2.Distance(u.Pos, site.Pos) > 2;
            if (site.Paused) OrderMove(u.Side, new [] {u.Id}, site.Pos);
        }

        void FinishSite(SimBuilding site)
        {
            foreach (var u in State.Units)
            {
                if (u.BuildSite != site.Id || u.Work != "build") continue;
                ResetOrder(u);
                u.Work = u.ResourceId > 0 ? "gather" : "";
                u.BuildSite = "";
            }
            site.WaitingWorkers?.Clear();
            site.WorkerId = 0;
            site.Paused = false;
        }

        double SiteWorkRate(SimBuilding site)
        {
            // Sites are visited in issue order. A worker completing an earlier
            // site can transfer immediately, but may contribute only once/tick.
            var waiting = site.WaitingWorkers;
            if (waiting != null)
            {
                for (int i = 0; i < waiting.Count;)
                {
                    int id = waiting[i];
                    var next = State.Units.Find(u => u.Id == id && u.Side == site.Side && u.Hp > 0);
                    if (next != null && next.Work == "build") { i++; continue; }
                    waiting.RemoveAt(i);
                    if (next != null && Laborer(next) && CanReachSite(next, site.Pos)) AssignWorker(next, site);
                }
            }

            site.WorkerId = 0;
            double rate = 0;
            foreach (var worker in State.Units)
            {
                if (worker.Hp <= 0 || worker.BuildSite != site.Id || worker.Work != "build") continue;
                if (site.WorkerId == 0) site.WorkerId = worker.Id;
                if (Vec2.Distance(site.Pos, worker.Pos) > 2)
                {
                    if (worker.Route.Count == 0) OrderMove(worker.Side, new [] {worker.Id}, site.Pos);
                    continue;
                }
                ResetOrder(worker);
                if (WorkInterrupted(worker) || worker.HelpingTick == State.Tick) continue;
                worker.HelpingTick = State.Tick;
                double skill = worker.Kind == "mason" && State.Config.Era == Era.Kingdom ? 1.4 : GatheringMode ? 1 : 1.25;
                rate += skill * (rate == 0 ? 1 : 0.5);
            }
            if (site.WorkerId == 0 && !(waiting?.Count > 0))
            {
                if (GatheringMode)
                {
                    var worker = BuilderFor(site.Side, site.Pos, null, site);
                    if (worker != null) AssignWorker(worker, site);
                }
                else
                {
                    var helper = FindHelper(site);
                    rate = helper == null ? 1 : helper.Kind == "mason" && State.Config.Era == Era.Kingdom ? 1.4 : 1.25;
                }
            }
            site.Paused = rate <= 0;
            return rate;
        }

        string GatherCommand(int side, SimCommand cmd, bool apply)
        {
            if (!GatheringMode) return "仅开疆立国可以采集";
            if (cmd.UnitIds == null || cmd.UnitIds.Length == 0 || cmd.UnitIds.Length > State.Units.Count) return "请选择己方农民";
            var node = State.Resources.Find(r => r.Id == cmd.TargetId);
            if (node == null || !IsVisible(side, node.Pos)) return "请先侦察资源";
            if (node.Left <= 0) return "资源已耗尽";
            var team = new List<SimUnit>();
            foreach (int id in cmd.UnitIds)
            {
                var u = State.Units.Find(v => v.Id == id);
                if (u == null || u.Side != side || u.Hp <= 0 || team.Contains(u)) return "请选择己方队伍";
                if (Laborer(u)) team.Add(u);
            }
            if (team.Count == 0) return "请选择农民采集";
            if (apply)
                foreach (var u in team)
                    if (u.Work != "gather" || u.ResourceId != node.Id) StartHarvest(u, node);
            return "";
        }

        void StartHarvest(SimUnit u, SimResource node)
        {
            ReleaseWorker(u);
            ResetOrder(u);
            int slot = 0;
            while (State.Units.Exists(v => v.Hp > 0 && v.ResourceId == node.Id && v.GatherSlot == slot)) slot++;
            u.Work = "gather";
            u.ResourceId = node.Id;
            u.GatherSlot = slot;
            if (u.Load == 0) ApproachResource(u, node);
        }

        void ApproachResource(SimUnit u, SimResource node)
        {
            double radius = u.GatherSlot < 8 ? 1.15 : 1.9, angle = u.GatherSlot * Math.PI / 4;
            var dest = new Vec2(node.Pos.X + (u.Side == 0 ? 1 : -1) * radius * Math.Cos(angle),
                node.Pos.Y + radius * Math.Sin(angle));
            if (!Map.CanWalk(dest.X, dest.Y, u.Role, State.Tick)) dest = node.Pos;
            OrderMove(u.Side, new [] {u.Id}, dest);
        }

        void Harvest(PlayerState p, SimUnit u)
        {
            if (u.Load > 0)
            {
                SimBuilding depot = null;
                double shortest = double.MaxValue;
                foreach (var b in State.Buildings)
                {
                    if (b.Side != u.Side || b.Hp <= 0 || !b.Ready) continue;
                    if (b.Kind != "mine" && b.Kind != "base" && b.Kind != "granary" &&
                        b.Kind != (u.LoadKind == "wood" ? "lumber" : "ore")) continue;
                    double distance = Vec2.Distance(b.Pos, u.Pos);
                    if (distance < shortest) { shortest = distance; depot = b; }
                }
                if (depot == null) return;
                if (shortest > 1.8)
                {
                    if (u.Route.Count == 0) OrderMove(u.Side, new [] {u.Id}, depot.Pos);
                    return;
                }
                ResetOrder(u);
                int amount = depot.Kind == "mine" && p.Branch == "expand" ? u.Load * 5 / 4 : u.Load;
                if (depot.Kind == "mine" || depot.Kind == "granary")
                    amount += u.Load * Math.Max(0, depot.Level - 1) / 8;
                if (u.LoadKind == "wood") p.Food += amount;
                else p.Metal += amount;
                u.Load = 0;
                u.LoadKind = "";
            }
            SimResource node = null;
            foreach (var r in State.Resources) if (r.Id == u.ResourceId) { node = r; break; }
            if (node == null || node.Left <= 0)
            {
                SimResource next = null;
                double best = double.MaxValue;
                foreach (var r in State.Resources)
                {
                    if (node == null || r.Left <= 0 || r.Kind != node.Kind || (r.Pos.X < 42) != (node.Pos.X < 42) ||
                        !IsVisible(u.Side,r.Pos)) continue;
                    double distance = Vec2.Distance(r.Pos, u.Pos);
                    if (distance < best) { best = distance; next = r; }
                }
                if (next != null) StartHarvest(u, next);
                else { ReleaseWorker(u); ResetOrder(u); }
                return;
            }
            if (u.Route.Count != 0) return;
            if (Vec2.Distance(u.Pos, node.Pos) > 2) { ApproachResource(u, node); return; }
            if (WorkInterrupted(u) || ++u.GatherTicks < 40) return;
            u.GatherTicks = 0;
            u.Load = Math.Min(node.Left, node.Kind == "wood" ? 20 : 8);
            u.LoadKind = node.Kind;
            node.Left -= u.Load;
        }
    }
}
