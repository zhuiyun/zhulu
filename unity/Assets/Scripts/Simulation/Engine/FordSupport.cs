using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class SimUnit
    {
        public long ProtectedUntil, AbilityAt, BoostUntil;
        public double Guided;
        public bool Prepared;
        public int Stationary;
    }

    public sealed partial class SimPoint
    {
        public long RelayAt;
    }

    public sealed partial class FordGameHost
    {
        private readonly List<SimUnit> _nearby = new List<SimUnit>();

        private void PrepareSupport()
        {
            bool industrial = State.Config.Era == Era.Industry;
            foreach (var u in State.Units)
            {
                u.Guided = 0;
                u.Prepared = u.Forged = u.AtClinic = u.InCover = false;
                bool moving = u.MovedAt > 0 && State.Tick - u.MovedAt <= 1;
                // Attack-move can retain waypoints for several minutes of stationary fire.
                u.Stationary = moving ? 0 : Math.Min(1000, u.Stationary + 1);
                if (!moving) u.RunUp = 0;
            }
            BuildingSupport();
            foreach (var u in State.Units)
                if (u.Side < 2 && u.Hp > 0 && u.Hp < u.MaxHp && (u.AtClinic || u.Role != UnitRole.Boat && Vec2.Distance(u.Pos, Home(u.Side)) < 9))
                    Recover(u, u.AtClinic || (u.Side==0 && State.Config.Front && State.Config.HasClinic) ? .4 : .2);
            foreach (var u in State.Units)
            {
                if (u.Side > 1 || u.Hp <= 0 || !string.IsNullOrEmpty(u.Work)) continue;
                string kind = FordEconomySim.GetCard(State, u.Kind)?.BaseKind;
                if (kind != "guide" && kind != "road" && kind != "courier" &&
                    (u.Stationary == 0 || kind != "medic" && kind != "drum" && kind != "wagon" && !(kind == "pike" && industrial))) continue;
                _nearby.Clear();
                Within(_targets, u.Pos, 3);
                foreach (var friend in _targets)
                    if (friend != u && friend.Side == u.Side && friend.Hp > 0 && friend.Role != UnitRole.Boat)
                        _nearby.Add(friend);
                _nearby.Sort((a,b) => {
                    int diff = Vec2.Distance(a.Pos,u.Pos).CompareTo(Vec2.Distance(b.Pos,u.Pos));
                    return diff == 0 ? a.Id.CompareTo(b.Id) : diff;
                });
                int count = 0;
                foreach (var t in _nearby)
                {
                    bool hurt = t.Hp < t.MaxHp && State.Tick - t.LastCombatTick >= 50;
                    if (kind == "medic" && !u.Engaged && u.AbilityAt <= State.Tick &&
                        t.Role != UnitRole.Cart && t.Role != UnitRole.Cavalry)
                    {
                        if (industrial && t.Hp < t.MaxHp * 0.4 && t.ProtectedUntil <= State.Tick)
                        {
                            t.ProtectedUntil = State.Tick + 40;
                            u.AbilityAt = State.Tick + 240;
                            break;
                        }
                        if (!industrial && hurt && Recover(t, 5))
                        {
                            u.AbilityAt = State.Tick + 10;
                            break;
                        }
                    }
                    if (kind == "wagon" && u.Stationary >= 20 && hurt && !u.Engaged &&
                        (t.Role == UnitRole.Cart) == industrial && Recover(t, .4)) break;
                    if (kind == "drum" && !t.Prepared && (t.Role == UnitRole.Bow || t.Role == UnitRole.Guard))
                    {
                        t.Prepared = true;
                        if (++count >= (industrial || u.Kind == "music" ? 1 : 2)) break;
                    }
                    if (kind == "pike" && industrial && t.Kind != "pike" && Vec2.Distance(u.Pos,t.Pos) <= 2)
                    {
                        t.ProtectedUntil = Math.Max(t.ProtectedUntil, State.Tick + 1);
                        break;
                    }
                    if ((kind == "guide" || kind == "road") && t.Guided == 0)
                    {
                        if (!industrial) t.Guided = u.Kind == "ranger" ? 1 : 0.5;
                        else if (Map.TerrainAt(t.Pos.X,t.Pos.Y,State.Tick) == TerrainType.Road)
                            t.BoostUntil = Math.Max(t.BoostUntil, State.Tick + 2);
                        if (++count >= (u.Kind == "ranger" ? 1 : 3)) break;
                    }
                    if (kind == "courier" && t.Route.Count > 0)
                    {
                        foreach (var p in State.Points)
                            if (p.Active == u.Side && p.RelayAt <= State.Tick && Vec2.Distance(u.Pos,p.Pos) <= 2.5)
                            {
                                p.RelayAt = State.Tick + 180;
                                t.BoostUntil = State.Tick + 80;
                            }
                        break;
                    }
                }
            }
        }
    }
}
