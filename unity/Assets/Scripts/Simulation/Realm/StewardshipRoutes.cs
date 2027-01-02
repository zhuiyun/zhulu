using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // One frontier decision, quoted against today's recurring income. No loot,
    // extra recruits, casualties or unowned/hidden income enter this estimate.
    public readonly struct DistrictPlan
    {
        public readonly int Distance, Food, Coin, Restored, BaseFood, BaseCoin;
        public readonly int ExtraFood, ExtraCoin;
        internal DistrictPlan(Province c,TreasuryMinute z,int distance,int restored,bool recovers)
        {
            Distance=distance;
            Restored=restored;
            int freight=RealmState.Freight(c,distance);
            int load=1+freight+(recovers?EconomyTuning.ExtraLoad:0);
            Food=1+freight+(recovers?EconomyTuning.SettleFood:0);
            Coin=1+c.Borough*EconomyTuning.HubCost+(recovers?EconomyTuning.SettleCoin:0)
                +EconomyTuning.Surcharge(z.Load+load,z.Budget)-z.Overhead;
            (BaseFood,BaseCoin)=recovers?EconomyTuning.Revenue(c):(0,0);
            // Two guards restore half rates after two minutes. Only quote
            // the cash gap up to that point, not speculative future returns.
            int seconds=EconomyTuning.SettlementWork*60/4;
            ExtraFood=Gap(Food,z.BalanceFood,seconds);
            ExtraCoin=Gap(Coin,z.BalanceCoin,seconds);
        }
        static int Gap(int charge,int balance,int seconds) =>
            (int)((Math.Max(0,100L*charge-balance)*seconds+5999)/6000);
    }

    public sealed partial class RealmState
    {
        // Count only our isolated hinterland. Do not probe the enemy's treasury,
        // troop numbers or visible neighbours when estimating a reconnection.
        int BehindGap(int side,Province gap,int[] route)
        {
            var seen=new HashSet<int>();
            var todo=new Queue<int>();
            void Visit(Province p)
            {
                foreach(int n in p.Links)
                {
                    var next=Cells[n];
                    if(next.Owner!=side || route[n]>=0 || n==gap.Id || seen.Contains(n) ||
                        next.Garrison<=0 && !Mature(next))continue;
                    if(Jobs.Exists(j=>j.Kind=="move" && j.To==n && j.Side!=side && j.ContactTime>0))continue;
                    seen.Add(n);
                    todo.Enqueue(n);
                }
            }
            Visit(gap);
            while(todo.Count>0)Visit(Cells[todo.Dequeue()]);
            return seen.Count;
        }

        DistrictPlan FrontierPlan(int side,Province c,TreasuryMinute z,int[] route)
        {
            int distance=-1;
            foreach(int n in c.Links)
                if(Cells[n].Owner==side && route[n]>=0 && (distance<0 || route[n]+1<distance))
                    distance=route[n]+1;
            int restored=z.Isolated>0 && distance>=0 ? BehindGap(side,c,route) : 0;
            return new DistrictPlan(c,z,distance,restored,Populated(c)&&!IsCamp(c.Site));
        }

        public DistrictPlan PreviewDistrict(int id)
        {
            if(!Stewardship || (uint)id>=Cells.Count || Cells[id].Owner==Player)
                throw new InvalidOperationException("请选择待夺据点");
            var d=TreasuryRoutes();
            return FrontierPlan(Player,Cells[id],Accounts(d,Player)[Player]??new TreasuryMinute(),d);
        }

        // Only suggest a single visible link from the connected side to this
        // pocket. For a besieged junction, look behind it for an alternate
        // crossing. Never promise a route through a second unowned province.
        public (int Site,int Restored) FindSupplyLink(int id,Func<int,bool> inSight)
        {
            if(!Stewardship || (uint)id>=Cells.Count || Cells[id].Owner!=Player ||
                Cells[id].Capital || inSight==null)return (-1,0);
            var d=TreasuryRoutes();
            if(d[id]>=0)return (-1,0);
            var visited=new bool[Cells.Count];
            var pocket=new Queue<int>();
            void Include(int n)
            {
                var c=Cells[n];
                if(visited[n]||c.Owner!=Player||d[n]!=-1||c.Garrison<=0&&!Mature(c))return;
                visited[n]=true;
                pocket.Enqueue(n);
            }
            if(d[id]==-2)
                foreach(int n in Cells[id].Links)Include(n);
            else Include(id);
            int best=-1,restored=0;
            while(pocket.Count>0)
            {
                var c=Cells[pocket.Dequeue()];
                foreach(int n in c.Links)
                {
                    if(visited[n])continue;
                    var gap=Cells[n];
                    if(gap.Owner==Player){Include(n);continue;}
                    visited[n]=true;
                    if(!inSight(n)||gap.Capital||Protected(Player,gap))continue;
                    bool reachable=false;
                    foreach(int link in gap.Links)
                        if(Cells[link].Owner==Player && d[link]>=0){reachable=true;break;}
                    if(!reachable)continue;
                    int count=BehindGap(Player,gap,d);
                    if(count>restored || count==restored && best>=0 &&
                        (gap.Garrison<Cells[best].Garrison || gap.Garrison==Cells[best].Garrison && n<best))
                    {
                        best=n;
                        restored=count;
                    }
                }
            }
            return (best,restored);
        }

        // Hold other orders and stocks fixed. Closing the specified junction
        // still allows every alternative path through friendly land.
        public (int Isolated,int Food,int Coin) SupplyRisk(int id)
        {
            if(!Stewardship || (uint)id>=Cells.Count || Cells[id].Owner!=Player || Cells[id].Capital)
                return default;
            var now=Treasury(Player);
            var then=Accounts(TreasuryRoutes(id),Player)[Player];
            if(then==null)return default;
            return (then.Isolated-now.Isolated,now.BalanceFood-then.BalanceFood,now.BalanceCoin-then.BalanceCoin);
        }
    }
}
