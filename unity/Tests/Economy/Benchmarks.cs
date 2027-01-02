using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;
using static Zhulu.Simulation.EconomyTuning;
using System.Text.Json;
namespace Zhulu.Simulation
{
    // Test assembly only. Laboratory fixtures never enter the Unity project.
    public sealed partial class RealmState
    {
        internal void LabStep(){SettleSecond();Time++;if(Time%300==0)ReviewDistricts();}
        internal void LabTick(){for(int i=0;i<60;i++)LabStep();}
        internal void LabCapture(int id,int side)
        {
            int old=Cells[id].Owner;
            Cells[id].Owner=side;
            OnWorldCaptured(Cells[id],old,side);
        }
        internal void LabMarket(){
            var d=TreasuryRoutes();ClearBorderMarkets(Accounts(d),d);
        }
        internal void LabDomains(){
            var d=TreasuryRoutes();foreach(var c in Cells)if(c.Owner==Player&&!c.Capital)
                c.Registered=d[c.Id]>=0&&Mature(c)&&Populated(c);
        }
    }
}
partial class Program
{
    // Numbers here are controlled positions on real Map4 links, never AI results.
    static readonly int[] Core={180,3};
    static readonly int[] Frontier={347,40,462,249,65,272};
    static readonly string[] Modes={"core","rush","half","settled","hub","cut"};
    static void Family(RealmState r,int n,int farms,int markets,int tier=3){
        var f=r.Local;f.Workers=n; f.Tier=tier;f.Gathering=null;
        r.Pawns.Clear();r.Buildings.Clear();
        for(int i=0;i<n;i++)r.Pawns.Add(new WorldPawn{Id=r.NextPawnId++,Kind=WorldPawnKind.Farmer,Site=f.Capital,Worker=i});
        for(int i=0;i<farms+markets+10;i++)
            r.Buildings.Add(new WorldBuilding{Id=r.NextBuildingId++,Kind=i<farms?"farm":i<farms+markets?"market":"house",Ready=true,Health=100});
    }
    static void Put(RealmState r,int id,int owner,int work=8,int borough=0,int count=2){
        var c=r.Cells[id];c.Owner=owner;c.Recovery=work;c.Registered=work==8;
        c.RecoverySeconds=0;
        c.Loyalty=80;c.Borough=borough;c.Garrison=count;c.RosterOwner=owner;c.Roster=null;c.Looted=true;c.Road=false;
    }
    static void Scenario(RealmState r,string mode,int n=96,int share=50,int away=40)
    {
        Check(r.Local.Capital==509,"seed layout drift");
        var home=r.Cells[509];Check(share==DefaultFoodShare,"locked share");
        int districts=0;
        foreach(int i in Core.Concat(Frontier))
        {
            var c=r.Cells[i];
            if((mode=="cut"&&i==3)||(mode=="core" && Frontier.Contains(i))){
                c.Owner=-1;c.Registered=false;c.Borough=0;c.Recovery=0;continue;
            }
            districts++;
            int progress=Core.Contains(i)?8:mode=="rush"?0:mode=="half"?4:8;
            Put(r,i,r.Player,progress,i==3&&mode=="hub"?1:0);
        }
        home.Garrison=n-districts*2-away;home.Roster=null;
        Check(home.Garrison>=1,"not enough troops to man the outposts");
        r.Jobs.Clear();
        if(away>0)r.Jobs.Add(new RealmJob{Side=r.Player,Kind="move",From=509,At=509,Next=16,To=16,Number=away,Due=9000});
        r.LabDomains();
    }
    static RealmState Position(string mode="rush",int n=96,int share=50,int away=40){
        var r=New(2718,false);Family(r,12,4,4);Scenario(r,mode,n,share,away);return r;
    }
    static void Grid()
    {
        var r=Position();
        Console.WriteLine("mode,heads,share,field,foodHands,coinHands,landFood,landCoin,foodIn,coinIn,militaryFood,militaryCoin,transport,service,load,budget,overhead,isolated,foodBalance,coinBalance,cap");
        foreach(var mode in Modes)
        foreach(int n in Enumerable.Range(60,101))
        foreach(int share in new[]{DefaultFoodShare})
        foreach(int away in new[]{0,20,40}){
            Scenario(r,mode,n,share,away);
            var z=r.Treasury(r.Player);
            Console.WriteLine(string.Join(",",mode,n,share,away,z.FarmHands,z.TradeHands,z.LandFood,z.LandCoin,z.InFood,z.InCoin,
                z.MilitaryFood,z.MilitaryCoin,z.Transport,z.CivilService,z.Load,z.Budget,z.Overhead,z.Isolated,z.BalanceFood,z.BalanceCoin,r.Capacity(0)));
        }
    }
}
