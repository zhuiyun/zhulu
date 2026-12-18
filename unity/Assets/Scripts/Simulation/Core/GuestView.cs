using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // All wire values must agree with the lobby before they are used as
        // array indices, map selectors or the local view's team assignment.
        public static bool ValidRoom(MatchConfig room) => room?.AiMask == 0 && ValidRoomSettings(room);

        private static bool ValidRoomSettings(MatchConfig room, bool grandBattle = false)
        {
            if (room.Front || room.LayoutVersion != CurrentLayoutVersion ||
                !Enum.IsDefined(typeof(MatchMode), room.Mode) || !Enum.IsDefined(typeof(MapKind), room.Map) ||
                !Enum.IsDefined(typeof(Era), room.Era) || room.Factions?.Length != 2 ||
                room.Defender < 0 || room.Defender > 1 || room.Difficulty < 0 || room.Difficulty > 2 ||
                room.Personality < 0 || room.Personality > 7 || room.Factions[0] == room.Factions[1]) return false;
            if (Array.IndexOf(RealmState.Nations, room.Factions[0]) < 0 ||
                Array.IndexOf(RealmState.Nations, room.Factions[1]) < 0) return false;
            return grandBattle || room.InitialArmy is 2 or 6 or 12 or 36 or 60 ||
                room.Mode == MatchMode.Lords && room.InitialArmy == 4;
        }

        public static bool SameRoom(MatchConfig room, MatchConfig next) =>
            ValidRoom(room) && ValidRoom(next) && SameRoomSettings(room, next);

        private static bool SameRoomSettings(MatchConfig room, MatchConfig next) =>
            room.Seed == next.Seed && room.Map == next.Map &&
            room.Mode == next.Mode && room.Era == next.Era && room.InitialArmy == next.InitialArmy &&
            room.Defender == next.Defender && room.Difficulty == next.Difficulty && room.Personality == next.Personality &&
            room.Factions[0] == next.Factions[0] && room.Factions[1] == next.Factions[1];

        private static bool ValidRuins(SimState state)
        {
            if (state.Ruins == null || state.Ruins.Count > SimRuin.Capacity) return false;
            long previous = 0;
            foreach (var r in state.Ruins)
            {
                if (r == null || string.IsNullOrEmpty(r.Id) || r.Id.Length > 64 ||
                    r.Tick < previous || r.Tick > state.Tick || state.Tick - r.Tick >= SimRuin.LifetimeTicks ||
                    r.Side < 0 || r.Side > 1 || r.Level < 1 || r.Level > 3 ||
                    r.QuarterTurns < 0 || r.QuarterTurns > 3 || !FordMapSim.IsValid(r.Pos) ||
                    r.Kind == "trap" || r.Kind != "base" && Array.IndexOf(FordEconomySim.BuildableKinds, r.Kind) < 0)
                    return false;
                previous = r.Tick;
            }
            return true;
        }

        public static bool ValidGuestView(SimState view, MatchConfig room, long previousTick)
        {
            if (view == null || view.SpectatorMask != 0 || !SameRoom(room, view.Config) ||
                !ValidWireState(view, room, previousTick)) return false;
            if (view.PendingOrders?.Count != 0 || view.CommandLog?.Count != 0 || view.PreviousOrders?.Count != 0 ||
                view.AiMemory?.Count != 0 || !ValidGuestGroups(view)) return false;
            foreach (var e in view.Events) if (e.Side == 0) return false;
            return true;
        }

        // Only the player's wing and recruiting tags travel with their units.
        // Pending maneuvers, per-side counters and undo snapshots stay on the host.
        private static bool PrivateOrders(SimUnit u) =>
            u.Detached || u.CrossingOrder || u.ReliefGroup != 0 || u.TacticalTicket != 0 || u.RallyWing != 0 ||
            u.RallyTarget.X != 0 || u.RallyTarget.Y != 0;

        private static bool ValidGuestGroups(SimState view)
        {
            if (view.Groups.Count == 0) return true;
            if (view.Groups.Count > 10) return false;
            var friendly = new Dictionary<int, string>();
            foreach (var u in view.Units)
                if (u.Side == 1 && u.Hp > 0) friendly[u.Id] = u.Kind;
            int slots = 0;
            var members = new HashSet<int>();
            foreach (var g in view.Groups)
            {
                if (g == null || g.Side != 1 || g.Slot < 0 || g.Slot > 9 ||
                    (slots & (1 << g.Slot)) != 0 || g.RosterRevision < 0 || g.Ids == null) return false;
                slots |= 1 << g.Slot;
                members.Clear();
                foreach (int id in g.Ids)
                    if (!friendly.ContainsKey(id) || !members.Add(id)) return false;
                if (g.Roster == null) continue; // Legacy ID-only groups are migrated on restore.
                foreach (var post in g.Roster)
                    if (post == null || post.Kind == null || !FordEconomySim.Catalog.ContainsKey(post.Kind) ||
                        !FordMapSim.IsValid(post.Position) || double.IsNaN(post.Facing) || double.IsInfinity(post.Facing) ||
                        post.Holder != 0 && (!members.Remove(post.Holder) || friendly[post.Holder] != post.Kind))
                        return false;
                if (members.Count != 0) return false;
            }
            return true;
        }

        private static bool ValidWireState(SimState view, MatchConfig room, long previousTick)
        {
            if (view.Version != 1 || view.TacticalWaits?.Count != 0 || view.LastTacticalTicket?.Length != 2 ||
                view.LastTacticalTicket[0] != 0 || view.LastTacticalTicket[1] != 0 ||
                view.Tick < 0 || view.Tick < previousTick || view.Winner < -2 || view.Winner > 1 ||
                view.Players?.Length != 2 || view.Score?.Length != 2 || view.Points?.Count != 3 ||
                view.Events == null || view.Units == null || view.Buildings == null || !ValidRuins(view) ||
                view.Groups == null || view.Camps == null || view.Carts == null || view.Resources == null ||
                view.ExploredBits?.Length != 2 * VisionWords) return false;
            for (int side = 0; side < 2; side++)
            {
                var p = view.Players[side];
                if (p == null || p.Side != side || p.Level < 1 || p.Level > 3 || p.Faction != room.Factions[side] ||
                    !(p.Food >= 0 && p.Food <= double.MaxValue && p.Metal >= 0 && p.Metal <= double.MaxValue) ||
                    p.Techs == null || p.SupplyDebt < 0 || p.SupplyPenalty < 0 || p.SupplyPenalty > 750) return false;
            }
            foreach (var point in view.Points)
                if (point == null || !FordMapSim.IsValid(point.Pos) || point.Owner < -1 || point.Owner > 1) return false;
            foreach (var u in view.Units)
                if (u == null || u.Id < 1 || u.Side < 0 || u.Side > 2 || !FordMapSim.IsValid(u.Pos) ||
                    u.Kind == null || !FordEconomySim.Catalog.ContainsKey(u.Kind) ||
                    !(u.MaxHp > 0 && u.Hp >= 0 && u.Hp <= u.MaxHp && u.MaxHp <= double.MaxValue) ||
                    double.IsNaN(u.Facing) || double.IsInfinity(u.Facing) ||
                    u.Route == null || u.Waypoints == null || u.ReliefGroup < 0 || u.ReliefGroup > 10 ||
                    u.TacticalTicket < 0 || u.RallyWing < 0 || u.RallyWing > 3 ||
                    u.RallyWing > 0 && u.TacticalTicket == 0 || !FordMapSim.IsValid(u.RallyTarget) ||
                    u.Side != 1 && PrivateOrders(u)) return false;
            foreach (var b in view.Buildings)
            {
                if (b == null || string.IsNullOrEmpty(b.Id) || b.Side < 0 || b.Side > 1 || b.Queue == null ||
                    !FordMapSim.IsValid(b.Pos) || b.Kind == null ||
                    b.QuarterTurns < 0 || b.QuarterTurns > 3 || b.GateLocked && b.Kind != "gate" ||
                    (b.Kind != "base" && Array.IndexOf(FordEconomySim.BuildableKinds, b.Kind) < 0) ||
                    !(b.MaxHp > 0 && b.Hp >= 0 && b.Hp <= b.MaxHp && b.MaxHp <= double.MaxValue)) return false;
                foreach (var q in b.Queue)
                    if (b.Side != 1 || q == null || q.Kind == null || !FordEconomySim.Catalog.ContainsKey(q.Kind) ||
                        q.ReliefGroup < 0 || q.ReliefGroup > 10) return false;
            }
            foreach (var c in view.Carts) if (c == null || !FordMapSim.IsValid(c.Pos)) return false;
            foreach (var c in view.Camps) if (c == null || !FordMapSim.IsValid(c.Pos)) return false;
            foreach (var r in view.Resources) if (r == null || !FordMapSim.IsValid(r.Pos)) return false;
            foreach (var e in view.Events) if (e == null || !FordMapSim.IsValid(e.Pos)) return false;
            return true;
        }

        private static bool ValidSupplyFields(SimCommand cmd)
        {
            if (cmd.RosterRevision < 0) return false;
            if (cmd.Type == CommandType.Replenish)
            {
                if (cmd.Count < 1 || cmd.SupplyBuildings?.Length != cmd.Count || cmd.OrderId <= 0) return false;
                foreach (string id in cmd.SupplyBuildings)
                    if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            }
            else if (cmd.SupplyBuildings?.Length > 0) return false;
            if (cmd.Type == CommandType.Reinforce)
                return cmd.SourceGroup >= 0 && cmd.SourceGroup <= 9 && cmd.SourceGroup != cmd.Slot;
            return cmd.Type != CommandType.Receive || cmd.SourceGroup == -1;
        }

        public string SubmitGuest(SimCommand cmd)
        {
            const int guest = 1;
            const string invalid = "指令无效";
            const string unavailable = "目标不可用";
            if (!ValidRoom(State?.Config) || cmd == null || !ValidInput(cmd) || !ValidSupplyFields(cmd) ||
                cmd.Kind?.Length > 32 || cmd.BuildingId?.Length > 64 || cmd.OrderId < 0) return invalid;
            // Treat stale/hidden IDs alike. A guessed ID must not reveal whether
            // an unseen soldier is alive, or disclose a hidden convoy's route.
            if (cmd.UnitIds?.Length > 0)
            {
                var missing = new HashSet<int>(cmd.UnitIds);
                if (missing.Count != cmd.UnitIds.Length) return invalid;
                foreach (var u in State.Units)
                    if (u.Side == guest && u.Hp > 0) missing.Remove(u.Id);
                if (missing.Count > 0) return unavailable;
            }
            if (cmd.Type == CommandType.Gather &&
                !State.Resources.Exists(r => r.Id == cmd.TargetId && IsVisible(guest, r.Pos))) return unavailable;
            if (cmd.Type == CommandType.Convoy &&
                !State.Carts.Exists(c => c.Id == cmd.TargetId && (c.Owner == guest || IsVisible(guest, c.Pos)))) return unavailable;
            if (cmd.Type == CommandType.Station && (cmd.Slot < 0 || cmd.Slot >= State.Points.Count ||
                State.Points[cmd.Slot].Active != guest && !IsVisible(guest, State.Points[cmd.Slot].Pos))) return unavailable;
            return Submit(guest, cmd);
        }

        // A transient projection, consumed synchronously before the next step.
        // Never serialize the host's full save file for the remote player.
        public SimState GuestView()
        {
            const int guest=1;
            var s=State;
            var view=new SimState {
                Config=s.Config, Tick=s.Tick, Winner=s.Winner, ResultReason=s.ResultReason,
                EventId=s.EventId, Score=s.Score,
                Players=new[]{new PlayerState{Side=0,Faction=s.Players[0].Faction},s.Players[guest]}
            };
            Array.Copy(s.ExploredBits,VisionWords,view.ExploredBits,VisionWords,VisionWords);
            foreach(var point in s.Points)
            {
                // Objectives have public locations and ownership. Contest progress
                // and current occupation are private outside the guest's vision.
                view.Points.Add(IsVisible(guest,point.Pos) ? point : new SimPoint {
                    Name=point.Name,Pos=point.Pos,Owner=point.Owner,
                    Active=point.Active==guest ? guest : -1,
                    FlagSide=point.FlagSide==guest ? guest : -1,FlagUntil=point.FlagSide==guest ? point.FlagUntil : 0
                });
            }
            foreach(var g in s.Groups) if(g.Side==guest) view.Groups.Add(g);
            foreach(var ev in s.Events)
            {
                if(ev.Side==guest || ev.Side<0 && IsVisible(guest,ev.Pos)) view.Events.Add(ev);
                else if(ev.Side<0) view.Events.Add(new SimEvent {
                    Id=ev.Id, Side=ev.Side, Tick=ev.Tick, Code=ev.Code, Text=ev.Text, Pos=new Vec2(42,25)
                });
            }
            foreach(var c in s.Carts) if(c.Owner==guest || IsVisible(guest,c.Pos)) view.Carts.Add(c);
            foreach(var c in s.Camps) if(IsVisible(guest,c.Pos)) view.Camps.Add(c);
            foreach(var r in s.Resources) if(IsVisible(guest,r.Pos)) view.Resources.Add(r);
            foreach(var r in s.Ruins) if(r.Side==guest || IsVisible(guest,r.Pos)) view.Ruins.Add(r);
            foreach(var u in s.Units)
            {
                if(u.Side==guest) view.Units.Add(u);
                else if(IsVisible(guest,u.Pos))
                {
                    // A visible shooter is not permission to disclose a target in fog.
                    bool shot=u.FiredAt>0 && s.Tick-u.FiredAt<=20 && IsVisible(guest,u.AttackPoint);
                    view.Units.Add(new SimUnit {
                        Id=u.Id, Side=u.Side, Name=u.Name, Kind=u.Kind, Role=u.Role, MarchRole=u.Role,
                        Pos=u.Pos, Facing=u.Facing, Hp=u.Hp, MaxHp=u.MaxHp, Engaged=u.Engaged,
                        LastCombatTick=u.Engaged ? u.LastCombatTick : -100, CampId=u.CampId,
                        NextAttackTick=u.Engaged ? u.NextAttackTick : 0, MovedAt=u.MovedAt,
                        Stationary=u.Stationary, RunUp=u.RunUp, Reach=u.Reach,
                        FiredAt=shot ? u.FiredAt : 0, AttackPoint=shot ? u.AttackPoint : default
                    });
                }
            }
            foreach(var b in s.Buildings)
            {
                if(b.Side==guest) view.Buildings.Add(b);
                else if(IsVisible(guest,b.Pos))
                {
                    if(b.Kind=="base") view.Players[0].Level=s.Players[0].Level;
                    view.Buildings.Add(new SimBuilding {
                        Id=b.Id, Side=b.Side, Kind=b.Kind, Pos=b.Pos, Hp=b.Hp, MaxHp=b.MaxHp,
                        Ready=b.Ready, Progress=b.Progress, Level=b.Level,
                        QuarterTurns=b.QuarterTurns, GateLocked=b.GateLocked
                    });
                }
            }
            return view;
        }
    }
}
