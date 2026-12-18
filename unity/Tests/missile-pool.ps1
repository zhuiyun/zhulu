# Drive the actual Fire / AnimateEffects paths with lightweight scene objects.
$ErrorActionPreference = 'Stop'
$views = Get-Content "$PSScriptRoot/../Assets/Scripts/Presentation/Bootstrap/MissileViews.cs" -Raw
$probe = @'
namespace UnityEngine
{
    public struct Vector3
    {
        public static Vector3 up => default;
        public static Vector3 operator +(Vector3 a,Vector3 b) => default;
        public static Vector3 operator -(Vector3 a,Vector3 b) => default;
        public static Vector3 operator *(Vector3 v,float f) => default;
        public static float Distance(Vector3 a,Vector3 b) => 10;
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t) => default;
    }
    public struct Quaternion { public static Quaternion FromToRotation(Vector3 a,Vector3 b) => default; }
    public struct Color { public Color(float r,float g,float b,float a) {} }
    public static class Mathf
    {
        public static float Min(float x,float y) => System.Math.Min(x,y);
        public static float Max(float x,float y) => System.Math.Max(x,y);
        public static float Clamp(float x,float lo,float hi) => System.Math.Clamp(x,lo,hi);
    }
    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public void SetParent(Transform parent,bool world) {}
    }
    public class GameObject
    {
        public Transform transform = new();
        public bool activeSelf = true, destroyed;
        public string name;
        public GameObject(string label) { name=label; }
        public void SetActive(bool active) { activeSelf=active; }
        public T AddComponent<T>() where T:new() => new T();
    }
    public class LineRenderer
    {
        public object sharedMaterial;
        public bool useWorldSpace;
        public int positionCount;
        public float startWidth,endWidth;
        public Color startColor,endColor;
        public void SetPosition(int i,Vector3 p) {}
    }
}
namespace Zhulu.Simulation
{
    public enum Era { Industry }
    public enum UnitRole { Boat, Bow, Siege }
    public class SimUnit { public int Id; public long FiredAt; public string Kind; public UnitRole Role; public Vector3 AttackPoint; }
    public class FordGameHost
    {
        public const double StepSeconds=.1;
        public object Map;
        public FordGameHost State => this;
        public FordGameHost Config => this;
        public Era Era => Era.Industry;
        public readonly List<(string Kind, Vector3 Pos)> Buildings = new();
        public bool InSight=true;
        public bool IsVisible(int side,Vector3 p) => InSight;
    }
}
namespace Zhulu.Presentation
{
    class UnitVisualActor
    {
        internal GameObject gameObject = new("unit");
        public float PrepareMissile(SimUnit u,ref Vector3 start) => .2f;
        public bool Fall(float dt) => false;
        internal bool Cancelled;
        public void CancelFlight() => Cancelled=true;
    }
    static class EnvironmentPropPlacer { public static void NormalizeScale(GameObject model,float scale) {} }
    static class TerrainMeshBuilder
    {
        public static Vector3 SimToWorld(object map,Vector3 p,long tick,float y) => p;
        public static Vector3 WorldToSim(Vector3 p) => p;
    }
    public sealed partial class BattleBootstrap
    {
        private readonly GameObject _scene=new("scene"), Arrow=new("arrow"), RockShot=new("rock");
        private readonly object Markers=new();
        private BattleBootstrap Catalog => this;
        private readonly FordGameHost Host=new();
        private readonly Dictionary<int,UnitVisualActor> _actors=new() { [2]=new() };
        private const int PlayerSide=0, _visualTick=1;
        private int _detail;
        private bool SpectatorOmniscient, IsSpectating, IsLocalSpectator;
        private static GameObject Instantiate(GameObject prefab,Transform parent,bool world) => new(prefab.name);
        private static void Destroy(GameObject go) { go.destroyed=true; }
        private void Shoot(string kind) => Fire(new SimUnit { Id=kind=="breaker" ? 2 : 1, Kind=kind,
            Role=kind=="breaker" ? UnitRole.Siege : UnitRole.Bow, FiredAt=2 },default,2);
        private static void Check(bool ok,string why)
        {
            if (!ok) throw new System.Exception("Missile pool regression: "+why);
        }
        public void Test(int detail,int cap)
        {
            _detail=detail;
            for(int i=0;i<cap;i++) Shoot("crossbow");
            Shoot("breaker");
            Check(_flights.Count==cap && _flights.TrueForAll(f=>f.Flying && f.Model.name=="arrow"),
                "full volley must not evict active arrows");
            AnimateEffects(1,false);
            var first=_flights[0].Model;
            Shoot("crossbow");
            Check(_flights[0].Flying && first==_flights[0].Model,"matching arrow reuse");
            Shoot("breaker");
            var stone=_flights.Find(f=>f.Flying && f.Stone);
            Check(stone!=null && stone.Model.name=="rock" && !stone.Model.activeSelf,
                "a spent arrow pool must allow a delayed catapult shot");
            Shoot("bow");
            Check(_flights.Exists(f=>f.Flying && f.Trace!=null) && !first.destroyed && !stone.Model.destroyed,
                "tracer must not replace an active arrow or a pending launch");
            AnimateEffects(.21f,false);
            Check(stone.Model.activeSelf && _flights.Count==cap,"release and shared capacity");
            AnimateEffects(0,true);
            Check(_flights.TrueForAll(f=>!f.Flying && !f.Model.activeSelf),"strategic zoom");
            for(int i=0;i<cap;i++) Shoot("crossbow");
            Check(_flights.Count==cap && _flights.TrueForAll(f=>f.Flying && !f.Stone && f.Trace==null),
                "return to arrows after mixed projectiles");
            _detail=1;
            AnimateEffects(1,false);
            for(int i=0;i<cap+1;i++) Shoot("breaker");
            Check(_flights.Count==40 && _flights.TrueForAll(f=>f.Flying && f.Stone),"lowered quality cap");
            AnimateEffects(1,false);
            IsSpectating=true;
            Host.InSight=false;
            Shoot("bow");
            Check(!_flights.Exists(f=>f.Flying),"hidden missile target leaked");
            SpectatorOmniscient=true;
            Shoot("crossbow");
            AnimateEffects(.03f,false);
            Check(_flights.Exists(f=>f.Flying && f.Model.activeSelf),"all-map spectator missed remote flight");
            Shoot("breaker");
            var retired=new UnitVisualActor();
            _falling.Add(retired);
            ResetViewEffects();
            Check(_flights.TrueForAll(f=>!f.Flying && !f.Model.activeSelf) && _actors[2].Cancelled &&
                _falling.Count==0 && retired.gameObject.destroyed,"old camera effects survived perspective switch");
            SpectatorOmniscient=false;
            Host.InSight=true;
            Shoot("breaker");
            Host.InSight=false;
            AnimateEffects(.21f,false);
            Check(!_flights.Exists(f=>f.Flying), "queued release revealed an unseen target");
            IsLocalSpectator=SpectatorOmniscient=true;
            Host.Buildings.Add(("trap",default));
            Shoot("breaker");
            Check(!_flights.Exists(f=>f.Flying), "projectile revealed concealed trap");
        }
    }
}
'@
Add-Type -TypeDefinition ($views + "`n" + $probe) -CompilerOptions '/langversion:9'
foreach ($level in 1,2,3) {
    [Zhulu.Presentation.BattleBootstrap]::new().Test($level, @(40,90,160)[$level-1])
}
Write-Output 'PASS missile pool: capped volleys, delayed launches, tracer reuse, zoom and detail changes'
