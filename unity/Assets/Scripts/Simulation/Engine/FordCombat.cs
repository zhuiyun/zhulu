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
            PrepareSupport();
            foreach (var u in State.Units)
            {
                u.Engaged = false;
                u.EnemyId = -1;
                if (u.Hp <= 0) continue;
                if (u.Side < 2 && State.Tick - u.LastCombatTick >= 80 && State.Players[u.Side].Techs.Contains("care"))
                    u.Hp = Math.Min(u.MaxHp, u.Hp + 0.15);
                if (!string.IsNullOrEmpty(u.Work) || u.Order == CommandType.Move || u.Order == CommandType.Return)
                {
                    WalkOrder(u);
                    continue;
                }
                if (u.Order == CommandType.Focus && u.Waypoints.Count == 0)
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
            if (!State.Config.Front && State.Tick % 10 == 0) StepTowers();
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
                        OnEconomyBuildingLost(hit.building);
                        Emit(hit.building.Side, "lost", "建筑被摧毁", hit.building.Pos);
                    }
                }
            }
        }

        private SimUnit ClosestOpponent(SimUnit u, double range)
        {
            SimUnit closest = null;
            double best = double.PositiveInfinity;
            foreach (var t in State.Units)
            {
                if (u.Side == t.Side || t.Hp <= 0 || Math.Abs(u.Pos.X-t.Pos.X) > range || Math.Abs(u.Pos.Y-t.Pos.Y) > range) continue;
                double d = Vec2.Distance(u.Pos, t.Pos);
                if (d > range || u.Side < 2 && !IsVisible(u.Side, t.Pos)) continue;
                if (u.Side == 2 && Vec2.Distance(u.Post, t.Pos) > 5) continue;
                if (d <= u.Reach && (u.Reach <= 2.1 ? !Map.WalkSegment(u.Pos, t.Pos, u.Role, State.Tick) : !SightLine(u.Pos, t.Pos))) continue;
                double priority = d + t.Hp/t.MaxHp * 0.3;
                if (priority >= best) continue;
                best = priority;
                closest = t;
            }
            return closest;
        }

        private void ActFocus(SimUnit u)
        {
            SimUnit unit = null;
            SimBuilding building = null;
            if (!string.IsNullOrEmpty(u.TargetBuildingId)) building = State.Buildings.Find(b => b.Id == u.TargetBuildingId && b.Hp > 0);
            else unit = State.Units.Find(t => t.Id == u.TargetId && t.Hp > 0);
            if (unit != null && IsVisible(u.Side, unit.Pos) || building != null && IsVisible(u.Side, building.Pos))
            {
                u.LastSeen = unit != null ? unit.Pos : building.Pos;
                ActAgainst(u, unit, building);
            }
            else if (!IsVisible(u.Side, u.LastSeen) && Vec2.Distance(u.Pos, u.LastSeen) > 1) Pursue(u, u.LastSeen);
            else ResetOrder(u);
        }

        private void Follow(SimUnit u)
        {
            Vec2 destination;
            if (u.Order == CommandType.Convoy)
            {
                var cart = State.Carts.Find(c => c.Id == u.TargetId);
                if (cart == null) { ResetOrder(u); return; }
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
                var leader = State.Units.Find(t => t.Id == u.TargetId && t.Hp > 0);
                if (leader == null) { ResetOrder(u); return; }
                destination = leader.Pos;
            }
            if (Vec2.Distance(u.Pos, destination) > 2) Pursue(u, destination);
            else { u.Pursuing = false; u.Route.Clear(); }
        }

        private void ActAgainst(SimUnit u, SimUnit target, SimBuilding building)
        {
            Vec2 goal = target != null ? target.Pos : building.Pos;
            double distance = Vec2.Distance(u.Pos, goal);
            double reach = u.Reach + (building == null ? 0 : 1.4);
            if (distance > reach || (u.Reach > 2.1 ? !SightLine(u.Pos, goal) : !Map.WalkSegment(u.Pos, goal, u.Role, State.Tick)))
            {
                Pursue(u, goal);
                return;
            }
            u.Engaged = true;
            u.LastCombatTick = State.Tick;
            u.EnemyId = target?.Id ?? -1;
            u.Facing = Math.Atan2(goal.Y - u.Pos.Y, goal.X - u.Pos.X);
            if (State.Tick < u.NextAttackTick) return;
            string kind = FordEconomySim.GetCard(State, u.Kind)?.BaseKind;
            int cooldown = kind == "breaker" ? 22 : u.Role == UnitRole.Bow ? 13 : 10;
            u.NextAttackTick = State.Tick + cooldown;
            double power = kind switch {
                "guard" or "pike" => 8, "bow" => 10, "cavalry" => 14, "breaker" => building == null ? 8 : 32,
                "scout" or "courier" or "guide" => 5, "banner" => 6, _ => 4
            };
            if (u.Side < 2)
            {
                var player = State.Players[u.Side];
                if (u.Prepared) power *= 1.15;
                if (player.Techs.Contains("craft")) power *= 1.12;
                if (player.Branch == "drill") power *= 1.08;
                if (player.Food <= 0) power *= 0.78;
            }
            if (target != null)
            {
                string other = FordEconomySim.GetCard(State, target.Kind)?.BaseKind;
                if (kind == "pike" && other == "cavalry") power *= 1.9;
                if (kind == "cavalry" && other == "bow") power *= 1.6;
                if (kind == "bow" && other == "pike") power *= 1.4;
                if (kind == "bow" && other == "guard") power *= 0.65;
                if (kind == "cavalry" && other == "pike") power *= 0.65;
                if (u.Reach > 2.1 && Map.TerrainAt(goal.X, goal.Y, State.Tick) == TerrainType.Forest) power *= 0.72;
                if (Map.SampleHeight(u.Pos.X, u.Pos.Y, State.Tick) - Map.SampleHeight(goal.X, goal.Y, State.Tick) > 0.7)
                    power *= 1.15;
                if (kind == "cavalry" && Map.TerrainAt(u.Pos.X, u.Pos.Y, State.Tick) == TerrainType.Mud) power *= 0.7;
            }
            _hits.Add((u.Side, target, building, power * cooldown * StepSeconds));
        }

        private void StepTowers()
        {
            foreach (var b in State.Buildings)
            {
                if (!b.Ready || b.Hp <= 0 || b.Kind != "tower" && b.Kind != "base") continue;
                double reach = b.Kind == "base" ? 6 : 8;
                SimUnit enemy = null;
                foreach (var u in State.Units)
                {
                    if (u.Side == b.Side || u.Hp <= 0 || !IsVisible(b.Side, u.Pos)) continue;
                    double distance = Vec2.Distance(u.Pos, b.Pos);
                    if (distance > reach || !SightLine(b.Pos, u.Pos)) continue;
                    reach = distance;
                    enemy = u;
                }
                if (enemy != null) _hits.Add((b.Side, enemy, null, b.Kind == "base" ? 7 : 11));
            }
        }
    }
}
