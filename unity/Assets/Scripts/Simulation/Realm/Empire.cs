using System;
using System.Collections.Generic;
namespace Zhulu.Simulation
{
    public readonly struct TrainingQuote
    {
        public readonly int Food, Coins, Duration;
        internal TrainingQuote(int unit,double efficiency)
        {
            Food=(int)(RealmState.Grain[unit]/efficiency);
            Coins=(int)(RealmState.Cash[unit]/efficiency);
            Duration=(int)(RealmState.Seconds[unit]/efficiency);
        }
    }
    [Serializable] public sealed class Production
    {
        public int Side, Facility, Unit, Count, Reinforce;
        // End remains the final deadline for compatibility with existing saves.
        // Count is the number still reserved, including the unit in training.
        public long End;
        // Zero duration identifies legacy orders, which always paid the base price.
        public int PaidFood, PaidCoins, UnitSeconds;
        public int FoodPerUnit => UnitSeconds>0 ? PaidFood : RealmState.Grain[Unit];
        public int CoinsPerUnit => UnitSeconds>0 ? PaidCoins : RealmState.Cash[Unit];
        public int Duration => UnitSeconds>0 ? UnitSeconds : RealmState.Seconds[Unit];
        public long Next => End-(Count-1L)*Duration;
    }
    public sealed partial class RealmState
    {
        public bool Empire;
        public long AlertUntil;
        public int AlertCount;
        public bool EndSeen;
        public bool WonEmpire => Local.Founded && Local.Active && Powers.FindAll(f=>!f.Minor&&f.Active).Count==1;
        public int IncomingAt(WorldBuilding tower,int radius)
        {
            int total=0;
            foreach(var job in Jobs)
            {
                if(job.Kind!="move"||job.Side==Player||job.To!=Local.Capital)continue;
                var from=Cells[job.At];var to=Cells[job.Next];
                float t=MarchProgress(job,Time);
                float x=from.X+((to.Id==Local.Capital?Local.HomeX:to.X)-from.X)*t;
                float y=from.Y+((to.Id==Local.Capital?Local.HomeY:to.Y)-from.Y)*t;
                if((x-tower.X)*(x-tower.X)+(y-tower.Y)*(y-tower.Y)<=radius*radius)total+=job.Number;
            }
            return total;
        }
        void TowerWatch()
        {
            if(!DirectControl||AllAI)return;
            foreach(var tower in Buildings)
            {
                if(tower.Kind!="tower"||!tower.Ready||tower.Health<=0)continue;
                int incoming=IncomingAt(tower,16);
                if(incoming==0)continue;
                if(!tower.Silent&&AlertUntil<=Time){AlertCount=incoming;AlertUntil=Time+12;Note("警戒箭塔 · 敌军来袭 "+incoming+" 人");}
                RealmJob target=null;int high=int.MinValue;
                foreach(var job in Jobs)
                {
                    if(job.Kind!="move"||job.Side==Player||job.To!=Local.Capital)continue;
                    var from=Cells[job.At];var to=Cells[job.Next];float t=MarchProgress(job,Time);
                    float x=from.X+((to.Id==Local.Capital?Local.HomeX:to.X)-from.X)*t-tower.X;
                    float y=from.Y+((to.Id==Local.Capital?Local.HomeY:to.Y)-from.Y)*t-tower.Y;
                    float d=x*x+y*y;if(d>64)continue;
                    var units=Powers[job.Side].Drilled;
                    int score=-(int)(d*10);
                    if(units!=null&&(tower.Priority==1&&units[3]>0||tower.Priority==2&&units[4]+units[5]>0))score+=700;
                    if(score>high){high=score;target=job;}
                }
                if(target!=null&&--target.Number<=0)Jobs.Remove(target);
            }
        }
        public List<Production> Orders=new List<Production>();
        public static readonly string[] Sites={"base","house","farm","market","camp","workshop","clinic","wall","gate","tower","stakes","trap"};
        public static readonly string[] SiteLabels={"主城","民居","农田","市集","军营","攻城工坊","医馆","城墙","城门","警戒箭塔","拒马","陷阱"};
        public static readonly int[] Prices={0,60,50,90,120,180,100,15,65,100,25,30};
        public static readonly string[] Units={"guard","pike","bow","cavalry","ram","breaker","medic","farmer"};
        public static readonly string[] UnitLabels={"盾卫","长枪兵","弓手","骑兵","冲车","投石车","军医","农民"};
        public static readonly int[] Grain={30,25,25,50,20,30,40,30}, Cash={10,15,20,40,100,150,30,0},
            Seconds={8,8,10,15,25,35,12,8},Unlock={1,1,1,2,2,3,2,1},Facility={4,4,4,4,5,5,6,0};
        public static int Price(string k)=>Prices[Array.IndexOf(Sites,k)];
        public void EnableEmpire()
        {
            Orders??=new List<Production>();
            if(Empire) { StartOpeningWork(); return; }
            Empire=true;
            foreach(var f in Powers)
            {
                if(Time==0 && !f.Founded) {f.Coins=860; f.Wood=f.Metal=f.Horses=f.Plans=0;}
                Normalize(f);
            }
            foreach(var b in Buildings)
            {
                if(b.Kind=="stable")b.Kind="house";
                if(b.Kind=="lumber"||b.Kind=="ore")b.Kind="market";
            }
            StartOpeningWork();
        }
        static void Normalize(RealmPower f)
        {
            f.Coins+=f.Wood/2+f.Metal+f.Horses*4+f.Plans*10;
            f.Wood=f.Metal=f.Horses=f.Plans=0;
            if(f.Tier<1)f.Tier=1;
            if(f.Infrastructure==null||f.Infrastructure.Length!=12)f.Infrastructure=new int[12];
            if(f.Drilled==null||f.Drilled.Length!=7)f.Drilled=new int[7];
        }
        int Built(int a,int k)
        {
            if(k==0)return Powers[a].Founded?1:0;
            if(LivingWorld && (a!=Player||AllAI))
            {
                int ready=0;
                if(Powers[a].Town!=null)foreach(var b in Powers[a].Town)if(b.Ready&&b.Kind==Sites[k]&&b.Health>0)ready++;
                return ready;
            }
            if(a!=Player||AllAI)
            {
                var buildings=Powers[a].Infrastructure;
                return buildings==null||k>=buildings.Length?0:buildings[k];
            }
            int n=0;
            foreach(var b in Buildings)if(b.Ready&&b.Kind==Sites[k]&&b.Health>0)n++;
            return n;
        }
        public int Capacity(int a)=>(Powers[a].Tier==1?20:Powers[a].Tier==2?40:80)+10*Built(a,1);
        public int Reserved(int a){int n=0;foreach(var o in Orders)if(o.Side==a)n+=o.Count;return n;}
        int Headcount(int a)
        {
            if(a==Player&&!AllAI)return Population;
            var f=Powers[a];
            if(!LivingWorld)return f.Workers+f.Scouts+f.FieldCount;
            int number=f.Workers+f.Scouts;
            foreach(var c in Cells)if(c.Owner==a)number+=c.Garrison;
            foreach(var j in Jobs)if(j.Side==a&&(j.Kind=="move"||j.Kind=="aid"||j.Kind=="deploy"))number+=j.Number;
            return number;
        }
        public string UpgradeTown(int a)
        {
            var f=Powers[a];
            if(Paused||!f.Founded||!f.Active||a==Player&&(WatchWorld&&!AllAI||InBattle))return "当前无法升级";
            if(f.Tier>=3)return "主城已满级";
            int price=f.Tier==1?250:500;
            if(f.Coins<price)return "需要 "+price+" 铜钱";
            Forward?.Invoke(new AtlasOrder{Op="upgrade"});
            f.Coins-=price;f.Tier++;return "";
        }
        public TrainingQuote TrainingCost(int unit) => new TrainingQuote(unit,SupplyEfficiency(Player));

