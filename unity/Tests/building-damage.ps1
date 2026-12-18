# Run the real effect builder and simulation types without launching the Unity editor.
# Mesh setters copy the buffers just like Unity, so reusing a list cannot falsify pause checks.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../Assets/Scripts'
$stub = @'
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zhulu.Simulation;

namespace UnityEngine.Rendering { public enum ShadowCastingMode { Off, On } }
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static void Destroy(Object obj) { if (obj != null) obj.destroyed = true; }
    }
    public class Material : Object {}
    public class MeshRenderer
    {
        public Material sharedMaterial;
        public Rendering.ShadowCastingMode shadowCastingMode;
        public bool enabled = true;
    }
    public class MeshFilter { public Mesh sharedMesh; }
    public class Transform
    {
        public Quaternion rotation = Quaternion.identity;
        public Vector3 position;
        public void SetParent(Transform root,bool worldPositionStays) {}
    }
    public class GameObject : Object
    {
        public static readonly List<GameObject> All = new();
        public readonly Transform transform = new();
        public MeshFilter filter;
        public MeshRenderer renderer;
        public GameObject(string label) { name = label; All.Add(this); }
        public T AddComponent<T>() where T : new()
        {
            var component = new T();
            if (component is MeshFilter f) filter=f;
            if (component is MeshRenderer r) renderer=r;
            return component;
        }
    }
    public class Mesh : Object
    {
        public static readonly List<Mesh> All = new();
        public Vector3[] vertices = Array.Empty<Vector3>();
        public Color32[] colors = Array.Empty<Color32>();
        public int[] indices = Array.Empty<int>();
        public Vector2[] uv = Array.Empty<Vector2>();
        public Mesh() { All.Add(this); }
        public void MarkDynamic() {}
        public void Clear()
        {
            vertices=Array.Empty<Vector3>(); colors=Array.Empty<Color32>();
            indices=Array.Empty<int>(); uv=Array.Empty<Vector2>();
        }
        public void SetVertices(List<Vector3> values) => vertices = values.ToArray();
        public void SetColors(List<Color32> values) => colors = values.ToArray();
        public void SetUVs(int channel,List<Vector2> values) => uv = values.ToArray();
        public void SetTriangles(List<int> values,int submesh) => indices = values.ToArray();
    }
    public struct Color32
    {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 right => new(1,0,0);
        public static Vector3 up => new(0,1,0);
        public static Vector3 forward => new(0,0,1);
        public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float k) => new(a.x*k,a.y*k,a.z*k);
        public static Vector3 operator *(float k,Vector3 a) => a*k;
    }
    public struct Quaternion
    {
        System.Numerics.Quaternion value;
        public static Quaternion identity => new() { value=System.Numerics.Quaternion.Identity };
        public static Quaternion Euler(float pitch,float yaw,float roll)
        {
            const float rad=MathF.PI/180;
            return new() { value=System.Numerics.Quaternion.CreateFromYawPitchRoll(yaw*rad,pitch*rad,roll*rad) };
        }
        public static Vector3 operator *(Quaternion q,Vector3 v)
        {
            var p=System.Numerics.Vector3.Transform(new System.Numerics.Vector3(v.x,v.y,v.z),q.value);
            return new(p.X,p.Y,p.Z);
        }
    }
    public struct Bounds
    {
        public Vector3 center,size;
        public Vector3 min => center - size*.5f;
        public Vector3 max => center + size*.5f;
    }
    public static class Mathf
    {
        public static float Max(float a,float b) => Math.Max(a,b);
        public static float Min(float a,float b) => Math.Min(a,b);
        public static float Clamp(float v,float a,float b) => Math.Clamp(v,a,b);
        public static float Sin(float a) => MathF.Sin(a);
        public static float Cos(float a) => MathF.Cos(a);
    }
}

namespace Zhulu.Presentation
{
    internal class CityGrowthVisuals
    {
        public Transform DamageAnchor = new();
        public bool UsesHanModel;
        public Bounds box;
        public Bounds DamageBounds() => box;
    }

