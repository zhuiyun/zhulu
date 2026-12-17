using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class SimState
    {
        // Indexed by map cell. Only allocate after the first road is laid.
        public long[] TrailUntil;
    }

    public sealed partial class SimUnit
    {
        public double HealingCredit;
        [NonSerialized] public bool AtClinic, Forged, InCover;
    }

    public sealed partial class FordGameHost
    {
        bool CanStrike(SimUnit u, Vec2 to, double reach, SimBuilding target = null)
        {
            if (Vec2.Distance(u.Pos, to) > reach) return false;
            if (u.Reach > 2.1) return SightLine(u.Pos, to);
            if (!Map.WalkSegment(u.Pos, to, u.Role, State.Tick)) return false;
            // Two pikemen fit within reach across a seam. Melee must hit the
            // barrier first, without obstructing an attack on that barrier.
            foreach (var b in _forts)
                if (b != target && b.Kind != "stakes" && Blocks(u, b) &&
                    Intersects(u.Pos, to, b.Pos, BodyRadius(u.Role) + FordEconomySim.BuildRadius(b.Kind))) return false;
            return true;
        }

        void LayTrail(Vec2 pos)
        {
            var kind = Map.TerrainAt(pos.X, pos.Y, State.Tick);
            if (kind != TerrainType.Forest && kind != TerrainType.Mud && kind != TerrainType.Slope) return;
            if (State.TrailUntil?.Length != FordMapSim.CellCount) State.TrailUntil = new long[FordMapSim.CellCount];
            State.TrailUntil[FordMapSim.Index(pos)] = State.Tick + 450;
        }

        bool OnTrail(Vec2 pos) => State.TrailUntil?.Length == FordMapSim.CellCount &&
            State.TrailUntil[FordMapSim.Index(pos)] > State.Tick;

        double Efficiency(SimUnit u) => u.Side >= 2 || State.Config.Front
            ? 1 : FordEconomySim.SupplyEfficiency(State.Players[u.Side]);

        // Buy healing in full supply units. A partly used ration stays with the
        // wounded soldier through movement and save/load. Rearm only off the front.
        bool Recover(SimUnit u, double hp)
        {
            if (u.Hp >= u.MaxHp || State.Tick - u.LastCombatTick < 50) return false;
            double gain = Math.Min(u.MaxHp - u.Hp, hp * Efficiency(u));
            if (gain <= 0) return false;
            if (!State.Config.Front)
            {
                var p = State.Players[u.Side];
                if (u.HealingCredit < gain - 1e-8)
                {
                    if (p.Food < 1 + CostOfRecovery(u.Side)) return false;
                    p.Food--;
                    u.HealingCredit += 5;
                }
                u.HealingCredit = Math.Max(0, u.HealingCredit - gain);
            }
            u.Hp += gain;
            return true;
        }

        void BuildingSupport()
        {
            foreach (var b in State.Buildings)
            {
                bool cover = b.Kind == "wall" || b.Kind == "gate" || b.Kind == "palisade";
                if (!b.Ready || b.Hp <= 0 || (!cover && b.Kind != "clinic" && b.Kind != "smith" && b.Kind != "shipyard")) continue;
                Within(_targets, b.Pos, cover ? 1.8 : FordEconomySim.SupportRadius(b.Level));
                foreach (var t in _targets)
                {
                    if (t.Side != b.Side) continue;
                    if (t.Role == UnitRole.Boat) { if (b.Kind == "shipyard") t.AtClinic = true; continue; }
                    if (b.Kind == "shipyard") continue;
                    if (cover) t.InCover = true;
                    else if (b.Kind == "smith") t.Forged = true;
                    else t.AtClinic = true;
                }
            }
        }

        void FieldDefenses()
        {
            foreach (var b in _forts)
            {
                bool trap = b.Kind == "trap";
                if (!trap && (b.Kind != "stakes" || State.Tick % 10 != 0)) continue;
                Within(_targets, b.Pos, trap ? 1.15 : 1.8);
                foreach (var t in _targets)
                {
                    if (t.Side == b.Side || t.Side == 2 || t.Role == UnitRole.Boat) continue;
                    bool mounted = t.Role == UnitRole.Cavalry;
                    if (!trap && !mounted) continue;
                    _hits.Add((b.Side, t, null, trap ? 48 : 24));
                    t.RunUp = 0;
                    if (!trap) continue;
                    b.Hp = 0;
                    OnEconomyBuildingLost(b);
                    Emit(b.Side, "snare", "陷阱已触发", b.Pos);
                    Emit(t.Side, "snare", "前军遭遇陷阱", b.Pos);
                    break;
                }
            }
        }
    }
}
