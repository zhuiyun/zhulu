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

        public static int Doctrine(MatchConfig cfg,int side) => cfg.Personality>=1 && cfg.Personality<=7 ?
            cfg.Personality : 1+(int)(SquadRoll(cfg.Seed,side+231)%7);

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

        private void PatrolWater(SimUnit ship)
        {
            if(ship.Engaged || ship.Route.Count>0 || ship.Waypoints.Count>0) return;
            int channelX=ship.Pos.X<42 ? 27 : 57;
            // Cover the approaches on this river only. Prefer contacts actually seen, then rotate bridges.
            var lanes=Map.BridgeRows;
            int lane=(int)((State.Tick/650+ship.Id)%lanes.Length);
            var watch=new Vec2(channelX,lanes[lane]);
            double best=9;
            foreach(var contact in State.AiMemory)
            {
                if(contact.Side!=ship.Side || Math.Abs(contact.Pos.X-channelX)>8) continue;
                double score=Vec2.Distance(ship.Pos,contact.Pos)*.16+Math.Abs(contact.Pos.X-channelX);
                if (score>=best) continue;
                best=score;
                watch=contact.Pos;
            }
            var target=Map.SailSlot(ship.Pos,watch);
            if(Vec2.Distance(ship.Pos,target)<1) return;
            ExecuteOrder(ship.Side,new SimCommand{Type=CommandType.Advance,UnitIds=new[]{ship.Id},Points=new[]{target}},false);
        }

        private void ThinkBattle(int side)
        {
            var cfg = State.Config;
            int difficulty = Math.Clamp(cfg.Difficulty, 0, 2);
            if ((State.Tick-10) % (90-difficulty*30) != 0) return;
            int doctrine=Doctrine(cfg,side);
            var memory = State.AiMemory;
            var force = new List<SimUnit>();
            foreach (var u in State.Units)
            {
                if (u.Side == side)
                {
                    if(u.Role==UnitRole.Boat) { PatrolWater(u); continue; }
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

            var archers = new List<int>();
            var reserves = new List<int>();
            var defenders = new List<int>();
            var flank = new List<int>();
            var wounded = new List<int>();
            int ranged=0, spears=0;
            foreach(var c in memory)
                if(c.Side==side)
                {
                    if(c.Kind=="bow" || c.Kind=="crossbow") ranged++;
                    if(c.Kind=="pike") spears++;
                }
            bool castle = !cfg.Front && (cfg.Mode==MatchMode.Siege || cfg.Mode==MatchMode.Survival);
            bool defending = castle && side==cfg.Defender;
            bool regroup = !cfg.Front && FordEconomySim.SupplyEfficiency(State.Players[side])<.78;
            int retreatCount=0;
            var escort = new List<int>();
            var squads = new[] { new List<int>(), new List<int>(), new List<int>() };
            bool trade = !cfg.Front && cfg.Mode == MatchMode.Trade;
            bool conquest = cfg.Front || cfg.Mode == MatchMode.Points || cfg.Mode == MatchMode.Quick || trade;
            int priority = (int)(SquadRoll(cfg.Seed, side + (int)(State.Tick / 1100)*2) % 2) * 2;
            int preferred = 1;
            if (difficulty > 0 && conquest)
            {
                double best = double.NegativeInfinity;
                for (int i = 0; i < State.Points.Count; i++)
                {
                    var p = State.Points[i];
                    double value = p.Active < 0 ? 8 : p.Active == side ? 2 : 10;
                    if (i == 1) value += doctrine==5 ? 4 : 2;
                    if (doctrine==3 && trade && i==0) value+=5;
                    if (doctrine==2 && p.Owner==side && p.Contested) value+=7;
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
                if (!cfg.Front && difficulty>0 && u.Hp<u.MaxHp*(doctrine==1 ? .14 : .28) &&
                    Vec2.Distance(u.Pos,home)>10 && retreatCount < Math.Max(1,force.Count/3))
                {
                    if(u.Order!=CommandType.Return) wounded.Add(u.Id);
                    retreatCount++;
                    continue;
                }
                if (u.Engaged || u.Order==CommandType.Return) continue;
                // A quicker return must not dispatch a wounded unit again before recovery starts.
                if(!cfg.Front && difficulty>0 && u.Hp<u.MaxHp*(doctrine==1 ? .14 : .28) &&
                    Vec2.Distance(u.Pos,home)<1 && State.Tick-u.LastCombatTick<100) continue;
                if(u.Neutral==NeutralRole.BanditArcher && force.Count>1)
                {
                    if(u.Waypoints.Count==0 || danger>0) archers.Add(u.Id);
                    continue;
                }
                if (danger > 0 && defenders.Count < danger + difficulty + (defending || doctrine==2 ? 3 : 1))
                {
                    defenders.Add(u.Id);
                    continue;
                }
                if (caravan != null && escort.Count < Math.Max(2, doctrine==6 ? force.Count*4/5 : force.Count*2/3))
                {
                    escort.Add(u.Id);
                    continue;
                }
                if (!conquest)
                {
                    // After losses, mass the next assault near home instead of
                    // feeding single recruits into the opposing tower.
                    int wave = doctrine==1 ? 2 : (doctrine==2 || doctrine==3 || defending ? 6 : (cfg.Mode == MatchMode.Lords ? 4 : 3));
                    if(regroup && Vec2.Distance(u.Pos,home)<10) continue;
                    if (defending && Vec2.Distance(u.Pos,home)<13 && force.Count<9 && State.Tick%1800<1500) continue;
                    if((u.Role==UnitRole.Cavalry || u.Role==UnitRole.Scout) &&
                        (doctrine==4 || ranged>spears) && difficulty>0 && force.Count>=5 &&
                        u.Waypoints.Count==0 && Vec2.Distance(u.Pos,home)<17)
                    {
                        flank.Add(u.Id);
                        continue;
                    }
                    if (force.Count < wave && Vec2.Distance(u.Pos, home) < 12) continue;
                    if (u.Waypoints.Count == 0 || Vec2.Distance(u.Waypoints[u.Waypoints.Count-1], Home(1-side)) > 10)
                        reserves.Add(u.Id);
                    continue;
                }
                if (u.Waypoints.Count > 0 && u.Order == CommandType.Advance) continue;
                uint group = SquadRoll(cfg.Seed, u.Id + 7) % 5;
                int dest = force.Count < 5 || group == 0 || doctrine==5 && group==1 ? preferred : group <= 2 ? priority : 1;
                if (u.Role == UnitRole.Scout && force.Count >= 6) dest = 2-priority;
                // Guard the same objective as the leader. Raiders peel off
                // only when enough defenders remain to hold the centre.
                if(u.Neutral!=NeutralRole.None)
                    dest=u.Neutral==NeutralRole.Raider && force.Count>=4 ? priority : preferred;
                if (Vec2.Distance(u.Pos, State.Points[dest].Pos) > 2.35) squads[dest].Add(u.Id);
            }
            void AdvanceTo(List<int> ids, Vec2 goal)
            {
                if (ids.Count == 0) return;
                ExecuteOrder(side, new SimCommand { Type = CommandType.Advance, UnitIds = ids.ToArray(),
                    Formation = ranged>=3 ? FormationKind.Loose : ids==defenders ? FormationKind.Compact : FormationKind.Auto, Points = new[] { goal } }, false);
            }
            if(wounded.Count>0) ExecuteOrder(side,new SimCommand{Type=CommandType.Return, UnitIds=wounded.ToArray()},false);
            if(flank.Count>0)
            {
                int lane=priority;
                int least=int.MaxValue;
                foreach(int l in new[]{priority,2-priority})
                {
                    int risk=0;
                    foreach(var c in memory)
                        if(c.Side==side && Math.Abs(c.Pos.Y-State.Points[l].Pos.Y)<7)
                            risk+=c.Kind=="pike" ? 3 : 1;
                    if(risk<least) { least=risk; lane=l; }
                }
                ExecuteOrder(side,new SimCommand{Type=CommandType.Advance, UnitIds=flank.ToArray(),
                    Formation=FormationKind.Wedge,Points=new[]{State.Points[lane].Pos,Home(1-side)}},false);
            }
            if(archers.Count>0)
            {
                var target=danger>0 ? threat : State.Points[preferred].Pos;
                double d=Vec2.Distance(target,home);
                double back=d<.01 ? 1 : Math.Min(1,3.5/d);
                AdvanceTo(archers,new Vec2(target.X+(home.X-target.X)*back,target.Y+(home.Y-target.Y)*back));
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
