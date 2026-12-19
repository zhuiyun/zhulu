using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class SimCommand
    {
        internal SimCommand Copy()
        {
            var c = (SimCommand)MemberwiseClone();
            c.UnitIds = (int[])UnitIds?.Clone();
            c.Points = (Vec2[])Points?.Clone();
            c.FormationLine = (Vec2[])FormationLine?.Clone();
            c.SupplyBuildings = (string[])SupplyBuildings?.Clone();
            return c;
        }
    }

    public sealed partial class SimUnit
    {
        public CommandType Order = CommandType.Stop;
        public bool Detached;
        public bool FaceOnArrival;
        public double DestinationFacing;
        public Vec2 LastSeen;
        public long LastCombatTick = -100;
        public long NextAttackTick;
        public int EnemyId = -1;
        public bool Pursuing;
        public FormationKind Formation;
        public int BlockedTicks;
        public long MovedAt, RepathAfter;
        public double RunUp;
    }

    public sealed partial class SimState
    {
        public List<SimGroup> Groups = new List<SimGroup>();
        public List<MarchSnapshot> PreviousOrders = new List<MarchSnapshot>();
        public List<SimContact> AiMemory = new List<SimContact>();
    }

    [Serializable]
    public sealed class SimGroup
    {
        public int Side, Slot;
        public int[] Ids;
        public int RosterRevision;
        public List<FormationPost> Roster;
    }

    [Serializable]
    public sealed class SimContact
    {
        public int Side, Id;
        public string Kind;
        public Vec2 Pos;
        public long Tick;
    }

    [Serializable]
    public sealed class MarchSnapshot
    {
        public int Id, Side, TargetId, WaypointIndex;
        public int TacticalTicket, RallyWing;
        public Vec2 RallyTarget;
        public bool Detached, CrossingOrder;
        public string BuildingId;
        public CommandType Order;
        public UnitRole MarchRole;
        public FormationKind Formation;
        public bool FaceOnArrival;
        public double DestinationFacing, Facing;
        public List<Vec2> Waypoints;
        public Vec2 LastSeen;
        public long Tick;
    }

    public sealed partial class FordGameHost
    {
        private static bool ValidInput(SimCommand cmd)
        {
            if (cmd.Type < CommandType.Move || cmd.Type > CommandType.Tactics ||
                cmd.QuarterTurns < 0 || cmd.QuarterTurns > 3 ||
                cmd.Formation < FormationKind.Auto || cmd.Formation > FormationKind.Ring ||
                double.IsNaN(cmd.Facing) || double.IsInfinity(cmd.Facing) ||
                cmd.SupplyBuildings?.Length > FordEconomySim.BatchSize ||
                cmd.Points?.Length > 128 || cmd.FormationLine?.Length > 2) return false;
            if ((cmd.Detach || cmd.Rejoin) && (cmd.Detach && cmd.Rejoin ||
                cmd.Type != CommandType.Move && cmd.Type != CommandType.Advance && cmd.Type != CommandType.Guard &&
                cmd.Type != CommandType.Return && cmd.Type != CommandType.Station)) return false;
            if (cmd.Points != null) foreach (var pos in cmd.Points) if (!FordMapSim.IsValid(pos)) return false;
            if (cmd.FormationLine != null) foreach (var pos in cmd.FormationLine) if (!FordMapSim.IsValid(pos)) return false;
            return true;
        }

        private string CheckOrder(int side, SimCommand cmd)
        {
            if (cmd.Type == CommandType.Tactics) return Tactic(side, cmd, false, out _);
            if (SupplyOrder(cmd.Type)) return SupplyAction(side, cmd, false);
            if (cmd.UnitIds == null || cmd.UnitIds.Length == 0) return "请先选择部队";
            var ids = new HashSet<int>(cmd.UnitIds);
            bool found = false;
            foreach (var u in State.Units)
            {
                if (!ids.Contains(u.Id) || u.Hp <= 0) continue;
                if (u.Side != side) return "只能指挥己方部队";
                if ((cmd.Type == CommandType.PinFire || cmd.Type == CommandType.VolleyRetreat) &&
                    u.Role != UnitRole.Bow) return "请只选择弓弩或步枪部队";
                found = true;
                if (cmd.Type != CommandType.Group && cmd.Append && u.Waypoints.Count - u.WaypointIndex + (cmd.Points?.Length ?? 0) > 128)
                    return "请等前方路线完成再追加";
            }
            if (!found) return "部队已离场";
            switch (cmd.Type)
            {
                case CommandType.Move:
                case CommandType.Advance:
                case CommandType.Patrol:
                    if (cmd.Points == null || cmd.Points.Length == 0) return "缺少目的地";
                    break;
                case CommandType.Group:
                    if (cmd.Slot < 0 || cmd.Slot > 9) return "编队编号无效";
                    break;
                case CommandType.Station:
                    if (cmd.Slot < 0 || cmd.Slot >= State.Points.Count) return "据点不存在";
                    break;
                case CommandType.VolleyRetreat:
                    if (cmd.Append || cmd.Points?.Length != 1 || cmd.FormationLine?.Length > 0 ||
                        cmd.TargetId > 0 || !string.IsNullOrEmpty(cmd.BuildingId))
                        return "射后退只需指定一个撤退点";
                    break;
                case CommandType.PinFire:
                    if (cmd.Append || cmd.Points?.Length > 0 || cmd.FormationLine?.Length > 0)
                        return "定点射击不能附带移动路线";
                    goto case CommandType.Focus;
                case CommandType.Focus:
                case CommandType.Escort:
                    bool escort = cmd.Type == CommandType.Escort;
                    if (!string.IsNullOrEmpty(cmd.BuildingId))
                    {
                        if (!escort && State.Config.Front) return "接管战场以部队和据点为目标";
                        var b = State.Buildings.Find(t => t.Id == cmd.BuildingId && t.Hp > 0);
                        if (b == null || (b.Side == side) != escort || !escort && !IsVisible(side, b.Pos))
                            return "建筑目标不可用";
                    }
                    else
                    {
                        var target = State.Units.Find(t => t.Id == cmd.TargetId && t.Hp > 0);
                        if (target == null || (target.Side == side) != escort || !escort && !IsVisible(side, target.Pos))
                            return "部队目标不可用";
                        if (!escort && target.Role == UnitRole.Boat && !State.Units.Exists(a =>
                            a.Side == side && a.Hp > 0 && ids.Contains(a.Id) && a.Reach > 2.1))
                            return "水军需用弓弩、投石车或艨艟迎击";
                        if (escort && ids.Count == 1 && ids.Contains(target.Id)) return "不能护卫自己";
                    }
                    // The target may move between aim, guest delivery and the execution tick.
                    // Reject a wholly out-of-range salvo before replacing an existing march.
                    if (cmd.Type == CommandType.PinFire &&
                        PreviewPinFire(side, cmd.UnitIds, cmd.TargetId, cmd.BuildingId) == 0)
                        return "目标在射程外，保留原令";
                    break;
                case CommandType.Convoy:
                    if (!State.Carts.Exists(c => c.Id == cmd.TargetId && (c.Owner == side || IsVisible(side, c.Pos))))
                        return "商队不在视野内";
                    break;
            }
            return string.Empty;
        }

        private void SaveOrders(int side, List<SimUnit> members)
        {
            State.PreviousOrders.RemoveAll(record => record.Side == side);
            foreach (var u in members)
            {
                // Do not restore spent construction materials or collection jobs.
                bool working = !string.IsNullOrEmpty(u.Work);
                State.PreviousOrders.Add(new MarchSnapshot {
                    Id = u.Id, Side = side, Tick = State.Tick, Detached = u.Detached, MarchRole = u.MarchRole, Facing = u.Facing,
                    Waypoints = working ? new List<Vec2>() : new List<Vec2>(u.Waypoints),
                    WaypointIndex = working ? 0 : u.WaypointIndex, Order = working ? CommandType.Stop : u.Order,
                    TacticalTicket = working ? 0 : u.TacticalTicket, RallyWing = working ? 0 : u.RallyWing,
                    RallyTarget = working ? default : u.RallyTarget, CrossingOrder = !working && u.CrossingOrder,
                    TargetId = u.TargetId, BuildingId = u.TargetBuildingId, LastSeen = u.LastSeen,
                    FaceOnArrival = u.FaceOnArrival, DestinationFacing = u.DestinationFacing, Formation = u.Formation
                });
            }
        }

        private string UndoOrder(int side)
        {
            int index = State.PendingOrders.FindLastIndex(order => order.Side == side);
            if (index >= 0)
            {
                State.PendingOrders.RemoveAt(index);
                return string.Empty;
            }
            int restored = 0;
            foreach (var record in State.PreviousOrders)
            {
                if (record.Side != side || State.Tick - record.Tick > 30) continue;
                var u = State.Units.Find(t => t.Id == record.Id && t.Side == side && t.Hp > 0);
                if (u == null || !string.IsNullOrEmpty(u.Work)) continue;
                ResetOrder(u);
                // A roster edit can outlive a march. Never make a removed soldier
                // permanently absent from a group that can no longer recall them.
                u.Detached = record.Detached && State.Groups.Exists(g => g.Side == side &&
                    g.Ids != null && Array.IndexOf(g.Ids, u.Id) >= 0);
                u.MarchRole = record.MarchRole;
                u.Formation = record.Formation;
                u.Order = record.Order;
                u.Advance = record.Order == CommandType.Advance;
                u.TargetId = record.TargetId;
                u.TargetBuildingId = record.BuildingId;
                u.LastSeen = record.LastSeen;
                u.Waypoints.AddRange(record.Waypoints);
                u.WaypointIndex = record.WaypointIndex;
                u.Facing = record.Facing;
                u.FaceOnArrival = record.FaceOnArrival;
                u.DestinationFacing = record.DestinationFacing;
                RestoreTactic(u, record);
                restored++;
            }
            State.PreviousOrders.RemoveAll(record => record.Side == side);
            return restored == 0 ? "没有可撤回的命令" : string.Empty;
        }

        private static void ClearTactic(SimUnit u)
        {
            u.TacticalTicket = u.RallyWing = 0;
            u.RallyTarget = default;
            u.CrossingOrder = false;
        }

        private static void ResetOrder(SimUnit u)
        {
            ClearTactic(u);
            u.Advance = false;
            u.TargetId = u.EnemyId = -1;
            u.TargetBuildingId = string.Empty;
            u.MarchRole = u.Role;
            u.Waypoints.Clear();
            u.WaypointIndex = 0;
            u.Route.Clear();
            u.Pursuing = false;
            u.BlockedTicks = 0;
            u.RepathAfter = 0;
            u.Order = CommandType.Stop;
            u.FaceOnArrival = false;
        }

        // Economy tasks retain their assignment as they move between job sites.
        internal void OrderMove(int side, int[] ids, Vec2 goal)
        {
            ExecuteOrder(side, new SimCommand { Type = CommandType.Move, UnitIds = ids, Points = new[] { goal } }, false);
        }

        private string ExecuteOrder(int side, SimCommand cmd, bool manual)
        {
            if (cmd.Type == CommandType.Tactics) return Tactic(side, cmd, true, out _);
            if (SupplyOrder(cmd.Type)) return SupplyAction(side, cmd, true);
            string error = CheckOrder(side, cmd);
            if (error.Length != 0) return error;
            var ids = new HashSet<int>(cmd.UnitIds);
            var members = State.Units.FindAll(u => u.Side == side && u.Hp > 0 && ids.Contains(u.Id) &&
                !(cmd.Type == CommandType.Escort && string.IsNullOrEmpty(cmd.BuildingId) && u.Id == cmd.TargetId));
            if (cmd.Type == CommandType.Group)
            {
                SaveRoster(side, cmd.Slot, members, cmd.Append);
                return string.Empty;
            }
            if (members.Count == 0) return "部队已离场";
            if (manual) SaveOrders(side, members);
            if (cmd.Append || cmd.Type == CommandType.Face)
                foreach (var u in members) ClearTactic(u);
            if (cmd.Type == CommandType.Face)
            {
                foreach (var u in members) { u.FaceOnArrival = true; u.DestinationFacing = u.Facing = cmd.Facing; }
                return string.Empty;
            }
            Vec2[] points = cmd.Points ?? Array.Empty<Vec2>();
            if (cmd.Type == CommandType.Return) points = new[] { Home(side) };
            if (cmd.Type == CommandType.Stop) points = Array.Empty<Vec2>();
            if (cmd.Type == CommandType.Station)
            {
                var destination = State.Points[cmd.Slot].Pos;
                if (points.Length == 0 || !points[points.Length-1].Equals(destination))
                {
                    points = (Vec2[])points.Clone();
                    Array.Resize(ref points, points.Length + 1);
                    points[points.Length-1] = destination;
                }
            }

            UnitRole slowest = members[0].Role;
            foreach (var u in members)
                if (u.Role != UnitRole.Boat && (slowest == UnitRole.Boat ||
                    FordMapSim.Speed(u.Role, TerrainType.Plain) < FordMapSim.Speed(slowest, TerrainType.Plain)))
                    slowest = u.Role;

            bool append = cmd.Append && cmd.Type != CommandType.Stop && cmd.Type != CommandType.Return;
            foreach (var u in members)
            {
                if (manual) ReleaseWorker(u);
                if (cmd.Detach || cmd.Rejoin)
                    u.Detached = cmd.Detach && State.Groups.Exists(g => g.Side == side && g.Ids != null &&
                        Array.IndexOf(g.Ids, u.Id) >= 0);
                if (!append) ResetOrder(u);
                else
                {
                    u.Waypoints.RemoveRange(0, u.WaypointIndex);
                    u.WaypointIndex = 0;
                    u.Route.Clear();
                    u.Pursuing = false;
                }
                u.MarchRole = u.Role == UnitRole.Boat ? UnitRole.Boat : slowest;
                u.Formation = cmd.Formation;
                u.Order = cmd.Type;
                u.Advance = cmd.Type == CommandType.Advance;
                u.FaceOnArrival = cmd.HasFacing;
                u.DestinationFacing = cmd.Facing;
                u.TargetId = cmd.TargetId;
                u.TargetBuildingId = cmd.BuildingId;
                if (u.Order == CommandType.Focus)
                    u.LastSeen = !string.IsNullOrEmpty(cmd.BuildingId)
                        ? State.Buildings.Find(b => b.Id == cmd.BuildingId).Pos : State.Units.Find(t => t.Id == cmd.TargetId).Pos;
                if (cmd.Type == CommandType.Patrol && u.Waypoints.Count == 0) u.Waypoints.Add(u.Pos);
            }

            for (int p = 0; p < points.Length; p++)
            {
                Vec2[] slots = Map.ComputeDeployment(members, points[p], slowest, State.Tick, cmd.Formation,
                    p == points.Length - 1 ? cmd.FormationLine : null, cmd.Type == CommandType.Move && cmd.Kind == "reverse-line");
                HashSet<int> berths = null;
                for (int i = 0; i < members.Count; i++)
                {
                    var member = members[i];
                    Vec2 goal = slots[i];
                    if (cmd.Type == CommandType.Return && member.Role == UnitRole.Boat)
                        goal = RepairBerth(member, goal, berths ??= new HashSet<int>());
                    member.Waypoints.Add(goal);
                }
            }
            if (cmd.Type == CommandType.Move && cmd.FormationLine?.Length == 2 &&
                (cmd.Kind == "deploy-line" || cmd.Kind == "reverse-line") && !cmd.Append && points.Length == 1)
                PrepareCrossing(members, points[0]);
            if (cmd.Type == CommandType.Move || members.Count >= 16 &&
                (cmd.Type == CommandType.Advance || cmd.Type == CommandType.Station || cmd.Type == CommandType.Return))
                PrepareMarch(members);
            return string.Empty;
        }

        // Ships return to a repair berth on their own river, never across dry land.
        Vec2 RepairBerth(SimUnit ship, Vec2 fallback, HashSet<int> taken)
        {
            double shortest = double.PositiveInfinity;
            Vec2 result = fallback;
            foreach (var yard in State.Buildings)
            {
                if (!yard.Ready || yard.Kind != "shipyard" || yard.Side != ship.Side || yard.Hp <= 0) continue;
                Vec2 berth = Map.SailSlot(ship.Pos, yard.Pos, taken);
                if (Vec2.Distance(berth, yard.Pos) > 5) continue;
                double d = Vec2.Distance(berth, ship.Pos);
                if (d < shortest) { shortest = d; result = berth; }
            }
            taken.Add(FordMapSim.Index(result));
            return result;
        }

        // Reuse an interior A* corridor only within the same order. Local approaches
        // and the final slot are unique; a different bank or obstacle falls back to A*.
        private void PrepareMarch(List<SimUnit> members)
        {
            var corridors = members.Count >= 16 ? new Dictionary<(int, int, int), List<Vec2>>() : null;
            int Sector(Vec2 p) => (int)p.X / 14 + 8 * ((int)p.Y / 12);
            foreach (var u in members)
            {
                if (u.Waypoints.Count == 0) continue;
                Vec2 end = u.Waypoints[0];
                int profile = u.Role == UnitRole.Boat ? 3 : u.Role == UnitRole.Cart ? 2 : u.Role == UnitRole.Cavalry ? 1 : 0;
                var key = (Sector(u.Pos), Sector(end), profile);
                if (corridors != null && corridors.TryGetValue(key, out var path))
                {
                    if (ClearApproach(u, u.Pos, end)) { u.Route.Add(end); continue; }
                    int first = path.Count - 2;
                    while (first >= 0 && !ClearApproach(u, u.Pos, path[first])) first--;
                    if (first >= 0)
                    {
                        int last = first;
                        while (last < path.Count-1 && !ClearApproach(u, path[last], end)) last++;
                        if (last < path.Count-1)
                        {
                            for (int i=first; i<=last; i++) u.Route.Add(path[i]);
                            u.Route.Add(end);
                            continue;
                        }
                    }
                }
                PlanMarch(u, end, u.Route);
                if (corridors != null && u.Route.Count > 1) corridors[key] = u.Route;
            }
        }

        private void WalkOrder(SimUnit u)
        {
            if (u.Pursuing) { u.Pursuing = false; u.Route.Clear(); }
            if (u.WaypointIndex >= u.Waypoints.Count) return;
            if (u.CrossingOrder && WaitForBridgeExit(u)) return;
            if (u.Route.Count == 0 && !PlanMarch(u, u.Waypoints[u.WaypointIndex], u.Route) &&
                (u.Order == CommandType.Focus || u.CrossingOrder || u.TacticalTicket != 0))
            {
                if (u.Order != CommandType.Focus) return; // A blocked wing is not ready.
                // A failed approach must not turn a flank into a frontal attack.
                HoldPosition(u);
                return;
            }
            if (!WalkRoute(u)) return;
            if (++u.WaypointIndex < u.Waypoints.Count) return;
            if (u.FaceOnArrival) u.Facing = u.DestinationFacing;
            if (u.Order == CommandType.Patrol)
            {
                u.Waypoints.Reverse();
                u.WaypointIndex = 1;
                return;
            }
            u.Waypoints.Clear();
            u.WaypointIndex = 0;
            if (u.Order == CommandType.Focus && !VisibleTarget(u, out _, out _))
                HoldPosition(u);
            if (u.Order == CommandType.Move && u.TacticalTicket > 0) u.Order = CommandType.Guard;
            else if (u.Order == CommandType.Move || u.Order == CommandType.Advance || u.Order == CommandType.Return)
                ResetOrder(u);
        }

        private bool WalkRoute(SimUnit u)
        {
            if (u.Route.Count == 0) return true;
            // Steering around a neighbour can leave an old path corner behind.
            // Only skip bends when the entire shortcut stays on walkable ground.
            while (u.Route.Count > 1 && Vec2.Distance(u.Pos, u.Route[0]) < 1.25 &&
                ClearApproach(u, u.Pos, u.Route[1])) u.Route.RemoveAt(0);
            Vec2 p = u.Route[0];
            double d = Vec2.Distance(u.Pos, p);
            var ground = Map.TerrainAt(u.Pos.X, u.Pos.Y, State.Tick);
            double speed = FordMapSim.Speed(u.Role, ground);
            double guidance = OnTrail(u.Pos) ? 1 : u.Guided;
            speed += guidance * Math.Max(0, FordMapSim.Speed(u.Role, TerrainType.Plain) - speed);
            if (!u.Pursuing && u.Role != UnitRole.Boat) speed = Math.Min(speed, FordMapSim.Speed(u.MarchRole,
                ground == TerrainType.Road ? TerrainType.Road : TerrainType.Plain));
            if (u.Kind == "scout" && State.Tick-u.LastCombatTick >= 50) speed *= 1.15;
            if (u.Kind == "lightHorse") speed *= 1.18;
            if (u.Formation == FormationKind.Column && !u.Pursuing &&
                (ground == TerrainType.Bridge || ground == TerrainType.Road)) speed *= 1.1;
            if (u.Side < 2 && !State.Config.Front && string.IsNullOrEmpty(u.Work))
                speed *= 0.65 + 0.35 * FordEconomySim.SupplyEfficiency(State.Players[u.Side]);
            if (u.BoostUntil > State.Tick) speed *= 1.2;
            if (u.Side < 2 && State.Players[u.Side].Techs.Contains("march")) speed *= 1.15;
            double step = StepSeconds * speed * (State.Config.Front ? 2.8 : 1.4);
            if (!u.Pos.Equals(p) && !Steer(u, p, d, step, ground)) return false;
            if (u.Route.Count == 0) return true;
            if (u.Pos.Equals(p))
            {
                u.Route.RemoveAt(0);
                return u.Route.Count == 0;
            }
            return false;
        }

        private void Pursue(SimUnit u, Vec2 destination)
        {
            if (u.Role == UnitRole.Boat)
            {
                destination = Map.SailSlot(u.Pos, destination);
                if (u.Pos.Equals(destination)) { u.Route.Clear(); u.Pursuing = true; return; }
            }
            if (!u.Pursuing || u.Route.Count == 0 || Vec2.Distance(u.Route[u.Route.Count-1], destination) > 1.2 && (State.Tick + u.Id) % 6 == 0)
                PlanMarch(u, destination, u.Route);
            u.Pursuing = true;
            WalkRoute(u);
        }
    }
}
