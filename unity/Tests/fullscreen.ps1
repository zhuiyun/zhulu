# Run with pwsh -NoProfile -File unity/Tests/fullscreen.ps1
# Feed synthetic screen reports through the shipped layout, GUI transforms and touch handlers.
# This tests geometry in pixels, not the device OS or Unity's native input/rendering backend.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Presentation'
$layout = Get-Content -LiteralPath "$root/UI/ScreenLayout.cs" -Raw
function Get-ScriptMembers([string]$file) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$root/$file.cs"))
    $result = @{}
    foreach ($node in $tree.GetRoot().DescendantNodes()) {
        if ($node -is [MethodDeclarationSyntax] -or $node -is [PropertyDeclarationSyntax] -or
            $node -is [EnumDeclarationSyntax] -or $node -is [StructDeclarationSyntax]) {
            $result[$node.Identifier.ValueText] = $node
        } elseif ($node -is [FieldDeclarationSyntax]) {
            $result[$node.Declaration.Variables[0].Identifier.ValueText] = $node
        }
    }
    return $result
}
function Get-GuiTransform($method) {
    foreach ($s in $method.Body.Statements) {
        if ($s -is [ExpressionStatementSyntax] -and [string]$s.Expression.Left -eq 'GUI.matrix') { return $s.ToString() }
    }
    throw 'No GUI.matrix assignment found in OnGUI'
}
$menu = Get-ScriptMembers 'Bootstrap/GameMenu'
$realm = Get-ScriptMembers 'Bootstrap/RealmMenu'
$atlas = Get-ScriptMembers 'Visuals/WorldAtlasView'
$world = Get-ScriptMembers 'Bootstrap/WorldMenu'
$battle = Get-ScriptMembers 'UI/BattleHud'
$gestures = Get-ScriptMembers 'Input/RtsGestures'
$controller = Get-ScriptMembers 'Input/RtsInputController'
$build = Get-ScriptMembers 'Input/Construction'
$types = Get-ScriptMembers '../Simulation/Core/SimTypes'
$handlers = @(
    $atlas.AtlasBearing, $realm.AtlasPointer, $world.ResizeAtlas, $world.FitWorld, $world.WorldFit, $world.WorldFocus, $world.AtWorldOverview, $world.MaxWorldScale, $battle.HudHit,
    $types.Vec2, $controller.Plan, $gestures.Motion, $controller.HasBuildPreview,
    $build.LinearSite, $build.PreviewCount, $build.PreviewPoint,
    $gestures.Ui, $gestures.ScreenPoint, $gestures.Begin, $gestures.CancelPointer, $gestures.Update
)
$source = @'
namespace UnityEngine
{
    using System;
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float w,float h) { this.x=x; this.y=y; width=w; height=h; }
        public float xMin=>x;
        public float yMin=>y;
        public float xMax=>x+width;
        public float yMax=>y+height;
        public Vector2 center=>new Vector2(x+width/2,y+height/2);
        public static Rect MinMaxRect(float x,float y,float r,float t)=>new Rect(x,y,r-x,t-y);
        public bool Contains(Vector2 p)=>p.x>=x && p.x<xMax && p.y>=y && p.y<yMax;
        public static bool operator ==(Rect a,Rect b)=>a.x==b.x && a.y==b.y && a.width==b.width && a.height==b.height;
        public static bool operator !=(Rect a,Rect b)=>!(a==b);
        public override bool Equals(object o)=>o is Rect b && this==b;
        public override int GetHashCode()=>HashCode.Combine(x,y,width,height);
        public override string ToString()=>$"({x},{y})-({xMax},{yMax})";
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new Vector2(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y);
        public static Vector2 operator /(Vector2 a,float b)=>new Vector2(a.x/b,a.y/b);
        public static implicit operator Vector2(Vector3 p)=>new Vector2(p.x,p.y);
    }
    public struct Vector3
    {
        public float x,y;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; }
    }
    public struct Quaternion { public static Quaternion identity=>default; }
    // The GUI transforms here only use translation and axis-aligned scale.
    public struct Matrix4x4
    {
        float x,y,sx,sy;
        public static Matrix4x4 TRS(Vector3 p,Quaternion q,Vector3 s)=>new Matrix4x4{x=p.x,y=p.y,sx=s.x,sy=s.y};
        public Matrix4x4 inverse=>new Matrix4x4{x=-x/sx,y=-y/sy,sx=1/sx,sy=1/sy};
        public Vector3 MultiplyPoint3x4(Vector3 p)=>new Vector3(x+p.x*sx,y+p.y*sy,0);
    }
    public static class GUI { public static Matrix4x4 matrix; }
    public static class Mathf
    {
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
        public static float Ceil(float x)=>(float)Math.Ceiling(x);
    }
    public enum ScreenOrientation { LandscapeLeft, LandscapeRight }
    public static class Application { public static bool isMobilePlatform; }
    public static class Time { public static int frameCount; public static float unscaledTime; }
    public static class Screen
    {
        public static int width,height,reads;
        public static ScreenOrientation orientation;
        public static Rect safeArea;
        public static Rect[] holes;
        public static Rect[] cutouts { get { reads++; return holes; } }
    }
}
namespace Zhulu.Presentation
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;
    public class FullscreenProbe
    {
        class Realm { public bool Sandbox=>true; public int Width=>2400; public int WorldHeight=>1600; }
        readonly Realm _realm=new Realm();
        Realm _viewingRealm;
        Rect _worldViewport,_worldFrame;
        float _cellSize=8, W,H,_returnScale;
        Vector2 _atlasCenter;
        AtlasBearing MapBearing=>default;
        static class Camera { public static object main=>null; }
        object MainCamera;
        bool Active=>true;
        bool IsSpectating=>false;
        object Host=>null;
        object _oldHost;
        FullscreenProbe Bootstrap=>this;
        void ResetBattle() {}
        void RefreshSelection() {}
        // The command deck itself runs in hud.ps1. Model an active drag here
        // so a safe-area revision must cancel it before the new hit map is used.
        bool _deckWheel;
        readonly List<int> _dragMembers = new List<int>();
        void DeckBegin(string key) { _dragMembers.Add(1); }
        void CancelFrontPeek() {}
        void UpdateDeckFronts() {}
        void UpdateTactics() {}
        int _cases,_screenRevision=-1,_finger;
        bool _multi,_pinching;
        Rect _safe;
        float _scale,_width,_height;
        enum Panel { None }
        readonly List<(Rect Rect,string Key)> _buttons = new List<(Rect,string)>();
        readonly List<int> _trace = new List<int>();
        Motion _motion;
        Panel _panel = Panel.None;
        Plan _plan = Plan.Direct;
        Vector2 _start,_at,_sample;
        bool _touch,_right,_add;
        float _pressedAt;
        string _pressed;
        int _origin;
        // Flat ground isolates safe-area mapping from the camera projection.
        bool _hasPlot,_draggingSite;
        string _blueprint;
        Vec2 _plot,_wallAnchor;
        Vec2? _lineStart;
        Vec2[] _previewSites;
        bool Ground(Vector2 p,out Vec2 point) { point=new Vec2(p.x,p.y); return true; }
        bool GrabSite(Vector2 p)=>false;
        void EndPlan() {}
        class Pick { public int Id=>0; public Pick Unit=>null; }
        Pick Nearest(Vector2 p,bool flag)=>new Pick();
        bool Friendly(Pick unit)=>false;
        /* handlers */

        static void Check(bool ok,string why)
        {
            if (!ok) throw new Exception($"{Screen.width}x{Screen.height} {Screen.orientation}: {why}");
        }
        static bool Near(float a,float b)=>Math.Abs(a-b)<.01f;
        static bool Near(Vector2 a,Vector2 b)=>Near(a.x,b.x) && Near(a.y,b.y);
        static Vector2 ToScreen(Vector2 p)
        {
            var g=GUI.matrix.MultiplyPoint3x4(new Vector3(p.x,p.y,0));
            return new Vector2(g.x,Screen.height-g.y);
        }
        static void CheckCorners(Rect safe,float w,float h)
        {
            Check(Near(ToScreen(new Vector2(0,0)),new Vector2(safe.x,safe.yMax)) &&
                  Near(ToScreen(new Vector2(w,h)),new Vector2(safe.xMax,safe.y)), $"GUI outside {safe}");
        }

        void RunCase(string name,int w,int h,Rect os,Rect expected,bool mobile=true,
            ScreenOrientation orientation=ScreenOrientation.LandscapeLeft,params Rect[] holes)
        {
            _cases++;
            Screen.width=w; Screen.height=h; Screen.safeArea=os; Screen.orientation=orientation;
            Screen.holes=holes; Application.isMobilePlatform=mobile;
            Time.frameCount++;
            Rect safe=ScreenLayout.Current;
            Check(safe==expected,$"{name}: expected {expected}, got {safe}");
            Check(safe==ScreenLayout.Resolve(w,h,os,holes,mobile),$"{name}: stale insets");
            int reads=Screen.reads;
            for (int i=0;i<5;i++) Check(ScreenLayout.Current==safe,$"{name}: layout changed within frame");
            Check(Screen.reads==reads,$"{name}: repeated cutout allocation");

            float scale=ScreenLayout.MenuScale(safe), width=safe.width/scale, height=safe.height/scale;
            Check(width>=919.99f && height>=489.99f && (Near(width,920) || Near(height,490)), "menu scale");
            /* menu transform */
            CheckCorners(safe,width,height);
            Rect worldView=ScreenLayout.WorldViewport(safe,scale,w,h);
            Check(Near(ToScreen(new Vector2(worldView.x,worldView.y)),new Vector2(0,h)) &&
                  Near(ToScreen(new Vector2(worldView.xMax,worldView.yMax)),new Vector2(w,0)),
                  $"{name}: world does not fill the physical window");
            Rect view=ScreenLayout.AtlasViewport(width,height);
            Check(view.width>=529 && view.height>=335.99f && view.x>=0 && view.y>=53 &&
                  view.xMax<=width-348 && view.yMax<=height-49, "atlas overlaps controls");
            foreach (var p in new[]{view.center,new Vector2(view.x+1,view.y+1),new Vector2(view.xMax-1,view.yMax-1)})
                Check(Near(AtlasPointer(ToScreen(p)),p),$"{name}: atlas tap shifted");

            // Carry an active gesture and a hot button across each orientation/size change.
            _motion=Motion.Hud;
            _finger=4;
            _pinching=_multi=true;
            _buttons.Add((default,"stale"));
            _deckWheel=true;
            _dragMembers.Add(1);
            Update();
            Check(_motion==Motion.Idle && _finger<0 && !_multi && !_pinching && _buttons.Count==0 && !_deckWheel && _dragMembers.Count==0,
                  $"{name}: stale input after resize");
            Check(_safe==safe && _screenRevision==ScreenLayout.Revision,$"{name}: stale battle layout");
            width=_width; height=_height;
            Check(width>=689.99f && height>=389.99f && (Near(width,690) || Near(height,390)), "HUD scale");
            /* battle transform */
            CheckCorners(safe,width,height);
            foreach (var r in new[]{new Rect(9,8,53,42),new Rect(width-64,8,55,42),new Rect(width-65,height-55,53,45)})
            {
                _buttons.Add((r,"tap"));
                Vector2 pos=ToScreen(r.center);
                Check(safe.Contains(pos) && Near(ScreenPoint(r.center),pos) && Near(Ui(pos),r.center),$"{name}: HUD hit shifted");
                _motion=Motion.Idle;
                Begin(pos,true);
                Check(_motion==Motion.Hud && _pressed=="tap",$"{name}: HUD hit fell through");
            }
            _motion=Motion.Idle;
            Begin(safe.center,true);
            Check(_motion==Motion.Pending,$"{name}: center ground tap lost");
            Time.frameCount++;
            Update();
            Check(_motion==Motion.Pending && _buttons.Count==3 && Screen.reads==reads,
                $"{name}: unchanged frame reset gesture or re-queried cutouts");
            _plan=Plan.Build;
            foreach (string kind in new[]{"wall","palisade"})
            {
                _blueprint=kind;
                _lineStart=null;
                _hasPlot=false;
                _draggingSite=true;
                Begin(safe.center,true);
                var anchor=new Vec2(width/2,height/2);
                Check(_motion==Motion.Place && !_draggingSite && Vec2.Distance(_wallAnchor,anchor)<.01,
                      $"{name}: {kind} start shifted");
                _hasPlot=true;
                _lineStart=_wallAnchor;
                _plot=new Vec2(width/2+40,height/2);
                _previewSites=new[]{new Vec2(width/2+36,height/2)};
                Begin(ToScreen(new Vector2(width/2+36,height/2)),true);
                Check(_motion==Motion.Place && _wallAnchor.Equals(_lineStart.Value),
                      $"{name}: {kind} endpoint lost original anchor");
                Begin(ToScreen(_buttons[0].Rect.center),true);
                Check(_motion==Motion.Hud,$"{name}: {kind} swallowed HUD tap");
            }
            foreach (var p in new[]{new Vector2(safe.x-1,safe.center.y),new Vector2(safe.xMax+1,safe.center.y),
                                    new Vector2(safe.center.x,safe.y-1),new Vector2(safe.center.x,safe.yMax+1)})
            {
                foreach (var plan in new[]{Plan.Build,Plan.Direct})
                {
                    _plan=plan;
                    _motion=Motion.Idle;
                    Begin(p,true);
                    Check(_motion==Motion.Idle,$"{name}: unsafe {plan} tap issued an order");
                }
            }
            _plan=Plan.Direct;
            _hasPlot=false;
        }

        void CheckZoom(Rect closed,Rect open)
        {
            _viewingRealm=_realm;
            void Resize(Rect v,float width,float height) { W=width; H=height; ResizeAtlas(v); }
            Resize(closed,1020,490);
            _cellSize=WorldFit;
            WorldFocus=new Vector2(1200,800);
            Resize(open,920,805);
            Check(Near(_cellSize,WorldFit) && Near(WorldFocus.x,1200) && Near(WorldFocus.y,800),"overview no longer fits after unfolding");
            _cellSize=16;
            WorldFocus=new Vector2(372,900);
            _returnScale=14;
            Resize(closed,1020,490);
            Check(_cellSize>WorldFit && _cellSize<16 && Near(WorldFocus.x,372) && Near(WorldFocus.y,900),"zoom lost after folding");
            Resize(open,920,805);
            Check(Near(_cellSize,16) && Near(_returnScale,14) && Near(WorldFocus.x,372) && Near(WorldFocus.y,900),"zoom drift after reopening");
        }

        public static void Run()
        {
            var t=new FullscreenProbe();
            var left=ScreenOrientation.LandscapeLeft;
            var right=ScreenOrientation.LandscapeRight;
            var wide=new Rect(0,0,2400,1080);
            Check(ScreenLayout.Resolve(0,1080,default,null,true)==default,"zero-width startup window");
            t.RunCase("desktop",1280,720,default,new Rect(0,0,1280,720),false);
            t.RunCase("small phone",854,480,default,Rect.MinMaxRect(17,22,837,474));
            t.RunCase("invalid insets",1920,1080,new Rect(float.NaN,0,250,260),Rect.MinMaxRect(38,49,1882,1066));
            t.RunCase("oversize insets",1920,1080,new Rect(-80,54,2100,1100),Rect.MinMaxRect(38,54,1882,1066));
            t.RunCase("16:9",1920,1080,default,Rect.MinMaxRect(38,49,1882,1066));
            t.RunCase("20:9",2400,1080,wide,Rect.MinMaxRect(38,49,2362,1066));
            t.RunCase("rotate equal insets",2400,1080,wide,Rect.MinMaxRect(38,49,2362,1066),true,right);
            t.RunCase("rotate back",2400,1080,wide,Rect.MinMaxRect(38,49,2362,1066));
            t.RunCase("left notch",2400,1080,wide,Rect.MinMaxRect(112,49,2362,1066),true,right,new Rect(0,401,112,278));
            t.RunCase("right notch",2400,1080,wide,Rect.MinMaxRect(38,49,2288,1066),true,left,new Rect(2288,401,112,278));
            t.RunCase("left camera",2400,1080,wide,Rect.MinMaxRect(94,49,2362,1066),true,right,new Rect(34,856,60,60));
            t.RunCase("right camera",2400,1080,wide,Rect.MinMaxRect(38,49,2306,1066),true,left,new Rect(2306,164,60,60));
            var bar=Rect.MinMaxRect(0,97,2400,1044);
            t.RunCase("navigation bar",2400,1080,bar,Rect.MinMaxRect(38,97,2362,1044));
            t.RunCase("side navigation",2400,1080,new Rect(0,0,2280,1080),Rect.MinMaxRect(38,49,2280,1066));
            var reported=Rect.MinMaxRect(136,65,2264,1060);
            t.RunCase("reported insets",2400,1080,reported,reported,true,left,new Rect(0,396,92,288));
            t.RunCase("ultrawide",3440,1440,default,Rect.MinMaxRect(51,65,3389,1422));
            t.RunCase("tablet",2048,1536,default,Rect.MinMaxRect(54,70,1994,1516));
            t.RunCase("unfolded",2208,1768,default,Rect.MinMaxRect(62,80,2146,1745));
            t.RunCase("hinge",2480,1800,default,Rect.MinMaxRect(1130,81,2417,1777),true,left,new Rect(1100,0,30,1800));
            t.RunCase("dual cutout",2560,1080,default,Rect.MinMaxRect(120,49,2460,1066),true,left,
                      new Rect(0,420,120,240),new Rect(2460,440,100,200));
            t.CheckZoom(new Rect(-95,-7,1120,530),new Rect(-640,-20,1580,866));
            Console.WriteLine($"PASS {t._cases} fullscreen cases, orientation changes, atlas and battle touch mapping (Unity stand-ins)");
        }
    }
}
'@
$source = $source.Replace('/* handlers */',($handlers -join "`n")).
    Replace('/* menu transform */',(Get-GuiTransform $menu.OnGUI)).
    Replace('/* battle transform */',(Get-GuiTransform $battle.OnGUI))
Add-Type -TypeDefinition "$layout`n$source"
[Zhulu.Presentation.FullscreenProbe]::Run()
