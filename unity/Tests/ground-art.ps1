# Run the real terrain builder, tile placement and bridge placement without a GPU.
# Capture submitted transforms and compare them with the source GLB triangles.
$ErrorActionPreference='Stop'
$assets=(Resolve-Path "$PSScriptRoot/../Assets").Path
$visuals="$assets/Scripts/Presentation/Visuals"
$setup=Get-Content "$assets/Scripts/Editor/ZhuluArtSetupMenu.cs" -Raw
$paths=[string[]]@([regex]::Matches($setup,'"Assets/(Art/HanGround/[^"]+\.glb)"') | ForEach-Object {
    Join-Path $assets $_.Groups[1].Value
})
if($paths.Length -ne 7 -or $setup -notmatch 'StoneArchBridge\s*=\s*LoadModel\("Assets/([^"]+\.glb)"'){
    throw "Missing terrain or bridge references"
}
$bridge=Join-Path $assets $Matches[1]
$probe=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityEngine;
using Zhulu.Simulation;
using Zhulu.Presentation;
using static Zhulu.Presentation.TerrainMeshBuilder;

namespace UnityEngine.Rendering {
    public enum ShadowCastingMode { Off }
    public enum LightProbeUsage { Off }
}
namespace UnityEngine {
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 up => new(0,1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float n)=>new(a.x*n,a.y*n,a.z*n);
    }
    public record struct Ray(Vector3 origin,Vector3 direction) {
        public Vector3 GetPoint(float t)=>origin+direction*t;
    }
    public static class Mathf {
        public static float Min(float x,float y)=>Math.Min(x,y);
        public static float Max(float x,float y)=>Math.Max(x,y);
        public static int Clamp(int v,int lo,int hi)=>Math.Clamp(v,lo,hi);
    }
    public record struct Color(float r,float g,float b);
    public record struct Vector4(float x,float y,float z,float w);
    public struct Quaternion {
        public static Quaternion identity=>default;
        public static Quaternion Euler(float x,float y,float z)=>default;
    }
    public record struct Matrix4x4(Vector3 centre,Vector3 size) {
        public static Matrix4x4 TRS(Vector3 c,Quaternion q,Vector3 s)=>new(c,s);
    }
    public class Material {
        public bool enableInstancing;
        public Material(Material source=null){}
        public void SetColor(string key,Color colour){}
        public void SetVector(string key,Vector4 v){}
    }
    public class RenderParams {
        public Rendering.ShadowCastingMode shadowCastingMode;
        public Rendering.LightProbeUsage lightProbeUsage;
        public bool receiveShadows;
        public RenderParams(Material mat){}
    }
    public class Mesh { public int index,subMeshCount; }
    public class MeshFilter { public Mesh sharedMesh; }
    public class MonoBehaviour { protected static void Destroy(Material m){} }
    public class Bounds { public Vector3 size,min; public void Encapsulate(Bounds other){} }
    public class Renderer { public Bounds bounds; }
    public class Transform { public Vector3 position,localScale; }
    public class GameObject {
        public string name;
        public Transform transform=new();
        public object component;
        public GameObject(string n=""){name=n;}
        public T AddComponent<T>() where T:new(){component=new T();return (T)component;}
        public T GetComponentInChildren<T>(bool hidden)=>(T)component;
        public T[] GetComponentsInChildren<T>()=>Array.Empty<T>();
    }
    public static class Object {
        public static readonly List<Transform> Bridges=new();
        public static GameObject Instantiate(GameObject item,Vector3 pos,Quaternion angle,Transform parent){
            var clone=new GameObject(); clone.transform.position=pos;
            Bridges.Add(clone.transform);
            return clone;
        }
    }
    public static class SystemInfo { public static bool supportsInstancing; }
    public static class Graphics {
        public static void RenderMeshInstanced(RenderParams r,Mesh m,int sub,List<Matrix4x4> poses){
            if(poses.Count==0 || poses.Count>256)throw new Exception("Bad instance batch");
            foreach(var pose in poses) RenderMesh(r,m,sub,pose);
        }
        public static void RenderMesh(RenderParams r,Mesh m,int sub,Matrix4x4 pose){
            if(sub==0) GroundProbe.Draw(m.index,pose);
        }
    }
}
namespace Zhulu.Presentation {
    public class ArtCatalog {
        public GameObject[] LandTiles=new GameObject[7],Trees,Cliffs,Boulders;
        public GameObject StoneArchBridge=new(),MountainPeak;
        public Material TerrainMaterial=new(),WaterMaterial=new();
    }
    public class HanScenery {
        public void Place(MapKind region,FordMapSim map,ArtCatalog art,long tick){}
        public bool Occupied(int x,int y)=>false;
    }
}

