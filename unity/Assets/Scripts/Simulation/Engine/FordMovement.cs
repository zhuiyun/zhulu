using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // This index is a per-tick cache. Save files only need positions, routes and timers.
        // Moving a unit also updates its bin, so later walkers cannot enter its new space.
        const int BinSize = 4;
        const int BinColumns = (FordMapSim.Width + BinSize - 1) / BinSize;
        const int BinRows = (FordMapSim.Height + BinSize - 1) / BinSize;
        readonly List<SimUnit>[] _bins = new List<SimUnit>[BinRows * BinColumns];
        readonly Dictionary<int, SimUnit> _byId = new Dictionary<int, SimUnit>();
        readonly List<SimUnit> _targets = new List<SimUnit>(), _neighbors = new List<SimUnit>();
        readonly List<SimBuilding> _forts = new List<SimBuilding>(), _barriers = new List<SimBuilding>();
        readonly HashSet<int> _avoid = new HashSet<int>();
        readonly List<Vec2> _detour = new List<Vec2>();
        static int Bin(Vec2 p) => Math.Clamp((int)p.X / BinSize, 0, BinColumns - 1) +
                                   Math.Clamp((int)p.Y / BinSize, 0, BinRows - 1) * BinColumns;

        void IndexTroops()
        {
            foreach (var bin in _bins) bin?.Clear();
            _byId.Clear();
            foreach (var u in State.Units)
            {
                if (u.Hp <= 0) continue;
                (_bins[Bin(u.Pos)] ??= new List<SimUnit>()).Add(u);
                _byId[u.Id] = u;
            }
            _forts.Clear();
            foreach (var b in State.Buildings)
                if (b.Ready && b.Hp > 0 && (b.Kind == "wall" || b.Kind == "gate" ||
                    b.Kind == "palisade" || b.Kind == "stakes" || b.Kind == "trap"))
                    _forts.Add(b);
        }

        void Within(List<SimUnit> found, Vec2 origin, double r)
        {
            found.Clear();
            int x0 = Math.Max(0, (int)(origin.X - r) / BinSize);
            int y0 = Math.Max(0, (int)(origin.Y - r) / BinSize);
            int x1 = Math.Min(BinColumns - 1, (int)(origin.X + r) / BinSize);
            int y1 = Math.Min(BinRows - 1, (int)(origin.Y + r) / BinSize);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var bin = _bins[x + y * BinColumns];
                if (bin == null) continue;
                foreach (var t in bin)
                {
                    double dx = t.Pos.X - origin.X, dy = t.Pos.Y - origin.Y;
                    if (dx * dx + dy * dy <= r * r) found.Add(t);
                }
            }
        }

        public static double BodyRadius(UnitRole role) => role switch
        {
            UnitRole.Boat => .6,
            UnitRole.Cart => .57,
            UnitRole.Cavalry => .48,
            UnitRole.Builder => .3,
            UnitRole.Scout => .31,
            _ => .355
        };

        static double BodyRadius(SimUnit u) => u.Neutral switch
        {
            NeutralRole.None => BodyRadius(u.Role),
            NeutralRole.TigerChief or NeutralRole.Commander => .55,
            _ => .48
        };

        // A swept circle handles head-on traffic and grazing contacts. Newly spawned
        // neighbours and old saves may overlap; allow separating motion in that case.
        static bool Intersects(Vec2 a, Vec2 b, Vec2 center, double r)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double ox = center.X - a.X, oy = center.Y - a.Y;
            double dot = dx * ox + dy * oy;
            if (dot <= 0) return false;
            double k = Math.Min(1, dot / (dx * dx + dy * dy));
            ox -= dx * k;
            oy -= dy * k;
            return ox * ox + oy * oy < r * r - 1e-8;
        }

        bool CanStep(SimUnit u, Vec2 next, out SimUnit blocker, out SimBuilding wall)
        {
            blocker = null;
            wall = null;
            if (!Map.WalkSegment(u.Pos, next, u.Role, State.Tick)) return false;
            double radius = BodyRadius(u);
            foreach (var b in _barriers)
            {
                if (!Intersects(u.Pos, next, b.Pos, radius + FordEconomySim.BuildRadius(b.Kind))) continue;
                wall = b;
                return false;
            }
            foreach (var other in _neighbors)
            {
                if (u == other || (u.Role == UnitRole.Boat) != (other.Role == UnitRole.Boat) ||
                    !Intersects(u.Pos, next, other.Pos, radius + BodyRadius(other))) continue;
                blocker = other;
                return false;
            }
            return true;
        }

        void CommitStep(SimUnit u, Vec2 next, TerrainType ground)
        {
            int old = Bin(u.Pos), target = Bin(next);
            if (old != target)
            {
                _bins[old].Remove(u);
                (_bins[target] ??= new List<SimUnit>()).Add(u);
            }
            double angle = Math.Atan2(next.Y - u.Pos.Y, next.X - u.Pos.X);
            if (u.Role == UnitRole.Cavalry)
            {
                if (ground == TerrainType.Mud || ground == TerrainType.Ford || ground == TerrainType.Forest)
                    u.RunUp = 0;
                else
                {
                    if (Math.Cos(angle - u.Facing) < .7) u.RunUp = 0;
                    u.RunUp = Math.Min(6, u.RunUp + Vec2.Distance(u.Pos, next));
                }
            }
            u.Facing = angle;
            u.MovedAt = State.Tick;
            u.Stationary = 0;
            u.Pos = next;
            if (u.Kind == "road" && State.Config.Era == Era.Kingdom) LayTrail(u.Pos);
        }

        // Keep automatic targeting and physical contact subject to the same order.
        static bool AvoidCombat(SimUnit u) => u.Order == CommandType.Move ||
            u.Order == CommandType.Focus && u.Waypoints.Count > 0 ||
            u.Order == CommandType.Return || !string.IsNullOrEmpty(u.Work);

        // Only the owner can pass through an unlocked gate. Stakes keep their original
        // anti-enemy role and traps must be traversable in order to trigger.
        static bool Blocks(SimUnit u, SimBuilding b) => u.Role != UnitRole.Boat && b.Ready && b.Hp > 0 &&
            (b.Kind == "wall" || b.Kind == "palisade" ||
             b.Kind == "gate" && (b.Side != u.Side || b.GateLocked) ||
             b.Kind == "stakes" && b.Side != u.Side);

        bool KnownBlock(SimUnit u, SimBuilding b) => Blocks(u, b) &&
            (b.Side == u.Side || u.Side == 2 || IsVisible(u.Side, b.Pos));

        // Commands run before the per-tick index refresh. Read the live buildings
        // here so a gate order and a move in the same tick agree, even on restore.
        bool ClearApproach(SimUnit u, Vec2 from, Vec2 to)
        {
            if (!Map.WalkSegment(from, to, u.Role, State.Tick)) return false;
            foreach (var b in State.Buildings)
                if (KnownBlock(u, b) && Intersects(from, to, b.Pos,
                    BodyRadius(u) + FordEconomySim.BuildRadius(b.Kind))) return false;
            return true;
        }

        void AvoidForts(SimUnit u, List<SimBuilding> buildings, Vec2? attackGoal)
        {
            _avoid.Clear();
            foreach (var b in buildings)
            {
                if (!KnownBlock(u, b)) continue;
                // A hostile panel can itself be the attack destination. Omit
                // only that footprint from A*, never from physical collision.
                if (attackGoal.HasValue && b.Side != u.Side && b.Pos.Equals(attackGoal.Value)) continue;
                double clearance = BodyRadius(u) + FordEconomySim.BuildRadius(b.Kind);
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (dx * dx + dy * dy < clearance * clearance)
                        _avoid.Add(FordMapSim.Index(new Vec2(b.Pos.X + dx, b.Pos.Y + dy)));
            }
            _avoid.Remove(FordMapSim.Index(u.Pos));
        }

        bool PlanMarch(SimUnit u, Vec2 end, List<Vec2> path, bool site = false)
        {
            if (u.Role == UnitRole.Boat)
                return Map.PlanRoute(path, u.Pos, end, u.Role, State.Tick);
            if (ClearApproach(u, u.Pos, end))
            {
                path.Clear();
                path.Add(end);
                return true;
            }
            AvoidForts(u, State.Buildings, site || AvoidCombat(u) ? null : end);
            if (_avoid.Count == 0) return Map.PlanRoute(path, u.Pos, end, u.Role, State.Tick);
            if (!_avoid.Contains(FordMapSim.Index(end)) &&
                Map.PlanRoute(path, u.Pos, end, u.Role, State.Tick, _avoid)) return true;
            // Reject unreachable worksites. Soldiers keep their order at a sealed
            // perimeter so a breach or opening the gate can release them later.
            return !site && Map.PlanRoute(path, u.Pos, end, u.Role, State.Tick);
        }

        // Replan only on persistent congestion. Pathfinding is a fallback, the common
        // case uses a short steer. Hidden enemy walls are not used to infer a route.
        void Reroute(SimUnit u, Vec2 end, bool intercepted)
        {
            if (State.Tick < u.RepathAfter) return;
            u.RepathAfter = State.Tick + 25 + u.Id % 9;
            AvoidForts(u, _forts, AvoidCombat(u) ? null : end);
            foreach (var other in _neighbors)
                if (other != u && other.Side == u.Side && (other.Role == UnitRole.Boat) == (u.Role == UnitRole.Boat)
                    && other.Stationary > 5)
                    _avoid.Add(FordMapSim.Index(other.Pos));
            if (intercepted)
            {
                // Look past the contact circle so the detour goes around a line
                // of defenders instead of steering back into its next member.
                Within(_targets, u.Pos, 8);
                foreach (var t in _targets)
                    if (t.Side != u.Side && t.Stationary > 5 && IsVisible(u.Side, t.Pos) &&
                        (t.Role == UnitRole.Boat) == (u.Role == UnitRole.Boat))
                        _avoid.Add(FordMapSim.Index(t.Pos));
            }
            _avoid.Remove(FordMapSim.Index(u.Pos));
            if (_avoid.Contains(FordMapSim.Index(end))) return;
            if (!Map.PlanRoute(_detour, u.Pos, end, u.Role, State.Tick, _avoid)) return;
            u.Route.Clear();
            u.Route.AddRange(_detour);
            u.BlockedTicks = 0;
        }

        bool Steer(SimUnit u, Vec2 goal, double distance, double step, TerrainType ground)
        {
            double dx = (goal.X - u.Pos.X) / distance, dy = (goal.Y - u.Pos.Y) / distance;
            var direct = distance <= step ? goal : new Vec2(u.Pos.X + dx * step, u.Pos.Y + dy * step);
            Within(_neighbors, u.Pos, 1.65);
            _barriers.Clear();
            foreach (var b in _forts)
                if (Blocks(u, b) && Vec2.Distance(u.Pos, b.Pos) <= 2.2)
                    _barriers.Add(b);
            if (CanStep(u, direct, out var other, out var wall))
            {
                u.BlockedTicks = 0;
                CommitStep(u, direct, ground);
                return true;
            }

            u.BlockedTicks++;
            // Move and Return keep their route and try to skirt the blocker.
            // An attack order can still engage an enemy holding the path.
            bool intercepted = other != null && other.Side != u.Side && (u.Side == 2 || IsVisible(u.Side, other.Pos));
            bool avoid = AvoidCombat(u);
            if (intercepted && !avoid && CanStrike(u, other.Pos, u.Reach))
            {
                ActAgainst(u, other, null);
                return false;
            }
            if (wall != null && wall.Side != u.Side && !avoid && !State.Config.Front &&
                u.Side < 2 && IsVisible(u.Side, wall.Pos) &&
                CanStrike(u, wall.Pos, u.Reach + 1.4, wall) &&
                (u.Order == CommandType.Focus || u.Order == CommandType.Advance))
            {
                ActAgainst(u, null, wall);
                return false;
            }
            // Finish beside a friendly sharing the last slot. If an enemy holds
            // it, wait for an opening without switching to idle auto-attacks.
            if (other != null && u.Route.Count == 1 && !u.Pursuing)
            {
                double separation = BodyRadius(u) + BodyRadius(other);
                if (distance <= separation + .15)
                {
                    if (intercepted && avoid && Vec2.Distance(other.Pos, goal) < separation) return false;
                    if (other.Side == u.Side && other.Stationary > 0)
                    {
                        u.Route.Clear();
                        u.BlockedTicks = 0;
                        return true;
                    }
                }
            }
            // Queue behind an ally already moving through a narrow opening.
            if (other != null && other.Side == u.Side && u.BlockedTicks < 12 && _barriers.Count > 0 &&
                Vec2.Distance(other.Pos, goal) < distance && other.MovedAt + 2 >= State.Tick) return false;
            if (u.BlockedTicks >= 9 || other == null)
                Reroute(u, u.Route[u.Route.Count - 1], intercepted && avoid);
            if (u.BlockedTicks == 0) return false;
            // Relative right first avoids the two walkers constantly mirroring each other.
            // In a packed gateway allow backing up to clear a two-cart jam.
            int turns = u.BlockedTicks >= 6 && _barriers.Count != 0 ? 6 : 4;
            for (int i = 1; i <= turns; i++)
            {
                double c = Math.Cos(i * Math.PI / 6), s = Math.Sin(i * Math.PI / 6);
                for (int turn = 1; turn >= -1; turn -= 2)
                {
                    var next = new Vec2(u.Pos.X + step * (dx * c - turn * dy * s),
                                        u.Pos.Y + step * (dy * c + turn * dx * s));
                    if (!CanStep(u, next, out _, out _)) continue;
                    CommitStep(u, next, ground);
                    return false;
                }
            }
            return false;
        }
    }
}
