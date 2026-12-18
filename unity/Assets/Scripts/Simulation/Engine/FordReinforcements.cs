using System;
using System.Collections.Generic;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Simulation
{
    // A saved post survives its holder. Detaching a wounded soldier or sending
    // help to another front doesn't create a vacancy; losing the holder does.
    [Serializable]
    public sealed class FormationPost
    {
        public int Holder;
        public string Kind;
        public Vec2 Position;
        public double Facing;
    }

    public sealed partial class SimCommand
    {
        public int RosterRevision, SourceGroup;
        public string[] SupplyBuildings;
    }

    // One-based binding, so untagged orders and pre-deck saves stay unassigned.
    public sealed partial class SimProduction { public int ReliefGroup; }
    public sealed partial class SimUnit { public int ReliefGroup; }

    public sealed class ReinforcementBalance
    {
        public string Kind;
        public int Establishment, Active, Training, Waiting;
        public int Needed => Math.Max(0, Establishment - Active - Training - Waiting);
    }

    public sealed partial class FordGameHost
    {
        private static bool SupplyOrder(CommandType type) =>
            type is CommandType.Replenish or CommandType.Reinforce or CommandType.Receive;

        private SimGroup SupplyGroup(int side, int slot) =>
            State.Groups.Find(g => g.Side == side && g.Slot == slot);

        private static FormationPost PostFor(SimUnit u) => new FormationPost {
            Holder = u.Id, Kind = u.Kind, Position = u.Pos, Facing = u.Facing
        };

        // Legacy groups contained IDs only. Preserve surviving members and no
        // speculative replacements for soldiers whose kind was never recorded.
        private void RestoreRosters()
        {
            foreach (var g in State.Groups)
            {
                if (g.Roster != null && (g.Roster.Count > 0 || g.Ids.Length == 0)) continue;
                g.Roster = new List<FormationPost>();
                foreach (var u in State.Units)
                    if (u.Side == g.Side && u.Hp > 0 && Array.IndexOf(g.Ids, u.Id) >= 0)
                        g.Roster.Add(PostFor(u));
                g.Ids = g.Roster.ConvertAll(p => p.Holder).ToArray();
            }
        }

        private static void TransferOut(SimGroup source, HashSet<int> moving)
        {
            if (source.Roster.RemoveAll(p => moving.Contains(p.Holder)) == 0) return;
            source.Ids = Array.FindAll(source.Ids, id => !moving.Contains(id));
            source.RosterRevision++;
        }

        private void SaveRoster(int side, int slot, List<SimUnit> members, bool append)
        {
            var previous = SupplyGroup(side, slot);
            int revision = (previous?.RosterRevision ?? 0) + 1;
            if (append && previous?.Roster != null)
            {
                var existing = new HashSet<int>(previous.Ids);
                var added = members.FindAll(u => !existing.Contains(u.Id));
                if (added.Count == 0) return;
                var moved = new HashSet<int>();
                foreach (var u in added)
                {
                    moved.Add(u.Id);
                    u.ReliefGroup = 0;
                    previous.Roster.Add(PostFor(u));
                }
                foreach (var g in State.Groups)
                    if (g.Side == side && g != previous) TransferOut(g, moved);
                previous.Ids = previous.Roster.FindAll(p => p.Holder > 0).ConvertAll(p => p.Holder).ToArray();
                previous.RosterRevision++;
                return;
            }
            if (previous != null)
            {
                // Replacing a group never cancels or charges an existing order.
                // Old recruits become ordinary troops, not members of a new team.
                State.Groups.Remove(previous);
                foreach (var b in State.Buildings)
                    if (b.Side == side) foreach (var q in b.Queue)
                        if (q.ReliefGroup == slot + 1) q.ReliefGroup = 0;
                foreach (var u in State.Units)
                {
                    if (u.Side != side) continue;
                    if (u.ReliefGroup == slot + 1) u.ReliefGroup = 0;
                    if (u.Detached && Array.IndexOf(previous.Ids, u.Id) >= 0 && !members.Contains(u))
                        u.Detached = false;
                }
            }
            var ids = members.ConvertAll(u => u.Id).ToArray();
            var moving = new HashSet<int>(ids);
            foreach (var g in State.Groups) if (g.Side == side) TransferOut(g, moving);
            foreach (var u in members) u.ReliefGroup = 0;
            State.Groups.Add(new SimGroup { Side = side, Slot = slot, Ids = ids,
                Roster = members.ConvertAll(PostFor), RosterRevision = revision });
        }

        // Follow an ordered formation translation, not individual pursuit or
        // the path of a wounded soldier. Record the final post once, so motion
        // between opening a confirmation sheet and submitting it is harmless.
        private void TrackFormation(SimGroup group)
        {
            if (group.Roster == null) return;
            int present = 0, redirected = 0;
            double dx = 0, dy = 0;
            foreach (var post in group.Roster)
            {
                if (post.Holder == 0 || !_byId.TryGetValue(post.Holder, out var u) ||
                    u.Hp <= 0 || u.Detached) continue;
                present++;
                bool marching = u.Waypoints.Count > u.WaypointIndex;
                var at = marching ? u.Waypoints[u.Waypoints.Count - 1] : u.Pos;
                if (marching && !at.Equals(post.Position))
                {
                    dx += at.X - post.Position.X;
                    dy += at.Y - post.Position.Y;
                    redirected++;
                }
                post.Position = at;
                post.Facing = u.FaceOnArrival ? u.DestinationFacing : u.Facing;
            }
            if (redirected == 0 || redirected != present || group.Roster.Count == group.Ids.Length) return;
            foreach (var post in group.Roster)
            {
                if (post.Holder != 0) continue;
                var at = new Vec2(post.Position.X + dx / present, post.Position.Y + dy / present);
                if (FordMapSim.IsValid(at)) post.Position = at;
            }
        }

        private void RecordVacancies()
        {
            foreach (var g in State.Groups) TrackFormation(g);
            foreach (var u in State.Units)
            {
                if (u.Hp > 0 || u.Side > 1) continue;
                foreach (var g in State.Groups)
                {
                    if (g.Side != u.Side || Array.IndexOf(g.Ids, u.Id) < 0) continue;
                    var post = g.Roster?.Find(p => p.Holder == u.Id);
                    if (post != null)
                    {
                        post.Holder = 0;
                        if (!u.Detached && u.Waypoints.Count == 0)
                        {
                            post.Position = u.Pos;
                            post.Facing = u.Facing;
                        }
                    }
                    g.Ids = Array.FindAll(g.Ids, id => id != u.Id);
                }
            }
        }

        public List<ReinforcementBalance> PreviewReinforcements(int side, int slot)
        {
            var rows = new List<ReinforcementBalance>();
            var group = SupplyGroup(side, slot);
            if (group?.Roster == null) return rows;
            var byKind = new Dictionary<string, ReinforcementBalance>();
            foreach (var post in group.Roster)
            {
                if (!byKind.TryGetValue(post.Kind, out var row))
                {
                    row = new ReinforcementBalance { Kind = post.Kind };
                    byKind.Add(post.Kind, row);
                    rows.Add(row);
                }
                row.Establishment++;
                if (post.Holder > 0) row.Active++;
            }
            foreach (var b in State.Buildings)
                if (b.Side == side && b.Hp > 0 && b.Ready)
                    foreach (var q in b.Queue)
                        if (q.ReliefGroup == slot + 1 && byKind.TryGetValue(q.Kind, out var r)) r.Training++;
            foreach (var u in State.Units)
                if (u.Side == side && u.Hp > 0 && u.ReliefGroup == slot + 1 &&
                    byKind.TryGetValue(u.Kind, out var row)) row.Waiting++;
            return rows;
        }

        // Allocate each next ticket to the producer with the earliest finish,
        // including existing work, production bonuses and faction eligibility.
        public string PreviewReplenish(int side, int slot, string kind, int count, out SimCommand plan)
        {
            plan = null;
            var request = new SimCommand { Type = CommandType.Replenish, Slot = slot, Kind = kind, Count = count };
            string error = EconomyError(side, request, out _);
            if (error != "") return error;
            var row = PreviewReinforcements(side, slot).Find(r => r.Kind == kind);
            if (row == null || row.Needed == 0) return "已满编或有在训、待接应人员";
            if (count < 1 || count > Math.Min(row.Needed, BatchSize)) return "缺额变化，请重新确认";
            var card = GetCard(State, kind);
            if (!Available(State, side, card)) return "该兵种无法招募";
            error = Budget(State.Players[side], card, false, count: count);
            if (error != "") return error;
            var sites = new List<SimBuilding>();
            var cost = new List<double>();
            var finish = new List<double>();
            foreach (var b in State.Buildings)
            {
                if (b.Side != side || !b.Ready || b.Hp <= 0 || !CanTrain(b.Kind, card) ||
                    b.Queue.Count > 0 && b.Queue[0].Blocked || PreviewTrain(side, b.Id, kind) != "") continue;
                double rate = TrainingRate(b), work = 0;
                foreach (var q in b.Queue) work += q.WorkSeconds;
                double duration = TrainingWork(b, card, State.Players[side]) / rate;
                sites.Add(b);
                cost.Add(duration);
                finish.Add(work / rate + duration);
            }
            if (sites.Count == 0) return "没有可用的招募建筑";
            var producers = new string[count];
            for (int i = 0; i < count; i++)
            {
                int best = 0;
                for (int j = 1; j < sites.Count; j++)
                    if (finish[j] < finish[best] - 1e-7) best = j;
                producers[i] = sites[best].Id;
                finish[best] += cost[best];
            }
            request.RosterRevision = SupplyGroup(side, slot).RosterRevision;
            request.SupplyBuildings = producers;
            request.OrderId = row.Needed;
            plan = request;
            return "";
        }

        private string SubmitReplenish(int side, SimCommand cmd, bool apply)
        {
            string error = PreviewReplenish(side, cmd.Slot, cmd.Kind, cmd.Count, out var fresh);
            if (error != "") return error;
            if (cmd.OrderId != fresh.OrderId || cmd.SupplyBuildings?.Length != cmd.Count)
                return "缺额变化，请重新确认";
            for (int i = 0; i < cmd.Count; i++)
                if (cmd.SupplyBuildings[i] != fresh.SupplyBuildings[i]) return "兵营分配已变化，请重新确认";
            if (!apply) return "";
            // The combined budget and every producer have just been checked in
            // this tick, so reuse normal FIFO, cancellation and refund handling.
            var card = GetCard(State, cmd.Kind);
            Budget(State.Players[side], card, true, count: cmd.Count);
            foreach (string id in fresh.SupplyBuildings)
                QueueTraining(State.Buildings.Find(b => b.Side == side && b.Id == id),
                    card, State.Players[side], 1, cmd.Slot + 1);
            return "";
        }

        private static bool CanReinforce(SimUnit u) =>
            u.Hp > u.MaxHp * .35 && !u.Detached && u.TacticalTicket == 0 && !u.Engaged && !u.Pursuing && u.Order == CommandType.Stop &&
            u.Waypoints.Count == 0 && u.Route.Count == 0 && string.IsNullOrEmpty(u.Work) && u.Load == 0;

        // Supply candidates are frozen by ID. A later death, reassignment or a
        // blocked route invalidates the offer; never pick a substitute silently.
        public SimCommand PreviewTransfer(int side, int slot, int source, HashSet<int> away = null)
        {
            var target = SupplyGroup(side, slot);
            bool receive = source == -1;
            var reserve = receive ? null : SupplyGroup(side, source);
            if (target?.Roster == null || source == slot || !receive && reserve == null) return null;
            var eligible = new List<SimUnit>();
            foreach (var u in State.Units)
                if (u.Side == side && CanReinforce(u) && away?.Contains(u.Id) != true &&
                    (receive ? u.ReliefGroup == slot + 1 :
                     u.ReliefGroup == 0 && Array.IndexOf(reserve.Ids, u.Id) >= 0)) eligible.Add(u);
            var quotas = new Dictionary<string, int>();
            foreach (var row in PreviewReinforcements(side, slot))
                quotas[row.Kind] = receive ? row.Waiting : row.Needed;
            var ids = new List<int>();
            var points = new List<Vec2>();
            var route = new List<Vec2>();
            foreach (var post in target.Roster)
            {
                if (eligible.Count == 0 || ids.Count == BatchSize) break;
                if (post.Holder > 0 || quotas[post.Kind] <= 0) continue;
                eligible.Sort((a, b) => {
                    int d = Vec2.Distance(a.Pos, post.Position).CompareTo(Vec2.Distance(b.Pos, post.Position));
                    return d == 0 ? a.Id.CompareTo(b.Id) : d;
                });
                var soldier = eligible.Find(u => u.Kind == post.Kind && ReachPost(u, post.Position, route));
                if (soldier == null) continue;
                eligible.Remove(soldier);
                ids.Add(soldier.Id);
                points.Add(post.Position);
                quotas[post.Kind]--;
            }
            if (ids.Count == 0) return null;
            return new SimCommand { Type = receive ? CommandType.Receive : CommandType.Reinforce, Slot = slot,
                RosterRevision = target.RosterRevision, UnitIds = ids.ToArray(), SourceGroup = source,
                Points = points.ToArray() };
        }

        private bool ReachPost(SimUnit u, Vec2 at, List<Vec2> route) =>
            CanStand(u, at) && PlanMarch(u, at, route, true) && route.Count > 0 && route[route.Count - 1].Equals(at);

        private string SupplyAction(int side, SimCommand cmd, bool apply)
        {
            var target = SupplyGroup(side, cmd.Slot);
            if (target?.Roster == null || target.RosterRevision != cmd.RosterRevision)
                return "编队已变化，请重新选择";
            if (!apply && State.PendingOrders.Exists(e => e.Side == side && e.Command.Slot == cmd.Slot &&
                    SupplyOrder(e.Command.Type))) return "该队已有申请，请等待执行";
            if (cmd.Type == CommandType.Replenish) return SubmitReplenish(side, cmd, apply);
            bool receive = cmd.Type == CommandType.Receive;
            var source = SupplyGroup(side, cmd.SourceGroup);
            if (cmd.UnitIds == null || cmd.UnitIds.Length < 1 || cmd.UnitIds.Length > BatchSize ||
                cmd.Points?.Length != cmd.UnitIds.Length || (!receive && (source == null || source == target)))
                return "请选择可用的补员";
            if (apply)
            {
                // Earlier orders in this tick may already have moved the gap.
                // The battle index is built later and may be empty after load.
                IndexTroops();
                TrackFormation(target);
            }
            var quota = new Dictionary<string, int>();
            foreach (var row in PreviewReinforcements(side, cmd.Slot))
                quota[row.Kind] = receive ? row.Waiting : row.Needed;
            var ids = new HashSet<int>();
            var posts = new HashSet<FormationPost>();
            var route = new List<Vec2>();
            var assignments = new List<(SimUnit soldier, FormationPost post)>();
            for (int i = 0; i < cmd.UnitIds.Length; i++)
            {
                int id = cmd.UnitIds[i];
                var u = State.Units.Find(unit => unit.Side == side && unit.Id == id);
                if (!ids.Add(id) || u == null || !CanReinforce(u) ||
                    (receive ? u.ReliefGroup != cmd.Slot + 1 :
                     u.ReliefGroup != 0 || Array.IndexOf(source.Ids, id) < 0))
                    return "预备人员已变化，请重新选择";
                var post = target.Roster.Find(p => p.Holder == 0 && p.Kind == u.Kind &&
                    p.Position.Equals(cmd.Points[i]) && !posts.Contains(p));
                if (post == null || quota[u.Kind]-- <= 0) return "缺额变化，请重新确认";
                if (!ReachPost(u, post.Position, route)) return "路线受阻，保留原令";
                posts.Add(post);
                assignments.Add((u, post));
            }
            if (!apply) return "";
            if (!receive) TransferOut(source, ids);
            foreach (var (u, post) in assignments)
            {
                post.Holder = u.Id;
                u.ReliefGroup = 0;
                ResetOrder(u);
                u.Order = CommandType.Guard;
                u.Waypoints.Add(post.Position);
                u.FaceOnArrival = true;
                u.DestinationFacing = post.Facing;
            }
            target.Ids = target.Roster.FindAll(p => p.Holder > 0).ConvertAll(p => p.Holder).ToArray();
            target.RosterRevision++;
            return "";
        }
    }
}
