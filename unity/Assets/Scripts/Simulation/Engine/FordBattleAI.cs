using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // Keep squad membership stable between plans and across a reload.
        // Spawn IDs alone assign the same advantageous roster to one map side.
        private static uint SquadRoll(uint seed, int salt)
        {
            uint mix = unchecked(seed ^ (uint)salt * 0x9e3779b9u);
            mix = unchecked((mix ^ (mix >> 16)) * 0x7feb352du);
            mix = unchecked((mix ^ (mix >> 15)) * 0x846ca68bu);
            return mix ^ (mix >> 16);
        }

        // Only shared goals and contacts seen through this side's fog are known.
        // Scouts report the last position. No hidden target object is retained.
        private void ObserveContacts(int side)
        {
            int difficulty = Math.Clamp(State.Config.Difficulty, 0, 2);
            var memory = State.AiMemory;
            memory.RemoveAll(c => c.Side == side && State.Tick - c.Tick > 50 + difficulty * 50);
            foreach (var u in State.Units)
            {
                if (u.Side == side || u.Side >= 2 || !IsVisible(side, u.Pos)) continue;
                var contact = memory.Find(c => c.Side == side && c.Id == u.Id);
                if (contact == null) { contact = new SimContact { Side = side, Id = u.Id }; memory.Add(contact); }
                contact.Kind = u.Kind;
                contact.Pos = u.Pos;
                contact.Tick = State.Tick;
            }
        }

        private void ThinkBattle(int side)
        {
            var cfg = State.Config;
            int difficulty = Math.Clamp(cfg.Difficulty, 0, 2);
            if ((State.Tick-10) % (90-difficulty*30) != 0) return;
            var memory = State.AiMemory;
            var force = new List<SimUnit>();
            foreach (var u in State.Units)
            {
                if (u.Side == side)
                {
                    if (string.IsNullOrEmpty(u.Work) && (cfg.Front || u.Kind != "builder" && u.Kind != "mason"))
                        force.Add(u);
                }
            }
            if (force.Count == 0) return;
            var home = Home(side);
            int danger = 0;
            Vec2 threat = home;
            foreach (var c in memory)
                if (c.Side == side && Vec2.Distance(c.Pos, home) < 14)
                {
                    danger++;
                    threat = c.Pos;
                }

            var reserves = new List<int>();
            var defenders = new List<int>();
            var escort = new List<int>();
            var squads = new[] { new List<int>(), new List<int>(), new List<int>() };
            bool trade = !cfg.Front && cfg.Mode == MatchMode.Trade;
            bool conquest = cfg.Front || cfg.Mode == MatchMode.Points || trade;
            int priority = (int)(SquadRoll(cfg.Seed, side + (int)(State.Tick / 1100)*2) % 2) * 2;
            int preferred = 1;
            if (difficulty > 0 && conquest)
            {
                double best = double.NegativeInfinity;
                for (int i = 0; i < State.Points.Count; i++)
                {
                    var p = State.Points[i];
                    double value = p.Active < 0 ? 8 : p.Active == side ? 2 : 10;
                    if (i == 1) value += 2;
                    if (p.Contested || p.Owner == side && p.Active < 0) value += 4;
                    foreach (var c in memory)
                        if (c.Side == side && Vec2.Distance(c.Pos, p.Pos) < 7) value -= 0.8;
                    if (value > best) { best = value; preferred = i; }
                }
            }
            SimCart caravan = trade && State.Carts.Count > 0 ? State.Carts[0] : null;
            force.Sort((a,b) => {
                int d = Vec2.Distance(a.Pos, threat).CompareTo(Vec2.Distance(b.Pos, threat));
                return d == 0 ? a.Id.CompareTo(b.Id) : d;
            });
            foreach (var u in force)
            {
                if (u.Engaged) continue;
                if (danger > 0 && defenders.Count < danger + difficulty + 1)
                {
                    defenders.Add(u.Id);
                    continue;
                }
                if (caravan != null && escort.Count < Math.Max(2, force.Count * 2 / 3))
                {
                    escort.Add(u.Id);
                    continue;
                }
                if (!conquest)
                {
                    // After losses, mass the next assault near home instead of
                    // feeding single recruits into the opposing tower.
                    int wave = cfg.Mode == MatchMode.Lords ? 4 : 3;
                    if (force.Count < wave && Vec2.Distance(u.Pos, home) < 12) continue;
                    if (u.Waypoints.Count == 0 || Vec2.Distance(u.Waypoints[u.Waypoints.Count-1], Home(1-side)) > 10)
                        reserves.Add(u.Id);
                    continue;
                }
                if (u.Waypoints.Count > 0 && u.Order == CommandType.Advance) continue;
                uint group = SquadRoll(cfg.Seed, u.Id + 7) % 5;
                int dest = force.Count < 5 || group == 0 ? preferred : group <= 2 ? priority : 1;
                if (u.Role == UnitRole.Scout && force.Count >= 6) dest = 2-priority;
                if (Vec2.Distance(u.Pos, State.Points[dest].Pos) > 2.35) squads[dest].Add(u.Id);
            }
            void AdvanceTo(List<int> ids, Vec2 goal)
            {
                if (ids.Count == 0) return;
                ExecuteOrder(side, new SimCommand { Type = CommandType.Advance, UnitIds = ids.ToArray(),
                    Formation = FormationKind.Compact, Points = new[] { goal } }, false);
            }
            AdvanceTo(defenders, threat);
            AdvanceTo(reserves, Home(1-side));
            for (int i = 0; i < squads.Length; i++) AdvanceTo(squads[i], State.Points[i].Pos);
            if (escort.Count > 0)
                ExecuteOrder(side, new SimCommand { Type = CommandType.Convoy, TargetId = caravan.Id,
                    UnitIds = escort.ToArray() }, false);
        }
    }
}
