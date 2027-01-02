# Compile the actual terrain decoder and local mesh generator without the Unity editor.
param([string]$ExportDir="")
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../Assets'
$source=Join-Path $root 'Scripts/Presentation/Visuals'
$probe=@'
using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
 public record struct Vector2(float x,float y);
 public record struct Vector3(float x,float y,float z) {
    public static Vector3 zero=>default;
    public static Vector3 up=>new(0,1,0);
    public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
 }
 public record struct Vector4(float x,float y,float z,float w) {
    public static Vector4 operator +(Vector4 a,Vector4 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z,a.w+b.w);
    public static Vector4 operator /(Vector4 a,float b)=>new(a.x/b,a.y/b,a.z/b,a.w/b);
 }
 public record struct Color32(byte r,byte g,byte b,byte a);
 public record struct RectInt(int xMin,int yMin,int width,int height) {
    public int xMax=>xMin+width;public int yMax=>yMin+height;
 }
 public static class Mathf {
    public static int Min(int a,int b)=>Math.Min(a,b);
    public static int FloorToInt(float a)=>(int)Math.Floor(a);
    public static int CeilToInt(float a)=>(int)Math.Ceiling(a);
 }
 public class GameObject { public bool activeSelf=true;public object transform;public void SetActive(bool a)=>activeSelf=a; }
 public class Material {}
 public class Mesh {
    public string name;public Vector3[] vertices,normals;public Color32[] colors32;public Vector2[] uv,uv2;public int[] triangles;
    public void Clear(){} public void MarkDynamic(){} public void RecalculateNormals(){} public void UploadMeshData(bool b){}
    public void SetVertices(List<Vector3> v){} public void SetColors(List<Color32> c){} public void SetTriangles(List<int> f,int k){}
 }
}
namespace Zhulu.Simulation { public class WorldBuilding { public string Kind;public int X,Y,Facing; public bool Ready; public long ClearDue; } public static class RealmState { public static float SiteScale(string kind)=>.72f; } }
namespace Zhulu.Presentation {
 internal sealed partial class WorldArt {
    const int Columns=120,Rows=80,TileCount=16;
    float Step=5,Width=600,Depth=400,_scale=24,_capitalX=0,_capitalY=0,_avenueLength=0;
    bool Campaign=true,CapitalBuilt=false,AvenueVisible=false,Detailed=true;
    int _desired=0;
    object _root=null;
    List<object> _permanent=new();
    Material _detailMaterial=null,_roadPaint=null;
    Zhulu.Simulation.WorldBuilding _home=new(){X=2348,Y=116};
    (float xMin,float xMax,float yMin,float yMax,float width,float height,Vector2 center) _view;
    class PropGroup {}
    class Tile { public GameObject Root=new(); public Relief Relief; public List<object> Assets=new(); public int DetailFaces=0; }
    Tile[] _tiles=new Tile[16];
    int Cell(float x,float y)=>Math.Clamp((int)(x/600),0,3)+4*Math.Clamp((int)(y/400),0,3);
    bool ReadyAt(float x,float y)=>_tiles[Cell(x,y)]!=null;
    float Height(float x,float y,float fallback)=>FloorAt(_tiles[Cell(x,y)],x%600,y%400);
    GameObject Place(object parent,Mesh mesh,Material mat)=>new();
    static BinaryReader Open(byte[] b,string tag) {
        var m=new MemoryStream();using var zip=new GZipStream(new MemoryStream(b),CompressionMode.Decompress);
        zip.CopyTo(m);m.Position=4;return new BinaryReader(m);
    }
    static readonly Dictionary<(int,int),(Vector3,Vector3,Color32)> seams=new();
    static int stones,cutStones,wet,dry,mossy,anchors;
    void CheckLand(Relief r,int id) {
        if(r.Patches.Length!=16 || r.Ground!=null) throw new Exception("ground staging");
        int relief=0;
        foreach(var patch in r.Patches) {
            if(patch.Vertices.Length>65535 || patch.Faces.Length<6*PatchX*PatchY) throw new Exception("patch size");
            foreach(int index in patch.Faces) if((uint)index>=patch.Vertices.Length) throw new Exception("terrain index");
            for(int i=0;i<PatchRow*(PatchY+1);i++) {
                var p=patch.Vertices[i];
                var n=patch.Normals[i];
                int x=(int)(p.x/LandPitch),y=(int)(-p.z/LandPitch);
                if(!float.IsFinite(p.y+n.y) || Math.Abs(n.x*n.x+n.y*n.y+n.z*n.z-1)>.0001f)
                    throw new Exception("bad terrain normal");
                float localX=p.x-id%4*600,localY=-p.z-id/4*400;
                float h=FloorAt(_tiles[id],localX,localY);
                if(Math.Abs(p.y-h)>.00001f)throw new Exception("foot height");
                float old=SampleBed(r.Bed,localX/Pitch,localY/Pitch);
                if(((x|y)&1)==0 && old!=h)throw new Exception("moved anchor");
                if((old<0)!=(h<0))throw new Exception("coast sign");
                if(Math.Abs(h-old)>.001f) relief++;
                if(x%PatchX!=0 && y%PatchY!=0)continue;
                var key=(x,y);var value=(p,n,patch.Colors[i]);
                if(seams.TryGetValue(key,out var prior) && prior!=value)
                    throw new Exception($"terrain seam {x},{y}: {prior} {value}");
                seams[key]=value;
            }
        }
        if(relief<1000)throw new Exception("no new relief");
        r.Patches=null;
    }
    void Check(int x,int y,int width,string dest) {
        _view=(x-width/2,x+width/2,y-width/3,y+width/3,width,width*.65f,new Vector2(x,y));
        _scale=1120f/width;
        PrepareGardens(null,x==2348);
        UpdateMeadow();
        var d=_garden;
        if(d.Colors.Count!=d.Points.Count || d.Points.Count>65535 || d.Faces.Count%3!=0) throw new Exception("buffer");
        foreach(int k in d.Faces) if((uint)k>=d.Points.Count) throw new Exception("index");
        foreach(var p in d.Points) if(!float.IsFinite(p.x+p.y+p.z)) throw new Exception("position");
        int count=d.Points.Count; UpdateMeadow();
        if(_permanent.Count!=2 || count!=d.Points.Count) throw new Exception("cache");
        if(dest.Length==0)return;
        using var w=new BinaryWriter(File.Create(Path.Combine(dest,$"{x}-{y}.mesh")));
        w.Write(count);w.Write(d.Faces.Count);
        foreach(var p in d.Points){w.Write(p.x);w.Write(p.z);w.Write(p.y);}
        foreach(var c in d.Colors){w.Write(c.r);w.Write(c.g);w.Write(c.b);}
        foreach(int k in d.Faces)w.Write(k);
        Console.WriteLine($"view {x},{y}: {count} vertices, {d.Faces.Count/3} faces");
    }
    // Rebuild an independent spatial index from just the rendered faces.
    // Include empty ground, cell boundaries, slash diagonals and tile corners.
    static int CompareSamples(Relief r,int tile)
    {
        float left=tile%4*600,top=tile/4*400;
        var reference=new List<RoadSurface>();
        foreach(var part in r.Parts)
        {
            if(!part.Name.StartsWith("驿道"))continue;
            var f=part.Faces;
            var bin=new RoadSurface(part.Vertices,f.Length/3,left,top,12.5f);
            for(int j=0;j<f.Length;j+=3)
                bin.Add(j/3,(ushort)f[j],(ushort)f[j+1],(ushort)f[j+2]);
            reference.Add(bin);
        }
        var random=new Random(2718+tile);
        for(int i=0;i<8192;i++)
        {
            double u=random.NextDouble(),v=random.NextDouble();
            int col=random.Next(LandX),row=random.Next(LandY);
            switch(i%8)
            {
                case 0: u=0;break;
                case 1: v=0;break;
                case 2: u=1-v;break;
                case 3: col=(i&8)==0?0:LandX;u=0;break;
                case 4: row=(i&8)==0?0:LandY;v=0;break;
                case 5: u=v=0;break;
            }
            float x=left+(float)(col+u)*LandPitch,z=-top-(float)(row+v)*LandPitch;
            float expected=-100;
            foreach(var bin in reference) expected=bin.Sample(x,z,expected);
            float actual=r.Road.Sample(x,z,-100);
            if(Math.Abs(actual-expected)>.0005f)
                throw new Exception($"indexed road sampling mismatch {tile} ({x},{z}) {actual} vs {expected}");
        }
        return 8192;
    }
    static List<(Vector3 Center,Vector3 Side)> BridgeEnds(string path)
    {
        var ends=new List<(Vector3 Center,Vector3 Side)>();
        for(int tile=0;tile<16;tile++)
        {
            using var reader=Open(File.ReadAllBytes(Path.Combine(path,$"CampaignProps4_{tile}.bytes")),"ZCP1");
            if(reader.ReadByte()!=tile)throw new Exception("wrong bridge tile");
            int groups=reader.ReadUInt16(), count=reader.ReadUInt16();
            for(int i=0;i<groups;i++)
            {
                reader.ReadString();reader.ReadString();
                reader.ReadBytes(28*reader.ReadInt32());
            }
            for(int i=0;i<count;i++)
            {
                int samples=reader.ReadUInt16();
                Vector3 previous=default;
                float radius=0;
                for(int j=0;j<samples;j++)
                {
                    float x=reader.ReadSingle(),y=reader.ReadSingle(),h=reader.ReadSingle();
                    float half=reader.ReadSingle();
                    var p=new Vector3(x,h,-y);
                    if(j==1 || j==samples-1)
                    {
                        var d=p-previous;
                        float span=(float)Math.Sqrt(d.x*d.x+d.z*d.z);
                        var side=new Vector3(d.z/span,0,-d.x/span);
                        if(j==1) ends.Add((previous,side*(.6f*radius)));
                        if(j==samples-1) ends.Add((p,side*(.6f*half)));
                    }
                    previous=p;
                    radius=half;
                }
            }
        }
        return ends;
    }
    // Project the actual three spur loops into the sculpted, graded terrain.
    // The centre alone cannot catch a downhill flank suspended over a valley.
    void CheckRidgeBases(string path,Zhulu.Simulation.Plains land)
    {
        var rings=new Dictionary<string,HashSet<Vector3>>();
        using(var file=Open(File.ReadAllBytes(Path.Combine(path,"CampaignModel_Ridges.bytes")),"ZCM1"))
        {
            int models=file.ReadUInt16();
            for(int j=0;j<models;j++)
            {
                string key=file.ReadString();
                int vertices=file.ReadInt32(),indices=file.ReadInt32();
                float low=float.MaxValue;
                var ring=new HashSet<Vector3>();
                for(int v=0;v<vertices;v++)
                {
                    var p=new Vector3(file.ReadSingle(),file.ReadSingle(),file.ReadSingle());
                    file.BaseStream.Position+=16;
                    if(p.y<low){ring.Clear();low=p.y;}
                    if(p.y==low)ring.Add(p);
                }
                file.BaseStream.Position+=4L*indices;
                if(key.StartsWith("Boulder"))continue;
                if(ring.Count<21)throw new Exception("missing spur base "+key);
                rings.Add(key,ring);
            }
        }
        int placed=0,count=0;
        float clearance=float.MaxValue;
        var levels=new[]{"","Mid","Far"};
        for(int tile=0;tile<16;tile++)
        {
            using var file=Open(File.ReadAllBytes(Path.Combine(path,$"CampaignProps4_{tile}.bytes")),"ZCP1");
            file.ReadByte();
            int groups=file.ReadUInt16();file.ReadUInt16();
            for(int i=0;i<groups;i++)
            {
                string group=file.ReadString(),key=file.ReadString();
                int n=file.ReadInt32();
                if(group!="Ridges" || key.StartsWith("Boulder")){file.BaseStream.Position+=28L*n;continue;}
                for(int p=0;p<n;p++)
                {
                    float x=file.ReadSingle(),h=file.ReadSingle(),y=-file.ReadSingle();
                    float yaw=file.ReadSingle()*(float)(Math.PI/180);
                    float sx=file.ReadSingle(),sy=file.ReadSingle(),sz=file.ReadSingle();
                    if(!land.HasCrest(x,y))continue;
                    h+=land.OffsetAt(x,y);
                    float c=(float)Math.Cos(yaw),s=(float)Math.Sin(yaw);
                    foreach(string tier in levels)
                    foreach(var v in rings[key+tier])
                    {
                        float u=x+c*sx*v.x+s*sz*v.z,w=y+s*sx*v.x-c*sz*v.z;
                        float depth=CanopyFloor(u,w)-(h+v.y*sy);
                        if(!(depth>.08f))throw new Exception($"exposed {key}{tier} at ({u},{w}) depth={depth}");
                        clearance=Math.Min(clearance,depth);
                        count++;
                    }
                    placed++;
                }
            }
        }
        if(placed<1000 || rings.Count!=21)throw new Exception("incomplete crest coverage");
        Console.WriteLine($"PASS {placed} ridges, {count} roots at three LODs, minimum burial={clearance:F3}");
    }
    static void CheckRoadNetwork(string path)
    {
        var land=new Zhulu.Simulation.Plains(File.ReadAllBytes(Path.Combine(path,"..","LivingPlains.bytes")));
        if(land.RoadCoverage==null)throw new Exception("missing road grid");
        int seen=0, triangles=0, samples=0, batches=0, parts=0;
        var ends=BridgeEnds(path);
        var terrain=new WorldArt();
        int joins=0,joinSamples=0;
        float worstJoin=0,worstEdge=0,steepest=0;
        var borders=new Dictionary<Vector3,int>();
        var rimLight=new Dictionary<Vector3,Vector3>();
        for(int tile=0;tile<16;tile++)
        {
            var art=new WorldArt();
            var r=DecodeRelief(File.ReadAllBytes(Path.Combine(path,$"Relief4_{tile}.bytes")),4,tile,2,true);
            int ox=tile%4*FineX,oy=tile/4*FineY;
            for(int y=-1;y<=FineY+1;y++)for(int x=-1;x<=FineX+1;x++)
                r.Bed[(y+1)*HaloRow+x+1]+=(short)land.Delta(ox+x,oy+y);
            r.Ground=File.ReadAllBytes(Path.Combine(path,$"CampaignGround4_{tile}.bytes"));
            SculptLand(r,tile,land.RoadCoverage);
            terrain._tiles[tile]=new Tile{Relief=new Relief{Land=r.Land}};
            art._tiles[tile]=new Tile{Relief=r};
            foreach(var (center,side) in ends)
            for(int lane=-2;lane<=2;lane++)
            {
                var end=center+side*(lane*.5f);
                if((int)(end.x/600)+4*(int)(-end.z/400)!=tile) continue;
                joinSamples++;
                var roadAtEnd=r.Road.Sample(end.x,end.z,-100);
                float gap=Math.Abs(roadAtEnd-end.y);
                if(lane==0)
                {
                    joins++;
                    worstJoin=Math.Max(worstJoin,gap);
                }
                else worstEdge=Math.Max(worstEdge,gap);
                if(gap>(lane==0 ? .002f : .045f)) throw new Exception($"join {tile} x={end.x} y={-end.z} deck={end.y} road={roadAtEnd} error={gap}");
            }
            samples+=CompareSamples(r,tile);
            art.CheckLand(r,tile);
            int expected=0;
            const int w=LandX*4+1;
            for(int y=0;y<LandY;y++)for(int x=0;x<LandX;x++)
            {
                int j=(oy*2+y)*w+ox*2+x;
                int Bit(int at)=>land.RoadCoverage[at]>>7;
                int count=Bit(j+1)+Bit(j+w);
                int Faces(int n)=>n==2?2:n==0?0:1;
                expected+=Faces(count+Bit(j))+Faces(count+Bit(j+w+1));
            }
            var edge=new HashSet<Vector3>();
            int actual=0;
            foreach(var part in r.Parts)
            {
                if(!part.Name.StartsWith("驿道")) continue;
                if(part.Vertices.Length>65535)throw new Exception("road index budget");
                for(int vi=0;vi<part.Vertices.Length;vi++)
                {
                    var v=part.Vertices[vi];
                    if((v.x>0 && v.x<2400 && v.x%600==0)||(v.z<0 && v.z>-1600 && v.z%400==0)) {
                        edge.Add(v);
                        if(rimLight.TryGetValue(v,out var n) && n!=part.Normals[vi])
                            throw new Exception($"road lighting seam {v} {n} {part.Normals[vi]}");
                        rimLight[v]=part.Normals[vi];
                    }
                    float h=art.FloorAt(art._tiles[tile],v.x-ox*2.5f,-v.z-oy*2.5f);
                    if(Math.Abs(h+.052f-v.y)>.0005f)throw new Exception($"detached road {v} / {h}");
                }
                for(int j=0;j<part.Faces.Length;j+=3)
                {
                    Vector3 a=part.Vertices[part.Faces[j]],b=part.Vertices[part.Faces[j+1]],c=part.Vertices[part.Faces[j+2]];
                    var u=b-a;var v=c-a;
                    float nx=u.y*v.z-u.z*v.y,ny=u.z*v.x-u.x*v.z,nz=u.x*v.y-u.y*v.x;
                    float grade=(float)Math.Sqrt(nx*nx+nz*nz)/ny;
                    if(ny<=0||grade>MaxRoadSlope)throw new Exception($"steep or inverted road {a} {grade}");
                    steepest=Math.Max(steepest,grade);
                    var mid=(a+b+c)*(1f/3);
                    if(Math.Abs(r.Road.Sample(mid.x,mid.z,-100)-mid.y)>.001f)
                        throw new Exception($"missing walking triangle {mid}");
                    actual++;
                }
            }
            if(expected!=actual || actual==0)throw new Exception($"lost road faces on {tile}: {expected} / {actual}");
            foreach(var v in edge)borders[v]=borders.GetValueOrDefault(v)+1;
            // Stage the actual tile in the same order as ReadCampaignTile and
            // Pump. A road can cross the camera frame before the last upload.
            var staged=art._tiles[tile];
            staged.Root.activeSelf=false;
            art.UploadPart(staged,null);
            int left=r.PendingRoads;
            if(left<=0 || !r.WaitingForRoads)throw new Exception("surface revealed early");
            while(r.Parts.Count>0)
            {
                var queue=r.Parts.ToArray();
                art.UploadSurfaceBatch(staged);
                int sent=queue.Length-r.Parts.Count;
                if(sent<1 || sent>6)throw new Exception("upload batch size");
                int vertices=0;
                for(int i=0;i<sent;i++)
                {
                    vertices+=queue[i].Vertices.Length;
                    if(queue[i].Name.StartsWith("驿道",StringComparison.Ordinal))left--;
                }
                if(sent>1 && vertices>16384)throw new Exception("surface upload budget");
                if(left!=r.PendingRoads || r.WaitingForRoads!=(left!=0))
                    throw new Exception("displayed incomplete road");
                parts+=sent;batches++;
            }
            if(left!=0 || r.WaitingForRoads)throw new Exception("incomplete staged tile");
            triangles+=actual;seen++;
        }
        terrain.CheckRidgeBases(path,land);
        foreach(var pair in borders)
            if(pair.Value<2) throw new Exception($"one-sided road seam {pair.Key}");
        if(joins!=408 || joinSamples!=joins*5)throw new Exception("missing abutment");
        if(batches>=parts)throw new Exception("no surface batching");
        Console.WriteLine($"PASS {parts} staged mesh parts in {batches} bounded uploads, complete roads on reveal");
        Console.WriteLine($"PASS {joins} bridge approaches, five samples each, max gap {worstJoin:F5} centre and {worstEdge:F5} shoulders");
        Console.WriteLine($"PASS {seen} graded tiles, {triangles} connected road faces, {samples} matched walking samples, {borders.Count} matching edge positions and normals, max pitch {Math.Atan(steepest)*180/Math.PI:F2} degrees");
        seams.Clear();
    }
    static void CheckWindowBands()
    {
        int tested=0;
        void Check(float x,float y,float dx,float dy)
        {
            var bands=new (float X,float Y,float Width,float Depth)[4];
            float l=x-dx-2,t=y-dy-2,r=x+dx+2,b=y+dy+2;
            double area=0;
            for(int i=0;i<4;i++)
            {
                var a=bands[i]=WindowBand(i,x-dx,y-dy,x+dx,y+dy,2400,1600);
                if(a.Width==0 && a.Depth==0)continue;
                if(!(a.Width>0 && a.Depth>0) || a.X<l-.005f || a.Y<t-.005f ||
                    a.X+a.Width>r+.005f || a.Y+a.Depth>b+.005f)
                    throw new Exception("window band out of bounds");
                if(a.X<2400 && a.Y<1600 && a.X+a.Width>.005f && a.Y+a.Depth>.005f)
                    throw new Exception("covered playable map");
                for(int j=0;j<i;j++)
                {
                    var p=bands[j];
                    if(p.Width>0 && Math.Min(a.X+a.Width,p.X+p.Width)-Math.Max(a.X,p.X)>.005f &&
                        Math.Min(a.Y+a.Depth,p.Y+p.Depth)-Math.Max(a.Y,p.Y)>.005f)
                        throw new Exception("overlapping window bands");
                }
                area+=(double)a.Width*a.Depth;
            }
            double expected=(double)(r-l)*(b-t)-
                (double)Math.Max(0,Math.Min(2400,r)-Math.Max(l,0))*Math.Max(0,Math.Min(1600,b)-Math.Max(t,0));
            if(Math.Abs(area-expected)>Math.Max(.05,Math.Abs(expected)*1e-5))
                throw new Exception($"gap in window bands {area} / {expected}");
            tested++;
        }
        Check(1200,800,10,10);
        Check(-100,-100,10,10);
        Check(2500,1700,10,10);
        foreach(double aspect in new[]{1280d/646,1280d/720,1024d/640,21d/9,32d/9,1d})
        for(int degrees=0;degrees<360;degrees+=5)
        {
            double angle=degrees*Math.PI/180,c=Math.Abs(Math.Cos(angle)),s=Math.Abs(Math.Sin(angle));
            double scale=Math.Max((2400*c+1600*s+24)/aspect,1600*c+2400*s+112);
            foreach(double h in new[]{scale,160d,20d})
            {
                float dx=(float)(.5*h*(aspect*c+s)),dy=(float)(.5*h*(aspect*s+c));
                Check(1200,800,dx,dy);
                Check(0,0,dx,dy);Check(2400,0,dx,dy);
                Check(0,1600,dx,dy);Check(2400,1600,dx,dy);
            }
        }
        Console.WriteLine($"PASS {tested} Mac window bands across rotations, corners and sizes");
    }
    static void CheckHorizon()
    {
        var (points,faces)=Horizon(2400,1600);
        if(points.Length!=8 || faces.Length!=24)throw new Exception("horizon budget");
        double area=0;
        for(int i=0;i<faces.Length;i+=3)
        {
            var p=points[faces[i]];var a=points[faces[i+1]]-p;var b=points[faces[i+2]]-p;
            double cross=(double)a.z*b.x-(double)a.x*b.z;
            if(cross<=0 || p.y>=0)throw new Exception("inverted horizon");
            area+=cross*.5;
        }
        if(area!=(double)(points[5].x-points[4].x)*(points[4].z-points[7].z)-2400*1600)
            throw new Exception("horizon overlaps playable ground or leaves a gap");
        int views=0;
        foreach(double aspect in new[]{4d/3,16d/9,21d/9,32d/9,1d})
        for(int deg=0;deg<360;deg+=5)
        {
            double a=deg*Math.PI/180,s=Math.Abs(Math.Sin(a)),c=Math.Abs(Math.Cos(a));
            double width=2400*c+1600*s+24,height=1600*c+2400*s+112;
            double viewport=Math.Max(width/aspect,height)*1.25;
            double dx=(aspect*c+s)*viewport*.5,dy=(aspect*s+c)*viewport*.5;
            if(dx>-points[4].x || dy>points[4].z)throw new Exception("unpainted rotated margin");
            views++;
        }
        Console.WriteLine($"PASS {views} horizon views, four open edges, eight triangles");
    }
    public static void Run(string path,string dest) {
        CheckHorizon();
        CheckWindowBands();
        CheckRoadNetwork(path);
        var slab=new LandscapeDetail();
        for(uint seed=0;seed<96;seed++){
            slab.Clear();
            slab.Paver(new Vector3(48,1,-92),.47f,seed,.08f,-.03f,(seed%8)*(float)Math.PI/4);
            if(slab.Points.Count!=33 || slab.Faces.Count!=168 ||
               Math.Abs(slab.PavingHeight(48,-92,1)-1.027f)>.0001f ||
               slab.PavingHeight(48.34f,-92,1)!=1)throw new Exception("slab crown or gap");
            for(int f=0;f<slab.Faces.Count;f+=3){
                var a=slab.Points[slab.Faces[f]];
                var b=slab.Points[slab.Faces[f+1]]-a;
                var c=slab.Points[slab.Faces[f+2]]-a;
                if(b.z*c.x-b.x*c.z<=0)throw new Exception("slab winding");
            }
        }
        slab.Clear();
        if(slab.PavingHeight(48,-92,1)!=1)throw new Exception("stale floor");
        Console.WriteLine("PASS 96 courtyard slabs, slope, joints and cache reset");
        if(dest.Length>0){
            // Reproducible geometry sample for Blender from the actual terrain generator.
            for(int row=-4;row<=4;row++)
            for(int col=-6;col<=6;col++){
                uint seed=LandscapeDetail.Hash(col,row);
                if(row<=0)slab.Paver(new Vector3(col*.47f,0,row*.47f),.47f,seed,0,0);
                else slab.RoadStone((col+.5f*(row&1))*.8f,-(.49f+(row-1)*.5f),0,0,0,0,0,seed,.39f,.24f);
            }
            using var file=new BinaryWriter(File.Create(Path.Combine(dest,"paving.mesh")));
            file.Write(slab.Points.Count);file.Write(slab.Faces.Count);
            foreach(var p in slab.Points){file.Write(p.x);file.Write(p.z);file.Write(p.y);}
            foreach(var c in slab.Colors){file.Write(c.r);file.Write(c.g);file.Write(c.b);}
            foreach(int t in slab.Faces)file.Write(t);
        }
        var cover=MeadowPixels(512);
        int bright=0,dark=0,stone=0;
        foreach(var c in cover) {
            if(c.r>170)bright++;
            if(c.r<100)dark++;
            if(c.b>0)stone++;
        }
        if(cover.Length!=262144 || bright<5000 || dark<5000 || stone<7000 || stone>30000)
            throw new Exception("meadow coverage");
        Console.WriteLine($"PASS meadow highlights={bright} shade={dark} gravel={stone}");
        for(int i=0;i<16;i++) {
            var art=new WorldArt();
            var r=DecodeRelief(File.ReadAllBytes(Path.Combine(path,$"Relief4_{i}.bytes")),4,i,2);
            art._tiles[i]=new Tile{Relief=r};art._desired=1<<i;
            r.Ground=File.ReadAllBytes(Path.Combine(path,$"CampaignGround4_{i}.bytes"));
            SculptLand(r,i);
            art.CheckLand(r,i);
            ShadeProbe.Check(art,i%4*600+300,i/4*400+200);
            art._garden.Clear();
            int before=wet+dry;
            for(int row=0;row<400;row+=80)
            for(int col=0;col<600;col+=100)
            {
                var d=art._garden;
                d.Clear();
                art.Contours(new RectInt(i%4*600+col,i/4*400+row,100,80),1<<i);
                if(d.Points.Count%41!=0 || d.Faces.Count!=d.Points.Count/41*210 ||
                    d.Points.Count>14000 || d.Colors.Count!=d.Points.Count) throw new Exception("shelf buffer");
                foreach(int v in d.Faces) if((uint)v>=d.Points.Count) throw new Exception("shelf index");
                for(int v=40;v<d.Points.Count;v+=41)
                {
                    var p=d.Points[v];
                    float h=art.FloorAt(art._tiles[i],p.x-i%4*600,-p.z-i/4*400);
                    if(!float.IsFinite(p.y) || p.y<=h || d.Points[v-40].y>=h) throw new Exception("floating ledge");
                    if(h<1) {
                        if(Math.Abs(h-.055f)>.002f) throw new Exception("shore drift");
                        wet++;
                    } else {
                        dry++;
                        var color=d.Colors[v];
                        if(color.g>color.b+30)mossy++;
                        for(int j=v-40;j<v;j+=4)
                        {
                            var rim=d.Points[j];
                            float floor=art.CanopyFloor(rim.x,-rim.z);
                            if(floor<=-99)continue;
                            if(rim.y>floor-.119f)throw new Exception("exposed shelf rim");
                            anchors++;
                        }
                    }
                }
            }
            if(wet+dry==before)throw new Exception("missing landscape "+i);
            art._garden.Clear();
            art.PaveRoads(i%4*600+300,i/4*400+200,44,32);
            if(art._garden.Points.Count!=0 || r.PendingRoads<1)
                throw new Exception("paving before road surface");
            var layers=r.Parts.ToArray();
            int pending=r.PendingRoads;
            while(r.PendingRoads>0) art.UploadPart(art._tiles[i],null);
            art.PaveRoads(i%4*600+300,i/4*400+200,44,32);
            var detail=art._garden;
            if(detail.Points.Count%LandscapeDetail.RoadVertices!=0 || detail.Points.Count>35500+LandscapeDetail.RoadVertices)
                throw new Exception("paving budget");
            stones+=detail.Points.Count/LandscapeDetail.RoadVertices;
            for(int t=0;t<detail.Points.Count;t+=LandscapeDetail.RoadVertices) {
                // Opposite long edges give the complete footprint even with bevels.
                var a=detail.Points[t+2];var b=detail.Points[t+10];
                var c=detail.Points[t];var d=detail.Points[t+8];
                var center=detail.Points[t+LandscapeDetail.RoadVertices-1];
                float height=art.StoneHeight(center.x,-center.z);
                if(height<0 || Math.Abs(center.y-height-.018f)>.0001f)
                    throw new Exception("paver outside route or lifted above ramp");
                if(Math.Abs(a.x-b.x)<.6f || Math.Abs(c.z-d.z)<.36f) cutStones++;
            }
            for(int t=0;t<detail.Faces.Count;t+=3) {
                var a=detail.Points[detail.Faces[t]];
                var b=detail.Points[detail.Faces[t+1]]-a;
                var c=detail.Points[detail.Faces[t+2]]-a;
                if(b.z*c.x-b.x*c.z<=0) throw new Exception("inverted stone face");
            }
            int roadParts=0,roadFaces=0;
            foreach(var part in layers) {
                if(part.Normals!=null) {
                    roadParts++;roadFaces+=part.Faces.Length/3;
                    foreach(var v in part.Normals)
                        if(Math.Abs(v.x*v.x+v.y*v.y+v.z*v.z-1)>.001f)throw new Exception("normal");
                }
                if(part.Vertices.Length>65535)throw new Exception("16 bit mesh overflow");
                foreach(int j in part.Faces)if((uint)j>=part.Vertices.Length)throw new Exception("terrain index");
            }
            if(pending!=roadParts || roadParts<1 || roadParts>12 || roadFaces<=0) throw new Exception("road bounds");
            foreach(int width in new[]{16,32,50,51,66,70,80,150})art.Check(i%4*600+300,i/4*400+200,width,"");
            if(i==3) { art.Check(2348,116,46,dest);art.Check(2259,192,54,dest); }
            if(i==5)art.Check(833,491,78,dest);
            if(i==6) { art.Check(1498,529,30,dest);art.Check(1341,601,40,dest); }
            if(i==8)art.Check(135,850,76,dest);
            art._scale=1;art.UpdateMeadow();
            if(art._grassObject.activeSelf)throw new Exception("visible in overview");
        }
        Console.WriteLine($"PASS {wet} shoreline rocks, {dry} hillside ledges"); if(wet==0||dry==0) throw new Exception("empty relief");
        if(mossy<dry/10 || mossy>dry/2 || anchors<dry*9)throw new Exception("dry shelf coverage");
        Console.WriteLine($"PASS {anchors} hillside rim samples, {mossy} moss-covered ledges");
        if(stones==0 || cutStones==0 || cutStones>=stones || seams.Count<40000) throw new Exception("empty ground details");
        Console.WriteLine($"PASS 256 patches, {seams.Count} edge samples, {stones} bevelled pavers including {cutStones} edge blocks");
    }
 }
 internal class ShadeProbe {
    WorldArt _art;
    readonly List<Vector3> _shadePoints=new();
    readonly List<Vector2> _shadeUV=new();
    readonly List<int> _shadeFaces=new();
    /* canopy */
    public static void Check(WorldArt art,float x,float y) {
        var batch=new ShadeProbe{_art=art};
        for(int j=0;j<48;j++) {
            batch.AddShade(x+j,y,2,1.74f,4);
            batch.AddShade(x+j,y,.8f,.8f,2);
        }
        if(batch._shadePoints.Count!=1632 || batch._shadeUV.Count!=1632 || batch._shadeFaces.Count>5760)
            throw new Exception("canopy batch");
        foreach(int index in batch._shadeFaces) {
            var p=batch._shadePoints[index];
            if(p.y<.087f || Math.Abs(art.CanopyFloor(p.x,-p.z)+.027f-p.y)>.0001f)
                throw new Exception("canopy height");
        }
        if(art.CanopyFloor(-1,y)>0 || art.CanopyFloor(x,1600)>0)
            throw new Exception("canopy beyond map");
        if(art.CanopyFloor(x,y)>.1f && batch._shadeFaces.Count==0)
            throw new Exception("missing canopy");
        batch._shadePoints.Clear();batch._shadeUV.Clear();batch._shadeFaces.Clear();
        for(int degrees=0;degrees<360;degrees+=15)
        {
            float c=(float)Math.Cos(degrees*Math.PI/180),s=(float)Math.Sin(degrees*Math.PI/180);
            int first=batch._shadePoints.Count;
            batch.AddRockShade(x,y,8,3,c,s);
            if(first==batch._shadePoints.Count)throw new Exception("rock shading budget");
            for(int k=first;k<batch._shadePoints.Count;k++)
            {
                var p=batch._shadePoints[k];
                var uv=batch._shadeUV[k];
                float u=(2*uv.x-1)*8,v=(2*uv.y-1)*3;
                if(p.x%WorldArt.LandPitch!=0 || p.z%WorldArt.LandPitch!=0 ||
                   Math.Abs(p.x-x-u*c+v*s)>.0005f || Math.Abs(-p.z-y-u*s-v*c)>.0005f ||
                   Math.Abs(p.y-art.CanopyFloor(p.x,-p.z)-.027f)>.0001f)
                    throw new Exception("detached or rotated rock shading");
            }
        }
        for(int i=0;i<60;i++)batch.AddRockShade(x,y,14,10,1,0);
        if(batch._shadePoints.Count>RockShadeVertices || batch._shadePoints.Count<9000)
            throw new Exception("unbounded rock shading");
        foreach(int index in batch._shadeFaces)
            if(batch._shadePoints[index].y<.087f)throw new Exception("shade under water");
    }
 }
 public static class TerrainProbe { public static void Run(string path,string dest)=>WorldArt.Run(path,dest); }
}
'@
$atlas=[IO.File]::ReadAllText("$source/WorldAtlasView.cs")
$start=$atlas.IndexOf('void AddShade(')
$probe=$probe.Replace('/* canopy */',$atlas.Substring($start,$atlas.IndexOf('void UpdateCanopyShade(')-$start))
$campaign=[IO.File]::ReadAllText("$source/CampaignArt.cs")
$start=$campaign.IndexOf('static Color32[] MeadowPixels')
$end=$campaign.IndexOf('void PrepareCampaign()', $start)
$probe+="`nnamespace Zhulu.Presentation { internal sealed partial class WorldArt { " + $campaign.Substring($start,$end-$start) + " } }"
$plains=[IO.File]::ReadAllText("$root/Scripts/Simulation/Realm/Plains.cs")
$begin=$plains.IndexOf('namespace Zhulu.Simulation')
$probe+="`n"+$plains.Substring($begin,$plains.IndexOf('public sealed partial class RealmState')-$begin)+"}"
foreach($n in 'WorldSurface','LandscapeDetail'){
    $s=[IO.File]::ReadAllText("$source/$n.cs")
    $probe+="`n"+$s.Substring($s.IndexOf('namespace Zhulu.Presentation'))
}
Add-Type -TypeDefinition $probe -CompilerOptions '/nowarn:0649'
[Zhulu.Presentation.TerrainProbe]::Run("$root/Resources/ZhuluWorld/Stream",$ExportDir)
Write-Host 'PASS 16 terrain packets, 128 detail views plus farm and arch, 16-bit indices, cache reuse and overview culling'
