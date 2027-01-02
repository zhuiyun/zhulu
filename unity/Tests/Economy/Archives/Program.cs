using Zhulu.Simulation;
using System.Text.Json;
using static Zhulu.Simulation.RealmState;
var options=new JsonSerializerOptions{IncludeFields=true,IgnoreReadOnlyProperties=true};
byte[] Read(string s)=>File.ReadAllBytes(Path.Combine(Environment.GetEnvironmentVariable("ZHULU_ASSETS"),s+".bytes"));
void Terrain(RealmState r){r.AttachOpenPlots(Read("OpenPlots"));r.AttachClearance(Read("Clearance"));r.AttachLandscape(new Plains(Read("LivingPlains")));}
void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
#if CANDIDATE
foreach(string path in args)
{
    var r=JsonSerializer.Deserialize<RealmState>(File.ReadAllText(path),options);
    int width=r.Local.Drilled.Length;
    var deadlines=r.Orders.Select(o=>o.End).ToArray();
    var ledgers=r.Powers.Select(f=>(f.Food,f.Coins,f.Workers,f.Drilled.Sum())).ToArray();
    int muster=r.Muster.Sum();
    var loyalty=r.Cells.Select(c=>(c.Level,c.Loyalty,c.Garrison)).ToArray();
    r.RestoreCampaignRoster();
    Terrain(r);Check(r.ValidWorld(),"invalid world "+path);
    string first=JsonSerializer.Serialize(r,options);
    r=JsonSerializer.Deserialize<RealmState>(first,options);Terrain(r);r.RestoreCampaignRoster();
    Check(first==JsonSerializer.Serialize(r,options),"repeat migration");
    Check(r.ValidWorld() && r.Muster.Length==100 && r.Muster.Sum()==muster && !r.Stewardship,"legacy");
    Check(r.Orders.Select(o=>o.End).SequenceEqual(deadlines),"deadline");
    Check(r.Powers.Select(f=>(f.Food,f.Coins,f.Workers,f.Drilled.Sum())).SequenceEqual(ledgers),"stock");
    Check(r.Cells.Select(c=>(c.Level,c.Loyalty,c.Garrison)).SequenceEqual(loyalty),"roster");
    var list=r.Orders.Where(o=>o.Side==r.Player).ToList();
    Check(list[0].Unit==FarmerUnit && list[1].Unit==4,"wrong profession");
    Check(list[1].Duration==(width==10?35:25),"wrong historic duration");
    int food=r.Local.Food,coin=r.Local.Coins;
    r.CancelProduction(list[1]);
    Check(r.Local.Food-food==(width==10?60:40)&&r.Local.Coins-coin==(width==10?300:200),"wrong refund");
    int workers=r.Local.Workers;r.Advance(9);
    Check(r.Local.Workers==workers+1&&r.ValidWorld(),"worker recruitment");
    r.Advance(120);Check(r.ValidWorld(),"after");
    Console.WriteLine("PASS original archive "+width+" -> 10, "+ledgers.Length+" seats, "+r.Time+"s, migrated orders, refund, deadline, garrison, census and second reload");
}
#else
{
    var r=CreateWorld(2718,4,0,Era.Kingdom,1,Read("Map4"));
    r.InstallCampaignPlots(Read("CampaignPlots"));Terrain(r);r.StartLivingWorld();r.Advance(400);
    int farmer=Array.IndexOf(Units,"farmer");
    Check(r.Enlist(0,-1,farmer,1)=="","farmer");
    r.Orders.Add(new Production{Side=0,Facility=-6,Unit=4,Count=2,End=r.Time+Seconds[4]*2,UnitSeconds=Seconds[4],PaidFood=Grain[4],PaidCoins=Cash[4]});
    var roster=r.Cells[r.Local.Capital];
    roster.RosterOwner=r.Player;roster.Roster=Enumerable.Range(0,Units.Length).Where(Soldier).ToList();
    roster.Garrison=roster.Roster.Count;
    for(int i=0;i<Units.Length;i++)if(Soldier(i)){r.Muster[Units.Length*9+i]=i+1;r.Local.Drilled[i]=2*i;}
    Check(r.ValidWorld(),"source invalid");
    File.WriteAllText(args[0],JsonSerializer.Serialize(r,options));
    Console.WriteLine("created old archive "+Units.Length+" slots t="+r.Time);
}
#endif
