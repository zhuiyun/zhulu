using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Jump between arrivals and economic boundaries. Chunk size never changes outcomes.
        public void Advance(long seconds, Action<RealmState> saveday=null)
        {
            if(Paused || seconds<=0) return;
            long end=Time+seconds;
            while (Time<end)
            {
                long next=LinkedWorld||Stewardship?Time+1:Math.Min(end,Time-Time%300+300);
                if(Sandbox && Time<180) next=Math.Min(next,Time-Time%15+15);
                foreach(var job in Jobs) next=Math.Min(next,job.Due);
                next=NextGathering(next);
                next=NextPawnEvent(next);
                next=NextEmpire(NextBuildingEvent(next));
                if(next<Time) throw new InvalidOperationException("任务时间损坏");
                int manager=Cells[Topic].Owner;
                if(manager>=0) Powers[manager].Held+=(int)(next-Time);
                // Bill the state that actually occupied [Time,next). End-of-second
                // arrivals and new orders affect only the following interval.
                if(Stewardship && next>Time)SettleSecond();
                Time=next;
                if(LivingWorld&&Time%2==0)
                    for(int side=0;side<Powers.Count;side++)
                    {
                        var f=Powers[side];
                        if(f.Active&&f.Founded&&f.Gathering!=null&&
                            (f.Gathering.Length>0&&Array.Exists(f.Gathering,t=>t!=null&&t.Sheltered)||
                             Jobs.Exists(j=>j.Kind=="move"&&j.Next==f.Capital&&j.To==f.Capital&&j.Side!=side)))
                            ShelterWorkers(side,f);
                    }
                bool changed=FinishGathering();
                changed=AdvancePawns() || changed;
                if(Empire && DirectControl) JoinFieldBattles();
                changed=AdvanceBuildings() || changed;
                if(LinkedWorld)
                {
                    SwapSeat();
                    try
                    {
                        changed=AdvancePawns()||changed;
                        JoinFieldBattles();
                        changed=AdvanceBuildings()||changed;
                    }
                    finally {SwapSeat();}
                }
                for(int i=0;i<Jobs.Count;)
                {
                    var job=Jobs[i];
                    if(job.Due>Time) { i++; continue; }
                    Jobs.RemoveAt(i);
                    Finish(job);
                    changed=true;
                }
                if(Sandbox && Time<=180 && Time%15==0) { WorldOpening(); changed=true; }
                if(Stewardship && Time%300==0)
                {
                    FinishTowns();
                    ReviewDistricts();
                    changed=true;
                }
                if(Time%300==0)
                {
                    if(!Stewardship)Economy();
                    WorldBuildingIncome();
                    if(Sandbox) WorldPulse();
                    if(Time%Session==0) Council();
                    Pacts.RemoveAll(p=>p.Peace<=Time && p.Transit<=Time && p.Trade<=Time && p.War<=Time);
                    CheckMilestones();
                    if(Time%900==0) Strategy();
                    changed=true;
                }
                changed=FinishTowns()||changed;
                changed=AdvanceEmpire()||changed;
                if(LivingWorld && Empire && Time>=60 && Time%5==0)
                    changed=CampaignDecisions()||changed;
                SyncWorldArmies();
                if(LinkedWorld)
                {
                    SwapSeat();
                    try {SyncWorldArmies();if(Time%5==0)AutoTrain();}
                    finally {SwapSeat();}
                }
                if(changed) Observe();
                if(CalendarSeconds%86400==0) saveday?.Invoke(this);
            }
        }

        public int Weight(int side)
        {
            int weight=0;
            foreach(var c in Cells) if(c.Owner==side) weight+=4*c.Garrison;
            foreach(var j in Jobs) if(j.Side==side && (j.Kind=="move" || j.Kind=="aid" || j.Kind=="deploy")) weight+=4*j.Number;
            if (DirectControl && side == Player) foreach (var p in Pawns) weight += 4 * p.Soldiers;
            if(IsPeer(side))foreach(var p in PeerPawns)weight+=4*p.Soldiers;
            return weight;
        }

        // S2: 现存驻军规模（不含农民/侦察兵/在途，区别于 Empire.cs 的 Headcount）。
        // 无欠粮时跳过全图统计。策略阶段复用地区链表统计结果。
        public double SupplyEfficiency(int side, int garrison=-1)
        {
            if(Stewardship)return (1000-FiscalPenalty(Powers[side]))/1000.0;
            int debt=Powers[side].RationCarry;
            if(debt<EconomyTuning.ArrearsOnset)return 1;
            if(garrison<0)garrison=GarrisonTotal(side);
            return EconomyTuning.Efficiency(EconomyTuning.ArrearsPenalty(debt,garrison));
        }

        private int GarrisonTotal(int side)
        {
            int total=0;
            foreach(var c in Cells)
                if(c.Owner==side && (!Sandbox || Powers[side].Founded))
                    total+=c.Garrison;
            return total;
        }

        private void Economy()
        {
            // S2: 分段军需按势力现存驻军规模查表。规模先单遍统计，
            // 保持 O(Cells) 与稳定遍历顺序（同 Seed 复现前提，S1 §5 约束①）。
            var head=new int[Powers.Count];
            var coinCarry=new int[Powers.Count];
            foreach(var c in Cells)
            {
                if(c.Owner<0 || c.Owner>=head.Length) continue;
                if(Sandbox && !Powers[c.Owner].Founded) continue;
                head[c.Owner]+=c.Garrison;
            }
            foreach(var c in Cells)
            {
                if(c.Owner<0) continue;
                var f=Powers[c.Owner];
                if(Sandbox && !f.Founded) continue;
                if(c.CrisisUntil<=Time) { c.Crisis=0; c.CrisisUntil=0; }
                int food=c.Capital ? 18 : 2+c.Level*2+(c.Good==0 ? 2 : 0);
                int metal=c.Capital ? 8 : 1+c.Level+(c.Good==1 ? 2 : 0);
                // Outlying occupied world sites contribute modest forage and tax ("以战养战").
                if(Sandbox && !c.Capital)
                {
                    if(c.Site==WorldSite.Clearing) food=metal=0;
                    else { food=4; metal=3; }
                }
                f.Food+=c.Crisis==1 ? food/2 : food;
                if(Empire)f.Coins+=metal;else f.Metal+=c.Crisis==3 ? metal/2 : metal;
                int rawFood=EconomyTuning.RosterFoodBase(c.Roster,c.Garrison);
                f.RationCarry+=EconomyTuning.UpkeepCostForBase(head[c.Owner],rawFood);
                coinCarry[c.Owner]+=EconomyTuning.RosterCoinCarry(c.Roster,c.Garrison);
            }
            foreach(var job in Jobs)
            {
                if(job.Kind=="move" || job.Kind=="aid")
                {
                    Powers[job.Side].RationCarry+=EconomyTuning.RosterFoodBase(job.Units,job.Number);
                    coinCarry[job.Side]+=EconomyTuning.RosterCoinCarry(job.Units,job.Number);
                }
            }
            if(LinkedWorld) foreach(var p in PeerPawns)
            {
                if(p.Soldiers<=0) continue;
                Powers[Peer].RationCarry+=EconomyTuning.UnitFoodBase(p.Troop)*p.Soldiers;
                coinCarry[Peer]+=EconomyTuning.UnitCoinCarry(p.Troop)*p.Soldiers;
            }
            if(DirectControl) foreach(var p in Pawns)
            {
                if(p.Soldiers<=0) continue;
                Local.RationCarry+=EconomyTuning.UnitFoodBase(p.Troop)*p.Soldiers;
                coinCarry[Player]+=EconomyTuning.UnitCoinCarry(p.Troop)*p.Soldiers;
            }
            foreach(var p in Pacts) if(p.Trade>=Time)
            {
                Powers[p.A].Food+=3;
                Powers[p.B].Food+=3;
                Powers[p.A].Metal+=2;
                Powers[p.B].Metal+=2;
            }
            for(int i=0;i<Powers.Count;i++)
            {
                var f=Powers[i];
                int pay=Math.Min(f.Food,f.RationCarry/100);
                f.Food-=pay;
                f.RationCarry-=pay*100;
                if(Empire && f.Active && (!Sandbox || f.Founded))
                {
                    int coinPay=EconomyTuning.CoinUpkeep(head[i])+coinCarry[i]/100;
                    if(coinPay>0) f.Coins=Math.Max(0,f.Coins-coinPay);
                }
            }
        }

        // Read-only estimate of net food change per simulated day (1440s ≈ 5 upkeep ticks).
        public int EstimateDailyGrainNet(int side)
        {
            if(side<0 || side>=Powers.Count) return 0;
            var f=Powers[side];
            if(!f.Active || (Sandbox && !f.Founded)) return 0;
            if(Stewardship)return Treasury(side).DailyFood(f);
            int head=0, incomePerTick=0, upkeepCarry=0;
            foreach(var c in Cells)
            {
                if(c.Owner!=side) continue;
                head+=c.Garrison;
            }
            foreach(var c in Cells)
            {
                if(c.Owner!=side) continue;
                int food=c.Capital ? 18 : 2+c.Level*2+(c.Good==0 ? 2 : 0);
                if(Sandbox && !c.Capital) food=c.Site==WorldSite.Clearing ? 0 : 4;
                incomePerTick+=c.Crisis==1 ? food/2 : food;
                upkeepCarry+=EconomyTuning.UpkeepCostForBase(head,EconomyTuning.RosterFoodBase(c.Roster,c.Garrison));
            }
            foreach(var job in Jobs)
                if(job.Side==side && (job.Kind=="move" || job.Kind=="aid")) upkeepCarry+=EconomyTuning.RosterFoodBase(job.Units,job.Number);
            if(DirectControl && side==Player) foreach(var p in Pawns) if(p.Soldiers>0) upkeepCarry+=EconomyTuning.UnitFoodBase(p.Troop)*p.Soldiers;
            if(LinkedWorld && side==Peer && PeerPawns!=null) foreach(var p in PeerPawns) if(p.Soldiers>0) upkeepCarry+=EconomyTuning.UnitFoodBase(p.Troop)*p.Soldiers;
            foreach(var p in Pacts) if(p.Trade>=Time && (p.A==side || p.B==side)) incomePerTick+=3;
            // Each upkeep tick runs every 300s (~4.8 ticks/day); Empire minute income runs 24 times/day.
            int minuteFood=0;
            if(Empire)
            {
                int farms=Built(side,2);
                minuteFood+=30*farms;
                if(LivingWorld) foreach(var c in Cells)
                    if(c.Owner==side && c.Borough>0 && c.Crisis!=1) minuteFood+=15*c.Borough;
                if(f.Workers>0)
                {
                    int share=side==Player?FoodShare:60;
                    int farmHands=(f.Workers*share+50)/100;
                    minuteFood+=farmHands*(10+Math.Min(6,farms*2));
                }
            }
            int netPerTick=incomePerTick-(upkeepCarry+50)/100;
            return (int)Math.Round(netPerTick*4.8)+minuteFood*24;
        }

        public void EconomySummary(int side, out int foodPerMin, out int coinPerMin, out int upkeepPermille, out int coinUpkeep5m)
        {
            foodPerMin=coinPerMin=coinUpkeep5m=0;
            upkeepPermille=1000;
            if(side<0 || side>=Powers.Count) return;
            var f=Powers[side];
            if(!f.Active || (Sandbox && !f.Founded)) return;
            if(Stewardship)
            {
                var z=Treasury(side);
                foodPerMin=z.InFood; coinPerMin=z.InCoin;
                upkeepPermille=z.Multiplier; coinUpkeep5m=(5*z.MilitaryCoin+50)/100;
                return;
            }
            int farms=Built(side,2), markets=Built(side,3);
            foodPerMin+=30*farms;
            coinPerMin+=15*markets;
            if(LivingWorld) foreach(var c in Cells)
            {
                if(c.Owner!=side || c.Borough<=0) continue;
                if(c.Crisis!=1) foodPerMin+=15*c.Borough;
                if(c.Crisis!=2) coinPerMin+=8*c.Borough;
            }
            if(f.Workers>0)
            {
                int share=side==Player?FoodShare:60;
                int farmHands=(f.Workers*share+50)/100;
                int tradeHands=f.Workers-farmHands;
                foodPerMin+=farmHands*(10+Math.Min(6,farms*2));
                coinPerMin+=tradeHands*(5+Math.Min(4,markets));
            }
            int head=0, coinCarry=0;
            foreach(var c in Cells)
            {
                if(c.Owner!=side) continue;
                head+=c.Garrison;
                coinCarry+=EconomyTuning.RosterCoinCarry(c.Roster,c.Garrison);
            }
            foreach(var j in Jobs)
                if(j.Side==side && (j.Kind=="move" || j.Kind=="aid")) coinCarry+=EconomyTuning.RosterCoinCarry(j.Units,j.Number);
            if(DirectControl && side==Player) foreach(var p in Pawns) if(p.Soldiers>0) coinCarry+=EconomyTuning.UnitCoinCarry(p.Troop)*p.Soldiers;
            if(LinkedWorld && side==Peer && PeerPawns!=null) foreach(var p in PeerPawns) if(p.Soldiers>0) coinCarry+=EconomyTuning.UnitCoinCarry(p.Troop)*p.Soldiers;
            upkeepPermille=EconomyTuning.UpkeepFactor(head);
            coinUpkeep5m=EconomyTuning.CoinUpkeep(head)+coinCarry/100;
        }

        public static string UnitUpkeepHint(int unitId)
        {
            if(unitId==FarmerUnit) return "内政增产 · 零维护";
            int fb=EconomyTuning.UnitFoodBase(unitId), cc=EconomyTuning.UnitCoinCarry(unitId);
            string food=fb==6?"1.5x粮":fb==3?"0.75x粮":"1.0x粮";
            string coin=cc==100?"1台1钱":cc==50?"2车1钱":cc==25?"4医1钱":cc==20?"5骑1钱":"无额外钱";
            return $"维护 {food}·{coin}";
        }

        private void Strategy()
        {
            // Build a stable per-power chain once instead of repeatedly scanning
            // every province for each power, including on very crowded boards.
            var head=new int[Powers.Count];
            Array.Fill(head,-1);
            var nextDistrict=new int[Cells.Count];
            var stationed=new int[Powers.Count];
            for(int i=Cells.Count-1;i>=0;i--)
            {
                int owner=Cells[i].Owner;
                if(owner<0) continue;
                stationed[owner]+=Cells[i].Garrison;
                nextDistrict[i]=head[owner];
                head[owner]=i;
            }
            // Count committed troops once. Later seats see orders already issued
            // this round, without a full job scan for every candidate.
            var threats=new int[Cells.Count];
            var support=new int[Cells.Count];
            var committed=new HashSet<(int Side,int To)>();
            foreach(var j in Jobs)
            {
                if(j.Kind!="move" && j.Kind!="aid") continue;
                if(j.Kind=="aid" || j.Side==Cells[j.To].Owner) support[j.To]+=j.Number;
                else threats[j.To]+=j.Number;
                committed.Add((j.Side,j.To));
            }
            for(int a=0; a<Powers.Count; a++)
            {
                var f=Powers[a];
                if(!f.Active || Sandbox && !f.Founded) continue;
                if((a==Player || IsPeer(a)) && !AllAI)
                {
                    if(f.DelegateUntil<=Time) { f.Policy=0; continue; }
                    string kind=f.Policy==1 ? (Cells[f.Capital].Level<2 ? "mine":"road") : f.Policy==2 ? "project" : "raise";
                    BuildFor(a,f.Capital,kind,stationed[a],true);
                    continue;
                }
                if(LivingWorld)continue; // Military orders use staggered campaign decisions.
                int source=f.Capital, target=-1, best=int.MinValue, send=0;
                int urgent=-1, urgency=0, donor=-1, relief=0;
                for(int i=head[a]; i>=0; i=nextDistrict[i])
                {
                    var c=Cells[i];
                    int deficit=threats[i]-support[i]-c.Garrison+1;
                    if(deficit>urgency && threats[i]>0)
                    {
                        urgent=i; urgency=deficit;
                    }
                    if(c.Garrison<4) continue;
                    int reserve=c.Capital?2:1;
                    foreach(int n in Neighbors(i))
                    {
                        var enemy=Cells[n];
                        if(enemy.Owner>=0 && enemy.Owner!=a && !Protected(enemy.Owner,c))
                            reserve=Math.Max(reserve,Math.Min(c.Garrison/2,enemy.Garrison-1));
                    }
                    reserve=Math.Max(reserve,threats[i]-support[i]+1);
                    int available=c.Garrison-reserve;
                    if(available<=0) continue;
                    foreach(int id in Neighbors(c.Id))
                    {
                        var dest=Cells[id];
                        if(dest.Owner==a || Protected(a,dest) || committed.Contains((a,id))) continue;
                        var guard=BorderGuard(dest,a);
                        int defense=dest.Garrison+support[id]+(guard==null?0:Math.Min(4,guard.Garrison-2));
                        if(available<=defense) continue;
                        int score=Math.Min(12,available-defense)-Leg(dest,a)/40+Roll(id,(int)(Time/900)+a,6)
                            +(Sandbox ? WorldPreference(a,c,dest) : 0)
                            +(id==Topic ? 25 : 0)+(dest.Owner<0 ? 4 : 0)
                            +(dest.Owner>=0 && Relation(a,dest.Owner)?.War>Time ? 28 : 0);
                        if(score>best)
                        {
                            best=score; source=c.Id; target=id;
                            send=Math.Min(available,defense+Math.Max(3,(available-defense)/2));
                        }
                    }
                }
                if(urgent>=0)
                {
                    foreach(int n in Neighbors(urgent))
                    {
                        var ally=Cells[n];
                        if(ally.Owner!=a || threats[n]>0) continue;
                        int free=ally.Garrison-Math.Max(2,ally.Garrison/2);
                        if(free>relief) { donor=n; relief=free; }
                    }
                    if(donor>=0) Dispatch(a,donor,urgent,Math.Min(urgency+1,relief));
                    if(Empire){if(Built(a,4)>0)Enlist(a,-5,1,2);continue;}
                    if(BuildFor(a,urgent,"raise",stationed[a])=="") continue;
                }
                else if(target>=0 && Roll(a,(int)(Time/900),4)<=Difficulty+1 &&
                        Dispatch(a,source,target,send)=="") threats[target]+=send;
                if(Empire||f.Minor && Time%3600!=0) continue;
                if(!f.Project && Time%Session>=10800 && f.Food>100) BuildFor(a,source,"project",stationed[a]);
                else if(Cells[source].Level<2 && f.Food>100) BuildFor(a,source,"mine",stationed[a]);
                else if(!Cells[source].Road && f.Food>140) BuildFor(a,source,"road",stationed[a]);
                else
                {
                    var weak=Cells[source];
                    for(int i=head[a]; i>=0; i=nextDistrict[i])
                        if(Cells[i].Garrison<weak.Garrison) weak=Cells[i];
                    BuildFor(a,weak.Id,"raise",stationed[a]);
                }
            }
        }

        private void Council()
        {
            int most=0, leader=Player;
            foreach(var f in Powers) if(!f.Minor) most=Math.Max(most,f.Held);
            int before=Local.Score;
            for(int i=0;i<Powers.Count;i++)
            {
                var f=Powers[i];
                if(!f.Minor && f.Active)
                {
                    if(most>0 && f.Held==most) f.Score++;
                    if(f.Project) f.Score++;
                    if(Pacts.Exists(p=>(p.A==i || p.B==i) && p.Trade>=Time)) f.Score++;
                    if(f.Score>Powers[leader].Score) leader=i;
                }
                f.Held=0;
                f.Project=false;
            }
            Note($"议会第 {Time/Session} 期 · 声望 +{Local.Score-before}");
            if(Time%Week==0)
            {
                string verdict=$"第 {Time/Week} 届议会 · {Powers[leader].Name} 领衔，己方声望 {Local.Score}";
                if(leader==Player && Local.Score>0) Award(CouncilVictory,"九州共主");
                History.Add(verdict);
                Note(verdict);
                foreach(var f in Powers) f.Score=0;
            }
            if(Time%86400!=0) return;
            Topic=Roll((int)(Time/86400),50,Sandbox ? Starts[WorldIndex]*7 : Cells.Count);
            DailyChanges();
            if(Sandbox) return; // WorldPulse is responsible for the capped population.
            // Border settlements can break away. Minor powers may rejoin a neighbouring state.
            int start=Roll((int)(Time/86400),90,Cells.Count);
            int frontier=0;
            foreach(var district in Cells) if(!district.Capital) frontier++;
            for(int j=0;j<Cells.Count;j++)
            {
                var c=Cells[(j+start)%Cells.Count];
                if(c.Owner<0 || c.Owner==Player || Jobs.Exists(x=>x.To==c.Id)) continue;
                var owner=Powers[c.Owner];
                if(!c.Capital && !owner.Minor && c.Garrison<6 && Time/86400%2==1 && frontier>1)
                {
                    int soldiers=c.Garrison;
                    AddPower(c.Id,"新"+c.Name,true);
                    c.Garrison=soldiers;
                    var free=Powers[c.Owner];
                    free.Food=owner.Food/4;
                    free.Metal=owner.Metal/4;
                    owner.Food-=free.Food;
                    owner.Metal-=free.Metal;
                    Note("边地成立新自治领");
                    break;
                }
                if(!owner.Minor || !c.Capital || Time/86400%2!=0 || Jobs.Exists(x=>x.Side==c.Owner)) continue;
                int next=-1;
                foreach(int id in Neighbors(c.Id))
                {
                    int b=Cells[id].Owner;
                    if(b>=0 && b!=Player && !Powers[b].Minor) next=b;
                }
                if(next<0 || Relation(c.Owner,Player)!=null || Jobs.Exists(job=>job.Kind=="aid" && job.To==c.Id)) continue;
                int old=c.Owner;
                foreach(var district in Cells) if(district.Owner==old) district.Owner=next;
                Powers[next].Food+=owner.Food;
                Powers[next].Metal+=owner.Metal;
                Powers[next].RationCarry+=owner.RationCarry;
                owner.Food=owner.Metal=owner.RationCarry=0;
                owner.Active=false;
                Pacts.RemoveAll(p=>p.A==old || p.B==old);
                c.Capital=false;
                Note(owner.Name+" 加入"+Powers[next].Name);
                break;
            }
        }
    }
}
