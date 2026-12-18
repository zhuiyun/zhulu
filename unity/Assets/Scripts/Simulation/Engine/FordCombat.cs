using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // Resolve hits after collecting every intent, so equally timed attacks
        // can both land regardless of player or creation order.
        private readonly List<(int side, SimUnit unit, SimBuilding building, double amount)> _hits =
            new List<(int, SimUnit, SimBuilding, double)>();

        private void StepBattle()
        {
            _hits.Clear();
            IndexTroops();
            PrepareSupport();
            foreach (var u in State.Units)
            {
                u.Engaged = false;
                u.EnemyId = -1;
                if (u.Hp <= 0) continue;
                if (u.Side < 2 && State.Tick - u.LastCombatTick >= 80 && State.Players[u.Side].Techs.Contains("care"))
                    Recover(u, .15);
                if (u.Order == CommandType.VolleyRetreat)
                {
                    // One chance this tick. Become a normal move even when reloading,
                    // crowded or out of range. There is never a delayed second shot.
                    u.Order = CommandType.Move;
                    if (State.Tick >= u.NextAttackTick)
                    {
                        Within(_targets, u.Pos, u.Reach);
                        var lastShot = BestOpponent(u, _targets, true);
                        if (lastShot != null) ActAgainst(u, lastShot, null, true);
                    }
                }
                if (AvoidCombat(u))
                {
                    WalkOrder(u);
                    continue;
                }
                if (u.Order == CommandType.Focus || u.Order == CommandType.PinFire)
                {
                    ActFocus(u);
                    continue;
                }
                if (u.Side == 2 && Vec2.Distance(u.Pos, u.Post) > 5)
                {
                    Pursue(u, u.Post);
                    continue;
                }

                bool hold = u.Order == CommandType.Guard || u.Order == CommandType.Station;
                bool follow = u.Order == CommandType.Escort || u.Order == CommandType.Convoy;
                double range = hold || u.Order == CommandType.Stop && u.Side != 2 ? u.Reach :
                    Math.Max(u.Reach, u.Side == 2 || follow ? 4 : 6);
                SimUnit target = ClosestOpponent(u, range);
                if (target != null)
                {
                    ActAgainst(u, target, null);
                    continue;
                }
                if (u.Side == 2)
                {
                    if (Vec2.Distance(u.Pos, u.Post) > 0.25) Pursue(u, u.Post);
                    continue;
                }
                if (!State.Config.Front && !follow)
                {
                    SimBuilding structure = null;
                    double best = range + 1.4;
                    foreach (var building in State.Buildings)
                    {
                        if (building.Side == u.Side || building.Hp <= 0 || !IsVisible(u.Side, building.Pos)) continue;
                        double d = Vec2.Distance(building.Pos, u.Pos);
                        if (d > best) continue;
                        structure = building;
                        best = d;
                    }
                    if (structure != null) { ActAgainst(u, null, structure); continue; }
                }
                if (follow && u.Waypoints.Count == 0) Follow(u);
                else WalkOrder(u);
            }
            if (!State.Config.Front)
            {
                FieldDefenses();
                if (State.Tick % 10 == 0) StepTowers();
            }
            foreach (var hit in _hits)
            {
                if (hit.unit != null)
                {
                    if (hit.unit.Hp <= 0) continue;
                    hit.unit.Hp -= hit.amount * (hit.unit.ProtectedUntil > State.Tick ? 0.7 : 1);
                    hit.unit.LastHitSide = hit.side;
                    hit.unit.LastCombatTick = State.Tick;
                }
                else
                {
                    if (hit.building.Hp <= 0) continue;
                    hit.building.Hp -= hit.amount;
                    if (hit.building.Hp <= 0)
                    {
                        RecordRuin(hit.building);
                        OnEconomyBuildingLost(hit.building);
                        Emit(hit.building.Side, "lost", "建筑被摧毁", hit.building.Pos);
                    }
                }
            }
        }

        private void RecordRuin(SimBuilding b)
        {
            if (!b.Ready || b.Kind == "trap") return;
            var ruins = State.Ruins;
            if (ruins.Count >= SimRuin.Capacity) ruins.RemoveAt(0);
            ruins.Add(new SimRuin {
                Id = b.Id, Kind = b.Kind, Pos = b.Pos, Side = b.Side, Tick = State.Tick,
                // In a high-level starting army the hall's appearance follows
                // its owner even if the underlying building was created at L1.
                Level = b.Kind == "base" ? State.Players[b.Side].Level : b.Level,
                QuarterTurns = b.QuarterTurns
            });
        }

        private SimUnit ClosestOpponent(SimUnit u, double range)
        {
            Within(_targets, u.Pos, range);
            return BestOpponent(u, _targets, false);
        }

        private SimUnit BestOpponent(SimUnit u, List<SimUnit> candidates, bool volley)
        {
            SimUnit closest = null;
            double best = double.PositiveInfinity;
            foreach (var t in candidates)
            {
                if (u.Side == t.Side || t.Hp <= 0 || (t.Role == UnitRole.Boat && u.Reach <= 2.1) ||
                    u.Side < 2 && !IsVisible(u.Side, t.Pos)) continue;
                if (u.Side == 2 && Vec2.Distance(u.Post, t.Pos) > 5) continue;
                double d = Vec2.Distance(u.Pos, t.Pos);
                if (volley)
                {
                    // Check every visible close threat, not just the preferred target.
                    if (d <= 2.1) return null;
                    if (d > u.Reach) continue;
                }
                double priority = d + t.Hp/t.MaxHp * 0.3;
                if (priority > best || priority == best && closest != null && t.Id >= closest.Id) continue;
                if (d <= u.Reach && !CanStrike(u, t.Pos, u.Reach)) continue;
                best = priority;
                closest = t;
            }
            return closest;
        }

        // UI estimates are read-only. The tick index is stale between Step calls
        // and is not built by a LAN guest, so use the visible snapshot instead.
        public int PreviewVolley(int side, IReadOnlyList<int> ids)
        {
            if (State == null || side < 0 || side > 1 || ids == null || ids.Count == 0) return 0;
            var selected = new HashSet<int>(ids);
            int count = 0;
            foreach (var u in State.Units)
                if (u.Side == side && u.Hp > 0 && u.Role == UnitRole.Bow && selected.Contains(u.Id) &&
                    State.Tick + 1 >= u.NextAttackTick && BestOpponent(u, State.Units, true) != null) count++;
            return count;
        }

        public int PreviewPinFire(int side, IReadOnlyList<int> ids, int targetId, string buildingId)
        {
            if (State == null || side < 0 || side > 1 || ids == null || ids.Count == 0) return 0;
            Vec2 target;
            SimBuilding building = null;
            if (!string.IsNullOrEmpty(buildingId))
            {
                if (State.Config.Front) return 0;
                building = State.Buildings.Find(item => item.Id == buildingId && item.Side != side && item.Hp > 0);
                if (building == null) return 0;
                target = building.Pos;
            }
            else
            {
                var t = State.Units.Find(item => item.Id == targetId && item.Side != side && item.Hp > 0);
                if (t == null) return 0;
                target = t.Pos;
            }
            if (!IsVisible(side, target)) return 0;
            var selected = new HashSet<int>(ids);
            int count = 0;
            foreach (var u in State.Units)
                if (u.Side == side && u.Hp > 0 && u.Role == UnitRole.Bow && selected.Contains(u.Id) &&
                    CanStrike(u, target, u.Reach + (building == null ? 0 : 1.4), building)) count++;
            return count;
        }

        private static void HoldPosition(SimUnit u)
        {
            ResetOrder(u);
            u.Order = CommandType.Guard;
        }

        private bool VisibleTarget(SimUnit u, out SimUnit unit, out SimBuilding building)
        {
            unit = null;
            building = null;
            if (!string.IsNullOrEmpty(u.TargetBuildingId)) building = State.Buildings.Find(b => b.Id == u.TargetBuildingId && b.Hp > 0);
            else _byId.TryGetValue(u.TargetId, out unit);
            return unit != null && unit.Side != u.Side && IsVisible(u.Side, unit.Pos) ||
                   building != null && building.Side != u.Side && IsVisible(u.Side, building.Pos);
        }

        private void ActFocus(SimUnit u)
        {
            bool visible = VisibleTarget(u, out var unit, out var building);
            bool pinned = u.Order == CommandType.PinFire;
            if (unit?.Role == UnitRole.Boat && u.Reach <= 2.1) { ResetOrder(u); return; }
            if (visible)
            {
                u.LastSeen = unit != null ? unit.Pos : building.Pos;
                ActAgainst(u, unit, building, pinned);
            }
            else if (pinned) HoldPosition(u);
            else if (!IsVisible(u.Side, u.LastSeen) && Vec2.Distance(u.Pos, u.LastSeen) > 1) Pursue(u, u.LastSeen);
            else ResetOrder(u);
        }

        private void Follow(SimUnit u)
        {
            Vec2 destination;
            if (u.Order == CommandType.Convoy)
            {
                var cart = State.Carts.Find(c => c.Id == u.TargetId);
                if (cart == null || (cart.Owner != u.Side && !IsVisible(u.Side, cart.Pos)))
                {
                    ResetOrder(u);
                    return;
                }
                destination = cart.Pos;
            }
            else if (!string.IsNullOrEmpty(u.TargetBuildingId))
            {
                var building = State.Buildings.Find(b => b.Id == u.TargetBuildingId && b.Hp > 0);
                if (building == null) { ResetOrder(u); return; }
                destination = building.Pos;
            }
            else
            {
                _byId.TryGetValue(u.TargetId, out var leader);
                if (leader == null) { ResetOrder(u); return; }
                destination = leader.Pos;
            }
            if (Vec2.Distance(u.Pos, destination) > 2) Pursue(u, destination);
            else { u.Pursuing = false; u.Route.Clear(); }
        }

        private void ActAgainst(SimUnit u, SimUnit target, SimBuilding building, bool stay = false)
        {
            Vec2 goal = target != null ? target.Pos : building.Pos;
            double reach = u.Reach + (building == null ? 0 : 1.4);
            if (!CanStrike(u, goal, reach, building))
            {
                if (!stay) Pursue(u, goal);
                return;
            }
            u.Engaged = true;
            u.LastCombatTick = State.Tick;
            u.EnemyId = target?.Id ?? -1;
            u.Facing = Math.Atan2(goal.Y - u.Pos.Y, goal.X - u.Pos.X);
            if (State.Tick < u.NextAttackTick) return;
            string kind = FordEconomySim.GetCard(State, u.Kind)?.BaseKind;
            int cooldown = kind switch
            {
                "breaker" => 22, "ram" => 18, "crossbow" => 20, "gunboat" => 17, "bow" => 13, _ => 10
            };
            u.NextAttackTick = State.Tick + cooldown;
            u.FiredAt = State.Tick;
            u.AttackPoint = goal;
            double power = kind switch {
                "guard" or "pike" => 8, "bow" => 10, "cavalry" => 14, "breaker" => building == null ? 8 : 32,
                "ram" => building == null ? 3 : 44, "crossbow" => 11, "lightHorse" => 10, "gunboat" => 12,
                "scout" or "courier" or "guide" => 5, "banner" => 6, _ => 4
            };
            if (u.Side < 2)
            {
                var player = State.Players[u.Side];
                if (u.Prepared) power *= 1.15;
                if (u.Forged) power *= 1.05;
                if (kind == "bow" && State.Config.Era == Era.Kingdom && u.Stationary >= (u.Prepared ? 15 : 30))
                    power *= 1.15;
                if (player.Techs.Contains("craft")) power *= 1.12;
                if (player.Branch == "drill") power *= 1.08;
                power *= Efficiency(u);
            }
            if (target != null)
            {
                string other = FordEconomySim.GetCard(State, target.Kind)?.BaseKind;
                bool mounted = kind == "cavalry" || kind == "lightHorse";
                bool mountedTarget = other == "cavalry" || other == "lightHorse";
                bool front = (u.Pos.X - target.Pos.X) * Math.Cos(target.Facing) +
                    (u.Pos.Y - target.Pos.Y) * Math.Sin(target.Facing) >= 0;
                bool braced = front && other == "pike" && target.Stationary >= 15;
                if (kind == "gunboat" && (other == "ram" || other == "porter" || other == "wagon")) power *= 1.6;
                if (target.Role == UnitRole.Boat)
                {
                    if (u.Role == UnitRole.Bow) power *= kind == "crossbow" ? 1.5 : 1.3;
                    if (kind == "breaker") power *= 2;
                }
                if (kind == "pike" && mountedTarget) power *= 1.9;
                if (kind == "crossbow" && (other == "guard" || other == "cavalry")) power *= 1.4;
                if (kind == "bow" && other == "pike") power *= 1.4;
                if (kind == "bow" && other == "guard") power *= .85;
                if (other == "ram" && u.Role == UnitRole.Bow) power *= .6;
                if (mounted)
                {
                    if (other == "bow" || other == "crossbow") power *= 1.6;
                    if (kind == "cavalry" && other == "guard") power *= 1.3;
                    if (kind == "lightHorse" && (other == "porter" || other == "builder" || !front)) power *= 1.3;
                    if (other == "pike") power *= braced ? .4 : .65;
                    // Only a continuous run can charge. An established spear front
                    // absorbs the impact and retaliates even in the rider's attack tick.
                    if (u.Role == UnitRole.Cavalry && u.RunUp >= 2)
                    {
                        if (braced) _hits.Add((target.Side, u, null, 12 * Efficiency(target)));
                        else power *= 1 + u.RunUp * (u.Formation == FormationKind.Wedge ? .16 : .12);
                    }
                }
                if (other == "guard" && front && target.Stationary >= (target.Prepared ? 10 : 20))
                    power *= State.Config.Era == Era.Kingdom ? .85 : .92;
                if (u.Reach > 2.1 && Map.TerrainAt(goal.X, goal.Y, State.Tick) == TerrainType.Forest) power *= 0.72;
                if (Map.SampleHeight(u.Pos.X, u.Pos.Y, State.Tick) - Map.SampleHeight(goal.X, goal.Y, State.Tick) > 0.7)
                    power *= 1.15;
                if (mounted && Map.TerrainAt(u.Pos.X, u.Pos.Y, State.Tick) == TerrainType.Mud) power *= 0.7;
                if (u.Reach > 2.1 && target.InCover && kind != "breaker") power *= .8;
            }
            u.RunUp = 0;
            double damage = power * cooldown * StepSeconds;
            _hits.Add((u.Side, target, building, damage));
            if (kind == "breaker")
            {
                // Impact is local, so spacing changes losses without an arbitrary
                // global damage modifier for every member of the selected formation.
                Within(_targets, goal, 2.25);
                foreach (var victim in _targets)
                    if (victim != target && victim.Side != u.Side)
                        _hits.Add((u.Side, victim, null, damage * (building == null ? .5 : .125)));
            }
        }

        private void StepTowers()
        {
            foreach (var b in State.Buildings)
            {
                if (!b.Ready || b.Hp <= 0 || b.Kind != "tower" && b.Kind != "base") continue;
                double reach = b.Kind == "base" ? 6 : 8;
                SimUnit enemy = null;
                Within(_targets, b.Pos, reach);
                foreach (var u in _targets)
                {
                    if (u.Side == b.Side || u.Hp <= 0 || !IsVisible(b.Side, u.Pos)) continue;
                    double distance = Vec2.Distance(u.Pos, b.Pos);
                    if (distance > reach || !SightLine(b.Pos, u.Pos)) continue;
                    reach = distance;
                    enemy = u;
                }
                if (enemy != null)
                {
                    int level = b.Kind == "base" ? State.Players[b.Side].Level : b.Level;
                    double damage = (b.Kind == "base" ? 12 : 15) * (1 + .1 * Math.Max(0, level - 1));
                    _hits.Add((b.Side, enemy, null, enemy.Kind == "ram" ? damage * .6 : damage));
                }
            }
        }
    }
}
