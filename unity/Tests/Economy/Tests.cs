using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;
using static Zhulu.Simulation.EconomyTuning;
using System.Text.Json;
partial class Program
{
    static readonly JsonSerializerOptions opts=new(){IncludeFields=true,IgnoreReadOnlyProperties=true};
    static string Snap(RealmState r)=>JsonSerializer.Serialize(r,opts);
    static RealmState Reload(RealmState r)
    {
        var x=JsonSerializer.Deserialize<RealmState>(Snap(r),opts);
        x.AllAI=r.AllAI;x.WatchWorld=r.WatchWorld;
        x.AttachOpenPlots(open);x.AttachClearance(ground);x.AttachLandscape(land);return x;
    }
    static void Test()
    {
        int total=0;
        void T(string label,Action act){act();Console.WriteLine("PASS "+label);total++;}
        T("reference units and marginal bands",()=>{
            Check(UpkeepCost(100,100)==600,"legacy 6");
            int last=0;
            for(int i=1;i<=2400;i++){
                int bill=FoodBill(i,i*4,0);
                Check(bill-last==UpkeepFactor(i)/10,"step at "+i);
                last=bill;
            }
            Check(FoodBill(100,400,0)==12000 && WageBill(100,0)==2160,"100 foot");
            Check(FoodBill(100,400,400)==14500,"field cost");
            Check(FoodBill(1,6,0)==150 && FoodBill(1,3,0)==75,"horses and engines");
            Check(WageBill(1,UnitCoinCarry(3))==24&&WageBill(1,UnitCoinCarry(4))==40,"special wage");
        });
        T("convex load and sublinear delegation",()=>{
            for(int tier=1;tier<=10;tier++) for(int b=0;b<1600;b++){
                int k=Delegated(tier,b);
                Check(k<=b && k*k<=2*tier*b && (k==b||(k+1)*(k+1)>2*tier*b),"rounding");
                int c=tier+3+k;
                Check(Surcharge(c,c)==0 && Surcharge(c+3,c)>Surcharge(c+2,c),"overhead");
            }
        });
        T("fixed positions against 2718 road links",()=>{
            var r=Position();
            var food=new[]{700,-2600,-800,3800,4700,-2900};
            var coin=new[]{7336,-1664,36,9136,10236,-6764};
            for(int i=0;i<Modes.Length;i++)
            {
                Scenario(r,Modes[i]);var z=r.Treasury(0);
                Check(z.BalanceFood==food[i]&&z.BalanceCoin==coin[i]&&z.Units==96&&z.Field==40,Modes[i]);
            }
            Check(r.Treasury(0).Isolated==6,"bridge");
        });
        T("four postings, one guard slowdown, no guard stall",()=>{
            var r=Position();
            int food=r.Local.Food, cash=r.Local.Coins;
            for(int i=1;i<=4;i++)
            {
                r.LabTick();
                Check(r.Cells[462].Recovery==i*2,"work");
                Check(r.Capacity(0)==(i==4?225:195),"delayed pop");
            }
            Check(r.Local.Food==food-68 && r.Local.Coins==cash-32 && r.Local.BackPay==56,"actual cents");
            r.LabTick();
            Check(r.Local.Food==food-30,"next full receipt");
            Put(r,462,0,0,0,1);Put(r,65,0,0,0,0);
            for(int i=0;i<8;i++)r.LabTick();
            Check(r.Cells[462].Registered && !r.Cells[65].Registered && r.Cells[65].Recovery==0,"guard");
        });
        T("disconnected borough is not an independent source",()=>{
            var r=Position("cut");var before=r.Treasury(0);
            r.Cells[462].Borough=3;
            var z=r.Treasury(0);
            Check(z.Isolated==6 && z.Hubs==0 && z.InFood==before.InFood,"island");
            r.LabTick();
            Check(!r.Cells[462].Registered&&r.CommissionBorough(249)!="","registration");
            Put(r,3,0);r.LabTick();
            Check(r.Cells[462].Registered && r.Treasury(0).Hubs==3,"restored");
        });
        T("road, active combat, local output after losing control",()=>{
            var r=Position("settled");
            var z=r.Treasury(0); r.Cells[249].Road=true;
            Check(r.Treasury(0).Load==z.Load-1,"road");
            r.Buildings[0].DistrictPlusOne=4; r.Buildings[1].DistrictPlusOne=4;
            Check(r.Treasury(0).FarmHands==6,"foreign holdings");
            r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=3,ContactTime=1,Number=2});
            Check(r.Treasury(0).CutSite==3 && r.Treasury(0).Isolated==7 && r.Treasury(0).FarmHands==4,"siege");
            r.Jobs.RemoveAt(1);r.Cells[3].Owner=-1;
            Check(r.Treasury(0).FarmHands==4,"captured farms");
        });
        T("AI, garrison, deployment, aid and direct pawns share one roster",()=>{
            var r=Position("core",100,50,0);
            var z=r.Treasury(0);
            r.Cells[509].Garrison-=4;
            r.Cells[180].Garrison+=4;
            Check(z.MilitaryFood==r.Treasury(0).MilitaryFood,"split");
            r.Cells[509].Garrison-=3;
            r.Pawns.Add(new WorldPawn{Id=900,Kind=WorldPawnKind.Army,Troop="cavalry",Soldiers=1,Site=509});
            r.Pawns.Add(new WorldPawn{Id=901,Kind=WorldPawnKind.Army,Troop="guard",Soldiers=0,Site=509});
            r.Jobs.Add(new RealmJob{Kind="deploy",Number=1,Unit=4,Side=0});
            r.Jobs.Add(new RealmJob{Kind="aid",Number=1,Units=new[]{5},Side=0});
            var x=r.Treasury(0);
            Check(x.Units==100 && x.Units==Live(r,0) && x.MilitaryCoin==2189,"no omission");
            Check(x.MilitaryFood==FoodBill(100,401,10),"jobs and type");
        });
        T("harvest flags, stopped movement, no double employment and finite demand",()=>{
            var r=New(2718,false);
            Check(r.Treasury(0).Available==0,"all gathering initially");
            r.Advance(59);
            int busy=r.Local.Gathering.Count(t=>t.LastHarvest>0);
            Check(busy>0,"collection");
            for(int i=0;i<4;i++)Check(r.AssignWorker(i,-1)=="","stop task");
            Check(r.Treasury(0).Available==4,"jobs resume only after task stops");
            r.Advance(61);Check(r.Treasury(0).Available==4,"idle");
            Family(r,100,120,120,1);var z=r.Treasury(0);
            Check(z.FarmHands==4 && z.TradeHands==4 && z.InFood==88 && z.InCoin==58,"job limit");
            Family(r,20,0,0,4);z=r.Treasury(0);
            Check(z.InFood==16&&z.InCoin==10,"vacant");
        });
        T("daily recurring projection and fraction carry",()=>{
            var r=Position("hub",99,50,40);
            r.Local.Food=120;r.Local.RationCarry=75;
            int delta=r.EstimateDailyGrainNet(0);
            for(int i=0;i<24;i++)r.LabTick();
            Check(r.Local.Food-120==delta,"projection drift "+delta+" "+r.Local.Food);
            int cash=10,debt=0;
            for(int k=0;k<100;k++)debt=PayAccount(ref cash,0,4,debt,100);
            Check(debt==0&&cash==6,"special fractions");
        });
        T("finite stores, old assets and refundable reservations",()=>{
            int grain=4200;PayAccount(ref grain,100,200,0,3000);
            Check(grain==4200,"confiscation");
            PayAccount(ref grain,10,2300,0,3000);Check(grain==4187,"draw");
            var r=Position("core",60,50,0);
            var z=r.Treasury(0);r.Local.Food=z.FoodLimit;
            Check(r.Enlist(0,-1,FarmerUnit,10)=="","reserve");
            Check(r.Treasury(0).EscrowFood==300,"escrow");
            r.LabTick();r.CancelProduction(r.Orders.Single());
            Check(r.Local.Food==z.FoodLimit,"cancel surplus");
            for(int i=0;i<300;i++)r.LabTick();
            Check(r.Local.Food==z.FoodLimit&&r.Local.Coins==z.CoinLimit,"unbounded wait");
        });
        T("cash strain, grain crisis, relief, no refund disband",()=>{
            var r=Position("rush",160,50,40);r.Local.Food=r.Local.Coins=0;
            r.LabTick();Check(r.Local.RationCarry>=100 && r.Local.BackPay>=100,"shortfall");
            Check(r.SupplyEfficiency(0)<1 && r.Cells[462].Recovery==0,"penalty");
            var q=r.TrainingCost(0);Check(q.Food>Grain[0] && q.Duration>Seconds[0],"training");
            int old=r.Cells[509].Garrison;
            Check(r.ReleaseGarrison(509,old)!="" && r.ReleaseGarrison(509,70)=="","retire guard");
            Check(r.Local.Food==0 && r.Local.Coins==0,"refund");
            r.Local.Coins=300;r.Local.Food=450;
            r.LabTick();
            Check(r.SupplyEfficiency(0)==1&&r.Cells[462].Recovery==2,"recovery");
            var j=new RealmJob{Number=2,Side=0,Kind="move",InitialForce=2};
            r.Local.LastWages=1000;r.Local.BackPay=1900;
            Check(!r.CombatSummary(j,r.Cells[462]).Contains("欠饷"),"training penalty is not a damage penalty");
            Check(r.SupplyEfficiency(0)<1,"replacement pressure");
        });
        T("commission, loss, occupation and prize only once",()=>{
            var r=Position("settled");int coins=r.Local.Coins,food=r.Local.Food;
            Check(r.CommissionBorough(3)=="" && r.CommissionBorough(3)!="","double");
            Check(r.Local.Coins==coins-120 && r.Local.Food==food-50,"price");
            r.LabCapture(3,1);r.Advance(60);
            Check(r.Cells[3].Borough==0 && !r.Jobs.Any(j=>j.To==3&&j.Kind=="borough"),"lost development");
            var s=Position("core");s.Cells[40].Looted=false;
            int f=s.Local.Food,c=s.Local.Coins;
            s.LabCapture(40,0);Check(s.Local.Food-f==37&&s.Local.Coins-c==20,"quarter");
            s.LabCapture(40,1);s.LabCapture(40,0);
            Check(s.Local.Food-f==37 && s.Local.Coins-c==20 && s.Cells[40].Recovery==0,"repeat");
            Put(s,347,1,8,2,6);var seat=s.Powers[1].Capital;
            s.LabCapture(seat,0);
            Check(!s.Powers[1].Active&&s.Cells[347].Owner==0&&!s.Cells[347].Registered&&
                s.Cells[347].Borough==2&&s.Cells[347].Loyalty==65,"mass reset");
        });
        T("peaceful surrender retains guard and cannot repeat loot",()=>{
            var r=Position("settled");
            Check(r.LeaveDistrict(509)!="" && r.LeaveDistrict(249)=="","retreat");
            Check(r.Cells[249].Owner==-1&&r.Cells[249].Garrison==2&&r.Cells[249].Looted,"transfer");
            int f=r.Local.Food;r.LabCapture(249,0);
            Check(f==r.Local.Food,"no loot");
        });
        T("exchange conserves coins, loses freight, cannot fabricate lots",()=>{
            var r=Position("core");
            var seller=r.Powers[1];var b=r.Local;
            var sale=new TreasuryMinute{TradeHands=1,FoodLimit=3000,CoinLimit=2500};
            b.Food=200;b.Coins=800;seller.Food=2400;seller.Coins=240;
            bool Trade(bool pact)=>SellLot(seller,sale,b,sale,pact,out _);
            Check(Trade(false)&&b.Food==245&&seller.Food==2350&&b.Coins==760&&seller.Coins==280,"40 payment");
            Check(Trade(true)&&b.Food==293&&seller.Food+b.Food==2593&&seller.Coins+b.Coins==1040,"charter");
            seller.Food=1800;Check(!Trade(false),"surplus floor");
            seller.Food=2300;b.Coins=101;Check(!Trade(false),"pay floor");
            Check(GrainBid(330,3300)==40&&GrainBid(331,3300)==30&&GrainBid(800,3300)==25,"price");
        });
        T("real trade frontier, mutual permission, attacks, treaty",()=>{
            var r=Position("core");r.Time=300;
            int p=r.Powers[1].Capital;
            var b=r.Local;var seller=r.Powers[1];
            seller.Workers=4;seller.Gathering=null;
            seller.Town.Add(new WorldBuilding{Ready=true,Kind="market",Health=100});
            seller.Food=2300;seller.Coins=100;
            b.Food=100;b.Coins=400;
            r.Cells[3].Links=r.Cells[3].Links.Append(p).ToArray();
            r.Cells[p].Links=r.Cells[p].Links.Append(3).ToArray();
            r.LabMarket();Check(b.Food==100,"disabled");
            Check(r.SetBorderMarket(true)=="","open");r.LabMarket();
            Check(b.Food==145&&b.LotsBought==1&&seller.LotsSold==1,"pair");
            r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=3,Number=1});
            r.LabMarket();Check(b.Food==145,"war");
            r.Jobs.RemoveAt(1);Check(r.Sign(1,"trade")=="","sign coins");
            r.LabMarket();Check(b.Food==193&&b.Coins==310,"concession");
            r.Sign(1,"war");r.LabMarket();Check(b.Food==193,"war pact");
        });
        T("controlled seat, spectator, linked orders and fixed split",()=>{
            var s=New(0,true);Check(s.SetBorderMarket(true)!=""&&s.ReleaseGarrison(s.Local.Capital,1)!=""&&s.CommissionBorough(-1)!="","watch");
            var r=New(2718,false);r.StartLink();var me=r.Local;
            Check(r.SubmitPeer(new AtlasOrder{Op="exchange",A=1})=="","peer");
            Check(!me.BorderMarket && r.Powers[1].BorderMarket && r.Player==0,"isolation");
            Check(r.SubmitPeer(new AtlasOrder{Op="release",Id=me.Capital,A=2})!="","other roster");
            Check(r.SubmitPeer(new AtlasOrder{Op="employ",A=100})!="" && r.PeerShare==50,"locked ratio");
            r.Advance(181);
            for(int a=0;a<2;a++)Check(r.Treasury(a).Units==Live(r,a),"peer billing");
            var old=r.Treasury(1).BalanceFood;
            r.SwapSeat();Check(r.Treasury(1).BalanceFood==old,"swap");r.SwapSeat();
            Check(r.ValidWorld(),"linked valid");
        });
        T("seed replay, paused time and flag-off compatibility",()=>{
            var a=New(2718,true);a.Advance(619);
            string freeze=Snap(a);
            for(int i=0;i<10;i++){a.Treasury(0);a.EstimateDailyGrainNet(1);}
            Check(freeze==Snap(a),"read mutation");
            var b=Reload(a);Check(b.ValidWorld()&&b.Stewardship,"after reload");
            b.Paused=true;b.Advance(99);b.Paused=false;
            a.Advance(424);for(int i=0;i<424;i++)b.Advance(1);
            Check(a.ValidWorld() && Snap(a)==Snap(b),"split advance");
            var old=New(2718,false,false);old.Advance(120);
            Check(!old.Stewardship && old.ValidWorld(),"legacy");
            bool refused=false;try{old.StartStewardship();}catch(InvalidOperationException){refused=true;}
            Check(refused,"mid-game enable");
        });
        RealTimeChecks(T);
        NewChecks(T);
        Console.WriteLine($"PASS all {total} groups");
    }
}