        public string Enlist(int a,int facility,int u,int count) => EnlistAt(a,facility,u,count,null);

        private string EnlistAt(int a,int facility,int u,int count,TrainingQuote? quoted)
        {
            if(!Empire||(uint)a>=Powers.Count||(uint)u>=8||count<1||count>99)return "无效订单";
            var f=Powers[a];
            if(!f.Active||!f.Founded||Paused||a==Player&&(WatchWorld&&!AllAI||InBattle))return "当前无法生产";
            if(f.Tier<Unlock[u])return $"主城 {Unlock[u]} 级解锁";
            int k=Facility[u];
            if(a==Player&&!AllAI)
            {
                if(k==0?facility!=-1:!Buildings.Exists(b=>b.Id==facility&&b.Ready&&b.Kind==Sites[k]&&b.Health>0))return "生产建筑不可用";
            }
            else if(LivingWorld)
            {
                facility=ProductionDoor(a,k);
                if(k!=0 && facility<0)return "生产建筑不可用";
            }
            else if(Built(a,k)==0||facility!=-k-1)return "生产建筑不可用";
            if(Headcount(a)+Reserved(a)+count>Capacity(a))return "人口不足，请增建民居";
            var price=quoted??new TrainingQuote(u,SupplyEfficiency(a));
            if(f.Food<price.Food*count||f.Coins<price.Coins*count)return "粮食或铜钱不足";
            long start=Time;
            foreach(var o in Orders)if(o.Side==a&&o.Facility==facility) start=Math.Max(start,o.End);
            Forward?.Invoke(new AtlasOrder{Op="train",Id=facility,A=u,B=count});
            Orders.Add(new Production{Side=a,Facility=facility,Unit=u,Count=count,
                PaidFood=price.Food,PaidCoins=price.Coins,UnitSeconds=price.Duration,End=start+price.Duration*count});
            f.Food-=price.Food*count;f.Coins-=price.Coins*count;return "";
        }
        public int Affordable(int unit) => AffordableAt(TrainingCost(unit));
        private int AffordableAt(TrainingQuote price)
        {
            int n=Math.Min(99,Capacity(Player)-Headcount(Player)-Reserved(Player));
            if(price.Food>0)n=Math.Min(n,Local.Food/price.Food);
            if(price.Coins>0)n=Math.Min(n,Local.Coins/price.Coins);
            return Math.Max(0,n);
        }