    public static class DamageTest
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception("Building damage regression: "+reason);
        }
        static Mesh Visible(Material material)
        {
            var obj=GameObject.All.SingleOrDefault(g=>!g.destroyed && g.renderer?.enabled==true &&
                g.renderer.sharedMaterial==material);
            var mesh=obj?.filter?.sharedMesh;
            if (mesh==null || mesh.vertices.Length==0) return null;
            int n=mesh.vertices.Length;
            Check(!mesh.destroyed && n<=64000 && n==mesh.colors.Length,"vertex budget, lifetime or color count");
            Check(mesh.vertices.All(v=>float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z)),"invalid vertex");
            Check(mesh.indices.Length>0 && mesh.indices.Length%3==0 && mesh.indices.All(i=>i>=0 && i<n),"invalid triangles");
            Check(mesh.colors.Any(c=>c.a>0),"invisible colors");
            Check(mesh.uv.Length==n && mesh.uv.All(v=>v.x>=0 && v.x<=1 && v.y>=0 && v.y<=1),"invalid UVs");
            return mesh;
        }
        static CityGrowthVisuals Town(float x=0)
        {
            var town=new CityGrowthVisuals { box=new Bounds { center=new Vector3(x,1,0), size=new Vector3(4,2,4) } };
            town.DamageAnchor.position=new Vector3(x,0,0);
            return town;
        }
        sealed class SceneProbe
        {
            public FordGameHost Host;
            public int PlayerSide;
            public bool IsSpectating,SpectatorOmniscient;
            public long _visualTick=-1;
            public bool _refreshProps;
            public readonly HashSet<int> _occupiedGround = new();
            public readonly Color32[] _mask = new Color32[FordMapSim.CellCount];
            SceneProbe _fog => this;
            public int uploads;
            void SetPixels32(Color32[] pixels) { Check(pixels.Length == _mask.Length, "mask size"); }
            void Apply(bool mipmaps) { uploads++; }
            /* scene visibility methods */
            public void Observe(BuildingDamageEffects _damageEffects)
            {
                UpdateVision();
                _damageEffects.BeginFrame();
                foreach(var b in Host.State.Buildings)
                {
                    var item=Town((float)b.Pos.X);
                    /* scene visibility and effect observation */
                }
                _visualTick=Host.State.Tick;
            }
        }
        static SceneProbe ObserveScene(FordGameHost Host, BuildingDamageEffects effects,
            int PlayerSide=0, bool IsSpectating=false, bool SpectatorOmniscient=false)
        {
            Host.RefreshVision();
            var probe=new SceneProbe { Host=Host, PlayerSide=PlayerSide, IsSpectating=IsSpectating,
                SpectatorOmniscient=SpectatorOmniscient };
            probe.Observe(effects);
            return probe;
        }
        public static string Run()
        {
            var fire=new Material();
            var smoke=new Material();
            var source=new BuildingDamageEffects(new Transform(),fire,smoke);
            var facing=Quaternion.Euler(29,150,0);
            var town=Town();
            var b=new SimBuilding { Kind="house", Id="b32", MaxHp=400, Ready=true };

            void Single(double hp, string kind="house", bool ready=true)
            {
                b.Kind=kind;
                b.Hp=hp;
                b.Ready=ready;
                source.BeginFrame();
                source.Observe(b,town);
                source.Render(.13f,false,facing);
                Check(b.Kind==kind && b.Hp==hp && b.Ready==ready,"rendering modified simulation");
            }
            void Empty(string reason) => Check(Visible(smoke)==null && Visible(fire)==null,reason);

            Single(200);
            Empty("exactly half health");
            Single(199);
            Check(Visible(smoke)!=null && Visible(fire)==null,"smoke below half health");
            Single(100);
            Check(Visible(smoke)!=null && Visible(fire)==null,"premature fire at one quarter");
            Single(99);
            var flames=Visible(fire);
            var haze=Visible(smoke);
            Check(flames!=null && haze!=null,"critical damage missing");
            Check(flames.colors.Any(c=>c.r>220 && c.b<80),"missing hot flame colors");
            int Count() => (Visible(smoke)?.vertices.Length ?? 0) + (Visible(fire)?.vertices.Length ?? 0);
            int near=Count();
            var smokeBefore=haze.vertices.ToArray();
            var fireBefore=flames.vertices.ToArray();
            source.Render(0,false,facing);
            Check(smokeBefore.SequenceEqual(Visible(smoke).vertices) &&
                fireBefore.SequenceEqual(Visible(fire).vertices),"animation advanced while paused");
            source.Render(0,false,Quaternion.Euler(29,60,0));
            Check(!smokeBefore.SequenceEqual(Visible(smoke).vertices),"paused camera rotation left smoke edge-on");
            source.Render(0,false,facing);
            Check(smokeBefore.SequenceEqual(Visible(smoke).vertices) &&
                fireBefore.SequenceEqual(Visible(fire).vertices),"camera rotation advanced paused animation");
            source.Render(.19f,false,facing);
            Check(!smokeBefore.SequenceEqual(Visible(smoke).vertices),"smoke did not move on resume");
            source.Render(0,true,facing);
            int far=Count();
            Check(far>0 && far<near,"strategic view did not reduce geometry");
            source.Render(0,false,facing);
            Check(Count()==near,"zoom changed damage state");
            Single(180);
            Check(Visible(fire)==null && Visible(smoke)!=null,"repair did not stop the fire");
            Single(400);
            Empty("full repair retained damage");
            Single(10,"house",false);
            Check(Visible(smoke)!=null,"damaged foundation hidden");
            var game=new FordGameHost();
            game.CreateMatch(new MatchConfig { Mode=MatchMode.Base, InitialArmy=1, AiMask=0 });
            game.State.Units.Clear();
            var enemy=game.State.Buildings.First(s=>s.Kind=="base" && s.Side==1);
            enemy.Hp=enemy.MaxHp*.1;
            game.SpawnUnit(0,"scout",enemy.Pos);
            ObserveScene(game,source);
            source.Render(0,false,facing);
            Check(Visible(smoke)!=null && Visible(fire)!=null,"visible enemy building hidden");
            game.State.Units.Clear();
            ObserveScene(game,source);
            source.Render(0,false,facing);
            Check(game.IsExplored(0,enemy.Pos) && !game.IsVisible(0,enemy.Pos),"fog fixture");
            Empty("stale geometry after losing visibility");
            var trap=new SimBuilding { Side=1, Kind="trap", Hp=20, MaxHp=20, Pos=new Vec2(42,25) };
            game.State.Buildings.Add(trap);
            game.RefreshVision();
            var playerFog=game.State.ExploredBits.ToArray();
            var view=ObserveScene(game,source,0,true,true);
            source.Render(0,false,facing);
            Check(Visible(fire)!=null && !game.IsVisible(0,enemy.Pos) && playerFog.SequenceEqual(game.State.ExploredBits),
                "all-map spectator changes player fog");
            Check(view._mask.All(c=>c.r==255) && view._occupiedGround.Contains(FordMapSim.Index(enemy.Pos)) &&
                !view._occupiedGround.Contains(FordMapSim.Index(trap.Pos)), "full-map mask, footprints or trap leak");
            view.Observe(source);
            Check(view.uploads==1,"constant spectator mask reuploaded");
            view.SpectatorOmniscient=false;
            view._visualTick=-1;
            view.Observe(source);
            Check(view._mask[FordMapSim.Index(enemy.Pos)].r==73 &&
                !view._occupiedGround.Contains(FordMapSim.Index(enemy.Pos)), "hidden foundation or stale spectator mask");
            source.Render(0,false,facing);
            Empty("west spectator retained hidden effects after changing perspective");
            ObserveScene(game,source,1,true,false);
            source.Render(0,false,facing);
            Check(Visible(fire)!=null,"east spectator cannot see its own damage");
            Single(0);
            Empty("destroyed building still emitted");
            Single(1,"trap");
            Empty("trap became visible from smoke");
            Single(10,"wall");
            Check(Visible(fire)!=null && Visible(fire).colors.All(c=>c.r<220),"wall did not produce stone debris");
            Vector3[] Cracks()
            {
                var stone=Visible(fire);
                return stone.vertices.Where((p,i)=>stone.colors[i].r<50).ToArray();
            }
            var cracks=Cracks();
            Check(cracks.Any(v=>v.z>0) && cracks.Any(v=>v.z<0),"cracks missing on one wall face");
            b.Level=2;
            town.DamageAnchor.rotation=Quaternion.Euler(0,90,0);
            Single(10,"wall");
            float depth=cracks.Max(v=>v.z);
            Check(Cracks().Any(v=>v.x>depth) && Cracks().Any(v=>v.x< -depth),"rotated buttress cracks not on both faces");

            town.UsesHanModel=true;
            Single(10,"wall");
            Check(Cracks().Length==0,"floating cracks over a fractured stone wall");

            // Include off-origin anchors and many simultaneously damaged sites.
            source.BeginFrame();
            for(int i=0;i<250;i++)
            {
                var site=new SimBuilding { Kind="house", Id="b"+i, Ready=true, MaxHp=400, Hp=40 };
                source.Observe(site,Town(i*5));
            }
            source.Render(.2f,false,facing);
            int crowded=Count();
            Check(crowded<=250*far && crowded>0,"large battles exceeded strategic detail level");
            Check(Visible(smoke).vertices.Max(v=>v.x)>1240 && Visible(fire).vertices.Max(v=>v.x)>1240,
                "last damaged site omitted");
            source.Render(0,true,facing);
            Check(Count()<=crowded,"strategic view increased the vertex budget");
            source.SetView(box => box.center.x == 0);
            source.Render(0,false,facing);
            Check(Count()==near,"off-screen buildings consumed near-view detail");
            source.SetView(box => box.center.x > 2000);
            source.Render(0,false,facing);
            Empty("paused camera retained off-screen smoke");
            source.SetView(null);
            // Stress the hard limit beyond the capacity of 16-bit mesh indices.
            source.BeginFrame();
            for (int i=0;i<5000;i++) source.Observe(b,town);
            source.Render(.2f,false,facing);
            Check(Count()>=crowded,"geometry disappeared at the hard limit");
            Check(Mesh.All.Count==2,"damage should share two reusable meshes");
            source.Dispose();
            Check(Mesh.All.All(m=>m.destroyed),"mesh leak on scene teardown");
            Check(!fire.destroyed && !smoke.destroyed,"destroyed shared material");
            return $"PASS building damage: smoke, fire, walls, repair, pause, fog, 250 sites ({crowded} vertices), 5000-site budget, {near} close vs {far} strategic";
        }
    }
}
'@
$files = @(Get-ChildItem "$src/Simulation" -Recurse -Filter '*.cs' | ForEach-Object FullName)
$files += "$src/Presentation/Visuals/BuildingDamageEffects.cs"
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp9)
# Keep the production visibility guard and observation in their original order.
$scene = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText("$src/Presentation/Bootstrap/BattleScene.cs"), $parse)
$loop = $scene.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Expression.ToString() -eq 's.Buildings'
} | Select-Object -First 1
$visibility = $scene.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -in 'SceneBuildingVisible','UpdateVision'
}
$stub = $stub.Replace('/* scene visibility methods */', ($visibility -join [Environment]::NewLine))
$observation = @($loop.Statement.Statements | Where-Object { $_.ToString() -match 'SceneBuildingVisible|_damageEffects.*\.Observe' })
if ($observation.Count -ne 2) { throw 'BattleScene damage visibility hook missing' }
$stub = $stub.Replace('/* scene visibility and effect observation */',($observation -join [Environment]::NewLine))
$trees = @($files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_),$parse,$_)
})
$trees += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($stub,$parse,'DamageTest.cs')
$refs = @(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'ZhuluBuildingDamageTest', [Microsoft.CodeAnalysis.SyntaxTree[]]$trees,
    [Microsoft.CodeAnalysis.MetadataReference[]]$refs, $options)
$buffer = [IO.MemoryStream]::new()
try {
    $result = $compilation.Emit($buffer)
    if (!$result.Success) {
        $result.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object { $_.ToString() }
        throw 'Building damage compilation failed'
    }
    [void][Reflection.Assembly]::Load($buffer.ToArray())
} finally { $buffer.Dispose() }
[Zhulu.Presentation.DamageTest]::Run()