// Read indexed POSITION streams. HanGround draws sharedMesh without node transforms.
public sealed class SourceSurface {
    readonly List<(Vector3 a, Vector3 b, Vector3 c)> faces=new();
    public int Parts;
    public float Bottom=float.PositiveInfinity,Top=float.NegativeInfinity;
    public SourceSurface(string path){
        byte[] bytes=File.ReadAllBytes(path);
        int length=BitConverter.ToInt32(bytes,12), start=28+length;
        using var json=JsonDocument.Parse(bytes.AsMemory(20,length));
        var root=json.RootElement;
        int Field(JsonElement e,string name,int fallback=0)=>e.TryGetProperty(name,out var v)?v.GetInt32():fallback;
        int Offset(JsonElement a,int index,int step){
            var v=root.GetProperty("bufferViews")[Field(a,"bufferView")];
            return start+Field(v,"byteOffset")+Field(a,"byteOffset")+Field(v,"byteStride",step)*index;
        }
        foreach(var prim in root.GetProperty("meshes")[0].GetProperty("primitives").EnumerateArray()){
            Parts++;
            var attributes=prim.GetProperty("attributes");
            var pos=root.GetProperty("accessors")[Field(attributes,"POSITION")];
            var ids=root.GetProperty("accessors")[Field(prim,"indices")];
            if(Field(pos,"componentType")!=5126) throw new Exception("Expected float positions");
            var verts=new Vector3[Field(pos,"count")];
            for(int i=0;i<verts.Length;i++){
                int b=Offset(pos,i,12);
                verts[i]=new(BitConverter.ToSingle(bytes,b),BitConverter.ToSingle(bytes,b+4),BitConverter.ToSingle(bytes,b+8));
            }
            Vector3 Point(int n){
                int i=Field(ids,"componentType") switch {
                    5121=>bytes[Offset(ids,n,1)],5123=>BitConverter.ToUInt16(bytes,Offset(ids,n,2)),
                    5125=>BitConverter.ToInt32(bytes,Offset(ids,n,4)),_=>throw new Exception("Unknown index type")};
                var v=verts[i]; Bottom=Math.Min(Bottom,v.y); Top=Math.Max(Top,v.y); return v;
            }
            for(int i=0;i<Field(ids,"count");i+=3) faces.Add((Point(i),Point(i+1),Point(i+2)));
        }
    }
    public float Height(float x,float z){
        float y=float.NegativeInfinity;
        foreach(var (a,b,c) in faces){
            float det=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
            if(Math.Abs(det)<1e-10f)continue;
            float s=((b.z-c.z)*(x-c.x)+(c.x-b.x)*(z-c.z))/det;
            float t=((c.z-a.z)*(x-c.x)+(a.x-c.x)*(z-c.z))/det;
            if(Math.Min(s,Math.Min(t,1-s-t))>=-.00001f) y=Math.Max(y,s*a.y+t*b.y+(1-s-t)*c.y);
        }
        return y;
    }
}
public static class GroundProbe {
    static FordMapSim map=new();
    static long tick;
    static string scenario;
    static int[] tiles=new int[FordMapSim.CellCount];
    static int[] coverage=new int[7];
    static SourceSurface[] surfaces=new SourceSurface[7];
    static float maxBridgeError;
    static int rays,scenarios,fordChanges;
    static void Require(bool ok,string label){
        if(!ok)throw new Exception(scenario+" "+label);
    }
    static void Close(double a,double b,string what,double eps=.00005){
        if(!(Math.Abs(a-b)<eps)) throw new Exception($"{scenario} {what}: {a} expected {b}");
    }
    static void PickAbove(Vec2 p,double height){
        Vector3 world=SimToWorld(map,p,tick);
        Close(world.x,p.X*CellScale,"x"); Close(world.z,p.Y*CellScale,"z");
        Close(world.y,height,"rendered height");
        var ray=new Ray(new(world.x,25,world.z),new(0,-1,0));
        if(!Pick(map,tick,ray,30,out var hit) || Vec2.Distance(hit,p)>.00002)
            throw new Exception($"{scenario} failed pick at {p.X},{p.Y}");
        Close(Surface(map,hit,tick),height,"picked height");
        rays++;
    }
    public static void Draw(int piece,Matrix4x4 pose){
        coverage[piece]++;
        var p=WorldToSim(pose.centre);
        if(!FordMapSim.IsValid(p)) return; // decorative continuation beyond the board
        var src=surfaces[piece];
        double top=pose.centre.y+src.Top*pose.size.y;
        int cell=FordMapSim.Index(p),x=cell%FordMapSim.Width,y=cell/FordMapSim.Width;
        var type=map.TerrainAt(x,y,tick);
        if(piece>=2){
            // The road stones and grass tufts are decoration, not walkable steps.
            double baseY=Surface(map,p,tick);
            Require(Math.Abs(pose.centre.y+src.Bottom*pose.size.y-baseY)<.01 && top-baseY<.09,
                "Floating or elevated detail");
            return;
        }
        bool water=piece==1;
        int scale=type==TerrainType.Slope ? 3 : 1;
        int dx=(int)Math.Round((p.X-x)*scale),dy=(int)Math.Round((p.Y-y)*scale);
        Close(p.X,x+(double)dx/scale,"column centre"); Close(p.Y,y+(double)dy/scale,"row centre");
        Close(pose.size.x,CellScale/(float)scale,"tile width"); Close(pose.size.z,pose.size.x,"tile depth");
        int bit=water ? 512 : 1<<((dy+1)*3+dx+1);
        Require((tiles[cell]&bit)==0,"Duplicate terrain instance");
        tiles[cell]|=bit;
        if(water){
            Require(type==TerrainType.Water || type==TerrainType.Bridge && map.HasWater,"Water on dry land");
            Close(top,WaterY,"mean water level");
            return;
        }
        Require(type!=TerrainType.Water,"River covered with land");
        if(type==TerrainType.Bridge) return; // tested against the arch below
        // Use exact centres for height samples, independently of float TRS rounding.
        double expected=map.SampleHeight(x+(double)dx/scale,y+(double)dy/scale,tick)*HeightScale;
        Close(top,expected,"tile surface");
        if(scale==3){
            var near=new Vec2(p.X+.11,p.Y+.11);
            if(FordMapSim.IsValid(near)) PickAbove(near,expected);
        }
    }
    static void CheckBoard(Era era){
        for(int i=0;i<tiles.Length;i++){
            int x=i%FordMapSim.Width,y=i/FordMapSim.Width;
            var type=map.TerrainAt(x,y,tick);
            var at=new Vec2(x,y);
            var prior=map.TerrainAt(x,y,0);
            if(type!=prior){
                Require(era==Era.Kingdom && tick>=FordMapSim.LowTideTick && prior==TerrainType.Water &&
                    type==TerrainType.Ford && map.CanSail(at,tick),"Bad tide transition");
                fordChanges++;
            }
            if(type==TerrainType.Water) Require(map.CanSail(at,tick),"Unnavigable water");
            if(type==TerrainType.Bridge) {
                Require(((tiles[i]&512)!=0)==map.HasWater,"Incorrect river under bridge");
            } else {
                int expected=type==TerrainType.Water ? 512 : type==TerrainType.Slope ? 511 : 16;
                // At a map edge the outer third of the slope is decorative.
                if(type==TerrainType.Slope){
                    if(x==0) expected&=~0b001_001_001;
                    if(x==FordMapSim.Width-1) expected&=~0b100_100_100;
                    if(y==0) expected&=~0b000_000_111;
                    if(y==FordMapSim.Height-1) expected&=~0b111_000_000;
                }
                if(tiles[i]!=expected) throw new Exception($"{scenario} missing tiles at {x},{y} ({type})");
            }
            double height=type==TerrainType.Water ? WaterY : map.SampleHeight(x,y,tick)*HeightScale;
            PickAbove(at,height);
        }
        foreach(var p in new Vec2[]{new(-.01,0),new(10,-.01),new(FordMapSim.Width-.99,1),new(40,FordMapSim.Height-.99)}){
            var ray=new Ray(new((float)p.X*CellScale,25,(float)p.Y*CellScale),new(0,-1,0));
            Require(!Pick(map,tick,ray,40,out _),"Selected border decoration");
        }
        var start=new Vector3(6,25,8);
        Require(!Pick(map,tick,new(start,Vector3.up),40,out _) &&
                !Pick(map,tick,new(start,new(0,0,1)),40,out _) &&
                !Pick(map,tick,new(start,new(0,-1,0)),24.9f,out _),"Invalid ray accepted");
    }
    // Re-use the source profile while still checking every instance and each outer lane.
    static Dictionary<(float,float),float> profile=new();
    static void CheckBridges(SourceSurface arch){
        var centres=new HashSet<(int,int)>();
        foreach(int row in map.BridgeRows)foreach(int col in new[]{27,57}) centres.Add((col,row));
        foreach(var bridge in UnityEngine.Object.Bridges){
            var p=WorldToSim(bridge.position);
            Require(centres.Remove(((int)p.X,(int)p.Y)),"Unexpected bridge location");
            Close(p.X,Math.Round(p.X),"arch centre x"); Close(p.Y,Math.Round(p.Y),"arch centre z");
            var size=bridge.localScale;
            // Include points near both outside lanes and both ends of the span.
            foreach(float dz in new[]{-2.5f,-2f,0f,2f,2.5f})
            for(float dx=-8.875f;dx<9;dx+=.25f){
                var sample=new Vec2(p.X+dx/CellScale,p.Y+dz/CellScale);
                var local=(dx/size.x,dz/size.z);
                if(!profile.TryGetValue(local,out float deck)) profile.Add(local,deck=arch.Height(local.Item1,local.Item2));
                float surface=Surface(map,sample,tick);
                float error=Math.Abs(bridge.position.y+deck*size.y-surface);
                if(!(error<.075f)) throw new Exception($"{scenario} deck deviation {error} at {dx}/{dz}");
                maxBridgeError=Math.Max(maxBridgeError,error);
                Close(surface,Surface(map,new Vec2(sample.X,p.Y),tick),"bridge lane height");
            }
        }
        Require(centres.Count==0,"Missing bridge");
    }
    public static string Run(string[] paths,string bridge){
        var art=new ArtCatalog();
        var arch=new SourceSurface(bridge);
        for(int i=0;i<paths.Length;i++){
            var src=surfaces[i]=new SourceSurface(paths[i]);
            var tile=art.LandTiles[i]=new GameObject();
            tile.AddComponent<MeshFilter>().sharedMesh=new Mesh{index=i,subMeshCount=src.Parts};
            if(i>1) continue;
            foreach(float x in new[]{-.5f,0,.5f})foreach(float z in new[]{-.5f,0,.5f}){
                Close(src.Height(x,z),i==0?1:-.05,"imported tile footprint");
            }
        }
        var draw=typeof(HanGround).GetMethod("LateUpdate",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        var maps=Enum.GetValues<MapKind>();
        Require(maps.Length==12,"Unexpected map count");
        foreach(var region in maps)
        foreach(uint seed in new uint[]{1,2718,0xDEADBEEF})
        foreach(var era in Enum.GetValues<Era>()){
            map.Configure(region,seed,era);
            foreach(long when in new[]{FordMapSim.LowTideTick-1,FordMapSim.LowTideTick}){
                tick=when; scenario=$"{region}/{seed}/{era}/{tick}"; scenarios++;
                Array.Clear(tiles);
                UnityEngine.Object.Bridges.Clear();
                SystemInfo.supportsInstancing=seed!=1;
                var terrain=CreateTerrainObject(map,tick,art,region);
                draw.Invoke(terrain.component,null);
                EnvironmentPropPlacer.Populate(map,art,seed,tick,region);
                CheckBoard(era);
                CheckBridges(arch);
            }
        }
        Require(fordChanges>0 && Array.TrueForAll(coverage,n=>n>0),"Missing ford transitions or unused terrain pieces");
        return $"PASS {maps.Length} maps, {scenarios} tide/seed/era cases, {rays} vertical picks, {fordChanges} exposed ford cells, max arch deviation {maxBridgeError:F4}";
    }
}
'@
$files=@((Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$files+=@("$visuals/TerrainMeshBuilder.cs","$visuals/HanGround.cs","$visuals/EnvironmentPropPlacer.cs")
$trees=@($files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_))
})
$trees+=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($probe)
$refs=@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'ZhuluGroundArt',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,
    [Microsoft.CodeAnalysis.MetadataReference[]]$refs,$opts)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compiler.Emit($stream)
    if(!$result.Success){throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine)}
    [void][Reflection.Assembly]::Load($stream.ToArray())
} finally { $stream.Dispose() }
[GroundProbe]::Run($paths,$bridge)