        // Reserve all orders together. Compare next completion times, including
        // existing work, so a busy camp does not delay an idle neighbour.
        public string TrainTogether(List<int> ids,int fallback,int unit,int count)
        {
            if(WatchWorld||AllAI||(uint)unit>=8||count<1||count>99)return "无法训练";
            if(ids==null||ids.Count<2||unit==7)return Enlist(Player,fallback,unit,count);
            var sites=Buildings.FindAll(b=>ids.Contains(b.Id)&&b.Ready&&b.Health>0&&b.Kind==Sites[Facility[unit]]);
            if(sites.Count==0)return "生产建筑不可用";
            var price=TrainingCost(unit);
            if(count>AffordableAt(price))return "资源或人口不足";
            var ends=new long[sites.Count];
            var batch=new int[sites.Count];
            for(int i=0;i<sites.Count;i++){
                ends[i]=Time;
                foreach(var o in Orders)if(o.Side==Player&&o.Facility==sites[i].Id)ends[i]=Math.Max(ends[i],o.End);
            }
            for(int j=0;j<count;j++){
                int best=0;
                for(int i=1;i<sites.Count;i++)if(ends[i]<ends[best])best=i;
                batch[best]++;ends[best]+=price.Duration;
            }
            int start=Orders.Count;
            for(int i=0;i<sites.Count;i++){
                if(batch[i]==0)continue;
                string err=EnlistAt(Player,sites[i].Id,unit,batch[i],price);
                if(err=="")continue;
                while(Orders.Count>start)CancelProduction(Orders[Orders.Count-1]);
                return err;
            }
            return "";
        }

        public bool Prioritize(Production order)
        {
            if(WatchWorld||Paused||InBattle||order==null||order.Side!=Player||!Orders.Contains(order))return false;
            var line=Orders.FindAll(o=>o.Side==Player&&o.Facility==order.Facility);
            if(line.IndexOf(order)<2)return false;
            Orders.Remove(order);
            Orders.Insert(Orders.IndexOf(line[0])+1,order);
            long t=line[0].End;
            foreach(var o in Orders)
                if(o.Side==Player&&o.Facility==order.Facility&&o!=line[0]){
                    t+=o.Duration*o.Count;
                    o.End=t;
                }
            return true;
        }

        void DispatchRecruit(WorldPawn p,WorldBuilding b)
        {
            if(b==null)return;
            if(b.RallyGroup>=1&&b.RallyGroup<=3)p.CommandGroup=b.RallyGroup;
            if(!b.RallyEnabled||!Finite(b.RallyX)||!Finite(b.RallyY))return;
            if(b.RallyX<0||b.RallyY<0||b.RallyX>=Width||b.RallyY>=WorldHeight)return;
            for(int i=0;i<9;i++){
                int slot=(p.Id+i)%9;
                float x=b.RallyX+(slot%3-1)*WorldUnit,y=b.RallyY+(slot/3-1)*WorldUnit;
                if(x<0||y<0||x>=Width||y>=WorldHeight||!WorkPathClear(x,y))continue;
                var path=WorldRouting.Find(p.X,p.Y,x,y,WorkPathClear,.5f,Width,WorldHeight);
                if(path==null)continue;
                SendPawn(p,x,y,WorldPawnOrder.Move);
                if(SetPawnRoute(p.Id,path)!="")StopPawnMotion(p);
                return;
            }
            Note("集结路线受阻，新兵留在营地");
        }

