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
    public static void Run(string root)
    {
        var p=Fixture();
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
