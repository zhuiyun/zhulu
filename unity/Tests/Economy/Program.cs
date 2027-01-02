using Zhulu.Simulation;
using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using static Zhulu.Simulation.RealmState;
partial class Program
{
    static readonly string assetPath=FindAssets();
    static string FindAssets()
    {
        string specified=Environment.GetEnvironmentVariable("ZHULU_ASSETS");
        if(!string.IsNullOrWhiteSpace(specified))return specified;
        foreach(string start in new[]{Directory.GetCurrentDirectory(),AppContext.BaseDirectory})
            for(var dir=new DirectoryInfo(start);dir!=null;dir=dir.Parent)
                foreach(string root in new[]{dir.FullName,Path.Combine(dir.FullName,"unity")})
                {
                    var path=Path.Combine(root,"Assets","Resources","ZhuluWorld");
                    if(File.Exists(Path.Combine(path,"Map4.bytes")))return path;
                }
        throw new DirectoryNotFoundException("Set ZHULU_ASSETS to unity/Assets/Resources/ZhuluWorld");
    }
    static byte[] Packet(string key)=>File.ReadAllBytes(Path.Combine(assetPath,key+".bytes"));
    static readonly byte[] map=Packet("Map4"),plots=Packet("CampaignPlots"),open=Packet("OpenPlots"),ground=Packet("Clearance");
    static readonly Plains land=new Plains(Packet("LivingPlains"));
    static RealmState New(uint seed,bool auto=true,bool use=true)
    {
        var r=CreateWorld(seed,4,0,Era.Kingdom,1,map);
        r.InstallCampaignPlots(plots);
        r.AttachOpenPlots(open);r.AttachClearance(ground);
        r.AllAI=r.WatchWorld=auto;
        r.AttachLandscape(land);
        r.StartLivingWorld();
#if !BASELINE
        if(use)r.StartStewardship();
#endif
        return r;
    }
    static void Check(bool ok,string s){if(!ok)throw new Exception(s);}
    static int Live(RealmState r,int a)=>r.Weight(a)/4;
    static string Stats(RealmState r,int a,int[] sites,int[] levels)
    {
        var f=r.Powers[a];
        int home=0, deep=0;
        foreach(var c in r.Cells) if(c.Owner==a){home+=c.Garrison;if(c.Loyalty<45)deep++;}
        var b=f.Town;
        int Num(string k)=>b.Count(v=>v.Ready&&v.Health>0&&v.Kind==k);
        int gap=0, deficit=0, labor=0, grossF=0, grossC=0, billsF=0, billsC=0, disconnected=0, newSites=0, bought=0,sold=0;
#if !BASELINE
        if(r.Stewardship){
            var z=r.Treasury(a);bought=f.LotsBought;sold=f.LotsSold;
            gap=z.Excess;deficit=f.BackPay;labor=z.Load;
            grossF=z.InFood;grossC=z.InCoin;billsF=z.OutFood;billsC=z.OutCoin;disconnected=z.Isolated;newSites=z.Unsettled;
        }
#endif
        return string.Join(",",r.Seed,r.Time,a,f.Minor?1:0,sites[a],levels[a],f.Tier,f.Workers,Num("farm"),Num("market"),Num("house"),Live(r,a),home,r.Capacity(a),f.Food,f.Coins,f.RationCarry,deep, (int)(1000*r.SupplyEfficiency(a)),r.Orders.Where(o=>o.Side==a).Sum(o=>o.Count),gap,deficit,labor,grossF,grossC,billsF,billsC,disconnected,newSites,bought,sold);
    }
    static void Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        if(args.Length==0)args=new[]{"test"};
        if(args[0]=="places"){Places();return;}
#if !BASELINE
        if(args[0]=="scale"){Scale();return;}
        if(args[0]=="tactics"){Tactics();return;}
        if(args[0]=="matchups"){Matchups();return;}
        if(args[0]=="forecast"){Forecast();return;}
        if(args[0]=="grid"){Grid();return;}
        if(args[0]=="test"){Test();return;}
#endif
        bool enable=args[0]!="off";
        if(!enable)args=args.Skip(1).ToArray();
        if(args.Length<2||!int.TryParse(args[0],out int length)||length<=0||length%300!=0)
            throw new ArgumentException("Use test, tactics, matchups, grid, forecast, scale, places, or [off] seconds seed [seed ...]. Seconds must be divisible by 300.");
        System.Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        var watch=Stopwatch.StartNew();
        Console.WriteLine("seed,t,side,minor,sites,boroughLv,tier,workers,farms,markets,houses,troops,stationed,cap,food,coins,carry,lowLoyalty,eff,queued,excess,payDebt,load,inFood,inCoin,outFood,outCoin,isolated,unsettled,bought,sold");
        foreach(var seed in args.Skip(1)){
            var r=New(uint.Parse(seed),true,enable);
            for(int t=0;t<=length;t+=300)
            {
                if(t!=0)r.Advance(300);
                Check(r.ValidWorld(),"invalid seed "+seed+" t="+t);
                var sites=new int[r.Powers.Count];var levels=new int[r.Powers.Count];
                foreach(var c in r.Cells)if(c.Owner>=0){sites[c.Owner]++;levels[c.Owner]+=c.Borough;}
                for(int a=0;a<r.Powers.Count;a++)if(r.Powers[a].Active)Console.WriteLine(Stats(r,a,sites,levels));
#if !BASELINE
                if(enable)
                {
                    Check(r.Powers.Sum(f=>f.LotsBought)==r.Powers.Sum(f=>f.LotsSold),"trade mismatch");
                    foreach(int a in Enumerable.Range(0,r.Powers.Count))if(r.Powers[a].Active)
                        Check(Live(r,a)==r.Treasury(a).Units,"military census");
                }
#endif
                if(t%3600==0)Console.Error.WriteLine($"seed={seed} t={t} active={r.Powers.Count(f=>f.Active)} max={sites.Max()} held={sites.Sum()} elapsed={watch.Elapsed.TotalSeconds:0.0}");
            }
        }
    }
}
