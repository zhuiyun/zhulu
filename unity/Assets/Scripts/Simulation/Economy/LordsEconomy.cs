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
                Node("wood", 4, 10, 1800);
                Node("ore", 2, 12, 720);
                Node("wood", 7, 16, 2600);
                Node("ore", 5, 20, 1000);
                int worker = 0;
                foreach (var u in State.Units)
                    if (u.Side == side && Laborer(u)) StartHarvest(u, State.Resources[first + (worker++ < 3 ? 0 : 1)]);
            }
            MakeCamp(17,12,1,"西岭寨");
            MakeCamp(67,12,1,"东岭寨");
            MakeCamp(17,39,1,"落石寨");
            MakeCamp(67,39,1,"白沙寨");
            MakeCamp(42,7,2,"雪门古驿");
            MakeCamp(42,25,3,"千川旧府");
            MakeCamp(42,43,2,"南岸书楼");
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

        SimUnit BuilderFor(int side, Vec2 pos, int[] ids, SimBuilding site)
        {
            SimUnit best = null;
            double nearest = double.MaxValue;
            List<Vec2> path = null;
            foreach (var u in State.Units)
            {
                if (u.Side != side || !Laborer(u) || u.Hp <= 0 || WorkInterrupted(u) || u.Work == "build") continue;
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
                if (distance > 2 && !Map.WalkSegment(u.Pos, pos, u.Role, State.Tick) &&
                    !Map.PlanRoute(path ??= new List<Vec2>(), u.Pos, pos, u.Role, State.Tick)) continue;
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
            site.WorkerId = u.Id;
            site.ReleasedId = 0;
            u.Work = "build";
            u.BuildSite = site.Id;
            site.Paused = Vec2.Distance(u.Pos, site.Pos) > 2;
            if (site.Paused) OrderMove(u.Side, new [] {u.Id}, site.Pos);
        }

        void FinishSite(SimBuilding site)
        {
            if (site.WorkerId > 0)
            {
                foreach (var u in State.Units)
                {
                    if (u.Id != site.WorkerId || u.BuildSite != site.Id) continue;
                    ResetOrder(u);
                    u.Work = u.ResourceId > 0 ? "gather" : "";
                    u.BuildSite = "";
                }
            }
            site.WorkerId = 0;
            site.Paused = false;
        }

        bool SiteWorking(SimBuilding site)
        {
            SimUnit worker = null;
            foreach (var u in State.Units)
                if (u.Id == site.WorkerId && u.Hp > 0 && u.BuildSite == site.Id) { worker = u; break; }
            site.Paused = true;
            if (worker == null)
            {
                if (!GatheringMode)
                {
                    // These modes also permit construction with no assigned worker.
                    site.WorkerId = 0;
                    site.Paused = false;
                    return true;
                }
                worker = BuilderFor(site.Side, site.Pos, null, site);
                if (worker == null) return false;
                AssignWorker(worker, site);
            }
            if (Vec2.Distance(site.Pos, worker.Pos) > 2)
            {
                if (worker.Route.Count == 0) OrderMove(worker.Side, new [] {worker.Id}, site.Pos);
                return false;
            }
            ResetOrder(worker);
            site.Paused = WorkInterrupted(worker);
            return !site.Paused;
        }

        string GatherCommand(int side, SimCommand cmd, bool apply)
        {
            if (!GatheringMode) return "仅开疆立国可以采集";
            if (cmd.UnitIds == null || cmd.UnitIds.Length == 0 || cmd.UnitIds.Length > State.Units.Count) return "请选择己方农民";
            var node = State.Resources.Find(r => r.Id == cmd.TargetId);
            if (node == null || node.Left <= 0) return "资源已耗尽";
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
                    if (b.Side != u.Side || b.Hp <= 0 || !b.Ready || (b.Kind != "mine" && b.Kind != "base")) continue;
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
                    if (node == null || r.Left <= 0 || r.Kind != node.Kind || (r.Pos.X < 42) != (node.Pos.X < 42)) continue;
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
