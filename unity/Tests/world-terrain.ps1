# Cross-check the exact baked passability used for direct orders and AI.
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$files=(Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$probe=@'
using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using Zhulu.Simulation;

public static class TerrainProbe
{
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static Plains Fixture()
    {
        int start=4+641*961*2+1281*1921;
        var b=new byte[start+3840000+960000];
        b[0]=90;b[1]=76;b[2]=80;b[3]=50;
        for(int x=4;x<=20;x++) b[start+4*2400+x]=3;
        b[start+6*2400+8]=4;
        b[start+8*2400+8]=5;
        b[start+9*2400+7]=5;
        var stream=new MemoryStream();
        using(var zip=new GZipStream(stream,CompressionLevel.Fastest,true))zip.Write(b,0,b.Length);
        return new Plains(stream.ToArray());
    }
    static void CheckCrossings(string root,Plains terrain)
    {
        var f=RealmState.CreateWorld(2718,4,0,0,1,File.ReadAllBytes(Path.Combine(root,"Map4.bytes")));
        f.EnableDirectControl();
        f.Time=100;
        f.Pawns.Clear();
        f.Jobs.Clear();
        int seat=f.Local.Capital,from=f.Powers[1].Capital;
        var p=new WorldPawn{Id=f.NextPawnId++,Kind=WorldPawnKind.Army,Order=WorldPawnOrder.Move,
            Soldiers=1,Site=seat,AttackMove=true,Troop="guard",Started=100,Arrives=104,FromX=100,FromY=90,ToX=124,ToY=90};
        var j=new RealmJob{Side=1,Kind="move",At=from,From=from,Next=seat,To=seat,LegStart=100,
            Due=104,Number=5,Track=new float[]{106,90,82,90},Distance=24};
        var b=new WorldPawn{Id=f.NextPawnId++,Kind=WorldPawnKind.Army,Order=WorldPawnOrder.Move,
            Soldiers=1,Site=seat,AttackMove=true,Troop="guard",Started=100,Arrives=104,FromY=84,ToY=108};
        var other=new RealmJob{Side=1,Kind="move",At=from,From=from,Next=3,To=3,LegStart=100,Due=104,Number=5,Distance=16};
        f.Pawns.Add(p);f.Pawns.Add(b);f.Jobs.Add(j);f.Jobs.Add(other);
        var hits=new RealmState.FieldContacts();
        // The first interception changes which lane the second soldier crosses.
        // The other column must stop only when someone actually reaches it.
        foreach(float lane in new[]{103.45f,100f})
        {
            b.FromX=b.ToX=lane;
            other.Track=new float[]{lane-6,93,lane+10,93};
            for(int order=0;order<2;order++)
            {
                f.Pawns.Reverse();f.Jobs.Reverse();
                f.FindContacts(hits,100,102);
                Check(Math.Abs(hits.Clock(p,102)-100.424)<.002,"first stop moved");
                Check(Math.Abs(hits.Clock(b,102)-(lane>100?100.849:101.374))<.002,"wrong second interception");
                Check(Math.Abs(hits.Clock(other,102)-(lane>100?102:101.374))<.002,"phantom stop");
            }
        }
        f.Pawns.Remove(b);f.Jobs.Remove(other);
        // Sweep through a corner at a different point in each replay. Repeating
        // a preview with a longer time window must never undo an earlier hit.
        var rng=new Random(2718);
        int[] rates={24,30,60,120};
        int frames=0,meetings=0;
        for(int i=0;i<5000;i++)
        {
            double t=.5+1.09*rng.NextDouble(),angle=(.23+.77*rng.NextDouble())*Math.PI/2;
            double a=rng.NextDouble()*2*Math.PI;
            float v=2+4*(float)rng.NextDouble(),u=2+6*(float)rng.NextDouble();
            double d=.15+1.04*rng.NextDouble(),x=100+d*Math.Sin(a),y=90-d*Math.Cos(a);
            p.Troop=i%3==0?"pike":"guard";
            p.Route=new float[]{(float)(100-v*t),90,100,90,(float)(100+v*(4-t)*Math.Cos(angle)),(float)(90+v*(4-t)*Math.Sin(angle))};
            p.RouteLength=v*4;
            j.Track=new float[]{(float)(x-u*t*Math.Cos(a)),(float)(y-u*t*Math.Sin(a)),(float)(x+u*(4-t)*Math.Cos(a)),(float)(y+u*(4-t)*Math.Sin(a))};
            j.Distance=u*4;
            double first=-1;
            int fps=rates[i%4];
            for(int k=1;k<=2*fps;k++)
            {
                double now=100+k/(double)fps;
                f.FindContacts(hits,100,now);frames++;
                double clock=hits.Clock(p,now);
                if(first<0 && clock<now){first=clock;meetings++;}
                if(first<0)continue;
                Check(Math.Abs(clock-first)<.00001 && Math.Abs(hits.Clock(j,now)-first)<.00001,"moving stop at bend");
            }
            if(first<=100.001)continue;
            f.PawnPosition(p,first,out float px,out float py);
            f.FieldPosition(j,first,out float jx,out float jy);
            double reach=f.SiteRadius/8.0*Math.Max(1.45,RealmState.WeaponDistance(p.Troop));
            Check(Math.Abs(Math.Sqrt((px-jx)*(px-jx)+(py-jy)*(py-jy))-reach)<.001,"corner cut through opponent");
        }
        Check(meetings>4400 && meetings<4650,"missed interceptions or false contacts");
        // The pass starts on plain ground and enters a hill before contact.
        f.LivingWorld=true;f.AttachLandscape(terrain);
        p.Route=new float[]{1.5f,4.5f,22.5f,4.5f};p.RouteLength=21;p.Troop="guard";
        j.Track=new float[]{5,4.5f,5,4.5f};j.Distance=0;
        f.FindContacts(hits,100,102);
        double expected=100+4*(2.5+.09375*1.4)/27.8;
        Check(Math.Abs(hits.Clock(p,102)-expected)<.0001,"ignored change of speed on hill");
        Console.WriteLine($"PASS 5000 bends, {frames} frames, {meetings} contacts, crossing columns and graded approach");
    }
    public static void Run(string root)
    {
        var p=Fixture();
        CheckCrossings(root,p);
        bool Free(float x,float y)=>!p.Blocked((int)x,(int)y);
        float[] hill={1.5f,4.5f,22.5f,4.5f};
        var route=WorldRouting.Find(1.5f,4.5f,22.5f,4.5f,Free,1,25,12,p);
        Check(route!=null && route.Length>4 && p.TravelDistance(route)<p.TravelDistance(hill),"did not avoid expensive hill");
        Check(Math.Abs(p.TravelDistance(new[]{8f,6.5f,9f,6.5f})-1.25)<.001,"soft bank");
        Check(Math.Abs(p.TravelDistance(hill)-27.8)<.001,"hill time");
        Check(p.Progress(hill,.1f)>.11f && p.Progress(hill,1)==1,"animation along weighted route");
        Check(double.IsInfinity(p.TravelDistance(new[]{6f,8.5f,11f,8.5f})),"skipped narrow cliff");
        Check(double.IsInfinity(p.TravelDistance(new[]{7.5f,8.5f,8.5f,9.5f})),"clipped diagonal cliff");
        Check(WorldRouting.Find(8.5f,8.5f,11,8,Free,1,25,12,p)==null,"invalid start");
        Check(WorldRouting.Find(11,8,8.5f,8.5f,Free,1,25,12,p)==null,"invalid destination");
        var terrain=new Plains(File.ReadAllBytes(Path.Combine(root,"LivingPlains.bytes")));
        const int w=2400,h=1600;
        var seen=new bool[w*h];
        var q=new Queue<int>();
        int landMasses=0,crests=0,roads=0;
        var counts=new int[6];
        for(int i=0;i<w*h;i++)
        {
            int x=i%w,y=i/w;
            var s=terrain.Surface(x,y);
            counts[(int)s]++;
            if(terrain.HasCrest(x,y)){crests++;Check(terrain.Blocked(x,y),"visible rock not solid");}
            seen[i]=s!=Plains.Ground.Road && s!=Plains.Ground.Deck;
            if(!seen[i]){roads++;Check(!terrain.Blocked(x,y),"road in water");}
        }
        void Visit(int i){if(!seen[i]){seen[i]=true;q.Enqueue(i);}}
        for(int i=0;i<w*h;i++)
        {
            if(seen[i])continue;
            Visit(i);int size=0;
            while(q.Count>0)
            {
                int v=q.Dequeue();size++;
                if(v%w>0)Visit(v-1);if(v%w<w-1)Visit(v+1);
                if(v>=w)Visit(v-w);if(v<w*h-w)Visit(v+w);
            }
            Check(size>100,"isolated road stub");
            landMasses++;
        }
        Check(landMasses==5 && roads>420000 && crests>1300,"broken mainland or island road network");
        foreach(int n in counts)Check(n>10000,"missing terrain");
        Console.WriteLine($"PASS {roads} road/deck cells, mainland + four islands, {crests} solid peaks, bank and hill cost");
    }
}
'@
$test=Join-Path ([IO.Path]::GetTempPath()) ("zhulu-terrain-"+[Guid]::NewGuid()+".cs")
try {
    [IO.File]::WriteAllText($test,$probe)
    Add-Type -Path ($files+@($test))
    [TerrainProbe]::Run("$assets/Resources/ZhuluWorld")
} finally { [IO.File]::Delete($test) }
