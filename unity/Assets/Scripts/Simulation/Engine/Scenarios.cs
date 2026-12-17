using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        public static int DurationSeconds(MatchMode mode) => mode switch
        {
            MatchMode.Quick => 900,
            MatchMode.Siege => 2700,
            MatchMode.Survival => 0,
            MatchMode.Lords => 1800,
            _ => 1200
        };

        private void RestoreSiegeSupply()
        {
            var cfg=State.Config;
            if(cfg.Front || cfg.Mode!=MatchMode.Siege || cfg.InitialArmy<=0) return;
            // Saves made before SiegeProvisioned assigned the two engines directly
            // after both rosters. IDs are never reused. A guest projection has no
            // host allocation counter, so only trust its explicit supply flags.
            long first=2L*cfg.InitialArmy+1;
            var engines=FordEconomySim.SiegeEngines;
            if(State.NextUnitId<first+engines.Length) return;
            foreach(var u in State.Units)
            {
                long index=u.Id-first;
                if(index>=0 && index<engines.Length && u.Side==1-cfg.Defender && u.Hp>0 && u.Kind==engines[index])
                    u.SiegeProvisioned=true;
            }
        }

        private void PlaceDefenderTower(int side,int flank)
        {
            var home=Home(side);
            int direction=side==0 ? 1 : -1;
            double radius=FordEconomySim.BuildRadius("tower");
            // Keep the original row whenever possible. Large armies can fill it
            // completely, so search farther out on the same flank.
            for(int dy=5;dy<=10;dy++)
            for(int dx=9;dx>=3;dx--)
            {
                var site=new Vec2(home.X+direction*dx,home.Y+flank*dy);
                if(!Map.CanWalk(site.X,site.Y,UnitRole.Builder,0) ||
                    State.Buildings.Exists(b=>Overlap(site,"tower",b)) ||
                    State.Units.Exists(u=>Vec2.Distance(site,u.Pos)<radius+BodyRadius(u.Role))) continue;
                CreateStronghold(side,"tower",site);
                return;
            }
        }

        private void InitScenario()
        {
            var cfg=State.Config;
            if(cfg.Front || cfg.Mode!=MatchMode.Siege && cfg.Mode!=MatchMode.Survival) return;
            cfg.Defender=Math.Clamp(cfg.Defender,0,1);
            int side=cfg.Defender;
            var keep=State.Buildings.Find(b=>b.Kind=="base" && b.Side==side);
            keep.Hp=keep.MaxHp=keep.MaxHp*1.5;
            PlaceDefenderTower(side,-1);
            PlaceDefenderTower(side,1);
            if(cfg.Mode==MatchMode.Siege)
            {
                var attack=State.Players[1-side];
                attack.Food+=FordEconomySim.SiegeOpeningFoodBonus;
                attack.Metal+=100;
                Reinforcements(1-side,0);
            }
            Emit(-1,"scenario", (side==0 ? "西岸" : "东岸") + (cfg.Mode==MatchMode.Siege ?
                "守城 · 守至 45 分钟或先破敌城" : "守城 · 每 90 秒有新敌军抵达"),State.Points[1].Pos);
        }

        void Reinforcements(int side,int wave)
        {
            int count=wave==0 ? FordEconomySim.SiegeEngines.Length : 4+wave*2;
            var ids=new List<int>();
            var home=Home(side);
            var occupied=new HashSet<int>();
            foreach(var u in State.Units) occupied.Add(FordMapSim.Index(u.Pos));
            foreach(var b in State.Buildings)
            {
                int r=(int)Math.Ceiling(FordEconomySim.BuildRadius(b.Kind));
                for(int x=-r;x<=r;x++) for(int y=-r;y<=r;y++)
                    occupied.Add(FordMapSim.Index(new Vec2(b.Pos.X+x,b.Pos.Y+y)));
            }
            for(int i=0;i<count;i++)
            {
                string kind=wave==0 ? FordEconomySim.SiegeEngines[i] :
                    (i+wave)%9==0 ? "breaker" : i%5==1 ? "pike" : i%5==2 ? "bow" :
                    i%5==3 ? "cavalry" : "guard";
                var spot=Map.SnapToLand(new Vec2(home.X+(side==0 ? 5 : -5),home.Y+i%9-4),UnitRole.Cart,State.Tick,occupied);
                if (!occupied.Add(FordMapSim.Index(spot))) break;
                var unit=SpawnUnit(side,kind,spot);
                unit.SiegeProvisioned=wave==0;
                ids.Add(unit.Id);
            }
            if (wave>0)
            {
                Emit(-1,"wave",$"第 {wave} 波援军抵达 · {ids.Count} 人",State.Points[1].Pos);
                // Orders are private until units are seen. Replays derive the wave from the tick.
                ExecuteOrder(side,new SimCommand{Type=CommandType.Advance, UnitIds=ids.ToArray(),
                    Formation=FormationKind.Wedge,Points=new[]{Home(1-side)}},false);
            }
        }

        private bool ResolveScenario()
        {
            var cfg=State.Config;
            if(cfg.Front || cfg.Mode<MatchMode.Quick) return false;
            bool west=false,east=false;
            double hpWest=0,hpEast=0;
            foreach(var b in State.Buildings)
                if(b.Kind=="base" && b.Hp>0)
                {
                    if(b.Side==0) { west=true; hpWest=b.Hp/b.MaxHp; }
                    else { east=true; hpEast=b.Hp/b.MaxHp; }
                }
            if(!west || !east)
            {
                FinishMatch(west==east ? -1 : west ? 0 : 1, west==east ? "双方主城同时失守" : "主城失守");
                return true;
            }
            if(cfg.Mode==MatchMode.Survival)
            {
                if(State.Tick>0 && State.Tick%900==0) Reinforcements(1-cfg.Defender,(int)(State.Tick/900));
                return true;
            }
            bool timedOut=State.Tick>=10L*DurationSeconds(cfg.Mode);
            if(cfg.Mode==MatchMode.Siege)
            {
                if(timedOut) FinishMatch(cfg.Defender,"守城成功");
                return true;
            }
            if(State.Tick%10==0 && State.Tick>600)
            {
                foreach(var point in State.Points)
                    if(point.Active>=0 && !point.Contested) State.Score[point.Active]++;
            }
            if(timedOut)
            {
                int lead=State.Score[0].CompareTo(State.Score[1]);
                if(lead==0) lead=hpWest.CompareTo(hpEast);
                FinishMatch(lead==0 ? -1 : lead>0 ? 0 : 1,lead==0 ? "双方平分秋色" :
                    State.Score[0]==State.Score[1] ? "同分 · 主城耐久领先" : "遭遇战 · 据点积分领先");
            }
            return true;
        }
    }
}
