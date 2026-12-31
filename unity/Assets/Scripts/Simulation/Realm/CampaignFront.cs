using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Orders always spend real garrisons through Dispatch. A failed route leaves
        // the roster and its reserve intact. Keep searches bounded per decision.
        void CommandFront(int side,RealmPower f,List<Province> land,TreasuryMinute book,int[] routes)
        {
            var inbound=new Dictionary<int,int>();
            var friendly=new Dictionary<int,int>();
            var held=new int[Powers.Count];
            foreach(var c in Cells)if(c.Owner>=0)held[c.Owner]++;
            int leader=-1;
            for(int i=0;i<held.Length;i++)
                if(Powers[i].Active&&(leader<0||held[i]>held[leader]))leader=i;
            foreach(var j in Jobs)
            {
                if(j.Kind!="move"&&j.Kind!="aid")continue;
                var index=j.Side==side?friendly:inbound;
                index.TryGetValue(j.To,out int n);
                index[j.To]=n+j.Number;
            }
            int Incoming(Province c)=>inbound.TryGetValue(c.Id,out int n)?n:0;
            int Support(Province c)=>friendly.TryGetValue(c.Id,out int n)?n:0;
            int Free(Province c)=>Math.Max(0,c.Garrison-Math.Max(c.Capital?3:c.Borough>0 || book!=null && !Mature(c) && Populated(c)?2:1,Incoming(c)-Support(c)+1));
            int attempts=0;
            bool Send(Province from,Province to,int count)
            {
                if(count<=0 || attempts>=5)return false;
                attempts++;
                if(Dispatch(side,from.Id,to.Id,count)!="")return false;
                friendly[to.Id]=Support(to)+count;
                return true;
            }

            // A capital takes precedence over a threatened frontier. If a border
            // cannot be held, save the mobile reserve instead of abandoning the seat.
            Province emergency=null;
            int worst=0;
            foreach(var c in land)
            {
                int shortage=Incoming(c)-Support(c)-c.Garrison+1;
                if(shortage<=0||Incoming(c)==0)continue;
                int priority=shortage+(c.Capital?1000:c.Borough>0?20:0);
                if(book!=null && !c.Capital)
                {
                    if(routes[c.Id]>=0)
                    {
                        var cut=TreasuryRoutes(c.Id);
                        foreach(var other in land)
                            if(other!=c && routes[other.Id]>=0 && cut[other.Id]<0)priority+=6;
                    }
                    else if(book.Isolated>1)priority+=6*BehindGap(side,c,routes);
                }
                if(priority>worst){emergency=c;worst=priority;}
            }
            if(emergency!=null)
            {
                int deficit=Incoming(emergency)-Support(emergency)-emergency.Garrison+2;
                Province refuge=null;
                int ready=0;
                foreach(int id in emergency.Links)
                {
                    var other=Cells[id];
                    if(other.Owner!=side||Incoming(other)>0)continue;
                    ready+=Free(other);
                    if(refuge==null||other.Capital||other.Garrison>refuge.Garrison&&!refuge.Capital)refuge=other;
                }
                if(ready<deficit && !emergency.Capital && refuge!=null && emergency.Garrison>1)
                    Send(emergency,refuge,emergency.Garrison-1);
                else foreach(int id in emergency.Links)
                {
                    var donor=Cells[id];
                    if(donor.Owner!=side||deficit<=0)continue;
                    int count=Math.Min(deficit,Free(donor));
                    if(Send(donor,emergency,count))deficit-=count;
                }
                if(emergency.Capital)return;
            }

            // Neighbours facing the same dominant empire independently commit
            // columns against its borders. Do not break a peace or transit pact.
            bool coalition=leader>=0&&leader!=side&&held[leader]>=Math.Max(8,2*land.Count)
                && !(Relation(side,leader)?.Peace>Time);
            if(coalition && ComputerSeat(leader))
            {
                foreach(var home in land)
                foreach(int id in home.Links)
                {
                    int ally=Cells[id].Owner;
                    if(ally<0||ally==side||ally==leader||!ComputerSeat(ally)||!Powers[ally].Active||
                       held[ally]*2>held[leader]||Relation(side,ally)?.War>Time||Relation(ally,leader)?.Peace>Time)continue;
                    if(!Array.Exists(Cells[id].Links,n=>Cells[n].Owner==leader))continue;
                    var pact=Relation(side,ally);
                    if(pact==null){pact=new Treaty{A=side,B=ally};Pacts.Add(pact);}
                    if(pact.Defense>Time)continue;
                    pact.Peace=Math.Max(pact.Peace,Time+300);
                    pact.Transit=Math.Max(pact.Transit,Time+300);
                    pact.Defense=Time+300;
                }
            }
            if(Difficulty<1 && Roll(side,(int)(Time/60),4)==0)return;
            int fronts=Math.Min(3,1+land.Count/5);
            if(book!=null)
            {
                // Relief gets a chance even under pressure. An expedition cannot
                // borrow against uncollected taxes or the first-capture bonus.
                if(f.RationCarry>=100 || f.BackPay>=100)
                {
                    if(book.Isolated==0)return;
                    fronts=1;
                }
                fronts=Math.Min(fronts,1+Math.Max(0,book.Budget-book.Load)/3);
            }
            var used=new HashSet<int>();
            for(int wave=0;wave<fronts && attempts<5;wave++)
            {
                Province goal=null, staging=null;
                int best=int.MinValue, cover=0;
                foreach(var from in land)
                {
                    if(used.Contains(from.Id)||Incoming(from)>0)continue;
                    foreach(int id in from.Links)
                    {
                        var dest=Cells[id];
                        if(dest.Owner==side||Protected(side,dest)||Support(dest)>0||Allied(side,dest.Owner))continue;
                        int strength=0;
                        foreach(int n in dest.Links)
                            if(Cells[n].Owner==side&&!used.Contains(n))strength+=Free(Cells[n]);
                        var guard=BorderGuard(dest,side);
                        int defense=dest.Garrison+(guard==null?0:Math.Min(4,guard.Garrison-2));
                        if(dest.Capital)defense+=2;
                        int value=WorldPreference(side,from,dest)+Math.Min(20,strength-defense)
                            +(dest.Capital?35:dest.Site==WorldSite.City?15:dest.Site==WorldSite.Village?8:0)
                            +(coalition&&dest.Owner==leader?35:0)+(Relation(side,dest.Owner)?.War>Time?20:0)
                            +Roll(id,(int)(Time/60)+side,7)-Leg(dest,side)/12;
                        if(book!=null)
                        {
                            if(dest.Site==WorldSite.City||dest.Site==WorldSite.Village)value+=6;
                            if(dest.Site==WorldSite.Ruins)value-=10;
                            var plan=FrontierPlan(side,dest,book,routes);
                            if(plan.Restored>0)value+=Math.Min(100,32+plan.Restored*12);
                            else
                            {
                                if(plan.Distance<0 || f.RationCarry>=100 || f.BackPay>=100 ||
                                    f.Food<book.ReserveFood+plan.ExtraFood ||
                                    f.Coins<book.ReserveCoin+plan.ExtraCoin)continue;
                                int strain=Math.Max(0,book.Unsettled-1);
                                if(!dest.Capital && strain>0 && book.Load>book.Budget &&
                                    plan.ExtraCoin>0)continue;
                                value+=Math.Min(8,plan.BaseFood+plan.BaseCoin)-Math.Min(24,plan.Coin+plan.Food-8);
                            }
                        }
                        if(strength<=defense)value-=65;
                        if(value<=best)continue;
                        best=value;goal=dest;staging=from;cover=defense;
                    }
                }
                if(goal==null)break;
                int available=0;
                foreach(int n in goal.Links)if(Cells[n].Owner==side&&!used.Contains(n))available+=Free(Cells[n]);
                if(available<=cover)
                {
                    // Bring up reserves from the interior for the next offensive.
                    Province rear=null;
                    foreach(var c in land)
                        if(c!=staging && !used.Contains(c.Id) && Free(c)>1 && (rear==null||Free(c)>Free(rear)))rear=c;
                    if(rear!=null && Support(staging)==0)Send(rear,staging,Math.Min(Free(rear),cover-available+4));
                    break;
                }
                int remaining=Math.Min(available,cover+Math.Max(3,(available-cover)/2));
                foreach(int n in goal.Links)
                {
                    var source=Cells[n];
                    if(source.Owner!=side||used.Contains(n)||remaining<=0)continue;
                    int send=Math.Min(remaining,Free(source));
                    if(send==0)continue;
                    used.Add(n);
                    if(Send(source,goal,send))remaining-=send;
                }
            }
        }
    }
}
