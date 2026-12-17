param(
    [string]$Repo=(Join-Path $PSScriptRoot '../..'),
    [string]$Revision='',
    [int]$FirstSeed=2700,
    [int]$Count=100,
    [string]$Out=(Join-Path $PWD 'build-audit.json')
)
$ErrorActionPreference='Stop'
if ($Count -lt 1 -or $FirstSeed -lt 0) { throw 'Count must be positive, FirstSeed nonnegative' }
$tmp=[IO.Directory]::CreateTempSubdirectory('zhulu-audit-').FullName
try {
    $src=Join-Path $Repo 'unity/Assets/Scripts/Simulation'
    $sha='working-tree'
    if ($Revision) {
        $sha = git -C $Repo rev-parse --verify "$Revision^{commit}"
        if ($LASTEXITCODE -ne 0) { throw 'No such revision' }
        git -C $Repo archive --format=zip --output="$tmp/sim.zip" $sha unity/Assets/Scripts/Simulation
        if ($LASTEXITCODE -ne 0) { throw 'Cannot export Simulation' }
        [IO.Compression.ZipFile]::ExtractToDirectory("$tmp/sim.zip",$tmp)
        $src=Join-Path $tmp 'unity/Assets/Scripts/Simulation'
    }
    @'
using System;
using System.Linq;
using System.Collections.Generic;
using Zhulu.Simulation;
public static class Audit {
    const int W=FordMapSim.Width,H=FordMapSim.Height;
    static string[] names={"涿郡桃溪","剑阁雄关","荆襄水网","汉中台地","凉州绿洲","洞庭群岛","夷陵深林","赤壁江湾","洛阳城郭","长坂险坡","官渡粮道","祁山栈道"};
    static string[] keys={"house","camp","mine","palisade","wall","wallL2","visible","straightPalisadeRun"};
    static FordGameHost Game(int map=0,int seed=2718, MatchMode mode=MatchMode.Lords) {
        var g=new FordGameHost();
        g.CreateMatch(new MatchConfig{Mode=mode,Map=(MapKind)map,Seed=(uint)seed,Era=Era.Kingdom,AiMask=0,InitialArmy=1,LayoutVersion=2});
        return g;
    }
    static SimCommand Build(string kind,Vec2 p)=>new SimCommand{Type=CommandType.Build,Kind=kind,Points=new[]{p}};
    static string Probe(FordGameHost g,int side,SimCommand cmd){
        string err=g.Submit(side,cmd);
        if(err==""){
            if(g.State.PendingOrders.Count!=1) throw new Exception("Order isolation");
            g.State.PendingOrders.Clear();
            g.State.Seq[side]--;
        }
        return err;
    }
    static List<Vec2> Visible(FordGameHost g,int s){
        var cells=new List<Vec2>();
        for(int x=0;x<W;x++)for(int y=0;y<H;y++){
            var pt=new Vec2(x,y);
            if(g.IsVisible(s,pt))cells.Add(pt);
        }
        return cells;
    }
    static int[] Scan(FordGameHost g,int s,int verify,out SimCommand trial,Dictionary<string,int>[] rejects){
        var cells=Visible(g,s);
        int[] n=new int[keys.Length];
        n[6]=cells.Count;
        var p=g.State.Players[s];var b=g.State.Buildings.First(t=>t.Side==s&&t.Kind=="base");
        int lev=b.Level;double food=p.Food,metal=p.Metal;
        if(p.Level!=1 || g.State.PendingOrders.Count>0) throw new Exception("Opening changed");
        int[,] hor=new int[W,H],vert=new int[W,H];
        trial=null;
        for(int k=0;k<6;k++){
            if(k==5)b.Level=p.Level=2;
            var cmd=Build(k==5?"wall":keys[k],default);
            foreach(var cell in cells){
                cmd.Points[0]=cell;
                var msg=Probe(g,s,cmd);
                if(msg!=""){
                    if(!rejects[k].TryGetValue(msg,out int v))v=0;
                    rejects[k][msg]=v+1;
                    continue;
                }
                if(k==verify&&n[k]==0)trial=Build(cmd.Kind,cell);
                n[k]++;
                if(k==3){
                    int x=(int)cell.X,y=(int)cell.Y;
                    hor[x,y]=1+(x>=2?hor[x-2,y]:0);vert[x,y]=1+(y>=2?vert[x,y-2]:0);
                    n[7]=Math.Max(n[7],Math.Max(hor[x,y],vert[x,y]));
                }
            }
        }
        p.Level=1;b.Level=lev;
        if(p.Food!=food ||p.Metal!=metal||g.State.PendingOrders.Count>0)throw new Exception("Mutated state");
        return n;
    }
    static object Stats(List<int[]> rows){
        var data=new Dictionary<string,object>();
        for(int i=0;i<keys.Length;i++){
            var a=rows.Select(r=>r[i]).ToArray();
            var sorted=a.OrderBy(x=>x).ToArray();
            var gaps=Enumerable.Range(0,a.Length/2).Select(j=>Math.Abs(a[2*j]-a[2*j+1])).ToArray();
            data[keys[i]]=new{min=a.Min(),mean=Math.Round(a.Average(),2),median=(sorted[a.Length/2-1]+sorted[a.Length/2])*.5,max=a.Max(),zero=a.Count(x=>x==0),unequalPairs=gaps.Count(x=>x>0),maxGap=gaps.Max()};
        }
        return data;
    }
    static object Worker(MatchMode mode){
        var g=Game(mode:mode);
        var old=g.State.Units.RemoveAll(u=>u.Side==0&&(u.Kind=="builder"||u.Kind=="mason"));g.RefreshVision();
        var cells=Visible(g,0);
        var errors=cells.Select(t=>Probe(g,0,Build("house",t))).GroupBy(e=>e).ToDictionary(a=>a.Key==""?"accepted":a.Key,a=>a.Count());
        var result=g.Submit(0,new SimCommand{Type=CommandType.Build,Kind="house"});
        for(int i=0;i<160;i++)g.Step();
        var house=g.State.Buildings.FirstOrDefault(b=>b.Side==0&&b.Kind=="house");
        return new{mode=mode.ToString(),removedWorkers=old,visible=errors,autoPlaceError=result,built=house?.Ready??false,completedCancel=house==null?null:g.Submit(0,new SimCommand{Type=CommandType.Cancel,BuildingId=house.Id,Slot=0})};
    }
    static object Barrier(int owner,int number){
        var g=Game(mode:MatchMode.Base);
        g.State.Units.Clear();
        g.State.Buildings.RemoveAll(b=>b.Kind!="base");
        for(int i=0;i<number;i++)g.State.Buildings.Add(new SimBuilding{Id="w"+i,Side=owner,Kind="wall",Hp=900, MaxHp=900, Ready=true,Level=1,Progress=1,Pos=new Vec2(10,number==1?3:1+i*2)});
        var u=g.SpawnUnit(0,"guard",new Vec2(6,3));g.RefreshVision();
        var err=g.Submit(0,new SimCommand{Type=CommandType.Move,UnitIds=new[]{u.Id},Points=new[]{new Vec2(14,3)}});
        double min=50;
        for(int i=0;i<200;i++){g.Step();min=Math.Min(min,Vec2.Distance(new Vec2(10,3),u.Pos));}
        return new{owner,number,err,minDistanceToWall=Math.Round(min,3),finalX=Math.Round(u.Pos.X,3),finalY=Math.Round(u.Pos.Y,3),crossed=u.Pos.X>10};
    }
    static object Ring(int side,CommandType type){
        var g=Game();
        Vec2[] Fence(Vec2 t) => (from dx in new[]{-1,1} from dy in new[]{-2,0,2} select new Vec2(t.X+dx,t.Y+dy)).ToArray();
        var possible=new HashSet<Vec2>(Visible(g,0).Where(t=>Probe(g,0,Build("palisade",t))==""));
        var home=g.State.Buildings.First(b=>b.Side==0&&b.Kind=="base");
        var choices=possible.OrderByDescending(t=>Vec2.Distance(home.Pos,t)).ThenBy(t=>t.X).ThenBy(t=>t.Y).Where(t=>Fence(t).All(v=>possible.Contains(v))).ToArray();
        if(choices.Length==0)return new{error="No legal closed ring on 2718"};
        var center=choices[0];
        var crew=g.State.Units.Where(u=>u.Side==0&&u.Kind=="builder").Select(u=>u.Id).ToArray();
        var err=Fence(center).Select(pt=>g.Submit(0,new SimCommand{Type=CommandType.Build,Kind="palisade",Points=new[]{pt},UnitIds=crew,Append=true})).ToArray();
        g.Step();
        var placed=g.State.Buildings.Where(b=>b.Side==0&&b.Kind=="palisade").ToArray();
        int ticks=1;
        for(;ticks<1200&&placed.Any(b=>!b.Ready);ticks++)g.Step();
        int built=placed.Count(b=>b.Ready);
        if(built!=6)throw new Exception("Construction failed for actual ring");
        center=new Vec2(center.X,center.Y+1);
        var spawn=new[]{new Vec2(center.X+5,center.Y),new Vec2(center.X-5,center.Y),new Vec2(center.X,center.Y+5),new Vec2(center.X,center.Y-5)}
            .Where(t=>FordMapSim.IsValid(t)&&g.Map.WalkSegment(t,center,UnitRole.Guard,g.State.Tick)).OrderByDescending(t=>Vec2.Distance(home.Pos,t)).First();
        g.State.Units.Clear();
        var u=g.SpawnUnit(side,"guard",spawn);
        g.RefreshVision();
        var moveErr=g.Submit(side,new SimCommand{Type=type,UnitIds=new[]{u.Id},Points=new[]{center}});
        double closest=50;
        for(int i=0;i<300;i++){g.Step();closest=Math.Min(closest,Vec2.Distance(center,u.Pos));}
        return new{side,type=type.ToString(),built,ticks,center=center.ToString(),spawn=spawn.ToString(),moveErr,closest=Math.Round(closest,3),alive=u.Hp>0,broken=placed.Count(b=>b.Hp<=0),damaged=placed.Count(b=>b.Hp<b.MaxHp)};
    }
    static object Chain(){
        var g=Game();
        var possible=Visible(g,0).Where(t=>Probe(g,0,Build("palisade",t))=="").ToList();
        var start=possible.First(t=>Enumerable.Range(0,4).All(i=>possible.Contains(new Vec2(t.X,t.Y+2*i))));
        var ps=Enumerable.Range(0,4).Select(i=>new Vec2(start.X,start.Y+2*i)).ToArray();
        var crew=g.State.Units.Where(u=>u.Side==0&&u.Kind=="builder").Select(u=>u.Id).ToArray();
        var multi=Build("palisade",start);multi.Points=new[]{start,ps[3]};multi.UnitIds=crew;multi.Append=true;
        var multiErr=Probe(g,0,multi);
        var baseErr=Probe(g,0,Build("base",start));
        var err=multiErr=="" ? new[]{g.Submit(0,multi)} :
            ps.Select(pt=>g.Submit(0,new SimCommand{Type=CommandType.Build,Kind="palisade",Points=new[]{pt},UnitIds=crew,Append=true})).ToArray();
        g.Step();
        var placed=g.State.Buildings.Where(b=>b.Side==0&&b.Kind=="palisade").ToArray();
        var waiting=placed.Select(b=>b.WaitingWorkers.Count).ToArray();
        var repeat=Probe(g,0,Build("palisade",start));
        int ticks=1;
        for(;ticks<900&&placed.Any(b=>!b.Ready);ticks++)g.Step();
        return new{start=start.ToString(),spacing=2,workers=crew.Length,multiErr,baseErr,orderErrors=err,sites=placed.Length,waiting,repeat,ticks,complete=placed.Count(b=>b.Ready)};
    }
    static object Rotation(){
        var g=Game();var pt=Visible(g,0).First(t=>Probe(g,0,Build("camp",t))=="");
        var results=new List<object>();
        foreach(int deg in new[]{0,90,180,270}){
            g=Game();var cmd=Build("camp",pt);
            // Use the legacy facing probe when auditing pre-rotation revisions.
            var turns=typeof(SimCommand).GetField("QuarterTurns");
            if(turns==null){cmd.HasFacing=true;cmd.Facing=deg*Math.PI/180;}
            else turns.SetValue(cmd,deg/90);
            string err=g.Submit(0,cmd);g.Step();
            var b=g.State.Buildings.FirstOrDefault(c=>c.Side==0&&c.Kind=="camp");
            int open=Visible(g,0).Count(t=>Probe(g,0,Build("house",t))=="");
            var stored=b==null ? null : typeof(SimBuilding).GetField("QuarterTurns")?.GetValue(b);
            results.Add(new{deg,err,storedTurns=stored,camp=b?.Pos.ToString(),houseOptions=open});
        }
        return new{hasQuarterTurns=typeof(SimBuilding).GetField("QuarterTurns")!=null,results};
    }
    public static object Run(int start,int count,string sha){
        var all=new List<int[]>();var maps=new List<object>();
        var rejects=Enumerable.Range(0,6).Select(x=>new Dictionary<string,int>()).ToArray();
        int tried=0,verified=0;
        for(int map=0;map<12;map++){
            var rows=new List<int[]>();
            for(int seed=start;seed<start+count;seed++){
                var g=Game(map,seed);
                var trials=new SimCommand[2];
                for(int s=0;s<2;s++)rows.Add(Scan(g,s,(seed+map)%4,out trials[s],rejects));
                for(int s=0;s<2;s++)if(trials[s]!=null){
                    tried++;
                    if(g.Submit(s,trials[s])!="")throw new Exception("Actual order rejected");
                }
                g.Step();
                for(int s=0;s<2;s++)if(trials[s]!=null&&g.State.Buildings.Any(b=>b.Side==s&&b.Kind==trials[s].Kind&&b.Pos.Equals(trials[s].Points[0])))verified++;
            }
            all.AddRange(rows);
            maps.Add(new{map=((MapKind)map).ToString(),name=names[map],stats=Stats(rows)});
            Console.Error.WriteLine($"[{map+1}/12] {names[map]}  house {rows.Average(r=>r[0]):F2} camp {rows.Average(r=>r[1]):F2} mine {rows.Average(r=>r[2]):F2} palisade {rows.Average(r=>r[3]):F2} wall {rows.Average(r=>r[4]):F2} L2wall {rows.Average(r=>r[5]):F2}");
        }
        return new{sha,mode="Lords",era="Kingdom",layout=FordGameHost.CurrentLayoutVersion,firstSeed=start,lastSeed=start+count-1,matches=12*count,sides=all.Count,width=W,height=H,
            method="Submit Build on every visible integer cell, revert only pending order and sequence on success. Counts are independently valid alternatives, not concurrent capacity. Invisible centers are excluded by SiteError. wallL2 changes only base and player level. straightPalisadeRun is longest horizontal or vertical run of independent centers spaced 2 apart.",
            proof=new{sample="Submit one accepted opening order per side, rotating house/camp/mine/palisade then Step once",tried,verified},
            total=Stats(all),maps,rejectionsInVision=Enumerable.Range(0,6).ToDictionary(k=>keys[k],k=>rejects[k]),
            probes=new{fixture="Valley 2718. Chain uses a two-point order with a single-site fallback on older revisions. Rotation uses QuarterTurns when supported. Workers removed before house tests. Barrier test uses injected ready walls, Base mode Move from (6,3) to (14,3) for 20s; owner 0 allied, 1 enemy. This tests movement only, not legal full-map wall construction. Ring builds 6 real palisades with unmodified opening workers and resources via Submit and Step. Then troops are replaced by one default guard for a controlled movement test. Checks movement for 30s.",ring=new[]{Ring(0,CommandType.Move),Ring(1,CommandType.Move),Ring(1,CommandType.Advance)},chain=Chain(),rotation=Rotation(),workers=new[]{Worker(MatchMode.Lords),Worker(MatchMode.Base)},barrier=new[]{Barrier(0,1),Barrier(1,1),Barrier(0,25),Barrier(1,25)}}};
    }
}
'@ | Set-Content -LiteralPath "$tmp/Audit.cs" -Encoding utf8
    Add-Type -Path @((Get-ChildItem -Path $src -Recurse -Filter '*.cs').FullName + "$tmp/Audit.cs") -CompilerOptions '/langversion:9'
    $report=[Audit]::Run($FirstSeed,$Count,$sha)
    $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $Out -Encoding utf8
    Write-Output $Out
} finally { Remove-Item -LiteralPath $tmp -Recurse -Force }