        public void CancelProduction(Production o) => CancelSelected(new[]{o});

        // Only references that are still in the local queue may be removed.
        // A completed order may already have been replaced by auto-training.
        public int CancelSelected(IEnumerable<Production> selected)
        {
            if(!Empire||WatchWorld||AllAI||Paused||InBattle||selected==null)return 0;
            var batch=new HashSet<Production>(selected);
            var affected=new HashSet<int>();
            int count=0;
            for(int i=Orders.Count-1;i>=0;i--){
                var o=Orders[i];
                if(o.Side!=Player||!batch.Contains(o))continue;
                Forward?.Invoke(new AtlasOrder{Op="untrain",Id=o.Facility,A=o.Unit,Serial=o.End});
                Orders.RemoveAt(i);
                Local.Food+=o.FoodPerUnit*o.Count;
                Local.Coins+=o.CoinsPerUnit*o.Count;
                count+=o.Count;
                affected.Add(o.Facility);
            }
            // Preserve time spent on any surviving active order at each site.
            var ends=new Dictionary<int,long>();
            foreach(var o in Orders){
                if(o.Side!=Player||!affected.Contains(o.Facility))continue;
                if(!ends.TryGetValue(o.Facility,out long t))t=Time;
                o.End=Math.Min(o.End,t+o.Duration*o.Count);
                ends[o.Facility]=o.End;
            }
            return count;
        }
        public int[] Muster=new int[21];
        public int TrainingReserve=100;
        public bool Replenishing(int group)
        {
            if(Muster==null||Muster.Length!=21||group<1||group>3)return false;
            for(int u=0;u<7;u++)if(Muster[(group-1)*7+u]>0)return true;
            return false;
        }
        public void ToggleMuster(int group)
        {
            if(WatchWorld||AllAI||InBattle||group<1||group>3)return;
            if(Muster==null||Muster.Length!=21)Muster=new int[21];
            int offset=(group-1)*7;
            if(Replenishing(group)){Array.Clear(Muster,offset,7);return;}
            foreach(var p in Pawns){
                if(p.Kind!=WorldPawnKind.Army||p.CommandGroup!=group)continue;
                int u=Array.IndexOf(Units,p.Troop??"guard");
                if((uint)u<7)Muster[offset+u]++;
            }
        }

        bool AutoTrain()
        {
            if(!DirectControl||WatchWorld||AllAI||Paused||InBattle||!Local.Active||!Local.Founded)return false;
            bool changed=false;
            int reserve=Math.Max(0,TrainingReserve);
            double efficiency=0;
            TrainingQuote PriceFor(int u)
            {
                if(efficiency==0)efficiency=SupplyEfficiency(Player);
                return new TrainingQuote(u,efficiency);
            }
            bool Allowed(TrainingQuote p)=>Local.Food-p.Food>=reserve&&Local.Coins-p.Coins>=reserve;
            int[] need=null;
            if(Replenishing(1)||Replenishing(2)||Replenishing(3)){
                need=(int[])Muster.Clone();
                foreach(var p in Pawns){
                    if(p.Kind!=WorldPawnKind.Army||p.CommandGroup<1||p.CommandGroup>3)continue;
                    int u=Array.IndexOf(Units,p.Troop??"guard");
                    if((uint)u<7)need[(p.CommandGroup-1)*7+u]--;
                }
                foreach(var o in Orders)if(o.Side==Player&&o.Unit<7){
                    int group=o.Reinforce;
                    if(group==0)group=Buildings.Find(b=>b.Id==o.Facility)?.RallyGroup??0;
                    if(group>0&&group<=3)need[(group-1)*7+o.Unit]-=o.Count;
                }
            }
            foreach(var b in Buildings){
                if(!b.Ready||b.Health<=0||(need==null&&b.RepeatUnitPlusOne==0))continue;
                if(Orders.Exists(o=>o.Side==Player&&o.Facility==b.Id))continue;
                int unit=b.RepeatUnitPlusOne-1,group=0;
                if(need!=null)for(int i=0;i<21;i++){
                    if(need[i]<=0||Sites[Facility[i%7]]!=b.Kind||!Allowed(PriceFor(i%7)))continue;
                    unit=i%7;group=i/7+1;break;
                }
                if((uint)unit>=7)continue;
                var price=PriceFor(unit);
                if(!Allowed(price)||EnlistAt(Player,b.Id,unit,1,price)!="")continue;
                Orders[Orders.Count-1].Reinforce=group;
                if(group>0)need[7*(group-1)+unit]--;
                changed=true;
            }
            return changed;
        }

