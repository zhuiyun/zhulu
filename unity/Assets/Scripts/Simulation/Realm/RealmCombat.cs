using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // Mirror roster edits for the visible front only. Each nibble stores
    // one plus the previous index. Zero means a previously unseen soldier.
    // No unit types, job counts, targeting or damage are derived from this.
    internal struct ExchangeOrder
    {
        const int Limit=12;
        ulong _previous;
        internal static ExchangeOrder Initial => new ExchangeOrder{_previous=0xCBA987654321UL};

        internal void ReplaceWithLast(int at,int last)
        {
            if((uint)at>=Limit)return;
            ulong source=last<Limit ? (_previous>>(last*4))&15UL : 0;
            _previous=(_previous & ~(15UL<<(at*4))) | (source<<(at*4));
        }

        internal void RemoveAt(int at)
        {
            if((uint)at>=Limit)return;
            ulong below=(1UL<<(at*4))-1;
            _previous=(_previous&below) | ((_previous>>4)&~below);
        }

        internal int SurvivingRank(int original,int count)
        {
            for(int i=0;i<count && i<Limit;i++)
                if((int)((_previous>>(i*4))&15)==original+1)return i;
            return -1;
        }
    }

    public sealed partial class RealmState
    {
        struct Line
        {
            public int Count,Health,Power,Horse,Pike,Bow,Shield,Medicine,Support,Bonus;
        }

        static Line MeasureLine(IList<int> roster,int count,int initial,int formation,MapKind terrain,bool charge)
        {
            if(count<=0) return new Line();
            var line=new Line{Count=count};
            bool rough=terrain is MapKind.Forest or MapKind.Ridge;
            for(int i=0;i<count;i++)
            {
                int id=roster!=null && i<roster.Count && Soldier(roster[i])?roster[i]:0;
                var spec=RealmRules.Catalog[Units[id]];
                line.Health+=spec.MaxHp;
                if(id==9)line.Power+=10;
                switch(spec.BaseKind)
                {
                    case "guard":line.Shield++;line.Power+=100;break;
                    case "pike":line.Pike++;line.Power+=90;break;
                    case "bow":line.Bow++;line.Power+=125;break;
                    case "cavalry":line.Horse++;line.Power+=120+(rough?-25:charge?35:0);break;
                    case "medic":line.Medicine++;line.Power+=45;break;
                    case "scout":line.Power+=rough?140:85;break;
                    case "breaker":line.Power+=70;break;
                    default:line.Support++;line.Power+=65;break;
                }
            }
            line.Bonus=Math.Min(15,line.Support*100/count)-(count*2<initial?15:0);
            line.Bonus+=formation switch {
                1=>line.Pike*16/count,2=>rough?10:0,3=>line.Bow*15/count,
                4=>charge?20:0,5=>line.Horse*16/count,6=>line.Shield*12/count,
                7=>rough?12:0,8=>(line.Pike+line.Bow)*8/count,_=>0};
            return line;
        }

        // Residual wounds travel with the march, so a save between volleys replays exactly.
        int Volley(Line us,Line enemy,int side,int tempo,ref int wounds)
        {
            if(us.Count<=0 || enemy.Count<=0 || enemy.Health<=0) return 0;
            long counter=45L*us.Pike*enemy.Horse+30L*us.Horse*enemy.Bow-30L*us.Bow*enemy.Shield;
            int bonus=us.Bonus+(int)(counter/us.Count/enemy.Count)-Math.Min(25,enemy.Medicine*100/enemy.Count);
            // A treasury deficit slows replacements, not the swing of a weapon.
            // Neither a large stockpile nor a last-second road cut changes damage.
            int supply=side<0 || Stewardship?1000:(int)(SupplyEfficiency(side)*1000);
            long damage=(long)us.Power*(100+bonus)/us.Count*135*enemy.Count/enemy.Health*supply/10000;
            long total=wounds+Math.Max(150L,Math.Min(3000L,damage))*Math.Min(tempo,us.Count);
            wounds=(int)(total%1000);
            return Math.Min(enemy.Count,(int)(total/1000));
        }

        static int CasualtyTier(int id)
        {
            if(!Soldier(id)) return 0;
            return RealmRules.Catalog[Units[id]].BaseKind switch
            {
                "guard" or "pike" or "breaker" => 0,
                "cavalry" or "scout" => 1,
                "bow" => 2,
                _ => 3
            };
        }

        static ExchangeOrder RemoveCasualties(List<int> roster,int killed)
        {
            var order=ExchangeOrder.Initial;
            for(int k=0;k<killed && roster.Count>0;k++)
            {
                int pick=roster.Count-1, best=CasualtyTier(roster[pick]);
                for(int i=roster.Count-2;i>=0 && best>0;i--)
                {
                    int tier=CasualtyTier(roster[i]);
                    if(tier<best){ best=tier; pick=i; }
                }
                order.RemoveAt(pick);
                roster.RemoveAt(pick);
            }
            return order;
        }

        static ExchangeOrder DropAttackUnits(RealmJob job,int lost)
        {
            int[] units=job.Units;
            int before=job.Number;
            var order=ExchangeOrder.Initial;
            if(units==null || lost<=0) return order;
            int len=Math.Min(before,units.Length);
            for(int k=0;k<lost && len>0;k++)
            {
                int pick=len-1, best=CasualtyTier(units[pick]);
                for(int i=len-2;i>=0 && best>0;i--)
                {
                    int tier=CasualtyTier(units[i]);
                    if(tier<best){ best=tier; pick=i; }
                }
                len--;
                order.ReplaceWithLast(pick,len);
                if(pick<len)
                {
                    units[pick]=units[len];
                    // The replacement keeps its own group and temporary
                    // detachment flag, including when it takes the last post.
                    var groups=job.FieldGroups;
                    if(groups!=null && pick<groups.Length)
                        groups[pick]=len<groups.Length ? groups[len] : 0;
                }
            }
            return order;
        }

        public string CombatSummary(RealmJob job,Province cell)
        {
            if(job==null || cell==null || job.Number<=0 || cell.Garrison<=0) return "";
            var a=MeasureLine(job.Units,job.Number,job.InitialForce,job.Formation,cell.Terrain,job.ContactTime==Time);
            var d=MeasureLine(cell.Roster,cell.Garrison,job.InitialDefense,0,cell.Terrain,false);
            if(!Stewardship && job.Side>=0 && SupplyEfficiency(job.Side)<.95)
                return $"缺粮 -{Math.Round((1-SupplyEfficiency(job.Side))*100)}%";
            if(a.Pike*d.Horse>0 && a.Pike*d.Horse>=a.Horse*d.Bow) return "枪克骑 ↑";
            if(a.Horse*d.Bow>0) return "骑克弓 ↑";
            if(a.Bow>0 && d.Shield*2>=d.Count) return "盾抗箭";
            if(a.Medicine>0 || d.Medicine>0) return "医兵护军";
            if(cell.Terrain is MapKind.River or MapKind.Bay or MapKind.Islands) return "水战地形";
            if(cell.Terrain is MapKind.Ridge or MapKind.Forest) return "险地固守 ↑";
            if(job.ContactTime==Time && a.Horse>0) return "骑兵冲锋 ↑";
            return job.Formation>0 ? "阵型接敌" : "交战中";
        }

        void Exchange(RealmJob job,Province cell)
        {
            if(job.Number<=0 || cell.Garrison<=0) return;
            FitRoster(cell);
            int tempo=Math.Max(1,(job.Number+cell.Garrison)/12);
            var attack=MeasureLine(job.Units,job.Number,job.InitialForce,job.Formation,cell.Terrain,job.ContactTime==Time);
            var defense=MeasureLine(cell.Roster,cell.Garrison,job.InitialDefense,0,cell.Terrain,false);
            if(cell.Terrain is MapKind.Ridge or MapKind.Forest) defense.Bonus+=12;
            if(cell.Capital || cell.Borough>0) defense.Bonus+=Math.Max(0,10-attack.Support*5);
            int killed=Volley(attack,defense,job.Side,tempo,ref job.DefenseWounds);
            int lost=Volley(defense,attack,cell.Owner,tempo,ref job.AttackWounds);
            job.LastExchange=Time;
            job.AttackLost=lost;
            job.DefenseLost=killed;
            job.AttackOrder=DropAttackUnits(job,lost);
            job.Number-=lost;
            cell.Garrison-=killed;
            job.DefenseRemaining=cell.Garrison;
            job.DefenseOrder=ExchangeOrder.Initial;
            if(killed>0 && cell.Garrison>=0 && cell.Roster.Count>cell.Garrison)
                job.DefenseOrder=RemoveCasualties(cell.Roster,cell.Roster.Count-cell.Garrison);
        }
    }
}
