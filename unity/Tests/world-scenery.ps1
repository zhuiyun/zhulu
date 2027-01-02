# Exercise the actual campaign culling and cache against streamed prop positions.
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$vis=Join-Path $assets 'Scripts/Presentation/Visuals'
$art=[IO.File]::ReadAllText("$vis/CampaignArt.cs")
$stream=[IO.File]::ReadAllText("$vis/WorldArt.cs")
$atlas=[IO.File]::ReadAllText("$vis/WorldAtlasView.cs")
function Section([string]$text,[string]$begin,[string]$end) {
    $i=$text.IndexOf($begin)
    $text.Substring($i,$text.IndexOf($end,$i)-$i)
}
$probe=@'
using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
namespace Zhulu.Simulation {
    class RealmState {
        public record Power(bool Active,int Capital);
        public record Cell(int[] ResourceXY);
        public List<Power> Powers=new();
        public List<Cell> Cells=new();
        public object Landscape=>null;
        public List<int> ClearedProps=new();
        public bool RemovedAt(float x,float y)=>ClearedProps.Count>0;
        public static bool SparseStone(float x,float y)=>false;
    }
}
namespace Zhulu.Presentation {
    record struct Vector2(float x,float y) {
        public static Vector2 zero=>default;
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float f)=>new(a.x*f,a.y*f);
    }
    record struct Vector3(float x,float y,float z) {
        public static Vector3 operator *(Vector3 a,float f)=>new(a.x*f,a.y*f,a.z*f);
    }
    record struct Rect(float xMin,float yMin,float xMax,float yMax)
    {
        public Vector2 center=>new((xMin+xMax)*.5f,(yMin+yMax)*.5f);
        public float width=>xMax-xMin;
        public float height=>yMax-yMin;
    }
    class WorldAtlasView { public const float ProjectionSlope=1.46f; }
    class Mathf { public static float Max(float a,float b)=>Math.Max(a,b); }
    class Mesh {}
    class MeshRenderer { public object sharedMaterial; }
    class MeshFilter {
        public Mesh sharedMesh;
        public MeshFilter transform=>this;
        public MeshFilter gameObject=>this;
        public Vector3 localPosition,localScale;
        public float localRotation;
        public bool activeSelf;
        public void SetActive(bool b)=>activeSelf=b;
        public T GetComponent<T>() where T:new()=>new();
    }
    class Quaternion { public static float Euler(float x,float y,float z)=>y; }
    /* bearing */
    public class Scenery {
        struct Decoration { public Vector3 Position,Scale; public float Yaw; }
        /* group */
        class Tile {
            public MeshFilter Root=new(){activeSelf=true};
            public Tile Relief=>this;
            public PropGroup[] Groups;
        }
        int[] _ordered={0};
        Tile[] _tiles={new Tile()};
        readonly Dictionary<string,Mesh> _campaignMeshes=new();
        static (Vector3 center,Vector3 extents) ModelBounds(Mesh mesh) =>
            (new Vector3(0,3,0),new Vector3(3,3.6f,3));
        readonly List<MeshFilter> _props=new();
        long visits;
        int _used,_activeProps,_detailCount=1;
        object _root,_stonePaint,_ridgePaint,_timberPaint,_archPaint;
        bool Detailed=true,CapitalBuilt;
        float _scale=35,_capitalX,_capitalY,_avenueLength;
        Rect _view,_projectedView;
        AtlasBearing _bearing;
        void DrawAvenue(){}
        void CampaignMesh(string a,string b){}
        MeshFilter Place(object a,Mesh b,object c)=>new();
        const int RequestLimit=2;
        readonly record struct Job(string Key);
        sealed record Load(Job Job)
        {
            public static Load Start(Job job,float scale,object plains)=>new(job);
        }
        readonly List<Job> _queue=new();
        readonly List<Load> _pending=new();
        const float _mapScale=2;
        /* schedule */
        void CheckQueue()
        {
            _queue.AddRange(new Job[]{new("tile"),new("market"),new("capital"),new("capital"),new("tree")});
            Schedule();
            if(_pending.Count!=2 || _pending[0].Job.Key!="tile" || _pending[1].Job.Key!="market")
                throw new Exception("visible models must stream concurrently with ground");
            _pending.RemoveAt(1);
            Schedule("market");
            if(_pending.Count!=2 || _pending[1].Job.Key!="capital")
                throw new Exception("a completed model occupied its own streaming slot");
            _queue.RemoveAt(1);
            _pending.RemoveAt(0);
            Schedule("tile");
            if(_pending.Count!=2 || _pending[0].Job.Key!="capital" || _pending[1].Job.Key!="tree")
                throw new Exception("a duplicate model request displaced the next pack");
        }
        /* draw */
        public static void Run(string path)=>new Scenery().Check(path);
        void Check(string path) {
            CheckQueue();
            using var reader=new BinaryReader(new GZipStream(File.OpenRead(path),CompressionMode.Decompress));
            reader.ReadBytes(5);
            int count=reader.ReadUInt16();
            reader.ReadUInt16();
            var groups=new List<PropGroup>();
            for(int i=0;i<count;i++) {
                string pack=reader.ReadString(),key=reader.ReadString();
                int n=reader.ReadInt32();
                var g=new PropGroup{Pack=pack,Key=key,Mid=key+"Mid",Far=key+"Far",Priority=2,Items=new Decoration[n]};
                for(int j=0;j<n;j++) {
                    var d=new Decoration{Position=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle()),
                        Yaw=reader.ReadSingle(),Scale=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle())};
                    g.Items[j]=d;
                }
                if(pack=="Canopy") { groups.Add(g); _campaignMeshes[key]=new(); }
            }
            var relief=_tiles[0];
            relief.Groups=groups.ToArray();
            foreach(var g in groups)g.IndexPositions();
            LandState=new();
            LandState.Powers.Add(new(true,0)); LandState.Powers.Add(new(false,1));
            LandState.Cells.Add(new(new[]{388,888,388,908,352,900}));
            LandState.Cells.Add(new(new[]{371,889}));
            _view=new Rect(340,860,400,929);
            FindDeposits();
            if(_nearbyDeposits.Count!=3 || CrownScale(389.68f,894.84f)>.65f ||
               CrownScale(388,888)<.4f || CrownScale(371,889)!=1 ||
               CrownScale(394,892)!=CrownScale(382,884)) throw new Exception("deposit canopy clearance");
            long total=0,hits=0;
            void Frame(bool reuse,[System.Runtime.CompilerServices.CallerLineNumber] int line=0) {
                _used=0; DrawCampaign(); _activeProps=_used;
                if(SceneryReused!=reuse) throw new Exception($"frame {line}: expected reuse={reuse}, visible={_used}");
            }
            foreach(var seed in groups) for(int angle=0;angle<360;angle+=15) {
                var p=seed.Items[seed.Items.Length/2].Position;
                var pivot=new Vector2(p.x,-p.z);
                _bearing=new AtlasBearing(angle,pivot);
                var span=_bearing.Span(36,25)*.5f;
                _view=new(p.x-span.x,-p.z-span.y,p.x+span.x,-p.z+span.y);
                _projectedView=new(p.x-18,-p.z-12.5f,p.x+18,-p.z+12.5f);
                Frame(false);
                int expected=0;
                foreach(var g in groups) foreach(var d in g.Items) {
                    total++;
                    var at=_bearing.Forward(new(d.Position.x,-d.Position.z));
                    if(d.Scale.x<=0 || Math.Abs(at.x-p.x)>26 ||
                       Math.Abs(at.y-WorldAtlasView.ProjectionSlope*d.Position.y+p.z)>20.5f)continue;
                    if(expected<InstanceLimit && _props[expected++].localPosition!=d.Position)
                        throw new Exception("lost or reordered visible tree");
                }
                if(_used!=expected)throw new Exception("tree count");
                hits+=expected;
                Frame(true);
                if(_used!=expected)throw new Exception("lost cached tree");
            }
            if(hits==0 || visits*2>=total)throw new Exception("ineffective index");
            // A tree outside the buildable square can still hide a doorway.
            // Reproduce the measured offsets relative to a live Gold tree in
            // the streamed test tile, then hold the view through build/removal.
            var grove=groups.Find(g=>g.Key=="Gold");
            var trunk=grove.Items[grove.Items.Length/2].Position;
            float x=trunk.x,y=-trunk.z;
            _bearing=default;
            _view=_projectedView=new(x-14,y-14,x+14,y+14);
            Frame(false);
            int index=_props.FindIndex(0,_used,slot=>slot.localPosition==trunk);
            if(index<0) throw new Exception("gate fixture has no visible tree");
            var original=_props[index].localScale;
            var door=new Vector3(x-1.54f,trunk.y-2.13f,trunk.z+5.9f);
            ProtectEntrance(door,.9f);
            Frame(false);
            if(_props[index].localPosition!=trunk || _props[index].localScale.x>=original.x)
                throw new Exception("gate failed to trim the foreground tree in place");
            var tree=new Mesh();
            var scale=new Vector3(.86f,.74f,.86f);
            float foot=y-trunk.y*WorldAtlasView.ProjectionSlope;
            float factor=EntranceScale(new(x,y),foot,tree,scale);
            if(factor<.18f || factor>.35f ||
                EntranceScale(new(x,y-8),foot-4,tree,scale)!=1 ||
                EntranceScale(new(x+7,y),foot,tree,scale)!=1)
                throw new Exception("gate crown projection or unrelated tree changed");
            _entranceCount=0; ProtectEntrance(door,.9f); Frame(true);
            _entranceCount=0; Frame(false); Frame(true);
            if(EntranceScale(new(x,y),foot,tree,scale)!=1 || _props[index].localScale!=original)
                throw new Exception("removed gate still affects crowns");
            LandState.ClearedProps.Add(1); Frame(false);
            if(_used!=0)throw new Exception("cleared scenery survived");
            LandState=new(); Frame(false); Frame(true);
            _scale++; Frame(false); Frame(true);
            // Reuse the same renderer for all scenery classes. Neither a tree
            // nor a bridge can inherit the projected rock footprint.
            var first=grove.Items[grove.Items.Length/2];
            first.Position=trunk;
            foreach(var (key,pass) in new[]{("CliffA",1),("Gold",2),("SnowA",1),("Bridge",0)})
            {
                var g=new PropGroup{Key=key,Mid=key+"Mid",Far=key+"Far",Priority=pass,Items=new[]{first}};
                _campaignMeshes[key]=new Mesh();
                _used=0;
                DrawGroup(g);
                if(_used!=1 || IsRock(0)!=(pass==1) || IsCanopy(0)!=(pass==2))
                    throw new Exception("stale contact shade on "+key);
            }
            relief.Root.activeSelf=false; Frame(false);
            if(_used!=0)throw new Exception("evicted scenery survived");
            relief.Root.activeSelf=true; _campaignMeshes.Clear(); Frame(false); Frame(false);
            Console.WriteLine($"PASS {hits} visible trees, {visits}/{total} candidates, rotations, parallel loading, cache, clearance, reload, zoom and eviction");
        }
    }
}
'@
$probe=$probe.Replace('/* bearing */',(Section $atlas 'internal readonly struct AtlasBearing' 'internal sealed partial class WorldAtlasView'))
$probe=$probe.Replace('/* group */',(Section $art 'sealed class PropGroup' 'static readonly VertexAttributeDescriptor'))
$draw=$art.Substring($art.IndexOf('const int InstanceLimit='))
$draw=$draw.Substring(0,$draw.LastIndexOf('    }')).Replace('var d=group.Items[j];','visits++; var d=group.Items[j];')
$probe=$probe.Replace('/* schedule */',(Section $stream 'private void Schedule(' '// Repaint calls this'))
$probe=$probe.Replace('/* draw */',$draw)
Add-Type -TypeDefinition $probe -CompilerOptions '/nowarn:0649'
[Zhulu.Presentation.Scenery]::Run("$assets/Resources/ZhuluWorld/Stream/CampaignProps4_5.bytes")