        long NextEmpire(long end)
        {
            if(!Empire)return end;
            end=NextTown(end);
            if(DirectControl&&!AllAI&&!WatchWorld&&(Replenishing(1)||Replenishing(2)||Replenishing(3)||Buildings.Exists(b=>b.RepeatUnitPlusOne>0)))
                end=Math.Min(end,Time-Time%5+5);
            foreach(var o in Orders)end=Math.Min(end,Math.Max(Time+1,o.Next));
            if(LivingWorld&&Jobs.Exists(j=>j.Kind=="move"&&j.Next==j.To&&Cells[j.To].Capital))end=Math.Min(end,Time-Time%2+2);
            if(DirectControl&&Jobs.Exists(j=>j.Kind=="move"&&j.Side!=Player&&j.To==Local.Capital)&&Buildings.Exists(b=>b.Ready&&b.Kind=="tower"))
                end=Math.Min(end,Time-Time%2+2);
            return Math.Min(end,Time-Time%60+60);
        }
        WorldPawn DeployAtDoor(WorldPawnKind kind,int site,WorldBuilding source,int sequence)
        {
            float x=source?.X??Local.HomeX, y=source?.Y??Local.HomeY;
            float offset=source!=null ? BuildingRadius(source.Kind)+.55f : HasCampaignPlots ? 7.25f : 5;
            for(int ring=0;ring<14;ring++)
            {
                int slots=8+ring*4;
                for(int i=0;i<slots;i++)
                {
                    float tx=x+(((sequence+i)%slots)-(slots-1)*.5f)*.85f, ty=y+offset+ring*.85f;
                    if(tx<0||ty<0||tx>=Width||ty>=WorldHeight||InCapitalFootprint(tx,ty)||ObstacleAt(tx,ty))continue;
                    if(Buildings.Exists(b=>!IsClearing(b.Kind)&&Math.Max(Math.Abs(tx-b.X),Math.Abs(ty-b.Y))<BuildingRadius(b.Kind)+.2f))continue;
                    if(Pawns.Exists(p=>Math.Abs(tx-p.ToX)<.78f&&Math.Abs(ty-p.ToY)<.78f))continue;
                    return AddPawn(kind,site,tx,ty);
                }
            }
            return AddPawn(kind,site,Local.HomeX,Math.Min(WorldHeight-1,Local.HomeY+offset+5));
        }

