using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$files=(Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$driver=@'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Zhulu.Simulation;
namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        internal int TestRise(WorldSite kind) => RaisePower(kind,null,new bool[Cells.Count]);
    }
}
public static class StartSpacingProbe
{
    static int cases;
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    static int[] Hops(RealmState world)
    {
        var steps=Enumerable.Repeat(-1,world.Cells.Count).ToArray();
        var pending=new Queue<int>();
        steps[world.Local.Capital]=0; pending.Enqueue(world.Local.Capital);
        while(pending.Count>0)
        {
            int at=pending.Dequeue();
            foreach(int next in world.Cells[at].Links)
                if(steps[next]<0) { steps[next]=steps[at]+1; pending.Enqueue(next); }
        }
        return steps;
    }
    static long Square(int x,int y)=> (long)x*x+(long)y*y;
    static bool Outside(RealmState world,Province at,int gap,int hops)
    {
        var local=world.Local; var origin=world.Cells[local.Capital];
        int x=local.Founded ? local.HomeX : origin.X, y=local.Founded ? local.HomeY : origin.Y;
        int required=gap+(local.Founded ? 0 : world.FoundRadius);
        return Square(at.X-x,at.Y-y)>=(long)required*required && Hops(world)[at.Id]>=hops;
    }
    static void CheckFounders(byte[] map,JsonSerializerOptions json)
    {
        var kinds=new[]{WorldSite.Refugees,WorldSite.Remnants,WorldSite.Revolt,WorldSite.Stronghold};
        var world=RealmState.CreateWorld(2718,RealmState.CampaignWorld,0,0,1,map);
        Check(world.PowerLimit==84 && world.Powers.Count==72 && !world.Powers.Any(f=>f.Minor),"campaign roster");
        // Count all new houses together. A camp, rebellion and refugee wave
        // must not each receive a separate budget on the same tick.
        for(int i=0;i<12;i++)
        {
            world.Time=Math.Max(0,i-1)*RealmState.Session;
            Check(world.TestRise(kinds[i%4])==72+i && world.Powers[72+i].Minor,"missing minor "+i);
            if(i>0)Check(world.TestRise(WorldSite.Uprising)<0,"founding cadence "+i);
        }
        world.Time+=20*RealmState.Session;
        Check(world.Powers.Count==84 && world.ValidWorld() && world.TestRise(WorldSite.Uprising)<0,"campaign maximum");
        world.PowerLimit=83;
        Check(!world.ValidWorld(),"unrecognized cap accepted");
        world.PowerLimit=108;
        Check(world.ValidWorld() && world.TestRise(WorldSite.Uprising)<0,"legacy cap reopened growth");
        for(int i=84;i<109;i++)
        {
            var c=world.Cells.First(p=>p.Site==WorldSite.Clearing && p.Owner<0);
            c.Capital=true; c.Owner=i; c.Site=WorldSite.Remnants;
            world.Powers.Add(new RealmPower{Name="旧部"+i,Minor=true,Capital=c.Id,Founded=true,HomeX=c.X,HomeY=c.Y});
            if(i!=84 && i!=107)continue;
            var old=JsonSerializer.Deserialize<RealmState>(JsonSerializer.Serialize(world,json),json);
            Check(old.ValidWorld() && old.TestRise(WorldSite.Uprising)<0 && old.Powers.Count==i+1 &&
                old.Cells[c.Id].Owner==i && old.Powers[i].Capital==c.Id,"old house renumbered or dropped "+i);
        }
        Check(!world.ValidWorld(),"too many legacy founders");
        Console.WriteLine("PASS 72 opening houses, 12 new founders, old 85/108 retained, invalid 109 rejected");
    }
    public static void Run(byte[][] maps)
    {
        var json=new JsonSerializerOptions { IncludeFields=true,IgnoreReadOnlyProperties=true };
        CheckFounders(maps[RealmState.CampaignWorld],json);
        for(int map=0;map<5;map++)
        {
            int minHome=int.MaxValue,minCamp=int.MaxValue,minPair=int.MaxValue;
            for(uint seed=0;seed<96;seed++) for(int side=0;side<4;side++)
            {
                cases++;
                var world=RealmState.CreateWorld(seed,map,side,0,1,maps[map]);
                string context=$"map={map} seed={seed} player={side}";
                int scale=map==RealmState.CampaignWorld ? 2 : 1;
                Check(world.Width==1200*scale && world.WorldHeight==800*scale,context+": wrong world bounds");
                Check(world.FactionClearance==180*scale && world.CampClearance==100*scale,context+": wrong opening buffers");
                int n=RealmState.Starts[map];
                int authored=BitConverter.ToUInt16(maps[map],maps[map].Length-12*n*2+(int)(seed%12)*n*2);
                var origin=world.Cells[world.Local.Capital];
                Check(origin.Id==authored,context+": player spawn moved");
                Check(world.Powers.Count==n && world.Powers.Select(f=>f.Capital).Distinct().Count()==n,context+": factions lost or overlapped");
                Check(world.ValidWorld(),context+": invalid world");
                var hops=Hops(world);
                foreach(var power in world.Powers)
                {
                    var seat=world.Cells[power.Capital];
                    Check(world.IsBuildable(seat.Id,seat.X,seat.Y),context+": relocation cannot found a city");
                    Check(seat.ResourceXY.Length==6 && power.Workers==4 && power.Scouts==1,context+": missing starting economy");
                    if(power==world.Local) continue;
                    if(map==RealmState.CampaignWorld)
                    {
                        foreach(var other in world.Powers)
                        {
                            if(other==world.Local || other.Capital>=seat.Id) continue;
                            var site=world.Cells[other.Capital];
                            long between=Square(site.X-seat.X,site.Y-seat.Y);
                            Check(between>=120*120,context+": relocated AI overlapped a neighbour");
                            minPair=Math.Min(minPair,(int)Math.Sqrt(between));
                        }
                    }
                    long distance=Square(seat.X-origin.X,seat.Y-origin.Y);
                    int safe=world.FactionClearance+2*world.FoundRadius;
                    Check(distance>=(long)safe*safe && hops[seat.Id]>=4,context+": enemy too close");
                    minHome=Math.Min(minHome,(int)Math.Sqrt(distance));
                }
                Check(world.Cells.Count(c=>c.Site==WorldSite.Bandits)==n/2 &&
                    world.Cells.Count(c=>c.Site==WorldSite.Mountain)==n/2,context+": removed camps instead of relocating them");
                foreach(var camp in world.Cells.Where(c=>c.Site==WorldSite.Bandits || c.Site==WorldSite.Mountain))
                {
                    Check(Outside(world,camp,world.CampClearance,3),context+": camp in opening buffer");
                    minCamp=Math.Min(minCamp,(int)Math.Sqrt(Square(camp.X-origin.X,camp.Y-origin.Y)));
                }
                Check(origin.Links.All(id=>world.Cells[id].Owner==-1 && world.Cells[id].Site!=WorldSite.Bandits &&
                    world.Cells[id].Site!=WorldSite.Mountain),context+": no neutral first step");
                if(seed>=12 || side!=0) continue;
                var repeat=RealmState.CreateWorld(seed,map,side,0,1,maps[map]);
                Check(JsonSerializer.Serialize(world,json)==JsonSerializer.Serialize(repeat,json),context+": nondeterministic layout");
                // Confirm the player at an edge of the legal area, then advance a
                // saved world through real faction emergence and camp returns.
                foreach(int resource in new[]{0,1,2}) for(int i=0;i<6;i++) world.Gather(resource);
                int px=origin.X,py=origin.Y;
                for(int x=origin.X-world.FoundRadius;x<=origin.X+world.FoundRadius;x++)
                    for(int y=origin.Y-world.FoundRadius;y<=origin.Y+world.FoundRadius;y++)
                        if(world.IsBuildable(origin.Id,x,y) && Square(x-origin.X,y-origin.Y)>Square(px-origin.X,py-origin.Y)) { px=x; py=y; }
                Check(world.Found(px,py)=="",context+": founding at edge failed");
                foreach(var power in world.Powers.Where(f=>f!=world.Local))
                {
                    var seat=world.Cells[power.Capital];
                    double available=Math.Sqrt(Square(seat.X-px,seat.Y-py))-world.FoundRadius;
                    Check(available>=world.FactionClearance,context+": legal city placement breaks gap");
                }
                world=JsonSerializer.Deserialize<RealmState>(JsonSerializer.Serialize(world,json),json);
                world.Advance(86400);
                Check(world.ValidWorld(),context+": invalid saved day replay");
                if(map==RealmState.CampaignWorld)
                    Check(world.Powers.Count<=n+6,context+": crowded first day");
                foreach(var power in world.Powers.Skip(n))
                    Check(Outside(world,world.Cells[power.Capital],world.FactionClearance,4),context+": new faction spawned too close");
                foreach(var camp in world.Cells.Where(c=>c.ResourceXY!=null &&
                    (c.Site==WorldSite.Bandits || c.Site==WorldSite.Mountain || c.Site==WorldSite.Stronghold) && !c.Capital))
                    Check(Outside(world,camp,world.CampClearance,3),context+": returning camp spawned too close");
            }
            if(map==RealmState.CampaignWorld) Console.WriteLine($"Minimum AI separation >= {minPair} map units");
            Console.WriteLine($"Map {map}: nearest opening faction >= {minHome}, camp >= {minCamp} map units");
        }
        Console.WriteLine($"Start spacing PASS: {cases} starts, 5 maps, 12 layouts, 4 factions, 8 seed variants; preserved player/army/resource slots, city footprints, neutral exits, saved 24-hour growth");
    }
}
'@
$trees=@($files | ForEach-Object { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_)) })
$trees+=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($driver)
$usingLines=@($trees | ForEach-Object { $_.GetRoot().Usings | ForEach-Object ToString })
$code=(($usingLines | Sort-Object -Unique) -join "`n")+"`n"
$code+=(($trees | ForEach-Object { $_.GetRoot().Members.ToString() }) -join "`n")
Add-Type -TypeDefinition $code
$maps=[byte[][]]@(0..4 | ForEach-Object { ,([IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map$_.bytes")) })
[StartSpacingProbe]::Run($maps)
