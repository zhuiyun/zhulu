using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class SimState
    {
        // Set locally from the negotiated perspective, never accepted from JSON
        // or persisted in an existing player's save. 0 = regular simulation.
        [NonSerialized] public int SpectatorMask;
    }

    public sealed partial class FordGameHost
    {
        // A tactical AI exhibition. Normal LAN player rooms keep their army limits.
        public const int GrandArmy = 200;
        public static MatchConfig GrandBattle() => new MatchConfig {
            Map = MapKind.Plateau, Mode = MatchMode.Base, Seed = 2720, Era = Era.Kingdom,
            InitialArmy = GrandArmy, Personality = 4, Difficulty = 1, Defender = 1,
            LayoutVersion = CurrentLayoutVersion, AiMask = 3,
            Factions = new[] { RealmState.Nations[0], RealmState.Nations[1] }
        };

        public static bool IsGrandBattle(MatchConfig room) =>
            room != null && room.AiMask == 3 && room.InitialArmy == GrandArmy &&
            room.Mode == MatchMode.Base && room.Map == MapKind.Plateau && room.Era == Era.Kingdom;

        public static bool ValidSpectatorRoom(MatchConfig room) =>
            room != null && (room.AiMask == 0 || room.AiMask == 3) &&
            room.FrontAttack == 0 && room.FrontDefense == 0 && ValidRoomSettings(room, IsGrandBattle(room));

        public static bool SameSpectatorRoom(MatchConfig a, MatchConfig b) =>
            ValidSpectatorRoom(a) && ValidSpectatorRoom(b) && a.AiMask == b.AiMask && SameRoomSettings(a, b);

        private static int ViewMask(int perspective) => perspective switch { -1 => 3, 0 => 1, 1 => 2, _ => 0 };

        private static MatchConfig PublicRoom(MatchConfig room) => new MatchConfig {
            Map = room.Map, Era = room.Era, Mode = room.Mode, Seed = room.Seed, InitialArmy = room.InitialArmy,
            LayoutVersion = room.LayoutVersion, Difficulty = room.Difficulty, Personality = room.Personality,
            Defender = room.Defender, AiMask = room.AiMask, Factions = (string[])room.Factions.Clone()
        };

        // Use the same map/LOS algorithm for sender and recipient. In particular,
        // a trap can grant sight in a playable match but must not become an
        // invisible camera in a spectator frame. Cache map geometry, not frames.
        [ThreadStatic] private static FordGameHost _sightProbe;
        [ThreadStatic] private static MatchConfig _sightRoom;

        private static int[] ProjectedSight(SimState state, int mask)
        {
            var probe = _sightProbe ??= new FordGameHost();
            if (!SameSpectatorRoom(_sightRoom, state.Config))
            {
                var c = state.Config;
                probe.Map.Configure(c.Map, c.Seed, c.Era, c.LayoutVersion);
                probe._views.Clear();
                _sightRoom = PublicRoom(c);
            }
            probe.State = state;
            try { probe.CalculateVision(mask); return probe._visible; }
            finally { probe.State = null; }
        }

        // Only completed, publicly displayable actions. Never forward rejection
        // reasons, queued orders, hidden traps or private account/economy messages.
        private static bool PublicEvent(SimEvent e, int perspective) =>
            e != null && e.Side >= -1 && e.Side <= 1 &&
            (perspective == -1 || e.Side == -1 || e.Side == perspective) &&
            (e.Code is "capture" or "trade" or "result" or "scenario" or "wave" or "flag" or
                "built" or "upgraded" or "trained" or "lost" or "supply") &&
            !string.IsNullOrEmpty(e.Text) && e.Text.Length <= 256 && !e.Text.Contains("陷阱") &&
            FordMapSim.IsValid(e.Pos);

        public bool SpectatorEventVisible(SimEvent e, int perspective)
        {
            int allowed = State?.SpectatorMask ?? 0;
            return State != null && ViewMask(perspective) != 0 &&
                (allowed == 0 || allowed == 3 || allowed == ViewMask(perspective)) &&
                PublicEvent(e, perspective) && (perspective == -1 || IsVisible(perspective, e.Pos));
        }

        // A detached, display-only frame. Never pass model references to a
        // transport queue: Restore, UI changes or a later Step must not alias it.
        public SimState SpectatorView(int perspective)
        {
            var s = State;
            int mask = ViewMask(perspective);
            if (mask == 0 || s == null || s.SpectatorMask != 0 || !ValidSpectatorRoom(s.Config)) return null;
            bool all = perspective == -1;
            // One pass over traps, even with many archers. Neither the worker's
            // animation nor a missile endpoint should identify a concealed site.
            HashSet<Vec2> trapPositions = null;
            HashSet<string> trapIds = null;
            bool privateSight = false;
            foreach (var b in s.Buildings)
            {
                if (b.Kind != "trap") continue;
                (trapPositions ??= new HashSet<Vec2>()).Add(b.Pos);
                (trapIds ??= new HashSet<string>()).Add(b.Id);
                if (b.Side == perspective) privateSight = true;
            }
            var sight = privateSight ? ProjectedSight(s, mask) : _visible;
            bool Seen(Vec2 p) => all || TestBit(sight, perspective, p);
            var v = new SimState {
                SpectatorMask = mask, Config = PublicRoom(s.Config), Tick = s.Tick, Score = (int[])s.Score.Clone(),
                Winner = s.Winner, ResultReason = s.Winner == -2 ? null : s.ResultReason
            };
            for (int side = 0; side < 2; side++)
            {
                var player = s.Players[side];
                var copy = v.Players[side] = new PlayerState { Side = side, Faction = player.Faction };
                if (!all && side != perspective) continue;
                Array.Copy(s.ExploredBits, side * VisionWords, v.ExploredBits, side * VisionWords, VisionWords);
                copy.Food = player.Food;
                copy.Metal = player.Metal;
                copy.Level = player.Level;
                copy.Cleared = player.Cleared;
                copy.SupplyDebt = player.SupplyDebt;
                copy.SupplyPenalty = player.SupplyPenalty;
            }
            foreach (var p in s.Points)
            {
                // Locations and ownership are public. A fight or a flag on an
                // unseen objective is not, even if the tile was once explored.
                var copy = new SimPoint { Name = p.Name, Pos = p.Pos, Owner = p.Owner };
                if (Seen(p.Pos))
                {
                    copy.Active = p.Active;
                    copy.Progress = p.Progress;
                    copy.Challenger = p.Challenger;
                    copy.Contested = p.Contested;
                    copy.FlagSide = p.FlagSide;
                    copy.FlagUntil = p.FlagUntil;
                }
                v.Points.Add(copy);
            }
            foreach (var b in s.Buildings)
            {
                if (b.Hp <= 0 || b.Kind == "trap" || b.Side != perspective && !Seen(b.Pos)) continue;
                if (b.Kind == "base") v.Players[b.Side].Level = s.Players[b.Side].Level;
                v.Buildings.Add(new SimBuilding {
                    Id = b.Id, Kind = b.Kind, Pos = b.Pos, Side = b.Side, Level = b.Level,
                    Hp = b.Hp, MaxHp = b.MaxHp, Ready = b.Ready, Progress = b.Progress,
                    QuarterTurns = b.QuarterTurns, GateLocked = b.GateLocked
                });
            }
            foreach (var u in s.Units)
            {
                if (u.Hp <= 0 || !Seen(u.Pos)) continue;
                bool shot = u.FiredAt > 0 && u.FiredAt <= s.Tick && s.Tick - u.FiredAt <= 20 &&
                    Seen(u.AttackPoint) && trapPositions?.Contains(u.AttackPoint) != true;
                bool building = u.Work == "build" && trapIds?.Contains(u.BuildSite) != true;
                v.Units.Add(new SimUnit {
                    Id = u.Id, Side = u.Side, Name = u.Name, Kind = u.Kind, Role = u.Role, MarchRole = u.Role,
                    Pos = u.Pos, Facing = u.Facing, Hp = u.Hp, MaxHp = u.MaxHp, Reach = u.Reach,
                    Engaged = u.Engaged, MovedAt = u.MovedAt, Stationary = u.Stationary, Prepared = u.Prepared,
                    LastCombatTick = u.Engaged ? u.LastCombatTick : -100, NextAttackTick = u.Engaged ? u.NextAttackTick : 0,
                    FiredAt = shot ? u.FiredAt : 0, AttackPoint = shot ? u.AttackPoint : default,
                    Work = building || u.Work == "gather" ? u.Work : "", Load = u.Work == "gather" && u.Load > 0 ? 1 : 0,
                    HelpingTick = u.HelpingTick, SiegeProvisioned = u.SiegeProvisioned
                });
            }
            foreach (var r in s.Ruins)
                if (r.Kind != "trap" && Seen(r.Pos)) v.Ruins.Add(new SimRuin {
                    Id = r.Id, Kind = r.Kind, Side = r.Side, Pos = r.Pos, Tick = r.Tick,
                    Level = r.Level, QuarterTurns = r.QuarterTurns
                });
            foreach (var r in s.Resources)
                if (Seen(r.Pos)) v.Resources.Add(new SimResource { Id = r.Id, Kind = r.Kind, Pos = r.Pos, Left = r.Left });
            foreach (var c in s.Camps)
                if (Seen(c.Pos)) v.Camps.Add(new SimCamp {
                    Id = c.Id, Name = c.Name, Tier = c.Tier, Pos = c.Pos, Cleared = c.Cleared, Winner = c.Winner
                });
            foreach (var c in s.Carts)
                if (Seen(c.Pos)) v.Carts.Add(new SimCart {
                    Id = c.Id, Name = c.Name, Pos = c.Pos, Owner = c.Owner, Value = c.Value,
                    Moving = c.Moving, Contested = c.Contested, Progress = c.Progress, Challenger = c.Challenger
                });
            foreach (var e in s.Events)
            {
                if (!PublicEvent(e, perspective) || !Seen(e.Pos)) continue;
                v.EventId = e.Id;
                v.Events.Add(new SimEvent { Id = e.Id, Tick = e.Tick, Side = e.Side, Code = e.Code, Text = e.Text, Pos = e.Pos });
            }
            return v;
        }

        public static bool ValidSpectatorView(SimState view, MatchConfig room, long previousTick, int perspective)
        {
            int mask = ViewMask(perspective);
            if (view == null || mask == 0 || view.SpectatorMask != 0 && view.SpectatorMask != mask ||
                !SameSpectatorRoom(room, view.Config) || !ValidWireState(view, room, previousTick) ||
                view.PendingOrders?.Count != 0 || view.CommandLog?.Count != 0 || view.PreviousOrders?.Count != 0 ||
                view.AiMemory?.Count != 0 || view.Groups.Count != 0 || view.TrailUntil?.Length > 0 ||
                view.Seq?.Length != 2 || view.Seq[0] != 0 || view.Seq[1] != 0 ||
                view.NextUnitId != 1 || view.NextBuildingId != 1 || view.Events.Count > 100 ||
                view.ResultReason?.Length > 256 || view.Score[0] < 0 || view.Score[1] < 0) return false;

            for (int side = 0; side < 2; side++)
            {
                var p = view.Players[side];
                if (p.Techs.Count != 0 || p.Wrecks?.Count != 0 || !string.IsNullOrEmpty(p.ResearchKind) ||
                    !string.IsNullOrEmpty(p.UpgradeBranch) || p.ProductionIndex != 0) return false;
                bool explored = false;
                for (int i = side * VisionWords; i < (side + 1) * VisionWords; i++)
                    if (view.ExploredBits[i] != 0) { explored = true; break; }
                if (explored != ((mask & (1 << side)) != 0)) return false;
                if (!explored && (p.Food != 0 || p.Metal != 0 || p.Cleared != 0 || p.SupplyDebt != 0 ||
                    p.SupplyPenalty != 0 || p.Level != 1 && !view.Buildings.Exists(b => b.Side == side && b.Kind == "base")))
                    return false;
            }

            var ids = new HashSet<int>();
            foreach (var u in view.Units)
                if (!ids.Add(u.Id) || PrivateOrders(u) || u.Hp <= 0 || u.Role != FordEconomySim.Catalog[u.Kind].Role(room.Era) ||
                    u.MarchRole != u.Role || u.Order != CommandType.Stop || u.Route.Count != 0 || u.Waypoints.Count != 0 ||
                    u.Name?.Length > 64 || u.Work != "build" && u.Work != "gather" && !string.IsNullOrEmpty(u.Work) ||
                    u.TargetId != -1 || u.EnemyId != -1 || !string.IsNullOrEmpty(u.TargetBuildingId) ||
                    !string.IsNullOrEmpty(u.BuildSite) || u.ResourceId != 0 || u.LastSeen.X != 0 || u.LastSeen.Y != 0 ||
                    u.Post.X != 0 || u.Post.Y != 0 || u.FiredAt < 0 || u.FiredAt > view.Tick ||
                    !FordMapSim.IsValid(u.AttackPoint) || !(u.Reach >= 0 && u.Reach <= double.MaxValue) ||
                    u.FiredAt == 0 && (u.AttackPoint.X != 0 || u.AttackPoint.Y != 0) ||
                    u.FiredAt > 0 && view.Tick - u.FiredAt > 20) return false;
            var buildings = new HashSet<string>();
            foreach (var b in view.Buildings)
                if (b.Kind == "trap" || b.Id.Length > 64 || !buildings.Add(b.Id) || b.Hp <= 0 ||
                    b.Level < 1 || b.Level > 3 || !(b.Progress >= 0 && b.Progress <= 1) ||
                    b.Queue.Count != 0 || b.WaitingWorkers?.Count != 0 || b.HasRally || b.Rally.X != 0 ||
                    b.Rally.Y != 0 || b.NextProductionId != 1 || b.WorkerId != 0) return false;

            // Rebuild sight from authorized actors only. Explored terrain is not
            // proof that a shot, an event or a collapsing building is visible now.
            var sight = perspective == -1 ? null : ProjectedSight(view, mask);
            bool Seen(Vec2 pos) => sight == null || TestBit(sight, perspective, pos);
            foreach (var u in view.Units)
                if (!Seen(u.Pos) || u.FiredAt > 0 && !Seen(u.AttackPoint)) return false;
            foreach (var b in view.Buildings) if (b.Side != perspective && !Seen(b.Pos)) return false;
            foreach (var p in view.Points)
                if (p.Active < -1 || p.Active > 1 || p.Challenger < -1 || p.Challenger > 1 ||
                    p.FlagSide < -1 || p.FlagSide > 1 || !(p.Progress >= 0 && p.Progress <= 100) ||
                    !Seen(p.Pos) && (p.Active != -1 || p.Contested || p.Progress != 0 || p.Challenger != -1 ||
                        p.FlagSide != -1 || p.FlagUntil != 0)) return false;
            foreach (var r in view.Ruins) if (!Seen(r.Pos) || !buildings.Add(r.Id)) return false;
            foreach (var r in view.Resources) if (!Seen(r.Pos)) return false;
            foreach (var c in view.Camps) if (!Seen(c.Pos)) return false;
            foreach (var c in view.Carts)
                if (!Seen(c.Pos) || c.Owner < -1 || c.Owner > 1 || c.Lane != 0 || !(c.Progress >= 0 && c.Progress <= 100))
                    return false;
            int previousId = 0;
            foreach (var e in view.Events)
            {
                if (!PublicEvent(e, perspective) || !Seen(e.Pos) || e.Tick < 0 || e.Tick > view.Tick || e.Id <= previousId)
                    return false;
                previousId = e.Id;
            }
            if (view.EventId != previousId) return false;
            view.SpectatorMask = mask;
            return true;
        }
    }
}