        bool AdvanceEmpire()
        {
            if(!Empire)return false;
            if(!OpeningWorkAssigned) StartOpeningWork();
            bool changed=false;
            for(int i=0;i<Orders.Count;)
            {
                var o=Orders[i];if(o.Next>Time){i++;continue;}
                if(--o.Count==0)Orders.RemoveAt(i);
                changed=true;
                var f=Powers[o.Side];if(!f.Active)continue;
                bool swap=IsPeer(o.Side);
                if(swap)SwapSeat();
                try {
                bool human=o.Side==Player&&!AllAI;
                var home=Cells[f.Capital];
                if(o.Unit==7)
                {
                    int worker=f.Workers++;
                    if(human)
                    {
                        var farmer=DeployAtDoor(WorldPawnKind.Farmer,home.Id,null,worker);
                        farmer.Worker=worker;
                        AutoGather(farmer);
                    }
                    else AssignWorkerFor(o.Side,worker,worker%2);
                }
                else
                {
                    Normalize(f);
                    f.Drilled[o.Unit]++;
                    if(human)
                    {
                        var b=Buildings.Find(v=>v.Id==o.Facility);
                        var p=DeployAtDoor(WorldPawnKind.Army,home.Id,b,f.Drilled[o.Unit]);
                        p.Soldiers=1;p.Troop=Units[o.Unit];
                        DispatchRecruit(p,b);
                        if(o.Reinforce>=1&&o.Reinforce<=3){
                            p.CommandGroup=o.Reinforce;
                            var lead=Pawns.Find(v=>v!=p&&v.Kind==WorldPawnKind.Army&&v.CommandGroup==p.CommandGroup&&!v.Detached);
                            if(lead!=null){
                                PawnPosition(lead,Time,out float tx,out float ty);
                                DispatchRecruit(p,new WorldBuilding{RallyEnabled=true,RallyX=tx,RallyY=ty});
                            }
                        }
                    }
                    else if(LivingWorld)MusterAtDoor(o,f);
                    else home.Garrison++;
                }
                if(human)Note(UnitLabels[o.Unit]+" 已集结"+(o.Count>0?" · 剩余 "+o.Count+" 名":""));
                } finally {if(swap)SwapSeat();}
            }
            if((Time%5==0||changed)&&AutoTrain())changed=true;
            if(Time%2==0&&Jobs.Count>0){if(LivingWorld)DefendTowns();else TowerWatch();}
            if(Time%60!=0)return changed;
            foreach(var f in Powers){Normalize(f);f.FieldCount=0;}
            foreach(var c in Cells)if(c.Owner>=0)Powers[c.Owner].FieldCount+=c.Garrison;
            foreach(var j in Jobs)if(j.Kind=="move"||j.Kind=="aid"||j.Kind=="deploy")Powers[j.Side].FieldCount+=j.Number;
            for(int a=0;a<Powers.Count;a++)
            {
                var f=Powers[a];if(!f.Active||!f.Founded)continue;
                f.Food+=30*Built(a,2);f.Coins+=15*Built(a,3);
                if(Time%86400==0)f.Coins+=40*f.Tier;
                if(!IsPeer(a)&&(a!=Player||AllAI))PlanTown(a,f);
            }
            return true;
        }
        void PlanTown(int a,RealmPower f)
        {
            int[] b=f.Infrastructure;
            if(LivingWorld)for(int i=1;i<b.Length;i++)b[i]=Built(a,i);
            bool threat=Jobs.Exists(j=>j.Side!=a&&j.To==f.Capital&&j.Kind=="move");
            int k=b[2]==0?2:b[3]==0?3:b[4]==0?4:Headcount(a)+Reserved(a)+3>=Capacity(a)?1:
                f.Tier<2?0:threat&&b[9]==0?9:b[5]==0?5:b[9]==0?9:b[7]==0?7:b[8]==0?8:b[6]==0?6:
                b[10]==0?10:b[11]==0?11:b[3]<3?3:b[2]<3?2:0;
            if(LivingWorld)
            {
                if(b[4]==0&&(threat||f.Personality==0||f.Personality==5))k=4;
                else if(b[3]==0&&f.Personality==4)k=3;
                else if(f.Tier>=2&&(threat||f.Personality==2)&&b[9]<2)k=9;
                else if(f.Tier==1&&k>=5)k=0;
                else if(b[4]==1&&f.Tier>=2&&(threat||f.Personality==0||f.Personality==5))k=4;
            }
            if(k==0&&f.Tier<3)UpgradeTown(a);
            else if(k>0&&f.Coins>=Prices[k]&&b[k]<12)
            {
                if(LivingWorld)PlanSite(a,k);
                else {f.Coins-=Prices[k];b[k]++;}
            }
            if(LivingWorld && f.Gathering!=null)
                for(int i=0;i<Math.Min(f.Workers,f.Gathering.Length);i++)
                    if(f.Gathering[i]?.Resource<0)
                        for(int n=0;n<3;n++)if(AssignWorkerFor(a,i,(i+n)%3)=="")break;
            if(b[4]==0)return;
            if(f.Workers<5&&Time<600)Enlist(a,-1,7,1);
            int u=threat?1:b[5]>0&&f.Drilled[4]==0?4:f.Tier==3&&f.Drilled[5]==0?5:
                b[6]>0&&f.Drilled[6]==0?6:(int)((Time/60+a)%4);
            if(LivingWorld&&f.Tier>=2&&!threat&&(f.Personality==5||f.Personality==6)&&Time%120==0)u=3;
            if(f.Tier<Unlock[u])u=0;
            if(f.Coins>100||threat||Time%180==0)Enlist(a,-Facility[u]-1,u,1);
            if(LivingWorld&&b[4]>1&&threat)Enlist(a,-5,2,1);
        }
        public string[] ArmyKinds(int side,int count)
        {
            if(!Empire||side<0)return null;
            var kinds=new string[count];int i=0;
            var d=Powers[side].Drilled;
            if(d!=null)for(int n=0;n<count&&i<count;n++)for(int j=0;j<7&&i<count;j++)if(d[j]>n)kinds[i++]=Units[j];
            while(i<count){kinds[i]=Units[i%3];i++;}
            return kinds;
        }
    }
}

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        public static string EmpireIncome(WorldSite site)=>site switch {
            WorldSite.Stable=>"每五分钟粮 +2，每刻钟铜钱 +4", WorldSite.City=>"每五分钟粮 +8、铜钱 +3",
            WorldSite.Lumber=>"每五分钟铜钱 +6",WorldSite.Mine=>"每五分钟铜钱 +6，限 30 轮",
            WorldSite.Pass=>"每五分钟铜钱 +2",_=>SiteIncome(site)};
        bool ValidEmpire()
        {
            if(Orders==null)return false;
            foreach(var o in Orders)
            {
                if(o==null||(uint)o.Side>=Powers.Count||(uint)o.Unit>=8||o.Count<1||o.Count>99||o.End<Time)return false;
                if(o.UnitSeconds<0||o.PaidFood<0||o.PaidCoins<0)return false;
                if(o.UnitSeconds>0 && (o.UnitSeconds<Seconds[o.Unit] || o.UnitSeconds>4*Seconds[o.Unit] ||
                    o.PaidFood<Grain[o.Unit] || o.PaidFood>4*Grain[o.Unit] ||
                    o.PaidCoins<Cash[o.Unit] || o.PaidCoins>4*Cash[o.Unit]))return false;
            }
            foreach(var f in Powers)
                if(f.Workers<0||f.Workers>20480||f.Tier<1||f.Tier>3||f.Coins<0||f.Food<0)return false;
            return true;
        }
        int Repel(int owner,int attacker,int number,RealmJob field=null)
        {
            int power=0;var f=Powers[attacker];Normalize(f);Normalize(Powers[owner]);
            if(LivingWorld||owner==Player&&!AllAI)
            {
                foreach(var b in owner==Player&&!AllAI ? Buildings : Powers[owner].Town)
                {
                    if(!b.Ready||b.Health<=0)continue;
                    switch(b.Kind)
                    {
                        case "tower":break;
                        case "wall": power++;break;
                        case "gate": power+=b.Shut?3:1;break;
                        case "stakes":power+=f.Drilled[3]>0?3:1;break;
                        case "trap":if(!b.Spent){power+=3;b.Spent=true;}break;
                        default:continue;
                    }
                    b.Health=Math.Max(0,b.Health-10);
                    if(b.Health==0&&(owner!=Player||AllAI))Powers[owner].Infrastructure[Array.IndexOf(Sites,b.Kind)]--;
                }
            }
            else power=Built(owner,9)*2+Built(owner,7)+Built(owner,8)+Built(owner,10)+Built(owner,11)*3;
            if(field?.Units!=null)
            {
                for(int i=0;i<Math.Min(number,field.Units.Length);i++)
                    power-=field.Units[i]==4?1:field.Units[i]==5?2:0;
            }
            else power-=f.Drilled[4]+2*f.Drilled[5];
            return Math.Max(0,number-Math.Max(0,power));
        }
        public string[] FieldKinds(List<WorldPawn> force)
        {
            var result=new List<string>();
            foreach(var p in force)for(int i=0;i<p.Soldiers;i++)result.Add(p.Troop??"guard");
            return result.ToArray();
        }
        public string WallLine(int x,int y,int dx,int dy,int count=6)
        {
            if(!Empire||count<1||count>12||(count>1&&Math.Abs(dx)+Math.Abs(dy)!=1))return "方向无效";
            if(Local.Coins<Price("wall")*count)return "铜钱不足";
            int first=NextBuildingId;
            for(int i=0;i<count;i++)
            {
                var error=PlaceWorldBuilding("wall",x+i*dx*WallStep,y+i*dy*WallStep);
                if(error=="")
                {
                    if(dy!=0) Buildings[Buildings.Count-1].Facing=2;
                    continue;
                }
                for(int j=first;j<NextBuildingId;j++)CancelWorldBuilding(j);
                return error;
            }
            return "";
        }
    }
}
