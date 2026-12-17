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
using System.Linq;
using System.IO;
using System.Text.Json;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Simulation;
using Zhulu.Presentation;
using static Zhulu.Presentation.TerrainMeshBuilder;

namespace UnityEngine.Rendering {
    public enum ShadowCastingMode { Off }
    public enum LightProbeUsage { Off }
    public enum GraphicsDeviceType { Vulkan,OpenGLES3 }
    public enum IndexFormat { UInt16,UInt32 }
}
namespace UnityEngine {
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 up => new(0,1,0);
        public static Vector3 one => new(1,1,1);
        public static Vector3 left => new(-1,0,0);
        public static Vector3 right => new(1,0,0);
        public static Vector3 forward => new(0,0,1);
        public static Vector3 back => new(0,0,-1);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float n)=>new(a.x*n,a.y*n,a.z*n);
        public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)+(a.z-b.z)*(a.z-b.z));
    }
    public record struct Ray(Vector3 origin,Vector3 direction) {
        public Vector3 GetPoint(float t)=>origin+direction*t;
    }
    public static class Mathf {
        public static float Min(float x,float y)=>Math.Min(x,y);
        public static float Max(float x,float y)=>Math.Max(x,y);
        public static int Clamp(int v,int lo,int hi)=>Math.Clamp(v,lo,hi);
    }
    public record struct Color(float r,float g,float b){ public static Color white=>new(1,1,1); }
    public record struct Color32(byte r,byte g,byte b,byte a);
    public record struct Plane(double X,double Y,double Z,double D);
    public static class GeometryUtility {
        public static bool TestPlanesAABB(Plane[] planes,Bounds b) {
            foreach(var p in planes) {
                double r=Math.Abs(p.X)*b.extents.x+Math.Abs(p.Y)*b.extents.y+Math.Abs(p.Z)*b.extents.z;
                if(p.X*b.center.x+p.Y*b.center.y+p.Z*b.center.z+p.D < -r)return false;
            }
            return true;
        }
    }
    public static class Time {public static int frameCount;public static double realtimeSinceStartupAsDouble=>0;}
    public static class Debug { public static void LogWarning(string msg)=>throw new Exception(msg); }
    public static class Resources {
        public static int Reads;
        public static T Load<T>(string s) {Reads++;return (T)(object)new GameObject(s);}
    }
    public class Camera { public static Camera main; public Transform transform=new(); }
    public record struct Vector4(float x,float y,float z,float w);
    public struct Quaternion {
        public static Quaternion identity=>default;
        public float yaw;
        public static Quaternion Euler(float x,float y,float z)=>new Quaternion{yaw=y};
    }
    public record struct Matrix4x4(Vector3 centre,Vector3 size) {
        public static Matrix4x4 identity=>new(default,Vector3.one);
        public static Matrix4x4 TRS(Vector3 c,Quaternion q,Vector3 s)=>new(c,s);
    }
    public class Material {
        public string name;
        public bool enableInstancing;
        public Material(Material source=null){}
        public void SetColor(string key,Color colour){}
        public void SetVector(string key,Vector4 v){}
    }
    public class RenderParams {
        public Rendering.ShadowCastingMode shadowCastingMode;
        public Rendering.LightProbeUsage lightProbeUsage;
        public bool receiveShadows;
        public Material material;
        public RenderParams(Material mat){material=mat;}
    }
    public struct CombineInstance {
        public Mesh mesh;
        public int subMeshIndex;
        public Matrix4x4 transform;
    }
    public class Mesh {
        public int index=-1,subMeshCount;
        public bool isReadable=true;
        public string name;
        public IndexFormat indexFormat;
        public CombineInstance[] parts;
        public static int combinations;
        public void Clear(){parts=null;subMeshCount=0;}
        public void CombineMeshes(CombineInstance[] combine,bool mergeSubMeshes=true,bool useMatrices=true){
            if(!mergeSubMeshes || !useMatrices || indexFormat!=IndexFormat.UInt32 || combine.Length==0)
                throw new Exception("Invalid combined terrain batch");
            Mesh source=combine[0].mesh;
            if(!source.isReadable || combine.Length>256*source.subMeshCount)
                throw new Exception("Unreadable source or oversized batch");
            var masks=new Dictionary<Matrix4x4,int>();
            foreach(var part in combine){
                if(part.mesh!=source || part.subMeshIndex<0 || part.subMeshIndex>=source.subMeshCount)
                    throw new Exception("Invalid terrain submesh");
                masks.TryGetValue(part.transform,out int mask);
                int bit=1<<part.subMeshIndex;
                if((mask&bit)!=0) throw new Exception("Duplicate terrain submesh");
                masks[part.transform]=mask|bit;
            }
            if(masks.Values.Any(mask=>mask!=(1<<source.subMeshCount)-1))
                throw new Exception("Missing combined terrain submesh");
            // Unity copies the input geometry. Keep the submitted transforms even if
            // the caller subsequently reuses the same CombineInstance array.
            parts=combine.ToArray();
            subMeshCount=1;
            combinations++;
        }
    }
    public class MeshFilter { public Mesh sharedMesh; }
    public class MonoBehaviour {
        public Transform transform=new();
        protected static void Destroy(Material m){}
        protected static void Destroy(Mesh m){m.Clear();}
        protected static void Destroy(GameObject g){Object.Destroy(g);}
        protected static GameObject Instantiate(GameObject item,Vector3 pos,Quaternion q,Transform parent)=>
            Object.Instantiate(item,pos,q,parent);
    }
    public class Bounds {
        public Vector3 size,min,center,extents;
        public Bounds(Vector3 c,Vector3 s){center=c;size=s;extents=s*.5f;min=c-extents;}
        public void Encapsulate(Bounds other){}
    }
    public class Renderer { public Bounds bounds; public Rendering.ShadowCastingMode shadowCastingMode; }
    public class Transform {
        public Transform parent;
        public Vector3 position,localScale;
        public void SetParent(Transform p,bool world){parent=p;}
    }
    public class GameObject {
        public string name;
        public Transform transform=new();
        public object component;
        public bool activeSelf=true;
        public void SetActive(bool value){activeSelf=value;}
        public GameObject(string n=""){name=n;}
        public T AddComponent<T>() where T:new(){component=new T();return (T)component;}
        public T GetComponent<T>() where T:class=>component as T;
        public T GetComponentInChildren<T>(bool hidden)=>(T)component;
        public T[] GetComponentsInChildren<T>(bool hidden=false)=>Array.Empty<T>();
    }
    public static class Object {
        public static readonly List<Transform> Bridges=new();
        public static readonly List<(string model,Vector3 position,float yaw)> Created=new();
        public static readonly List<GameObject> Painted=new();
        public static int Destroyed;
        public static void Destroy(GameObject go){if(go.name!="vegetation-probe")Destroyed++;}
        public static GameObject Instantiate(GameObject item,Vector3 pos,Quaternion angle,Transform parent){
            var clone=new GameObject(); clone.transform.position=pos;
            if(item.name=="bridge") Bridges.Add(clone.transform);
            Created.Add((item.name,pos,angle.yaw));
            return clone;
        }
    }
    public static class SystemInfo {
        public static bool supportsInstancing;
        public static GraphicsDeviceType graphicsDeviceType;
    }
    public static class Graphics {
        public static int instanced,combined,direct;
        public static void RenderMeshInstanced(RenderParams r,Mesh m,int sub,List<Matrix4x4> poses){
            if(!SystemInfo.supportsInstancing || SystemInfo.graphicsDeviceType==GraphicsDeviceType.OpenGLES3 ||
               !r.material.enableInstancing || poses.Count==0 || poses.Count>256)
                throw new Exception("Bad instance batch or unsupported instancing path");
            instanced++;
            foreach(var pose in poses) Replay(m,sub,pose);
        }
        public static void RenderMesh(RenderParams r,Mesh m,int sub,Matrix4x4 pose){
            if(r.material.enableInstancing) throw new Exception("Fallback still enables instanced shader");
            if(m.parts==null) direct++; else combined++;
            Replay(m,sub,pose);
        }
        static void Replay(Mesh m,int sub,Matrix4x4 pose){
            if(sub<0 || sub>=m.subMeshCount) throw new Exception("Missing terrain submesh");
            if(m.parts!=null){
                if(pose!=Matrix4x4.identity) throw new Exception("Combined terrain transformed twice");
                foreach(var part in m.parts) Replay(part.mesh,part.subMeshIndex,part.transform);
                return;
            }
            if(sub==0) GroundProbe.Draw(m.index,pose);
        }
    }
}
namespace Zhulu.Presentation {
    public class ArtCatalog {
        public GameObject[] LandTiles=new GameObject[7],Trees,Cliffs,Boulders;
        public string[] Landmarks;
        public GameObject StoneArchBridge=new("bridge"),MountainPeak;
        public Material TerrainMaterial=new(),WaterMaterial=new(),HanModelMaterial=new();
    }
    public static class HanStyle {
        public static void Paint(GameObject go,Material ink,Color c,bool town)=>UnityEngine.Object.Painted.Add(go);
    }
    // The separate environment model test validates plant resources and LODs.
    // This probe measures ground/bridge queues, with plant rendering substituted.
    internal sealed class HanVegetation {
        internal static readonly List<GameObject> Created=new();
        internal int Lod;
        internal bool SetLod(int lod){Lod=lod;return true;}
        internal static string Landmark(string model)=>model.Contains("tree") || model.Contains("bamboo") || model.Contains("reeds") ? "plant" : null;
        internal static GameObject Create(string id,int lod,Transform parent,Vector3 position,float yaw,float size,Material material){
            var go=new GameObject("vegetation-probe");go.transform.position=position;go.AddComponent<HanVegetation>().Lod=lod;Created.Add(go);return go;
        }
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
    static int rays,scenarios,fordChanges,poses,boardCount,viewCount,planned,opening,first;
    static int wideProps,wideGround,wideFirst;
    static bool countOnly;
    static readonly Color32[] all=Enumerable.Repeat(new Color32(255,255,255,255),FordMapSim.CellCount).ToArray();
    static readonly HashSet<int> vacant=new();
    static readonly Plane[] full=Array.Empty<Plane>(), outside=new[]{new Plane(1,0,0,-1000)};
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
        poses++; if(countOnly)return;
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
    // West-facing player's opening camera: distance 48, yaw 0, initial pitch
    // from RtsCameraController. Assume a 20:9 display and a vertical FOV of 60°.
    static Plane[] WideView(double x,double z) {
        const double distance=48;
        double pitch=(22+(68-22)*(distance-10)/(155-10))*Math.PI/180;
        double sin=Math.Sin(pitch),cos=Math.Cos(pitch);
        double ty=Math.Tan(Math.PI/6),tx=ty*20/9;
        Plane Side(double a,double b,double c,double offset=0) =>
            new(a,b,c,offset-a*x-b*distance*sin-c*(z-distance*cos));
        return new[]{Side(1,-sin*tx,cos*tx),Side(-1,-sin*tx,cos*tx),
            Side(0,-sin*ty+cos,cos*ty+sin),Side(0,-sin*ty-cos,cos*ty-sin),
            Side(0,-sin,cos,-.3),Side(0,sin,-cos,600)};
    }
    // Execute the production streaming queue twice: reveal everything at once,
    // then start at a real Lords spawn and pan out. Both must converge on exactly
    // the same transforms. No hidden anchors or stale queued objects may spawn.
    static void CheckStreaming(ArtCatalog art,MapKind region) {
        scenario="stream/"+region;
        var game=new FordGameHost();
        game.CreateMatch(new MatchConfig { Map=region, Mode=MatchMode.Lords, Seed=2718, AiMask=0 });
        map=game.Map;tick=0;
        var home=game.Home(0);
        double x=home.X*CellScale,z=home.Y*CellScale;
        var view=new[]{new Plane(1,0,0,24-x),new Plane(-1,0,0,24+x),
            new Plane(0,0,1,16-z),new Plane(0,0,-1,16+z)};
        var wide=WideView(x,z);
        var seen=new Color32[FordMapSim.CellCount];
        for(int i=0;i<seen.Length;i++)
            if(game.IsExplored(0,new Vec2(i%FordMapSim.Width,i/FordMapSim.Width)))seen[i]=all[i];
        art.Landmarks=HanScenery.Layout(region).Select(a=>a.Model).Distinct().ToArray();
        art.Trees=new GameObject[]{new("tree0"),new("tree1"),new("tree2")};
        art.Cliffs=new GameObject[]{new("cliff0"),new("cliff1")};
        art.Boulders=new GameObject[]{new("boulder")};
        art.MountainPeak=new GameObject("peak");
        var created=UnityEngine.Object.Created;
        var painted=UnityEngine.Object.Painted;
        EnvironmentPropPlacer Start() {
            created.Clear(); painted.Clear(); Resources.Reads=0;
            HanVegetation.Created.Clear();
            UnityEngine.Object.Destroyed=0;
            var p=new EnvironmentPropPlacer(map,art,2718,0,region);
            Require(created.Count==0&&Resources.Reads==0,"Eager prop load");
            // Inspect the production plan, including the new plant stream. These
            // plants must remain decorative and leave road/bridge approaches clear.
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var slots=(System.Collections.IEnumerable)typeof(EnvironmentPropPlacer).GetField("_slots",flags).GetValue(p);
            int plants=0;
            foreach(var slot in slots){
                var type=slot.GetType();
                var species=(string)type.GetField("Species",flags).GetValue(slot);
                if(species==null || species=="plant")continue;
                plants++;
                var pos=(Vector3)type.GetField("Position",flags).GetValue(slot);
                var at=WorldToSim(pos);int sx=(int)Math.Round(at.X),sy=(int)Math.Round(at.Y);
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
                    Require(map.TerrainAt(sx+dx,sy+dy,0) is not (TerrainType.Road or TerrainType.Bridge or TerrainType.Ford),"Plant blocks road approach");
            }
            Require(plants>0,"Missing vegetation plan");
            return p;
        }
        void Step(EnvironmentPropPlacer p,int limit) {
            Time.frameCount++;int before=created.Count;
            p.Pump(null,limit);p.Pump(null,limit);
            Require(created.Count-before<=limit,"Per-frame budget exceeded");
        }
        var p=Start();
        p.Refresh(all,vacant,full);
        for(int i=0;i<260;i++) Step(p,4);
        Require(HanVegetation.Created.Count<=224,"Unbounded vegetation instances");
        var expected=created.ToHashSet();
        Require(expected.Count==created.Count&&created.Count>6,"Missing or duplicate scenery");
        planned+=created.Count;
        p=Start();
        p.Refresh(seen,vacant,wide);
        Step(p,2);wideFirst+=created.Count;
        for(int i=0;i<512;i++) Step(p,2);
        wideProps+=created.Count;
        Require(created.Count<expected.Count&&expected.IsSupersetOf(created),"Unexpected wide-screen props");
        p=Start();
        p.Refresh(all,vacant,full);
        p.Refresh(all,vacant,outside);
        Step(p,2);
        Require(created.Count==0&&Resources.Reads==0,"Stale camera request");
        p.Refresh(seen,vacant,view);
        Step(p,2);first+=created.Count;
        for(int i=0;i<512;i++) Step(p,2);
        opening+=created.Count;
        Require(created.Count<expected.Count,"Unexplored terrain instantiated");
        foreach(var item in created) {
            Vec2 at=WorldToSim(item.position);
            Require(!FordMapSim.IsValid(at)||game.IsExplored(0,at),"Hidden model loaded");
        }
        p.Refresh(all,vacant,full);
        for(int i=0;i<260;i++) Step(p,4);
        Require(expected.SetEquals(created)&&expected.Count==created.Count&&painted.Count==created.Count,
            "Scouting order changed model placements");
        var b=painted.First(x=>x.name.StartsWith("Bridge_"));
        var occupied=new HashSet<int>{FordMapSim.Index(WorldToSim(b.transform.position))};
        p.Refresh(all,occupied,full);Require(!b.activeSelf,"Foundation did not hide prop");
        p.Refresh(all,vacant,full);Require(b.activeSelf,"Prop not restored");
        p.Refresh(all,vacant,outside);
        Require(UnityEngine.Object.Destroyed==expected.Count,"Offscreen props retained");
        p.Refresh(all,vacant,full);
        Step(p,2);
        Require(created.Count==expected.Count+2,"Cannot stream after evicting props");

        var ground=(HanGround)CreateTerrainObject(map,0,art,region).component;
        int DrawView(Plane[] planes) {
            poses=0;ground.SetView(planes);ground.Draw();return poses;
        }
        countOnly=true;
        poses=0;ground.Draw();Require(poses==0,"Eager ground generation");
        int start=DrawView(view),whole=DrawView(full);
        int built=Mesh.combinations;
        Require(DrawView(full)==whole && Mesh.combinations==built,"Stationary camera rebuilt ground");
        Require(start>0&&start<whole&&DrawView(outside)==0&&DrawView(view)==start&&DrawView(full)==whole,
            "Chunks failed to release or return");
        int visible=DrawView(wide);
        Require(visible>0&&visible<=whole,"Invalid perspective coverage");
        wideGround+=visible;
        viewCount+=start; boardCount+=whole;
        countOnly=false;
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
                SystemInfo.graphicsDeviceType=seed==2718 ? GraphicsDeviceType.OpenGLES3 : GraphicsDeviceType.Vulkan;
                int instanced=Graphics.instanced,combined=Graphics.combined,direct=Graphics.direct;
                var terrain=CreateTerrainObject(map,tick,art,region);
                var ground=(HanGround)terrain.component;
                ground.SetView(full);
                ground.Draw();
                if(seed==2718) Require(Graphics.combined>combined && Graphics.instanced==instanced,"GLES3 must combine readable ground");
                else if(seed==1) Require(Graphics.instanced==instanced && (Graphics.direct>direct || Graphics.combined>combined),"Missing non-instanced ground");
                else Require(Graphics.instanced>instanced && Graphics.combined==combined && Graphics.direct==direct,"Lost Vulkan instancing");
                var props=new EnvironmentPropPlacer(map,art,seed,tick,region);
                props.Refresh(all,vacant,full);
                for(int i=0;i<6;i++) { Time.frameCount++;props.Pump(null,2); }
                CheckBoard(era);
                CheckBridges(arch);
            }
        }
        SystemInfo.graphicsDeviceType=GraphicsDeviceType.OpenGLES3;
        foreach(var region in maps) CheckStreaming(art,region);
        var source=art.LandTiles[0].GetComponentInChildren<MeshFilter>(true).sharedMesh;
        source.isReadable=false;
        int previous=Graphics.direct;
        countOnly=true;
        var fallback=(HanGround)CreateTerrainObject(map,tick,art,maps[0]).component;
        fallback.SetView(full);
        fallback.Draw();
        Require(Graphics.direct>previous,"Unreadable GLES3 mesh needs direct drawing");
        Console.WriteLine($"PASS Vulkan instanced={Graphics.instanced}, combined={Graphics.combined}, direct={Graphics.direct}");
        Require(fordChanges>0 && Array.TrueForAll(coverage,n=>n>0),"Missing ford transitions or unused terrain pieces");
        return $"PASS {maps.Length} maps, {scenarios} tide/seed/era cases, {rays} vertical picks, {fordChanges} exposed ford cells, max arch deviation {maxBridgeError:F4}; 12 Lords starts: props full={planned}, near={opening}, near first={first}, 20:9={wideProps}, 20:9 first={wideFirst}, ground full={boardCount}, near={viewCount}, 20:9={wideGround}";
    }
}
'@
$files=@((Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$files+=@("$visuals/TerrainMeshBuilder.cs","$visuals/HanGround.cs","$visuals/EnvironmentPropPlacer.cs","$visuals/HanScenery.cs")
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
