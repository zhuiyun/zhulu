using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    /// <summary>
    /// 10 Hz deterministic match host. All player input, AI decisions and future
    /// LAN orders pass through Submit() so simulation stays decoupled from rendering.
    /// </summary>
    public sealed class FordGameHost
    {
        public const double StepSeconds = 0.1; // 10 Hz fixed simulation tick

        public SimState State { get; private set; }
        public FordMapSim Map { get; } = new FordMapSim();

        public void CreateMatch(MatchConfig config)
        {
            State = new SimState { Config = config ?? new MatchConfig() };
            Map.Configure(State.Config.Map, State.Config.Seed, State.Config.Era);

            for (int side = 0; side < 2; side++)
            {
                State.Players[side] = new PlayerState
                {
                    Side = side,
                    Faction = State.Config.Factions[side],
                    Food = State.Config.Mode == MatchMode.Lords ? 330 : 260,
                    Metal = State.Config.Mode == MatchMode.Lords ? 100 : 80,
                    Level = State.Config.InitialArmy >= 12 ? 3 : State.Config.InitialArmy >= 6 ? 2 : 1
                };

                AddBuilding(side, "base", new Vec2(side == 0 ? 6 : 78, 25), 1800, true);
                AddBuilding(side, "camp", new Vec2(side == 0 ? 11 : 73, 20), 500, true);

                SpawnInitialArmy(side, State.Config.InitialArmy);
            }
        }

        private void SpawnInitialArmy(int side, int count)
        {
            string[] roster = { "guard", "guard", "pike", "pike", "bow", "bow", "cavalry", "cavalry", "scout", "builder", "guard", "bow" };
            int total = Math.Max(2, Math.Min(count, 36));
            for (int i = 0; i < total; i++)
            {
                string kind = roster[i % roster.Length];
                double x = (side == 0 ? 14 : 70) + (side == 0 ? 1 : -1) * ((i / 6) * 2.2);
                double y = 17 + (i % 6) * 3.0;
                SpawnUnit(side, kind, new Vec2(x, y));
            }
        }

        public SimUnit SpawnUnit(int side, string kind, Vec2 pos)
        {
            UnitCard card = FordEconomySim.Catalog.TryGetValue(kind, out var c) ? c : FordEconomySim.Catalog["guard"];
            UnitRole role = card.Role(State.Config.Era);
            var unit = new SimUnit
            {
                Id = State.NextUnitId++,
                Side = side,
                Kind = card.Kind,
                Name = card.Name(State.Config.Era),
                Role = role,
                MarchRole = role,
                Pos = pos,
                Hp = card.MaxHp,
                MaxHp = card.MaxHp,
                Reach = role == UnitRole.Bow ? 7.0 : role == UnitRole.Cart ? 9.0 : 1.6
            };
            State.Units.Add(unit);
            return unit;
        }

        private void AddBuilding(int side, string kind, Vec2 pos, double hp, bool ready)
        {
            State.Buildings.Add(new SimBuilding
            {
                Id = "b" + State.NextBuildingId++,
                Side = side,
                Kind = kind,
                Pos = pos,
                Hp = hp,
                MaxHp = hp,
                Ready = ready,
                Progress = ready ? 1.0 : 0.0
            });
        }

        public string Submit(int side, SimCommand command)
        {
            if (State == null || State.Winner != -2 || (side != 0 && side != 1) || command == null)
                return "指令无效";
            if (State.PendingOrders.Count >= 40)
                return "命令队列已满";

            int seq = ++State.Seq[side];
            State.PendingOrders.Add(new OrderedCommand
            {
                Side = side,
                Seq = seq,
                Tick = State.Tick + 1,
                Command = command
            });
            return string.Empty;
        }

        public void Step()
        {
            if (State == null || State.Winner != -2) return;
            State.Tick++;

            for (int i = 0; i < State.PendingOrders.Count; i++)
            {
                OrderedCommand entry = State.PendingOrders[i];
                Execute(entry.Side, entry.Command);
                State.CommandLog.Add(entry);
            }
            State.PendingOrders.Clear();

            StepMovement();
        }

        private void Execute(int side, SimCommand cmd)
        {
            if (cmd.Type == CommandType.Move || cmd.Type == CommandType.Advance)
            {
                if (cmd.UnitIds == null || cmd.UnitIds.Length == 0 || cmd.Points == null || cmd.Points.Length == 0)
                    return;

                var members = new List<SimUnit>();
                for (int i = 0; i < State.Units.Count; i++)
                {
                    SimUnit u = State.Units[i];
                    if (u.Side == side && u.Hp > 0 && Array.IndexOf(cmd.UnitIds, u.Id) >= 0)
                        members.Add(u);
                }
                if (members.Count == 0) return;

                UnitRole slowRole = members[0].Role;
                double minSpeed = FordMapSim.Speed(slowRole, TerrainType.Plain);
                for (int i = 1; i < members.Count; i++)
                {
                    double sp = FordMapSim.Speed(members[i].Role, TerrainType.Plain);
                    if (sp < minSpeed) { minSpeed = sp; slowRole = members[i].Role; }
                }

                Vec2 goal = cmd.Points[0];
                Vec2[] slots = Map.ComputeDeployment(members, goal, slowRole, State.Tick, cmd.Formation, cmd.FormationLine);
                for (int i = 0; i < members.Count; i++)
                {
                    members[i].MarchRole = slowRole;
                    members[i].Advance = cmd.Type == CommandType.Advance;
                    members[i].Route.Clear();
                    members[i].Route.Add(slots[i]);
                }
            }
            else if (cmd.Type == CommandType.Stop && cmd.UnitIds != null)
            {
                for (int i = 0; i < State.Units.Count; i++)
                {
                    SimUnit u = State.Units[i];
                    if (u.Side == side && Array.IndexOf(cmd.UnitIds, u.Id) >= 0)
                    {
                        u.Route.Clear();
                        u.Advance = false;
                    }
                }
            }
        }

        private void StepMovement()
        {
            for (int i = 0; i < State.Units.Count; i++)
            {
                SimUnit u = State.Units[i];
                if (u.Hp <= 0 || u.Route.Count == 0) continue;

                Vec2 target = u.Route[0];
                double dist = Vec2.Distance(u.Pos, target);
                double speed = FordMapSim.Speed(u.MarchRole, Map.TerrainAt(u.Pos.X, u.Pos.Y, State.Tick));
                double stepDist = speed * StepSeconds * 1.4;

                if (dist <= stepDist)
                {
                    u.Pos = target;
                    u.Route.RemoveAt(0);
                }
                else
                {
                    u.Pos = new Vec2(
                        u.Pos.X + (target.X - u.Pos.X) / dist * stepDist,
                        u.Pos.Y + (target.Y - u.Pos.Y) / dist * stepDist);
                }
            }
        }
    }
}
