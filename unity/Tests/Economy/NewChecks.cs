using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;
using static Zhulu.Simulation.EconomyTuning;
namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        internal void LabFire()=>DefendTowns();
        internal bool LabTrain()=>AutoTrain();
        internal bool LabValidAccounts()=>ValidStewardship();
    }
}
partial class Program
{
    static void NewChecks(Action<string,Action> Test)
    {
        Test("two-minute payment warning matches every live second without changing the world",()=>{
            var r=Position();
            bool grain=false,wages=false,solvent=false;
            foreach(string mode in new[]{"core","rush","settled","cut"})
            foreach(int n in new[]{60,96,160})
            foreach(int k in new[]{0,1,7,15,37,90,150,299})
            {
                Scenario(r,mode,n,DefaultFoodShare,40);
                var f=r.Local;
                r.Time=0;
                f.Food=k;f.Coins=2*k/3;
                f.FoodSeconds=7*k%60;f.CoinSeconds=17*k%60;
                f.RationSeconds=13*k%60;f.WageSeconds=11*k%60;
                f.RationCarry=91*k%100;f.BackPay=67*k%100;
                var b=r.Treasury(r.Player);
                string before=Snap(r);
                var predicted=FirstMissedIssue(f,b);
                Check(Snap(r)==before,"forecast changed live state");
                int food=-1,coin=-1;
                for(int t=1;t<=120;t++)
                {
                    r.LabStep();
                    if(food<0&&f.RationCarry>=100)food=t;
                    if(coin<0&&f.BackPay>=100)coin=t;
                }
                Check(predicted==(food,coin),$"timing {mode} {n} stock {k}: {predicted} vs {food}/{coin}");
                grain|=food>0;wages|=coin>0;solvent|=food<0&&coin<0;
            }
            Check(grain&&wages&&solvent,"missing risk scenario");
            r.Local.RationCarry=100;r.Local.BackPay=130;
            Check(FirstMissedIssue(r.Local,r.Treasury(r.Player))==(0,0),"current arrears");
            var tiny=new TreasuryMinute{InFood=1,MilitaryFood=100,FoodLimit=2};
            var actor=new RealmPower{Food=0,RationCarry=99};
            Check(FirstMissedIssue(actor,tiny).Food==1,"balanced minute can miss an early issue");
            actor.FoodSeconds=59;
            Check(FirstMissedIssue(actor,tiny).Food<0,"prepaid fractional supply");
        });
        Test("one fixed labor rule, old save isolation and exactly one resume order",()=>{
            var r=New(2718,false);
            for(int i=0;i<4;i++)Check(r.AssignWorker(i,-1)=="","stop");
            var sent=new List<AtlasOrder>();
            r.Forward=sent.Add;
            int changed=r.EmployIdle();
            Check(changed==4 && sent.Count==1 && sent[0].Op=="resume-work" && sent[0].A==0,"single command");
            Check(r.EmployIdle()==0,"busy labor reassigned");
            r.Forward=null;
            Check(r.FarmShare==50&&r.ValidWorld(),"new share");
            r.FoodShare=75;
            Check(r.FarmShare==50&&!r.ValidWorld(),"bad save overrode rule");
            var old=New(2718,false,false);old.FoodShare=75;
            var back=Reload(old);Check(back.FarmShare==75&&back.ValidWorld()&&!back.Stewardship,"old ratio overwritten");
            var civic=Position("settled");
            for(int n=0;n<=13;n++){
                Family(civic,n,10,10,10);
                var z=civic.Treasury(0);
                Check(z.FarmHands==(n+1)/2&&z.TradeHands==n/2,"odd labor");
                Check(z.FarmHands<=z.OpenFarmJobs&&z.TradeHands<=z.OpenTradeJobs,"more staff than jobs");
            }
        });
        Test("reserve is a floor for automatic orders only, host and guest independent",()=>{
            var r=Position("core",24,50,0);
            var b=new WorldBuilding{Id=r.NextBuildingId++,Kind="camp",Ready=true,Health=100,RepeatUnitPlusOne=2};
            r.Buildings.Add(b);
            var z=r.Treasury(0);
            Check(z.ReliefCount==6&&z.ReserveFood==150&&z.ReserveCoin==90,"relief size");
            r.Local.Food=z.ReserveFood;r.Local.Coins=220;
            Check(r.SetReserveProtection(true)==""&&!r.LabTrain()&&r.Orders.Count==0,"protected auto");
            Check(r.SetReserveProtection(false)==""&&r.LabTrain()&&r.Orders.Single().Unit==1,"regular auto");
            r.Local.Food=150;r.Orders.Clear();r.TrainingReserve=300;
            Check(r.SetReserveProtection(true)==""&&!r.LabTrain(),"ignored larger manual floor");
            Check(r.Enlist(0,b.Id,1,1)==""&&r.Local.Food==125,"manual blocked");
            var l=New(2718,false);l.StartLink();
            Check(l.SubmitPeer(new AtlasOrder{Op="keep-reserve",A=2})!=""&&
                l.SubmitPeer(new AtlasOrder{Op="keep-reserve",A=1})=="","invalid option");
            Check(l.Powers[l.Peer].ProtectReserve&&!l.Local.ProtectReserve,"peer state leaked");
            l.Paused=true;Check(l.SetReserveProtection(true)!="","paused");
            Check(New(2718,true).SetReserveProtection(true)!="","observer");
        });
        Test("district previews include alternate routes, never mutate or reveal enemy accounts",()=>{
            var r=Position("settled");
            string raw=Snap(r);
            var risk=r.SupplyRisk(3);
            Check(risk.Isolated==7&&risk.Food>0&&risk.Coin>0,"bridge");
            Check(r.DistrictState(3).Food>0&&Snap(r)==raw,"preview side effect");
            Put(r,480,0,0);r.Cells[480].Site=WorldSite.Ruins;
            Check(r.SupplyRisk(3).Isolated==1,"open bypass");
            var cut=Position("cut");
            raw=Snap(cut);var p=cut.PreviewDistrict(3);
            Check(p.Restored==6&&p.Distance>=0&&p.Food>0&&p.Coin>0&&Snap(cut)==raw,"recapture");
            var before=cut.Treasury(0);
            Put(cut,3,0,0);
            var after=cut.Treasury(0);
            Check(before.Isolated-after.Isolated==p.Restored,"route prediction");
            var a=cut.CampaignAccounts(true);
            Check(a.Count(x=>x!=null)==1&&a[0].Prosperity==after.Prosperity,"fog");
            var m=Position("core",20,50,0);m.Local.Food=m.Local.Coins=500;
            var lo=m.Treasury(0);m.Cells[509].Garrison+=60;var hi=m.Treasury(0);
            Check(hi.Prosperity<=lo.Prosperity&&hi.MilitaryFood>lo.MilitaryFood,"points for troops");
            Check(hi.Prosperity==hi.ProductionScore+hi.StabilityScore+hi.RoutesScore+hi.BudgetScore,"assessment");
            Check(after.Prosperity>before.Prosperity,"no value for restoring the route");
        });
        Test("visible relief route for a cut pocket, alternate crossing, fog, treaties and siege",()=>{
            var r=Position("cut");
            r.Cells[3].Garrison=5;r.Cells[480].Garrison=3;
            var snap=Snap(r);
            Check(r.FindSupplyLink(249,null)==(-1,0)&&r.FindSupplyLink(249,i=>false)==(-1,0),"fog leak");
            Check(r.FindSupplyLink(249,i=>i==3)==(3,6),"recapture");
            Check(r.FindSupplyLink(249,i=>i==480||i==3)==(480,6),"weaker bypass");
            Check(r.FindSupplyLink(180,i=>true)==(-1,0)&&r.FindSupplyLink(3,i=>true)==(-1,0),"irrelevant link");
            Check(Snap(r)==snap,"orders sent during preview");
            r.Cells[480].Owner=1;
            r.Pacts.Add(new Treaty{A=0,B=1,Peace=r.Time+60});
            Check(r.FindSupplyLink(249,i=>i==480||i==3)==(3,6),"ignores treaty");
            r.Pacts.Clear();
            Put(r,3,0);
            r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=3,ContactTime=1,Number=3});
            Check(r.FindSupplyLink(3,i=>i==480)==(480,6),"junction is in combat");
            Put(r,480,0,0);r.Cells[480].Site=WorldSite.Ruins;
            Check(r.FindSupplyLink(3,i=>true)==(-1,0)&&r.Treasury(0).Isolated==1,"unexpected route");
        });
        Test("district projects are priced once, require a route and compete for one site",()=>{
            var r=Position("settled");var f=r.Local;
            f.Food=f.Coins=800;
            Check(r.ImproveDistrict(509,"road")!=""&&r.ImproveDistrict(3,"mine")!=""&&
                r.ImproveDistrict(3,"relief")!="","invalid project");
            Check(r.ImproveDistrict(3,"road")=="" && r.ImproveDistrict(3,"road")!="","duplicate road");
            Check(f.Food==740&&f.Coins==780,"road price");
            Check(r.CommissionBorough(3)!=""&&f.Food==740&&f.Coins==780,"road plus borough");
            var s=Position("settled");Check(s.CommissionBorough(3)=="","borough first");
            var paid=Snap(s);Check(s.ImproveDistrict(3,"road")!=""&&paid==Snap(s),"borough plus road");
            var c=r.Cells[347];c.Crisis=1;c.CrisisUntil=500;
            Check(r.ImproveDistrict(c.Id,"relief")==""&&f.Food==700&&f.Coins==775,"aid price");
            Check(r.LeaveDistrict(c.Id)!="","surrender while building");
            var cut=Position("cut");
            Check(cut.ImproveDistrict(347,"road")!="","road across blockade");
            r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=3,ContactTime=1,Number=1});
            Check(r.ReleaseGarrison(3,1)!=""&&r.LeaveDistrict(3)!="","contested order");
        });
        Test("one paid borough levy shares the project slot and joins only the local garrison",()=>{
            var r=Position("hub",36,50,0);
            var c=r.Cells[3];
            int food=r.Local.Food,cash=r.Local.Coins,pop=r.Population;
            var orders=new List<AtlasOrder>();r.Forward=orders.Add;
            Check(r.RecruitGarrison(3,3)!=""&&r.RecruitGarrison(3,-1)!=""&&r.RecruitGarrison(180,1)!="","invalid levy");
            Check(r.RecruitGarrison(3,1)==""&&orders.Count==1&&orders[0].Op=="levy"&&orders[0].A==1,"missing order");
            r.Forward=null;
            Check(r.Local.Food==food-25&&r.Local.Coins==cash-15&&r.Reserved(0)==1&&r.Population==pop,"paid terms");
            var s=Snap(r);Check(r.RecruitGarrison(3,0)!=""&&r.ImproveDistrict(3,"road")!=""&&s==Snap(r),"double use");
            var saved=Reload(r);saved.Advance(7);
            Check(saved.Reserved(0)==1&&saved.Cells[3].Garrison==2,"early delivery");
            saved.Advance(1);
            Check(saved.Reserved(0)==0&&saved.Cells[3].Garrison==3&&saved.Cells[3].Roster.Last()==1,"wrong receiver");
            r.LabCapture(3,1);r.Advance(8);
            Check(!r.Jobs.Any(j=>j.Kind=="levy"&&j.To==3)&&c.Garrison==2,"levy crossed seats");
            var blocked=Position("hub",36,50,0);
            blocked.Cells[3].Garrison=GarrisonRecruitLimit(1);
            Check(blocked.RecruitGarrison(3,0)!="","local limit");
            blocked.Cells[3].Garrison=2;
            blocked.Jobs.Add(new RealmJob{Kind="move",To=3,Side=1,Number=1,ContactTime=1});
            Check(blocked.RecruitGarrison(3,0)!="","levy during siege");
            blocked.Jobs.Clear();blocked.Cells[509].Garrison=blocked.Capacity(0);
            Check(blocked.RecruitGarrison(3,1)!="","population cap");
            var cut=Position("cut");Put(cut,347,0,8,1,2);
            Check(cut.RecruitGarrison(347,1)!="","levy across cut");
        });
        Test("paired contact outcomes depend on formation and terrain at identical prices",()=>{
            var r=New(2718,false);
            Check(r.LabEngagement(1,0,6,7,0,MapKind.Valley,false)==(0,1,14),"unformed at valley");
            Check(r.LabEngagement(1,0,6,7,1,MapKind.Valley,false)==(1,0,12),"square at valley");
            Check(r.LabEngagement(1,0,6,7,1,MapKind.Forest,false)==(0,0,12),"square in forest");
        });
        Test("borough depot is finite, siege freezes receipts, treasury reservations block reshipping",()=>{
            var r=Position("settled");var c=r.Cells[347];
            Put(r,347,0,8,1,2);c.Site=WorldSite.City;c.Level=1;
            r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=3,ContactTime=1,Number=2});
            Check(r.DistrictState(347).Distance==-1 && r.DistrictState(347).Coin==0,"remote depot collects money");
            for(int k=0;k<37;k++)r.LabStep();
            Check(c.HeldGrain60==37*6 &&r.Treasury(0).Waiting60==37*6,"wrong local rate");
            var copy=Reload(r);r.LabStep();copy.LabStep();Check(Snap(r)==Snap(copy),"reload while cut");
            r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=347,ContactTime=1,Number=1});
            r.LabTick();Check(c.HeldGrain60==38*6&&r.DistrictState(347).Distance==-2,"collection under siege");
            r.Jobs.RemoveAt(2);
            for(int k=0;k<87;k++)r.LabStep();
            Check(c.HeldGrain60==720,"capacity");
            r.Jobs.RemoveAt(1);
            var z=r.Treasury(0);r.Local.Food=z.FoodLimit;r.LabStep();
            Check(c.HeldGrain60==720,"treasury overflow destroyed supply");
            r.Local.Food=z.FoodLimit-10;
            r.LabStep();Check(c.HeldGrain60==707 && r.Treasury(0).Waiting60==0,"throttling");
            r.Local.Food=z.FoodLimit-300;
            var s=Reload(r);r.LabTick();s.LabTick();
            Check(c.HeldGrain60==0&&Snap(r)==Snap(s),"unloading after save");
            Check(s.LabValidAccounts(),"invalid ledger before overflow");
            s.Cells[347].HeldGrain60=721;Check(!s.LabValidAccounts(),"overfull depot");
            c.HeldGrain60=481;r.LabCapture(347,1);Check(c.HeldGrain60==0,"capture carries depot");
        });
        Test("no double income when two depots share one treasury and a paid queue",()=>{
            var r=Position("settled",28,50,0);
            foreach(int id in new[]{347,462}) {
                Put(r,id,0,8,1,2);r.Cells[id].Site=WorldSite.City;r.Cells[id].Level=1;r.Cells[id].HeldGrain60=600;
            }
            r.Local.Food=100;r.Local.FoodSeconds=58;
            var copy=Reload(r);copy.Cells[347].HeldGrain60=copy.Cells[462].HeldGrain60=0;
            for(int k=0;k<57;k++){
                r.LabStep();copy.LabStep();
                long delta=60L*(r.Local.Food-copy.Local.Food)+r.Local.FoodSeconds-copy.Local.FoodSeconds;
                Check(delta==1200-r.Treasury(0).Stored60 && r.Local.Coins==copy.Local.Coins,"unbalanced "+k);
            }
            var t=r.Treasury(0);r.Local.Food=t.FoodLimit;
            Check(r.Enlist(0,-1,FarmerUnit,1)=="","prepay");
            r.Cells[347].HeldGrain60=100;
            r.LabStep();Check(r.Cells[347].HeldGrain60==100,"escrow cannot be spent");
        });
        Test("tower priority follows active roster, fire once per tower, no extra fire on split",()=>{
            var r=Position("core",20,50,0);
            var tower=new WorldBuilding{Kind="tower",X=300,Y=400,Priority=2,Ready=true,Health=100};
            r.Buildings.Add(tower);
            RealmJob Attack(int delta,params int[] units){
                var job=new RealmJob{Side=1,To=509,Next=509,At=453,Kind="move",Number=units.Length,Units=units,
                    Due=200,Track=new float[]{300+delta,400,300+delta,400}};
                r.Jobs.Add(job);return job;
            }
            var near=Attack(1,5,0);var heavy=Attack(7,4,1,3);var far=Attack(10,4);
            heavy.FieldGroups=new[]{1,2,10};
            r.LabFire();
            Check(heavy.Number==2&&heavy.Units[0]==3&&heavy.FieldGroups[0]==10&&near.Number==2&&far.Number==1,"priority");
            Check(r.AlertCount==6&&r.AlertUntil==12&&!TowerPriority(heavy,2),"alarm");
            tower.Priority=1;r.LabFire();
            Check(heavy.Number==1&&heavy.Units[0]==1&&!TowerPriority(heavy,1),"cavalry tail");
            r.LabFire();Check(near.Number==1&&far.Number==1,"one shot");
            tower.Health=0;r.LabFire();Check(near.Number==1,"destroyed tower");
            var old=r.Population;
            r.Jobs.Add(new RealmJob{Kind="deploy",Number=1,Unit=4,Side=0,To=509});
            Check(r.Population==old+4&&r.Treasury(0).Units==21,"siege deployment capacity");
        });
    }
}
