using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // The host owns the authoritative tick. No Unity time, input or random source
    // is consulted here; every mutable gameplay field lives in SimState.
    public sealed partial class FordGameHost
    {
        public const double StepSeconds = 0.1;
        public const int CurrentLayoutVersion = 2;
        public SimState State { get; private set; }
        public FordMapSim Map { get; } = new FordMapSim();

        public void CreateMatch(MatchConfig config)
        {
            config ??= new MatchConfig();
            config.LayoutVersion = CurrentLayoutVersion;
            State = new SimState { Config = config };
            Map.Configure(config.Map, config.Seed, config.Era, config.LayoutVersion);
            SetHomes(RollWestHome(config));
            _views.Clear();
            string[] names = { "北渡", "中枢", "南渡" };
            for (int i = 0; i < 3; i++)
                State.Points.Add(new SimPoint { Name = names[i], Pos = Map.Objective(i) });

            bool lords = !config.Front && config.Mode == MatchMode.Lords;
            for (int side = 0; side < 2; side++)
            {
                State.Players[side] = new PlayerState {
                    Side = side,
                    Faction = config.Factions != null && config.Factions.Length > side ? config.Factions[side] : (side == 0 ? "河冠" : "长原"),
                    Food = lords ? 330 : config.Front ? 260 : FordEconomySim.OpeningFood(config.Era, config.InitialArmy),
                    Metal = lords ? 100 : 80,
                    Level = lords ? 1 : config.InitialArmy >= 12 ? 3 : config.InitialArmy >= 6 ? 2 : 1
                };

                CreateStronghold(side, "base", Home(side));
                if (!lords && !config.Front)
                {
                    CreateStronghold(side, "camp", Plots(side, false)[0]);
                    if (config.InitialArmy >= 36)
                    {
                        foreach (var ore in Plots(side, true)) CreateStronghold(side, "mine", ore);
                        PlantStartingFarms(side, FordEconomySim.OpeningFarms(config.Era, config.InitialArmy));
                    }
                }
                int count = config.Front ? (side == 0 ? config.FrontAttack : config.FrontDefense) : lords ? 4 : config.InitialArmy;
                SpawnArmy(side, count, lords);
            }
            if (config.Front) SeedFrontGroups(config.FrontAssignments);
            else InitEconomy();
            InitScenario();
            RefreshVision();
        }

        public void Restore(SimState state)
        {
            if (state?.Config == null || state.Players == null || state.Players.Length != 2)
                throw new ArgumentException("无效战局");
            MatchConfig previous = State?.Config;
            State = state;
            // Older save files have no destruction history.
            if (!ValidRuins(state)) state.Ruins = new List<SimRuin>();
            RestoreSiegeSupply();
            RestoreRosters();
            // Bases in the snapshot are authoritative, even on older fixed-start
            // saves. A LAN guest sees its own base while the other is in fog.
            foreach (var b in state.Buildings)
                if (b.Kind == "base") { SetHomes(Mirror(b.Side, b.Pos)); break; }
            // Older saves predate stable order IDs. Keep their FIFO positions
            // for pending legacy commands and give new UI actions stable IDs.
            foreach (var b in State.Buildings)
            {
                if (b.Level < 1) b.Level = 1;
                if (b.NextProductionId > 1) continue;
                b.NextProductionId = 1;
                foreach (var q in b.Queue) q.Id = b.NextProductionId++;
            }
            if (previous == null || previous.Seed != state.Config.Seed || previous.Map != state.Config.Map ||
                previous.Era != state.Config.Era || previous.LayoutVersion != state.Config.LayoutVersion)
            {
                Map.Configure(state.Config.Map, state.Config.Seed, state.Config.Era, state.Config.LayoutVersion);
                _views.Clear();
            }
            RefreshVision();
        }

        readonly Vec2[] _homes = new Vec2[2];
        readonly Vec2[][] _deposits = new Vec2[2][], _pads = new Vec2[2][];

        static Vec2 Mirror(int side, Vec2 west) =>
            side == 0 ? west : new Vec2(FordMapSim.Width - 1 - west.X, west.Y);

        // The outer 18 columns are dry on every map. Keep the whole castle
        // footprint off the three road bands and mirror both approaches.
        public static Vec2 RollWestHome(MatchConfig config)
        {
            int slot = (int)(SquadRoll(config.Seed, 7829 + (int)config.Map) % 72);
            int y = 12 + slot % 9;
            return new Vec2(6 + slot / 18, slot % 18 < 9 ? y : 50 - y);
        }

        void SetHomes(Vec2 west)
        {
            if (_pads[0] != null && _homes[0].Equals(west)) return;
            int inward = west.Y < 25 ? 1 : -1;
            int row = Math.Abs(west.Y - 25) <= 7 ? -5 * inward : 5 * inward;
            for (int side = 0; side < 2; side++)
            {
                _homes[side] = Mirror(side, west);
                if (west.Equals(new Vec2(6,25)))
                {
                    _pads[side] = FordEconomySim.Plots(side, false);
                    _deposits[side] = FordEconomySim.Plots(side, true);
                    continue;
                }
                Vec2 Offset(int dx, int dy) => Mirror(side, new Vec2(west.X + dx, west.Y + dy));
                _pads[side] = new[] { Offset(5,row), Offset(0,row), Offset(8,0),
                    Offset(0,-row), Offset(5,-row), Offset(8,-row) };
                _deposits[side] = new[] { Offset(-2,9*inward), Offset(6,17*inward) };
            }
        }

        public Vec2 Home(int side) => _homes[side];
        public Vec2[] Plots(int side, bool mines) => (mines ? _deposits : _pads)[side];

        private void SpawnArmy(int side, int count, bool lords)
        {
            var roster = FordEconomySim.Roster;
            var occupied = new HashSet<int>();
            // Resolve collisions in the same left-bank coordinates for both
            // armies. Otherwise tie-breaking in SnapToLand favors one flank.
            foreach (var b in State.Buildings)
            {
                if (b.Side != side) continue;
                Vec2 center = Mirror(side, b.Pos);
                for (int dx = -3; dx <= 3; dx++)
                for (int dy = -3; dy <= 3; dy++)
                {
                    Vec2 point = new Vec2(center.X + dx, center.Y + dy);
                    if (Vec2.Distance(point, center) < FordEconomySim.BuildRadius(b.Kind) + .6)
                        occupied.Add(FordMapSim.Index(point));
                }
            }
            int width = lords ? 4 : Math.Min(29, Math.Max(4, (int)Math.Ceiling(Math.Sqrt(2.0 * count))));
            for (int i = 0; i < count; i++)
            {
                int row = i / width;
                int n = Math.Min(count - row * width, width);
                double x = Home(0).X + (lords ? 3.5 : 8 - (row % 10) * 1.42);
                double y = Home(0).Y + ((i % width) - (n - 1) * 0.5) * 1.5;
                string kind = lords ? "builder" : roster[i % roster.Length];
                if(State.Config.Front){var army=side==0?State.Config.FrontKinds:State.Config.EnemyKinds;
                    if(army!=null&&i<army.Length)kind=army[i];else if(kind=="builder"||kind=="gunboat")kind="guard";}
                var neutral=State.Config.Front && side==1 && State.Config.NeutralSite>0
                    ? WorldNeutrals.Defender((WorldSite)(State.Config.NeutralSite-1),i) : NeutralRole.None;
                if(neutral!=NeutralRole.None) kind=WorldNeutrals.Card(neutral);
                UnitRole role = FordEconomySim.GetCard(State, kind).Role(State.Config.Era);
                Vec2 pos = Map.SnapToLand(new Vec2(x,y), role, State.Tick, occupied);
                occupied.Add(FordMapSim.Index(pos));
                var soldier=SpawnUnit(side, kind, Mirror(side, pos));
                soldier.Neutral=neutral;
                if(neutral!=NeutralRole.None) soldier.Name=WorldNeutrals.Title(neutral);
            }
        }

        public SimUnit SpawnUnit(int side, string kind, Vec2 pos)
        {
            UnitCard card = FordEconomySim.GetCard(State, kind) ?? FordEconomySim.Catalog["guard"];
            UnitRole role = card.Role(State.Config.Era);
            if (role == UnitRole.Boat && !Map.HasWater)
                throw new InvalidOperationException("当前地图没有水路");
            Vec2 spawn = Map.SnapToLand(pos, role, State.Tick);
            if (role == UnitRole.Boat && !Map.CanWalk(spawn.X,spawn.Y,role,State.Tick))
                throw new InvalidOperationException("当前地图没有可用水路");
            var unit = new SimUnit {
                Id = State.NextUnitId++, Side = side, Kind = card.Kind, Name = card.Name(State.Config.Era),
                Role = role, MarchRole = role, Pos = spawn, Post = role == UnitRole.Boat ? spawn : pos,
                Facing = side == 1 ? Math.PI : 0, Hp = card.MaxHp, MaxHp = card.MaxHp,
                Reach = role == UnitRole.Boat ? 7.5 : kind == "crossbow" ? 8 : role == UnitRole.Bow ? 7 :
                    card.BaseKind == "breaker" ? 9 : card.BaseKind == "pike" ? 2.1 : 1.6
            };
            State.Units.Add(unit);
            return unit;
        }

        private void PlantStartingFarms(int side, int remaining)
        {
            // Search in west-bank coordinates to keep identical plots for both sides.
            // These cells are inside the dry 18-column starting area on every map.
            var west = Home(0);
            for (int radius = 5; remaining > 0 && radius <= 15; radius++)
            for (int dx = -radius; remaining > 0 && dx <= radius; dx++)
            for (int dy = -radius; remaining > 0 && dy <= radius; dy++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                var cell = new Vec2(west.X + dx, west.Y + dy);
                if (cell.X < 2 || cell.X > 16 || cell.Y < 2 || cell.Y > 48) continue;
                if (Math.Abs(cell.Y - 7) <= 2 || Math.Abs(cell.Y - 25) <= 2 || Math.Abs(cell.Y - 43) <= 2) continue;
                Vec2 pos = Mirror(side, cell);
                if (State.Buildings.Exists(b => Overlap(pos, "farm", b))) continue;
                CreateStronghold(side, "farm", pos, 3);
                remaining--;
            }
        }

        private void CreateStronghold(int side, string kind, Vec2 pos, int level = 1)
        {
            double hp = FordEconomySim.Cost[kind].MaxHp * (1 + .25 * (level - 1));
            State.Buildings.Add(new SimBuilding {
                Id = "b" + State.NextBuildingId++, Side = side, Kind = kind,
                Pos = pos, Hp = hp, MaxHp = hp, Ready = true, Progress = 1, Level = level
            });
        }

        public void Emit(int side, string code, string text, Vec2 pos)
        {
            if (State.Events.Count >= 100) State.Events.RemoveAt(0);
            State.Events.Add(new SimEvent {
                Id = ++State.EventId, Side = side, Tick = State.Tick, Code = code, Text = text, Pos = pos
            });
        }

        public string Submit(int side, SimCommand command)
        {
            if (State == null || State.Winner != -2 || side < 0 || side > 1 || command == null)
                return "指令无效";
            if (command.Type == CommandType.Undo) return UndoOrder(side);
            if (State.PendingOrders.Count >= 40) return "命令队列已满";
            if (!ValidInput(command)) return "指令内容无效";
            bool economy = FordEconomySim.IsEconomy(command.Type);
            if (economy && State.Config.Front) return "接管战场不能生产建造";
            string error = economy ? CheckEconomy(side, command) : CheckOrder(side, command);
            if (!string.IsNullOrEmpty(error)) return error;
            State.PendingOrders.Add(new OrderedCommand {
                Side = side, Seq = ++State.Seq[side], Tick = State.Tick + 1, Command = command.Copy()
            });
            return string.Empty;
        }

        public void Step()
        {
            if (State == null || State.Winner != -2) return;
            State.Tick++;
            // Entries are chronological. Trim an expired prefix once per tick,
            // including when an entire wall line crumbles on the same tick.
            int expired = 0;
            while (expired < State.Ruins.Count && State.Tick - State.Ruins[expired].Tick >= SimRuin.LifetimeTicks)
                expired++;
            if (expired > 0) State.Ruins.RemoveRange(0, expired);
            for (int i = 0; i < State.PendingOrders.Count;)
            {
                OrderedCommand entry = State.PendingOrders[i];
                if (entry.Tick > State.Tick) { i++; continue; }
                State.PendingOrders.RemoveAt(i);
                var cmd = entry.Command;
                string error = FordEconomySim.IsEconomy(cmd.Type) ? ExecuteEconomy(entry.Side, cmd) : ExecuteOrder(entry.Side, cmd, true);
                if (!string.IsNullOrEmpty(error)) Emit(entry.Side, "rejected", error, Home(entry.Side));
                if (State.CommandLog.Count >= 256) State.CommandLog.RemoveAt(0);
                State.CommandLog.Add(entry);
            }
            StepTactics();
            StepBattle();
            StepObjectives();
            if (!State.Config.Front) StepEconomy();
            if (State.Groups.Count > 0) RecordVacancies();
            State.Units.RemoveAll(u => u.Hp <= 0);
            State.Buildings.RemoveAll(b => b.Hp <= 0);
            RefreshVision();
            ResolveWinner();
            if (State.Winner != -2 || State.Tick % 10 != 0) return;
            for (int side = 0; side < 2; side++)
            {
                if ((State.Config.AiMask & (1 << side)) == 0) continue;
                ObserveContacts(side);
                if (!State.Config.Front) ThinkEconomy(side);
                ThinkBattle(side);
            }
        }
    }
}
