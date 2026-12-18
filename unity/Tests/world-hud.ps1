using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
$scripts=Join-Path $PSScriptRoot '../Assets/Scripts'
function Members($file,$names) {
    $tree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/$file.cs"))
    foreach($node in $tree.GetRoot().DescendantNodes()) {
        if(($node -is [MethodDeclarationSyntax] -or $node -is [PropertyDeclarationSyntax]) -and $names -contains $node.Identifier.ValueText) { $node.ToString() }
    }
}
$controls=Members 'Bootstrap/WorldHud' @('WorldContext','WorldBuildPanel','AtlasAccepts','DoubleWorldTap','SelectWorldPawn')
$controls+=Members 'Bootstrap/WorldMenu' @('WorldFit','FrameHome','WorldFocus','FitWorld','ResizeAtlas','AtWorldOverview','StrategicView','ToggleWorldOverview','FocusWorldPoint','RememberWorldView','WorldPoint','GatherPoint','WorldMoveTarget')
$controls+=Members 'Bootstrap/RealmMenu' @('ClampAtlas','SetPreviewCell','ZoomAtlas','WorldNorth','WorldSouth','SelectAtlasPosition','BeginAtlasDrag','ContinueAtlasDrag','CancelAtlasInput','AtlasTouch','AtlasInput')
$project=Members 'Visuals/WorldAtlasView' @('Project')
$pick=Members 'Visuals/WorldPawnView' @('Pick','PickPawn')
$source=@'
#define ENABLE_INPUT_SYSTEM
using WorldPhase=UnityEngine.TouchPhase;
using WorldTouch=UnityEngine.Touch;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Zhulu.Simulation;
namespace UnityEngine {
    public enum TouchPhase { Began, Moved, Ended, Canceled }
    public struct Touch {
        public static List<Touch> activeTouches=new();
        public Vector2 screenPosition;
        public int touchId;
        public TouchPhase phase;
    }
    public static class GUIUtility { public static int hotControl; }
    public enum EventType { MouseDown, MouseDrag, MouseUp, ScrollWheel, Repaint, Used }
    public class Event {
        public static Event current;
        public EventType type;
        public Vector2 mousePosition,delta;
        public int button;
        public bool isMouse=>type==EventType.MouseDown || type==EventType.MouseDrag || type==EventType.MouseUp;
        public void Use()=>type=EventType.Used;
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b) {x=a;y=b;}
        public static Vector2 one=>new Vector2(1,1);
        public static float Distance(Vector2 a,Vector2 b)=>(float)Math.Sqrt((a-b).sqrMagnitude);
        public float sqrMagnitude=>x*x+y*y;
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new Vector2(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float b)=>new Vector2(a.x*b,a.y*b);
        public static Vector2 operator /(Vector2 a,float b)=>new Vector2(a.x/b,a.y/b);
        public static Vector2 Min(Vector2 a,Vector2 b)=>new Vector2(Math.Min(a.x,b.x),Math.Min(a.y,b.y));
        public static Vector2 Max(Vector2 a,Vector2 b)=>new Vector2(Math.Max(a.x,b.x),Math.Max(a.y,b.y));
    }
    public struct Rect {
        public float x,y,width,height;
        public Rect(float a,float b,float c,float d) {x=a;y=b;width=c;height=d;}
        public Vector2 center=>new Vector2(x+width/2,y+height/2);
        public static bool operator ==(Rect a,Rect b)=>a.x==b.x && a.y==b.y && a.width==b.width && a.height==b.height;
        public static bool operator !=(Rect a,Rect b)=>!(a==b);
        public override bool Equals(object o)=>o is Rect r && this==r;
        public override int GetHashCode()=>HashCode.Combine(x,y,width,height);
        public bool Contains(Vector2 p)=>p.x>=x && p.x<x+width && p.y>=y && p.y<y+height;
    }
    public static class Mathf {
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
        public static int Clamp(int a,int b,int c)=>Math.Clamp(a,b,c);
        public static int FloorToInt(float a)=>(int)Math.Floor(a);
        public static int RoundToInt(float a)=>(int)Math.Round(a);
    }
    public static class Time {public static double realtimeSinceStartupAsDouble;}
}
namespace Zhulu.Presentation {
    using UnityEngine;
    public class WorldHudProbe {
        RealmState _realm,_viewingRealm;
        class WorldAtlasView {
            const float Slope=.82f;
            public const float OverviewScale=1.25f;
            public Vector2 PreviewFoot(Vector2 point)=>point;
            public Vector2 GroundPoint(Vector2 point)=>point;
            public bool HitPreview(Vector2 point,Vector2 candidate,float scale)=>(point-candidate).sqrMagnitude<1;
            /* projection */
            readonly Dictionary<(int,int),float> heights=new();
            public void Load(byte[] bytes)
            {
                using var input=new BinaryReader(new GZipStream(new MemoryStream(bytes),CompressionMode.Decompress));
                input.ReadBytes(9);
                int sites=input.ReadUInt16();
                for(int i=0;i<sites;i++) input.ReadBytes(input.ReadByte()+8);
                input.ReadBytes(61*41*2);
                for(int i=0;i<2;i++) input.ReadBytes(input.ReadInt32());
                int n=input.ReadUInt16();
                for(int i=0;i<n;i++) heights[(input.ReadUInt16()*2,input.ReadUInt16()*2)]=input.ReadInt16()/256f;
            }
            public bool PawnVisible(int id)=>id!=3;
            public Vector2 SitePoint(Province c)=>Project(new Vector2(c.X,c.Y),c.Elevation);
            public Vector2 ResourcePoint(Province c,int i)
            {
                int x=c.ResourceXY[2*i],y=c.ResourceXY[2*i+1];
                return Project(new Vector2(x,y),heights[(x,y)]);
            }
        }
        WorldAtlasView _worldView=new WorldAtlasView();
        float W=1090,H=550,_cellSize=8;
        const float MaxWorldScale=120;
        Rect _worldViewport=new Rect(0,0,1090,550);
        Rect _worldFrame;
        Vector2 _atlasCenter,_candidate,_returnFocus,_initialCenter,_pointerStart,_previewAnchor;
        float _returnScale,_atlasDistance;
        int _atlasFinger;
        bool _moving,_dragPreview,_grabbed,_atlasPinch,_atlasUiGesture;
        string _worldBlueprint="base";
        static Vector2 AtlasPointer(Vector2 p)=>p; // Pixel mapping exercised by fullscreen.ps1.
        Vector2 _atlasMid;
        int _orders;
        void SelectWorldPosition(Vector2 p) { _orders++; }
        void InspectLand(int i) {throw new Exception("world tap leaked to old map");}
        int _worldPawn=-1,_worldWorker=-1,_worldBuilding=-1,_lastWorldTap=-1,_lastWorldTapClass=-1;
        double _lastWorldTapAt=-10;
        bool _worldBuildOpen,_placingCapital,_worldSiteSelected;
        string _notice;
        List<int> _worldSelectedPawns=new(),_worldSelectedBuildings=new();
        void SelectCue() {}
        struct Hit {public int Id; public Rect Bounds,Body;}
        bool _placing;
        List<Hit> _pawnHits=new(),_buildingHits=new(),_siteHits=new(),_resourceHits=new(),_campLabels=new(),_resourceLabels=new();
        /* controls */
        /* pick */
        static void Check(bool ok,string why) {if(!ok) throw new Exception(why);}
        void CheckEdges(int width,int height)
        {
            Check(_realm.Width==width && _realm.WorldHeight==height,"wrong campaign bounds");
            _viewingRealm=_realm;
            _placingCapital=false;
            foreach(var dim in new[]{new Vector2(1090,550),new Vector2(1700,490),new Vector2(920,1620),new Vector2(920,490)})
            {
                W=dim.x; H=dim.y;
                var viewport=new Rect(-96,-20,W+144,H+44);
                ResizeAtlas(viewport);
                _cellSize=8; WorldFocus=new Vector2(200,400);
                ToggleWorldOverview();
                var focus=_worldFrame.center;
                Vector2 Pixel(Vector2 p)=>viewport.center+(p-_atlasCenter)*_cellSize;
                Check(AtWorldOverview && StrategicView,"full map not active");
                Check((Pixel(new Vector2(width/2,height/2))-focus).sqrMagnitude<.001f,"full map not centered");
                var topLeft=Pixel(new Vector2(-12,-56)); var bottomRight=Pixel(new Vector2(width+12,height+56));
                Check(topLeft.x>=7.99f && topLeft.y>=73.99f && bottomRight.x<=W-7.99f && bottomRight.y<=H-7.99f,"map or northern relief cropped");
                Check(topLeft.x<8.01f || topLeft.y<74.01f,"overview too small");
                SelectAtlasPosition(viewport,Pixel(new Vector2(-10,500)));
                Check(AtWorldOverview,"tap outside map accepted");
                ToggleWorldOverview();
                Check(Math.Abs(_cellSize-8)<.0001f && (WorldFocus-new Vector2(200,400)).sqrMagnitude<.001f,"previous camera not restored");
                foreach(float x in new[]{0f,width*.1f,width*.7f,(float)width})
                foreach(float y in new[]{0f,height*.5f,(float)height})
                {
                    var target=new Vector2(x,y);
                    ToggleWorldOverview();
                    var finger=Pixel(target);
                    ZoomAtlas(1.25f,finger-viewport.center); ClampAtlas();
                    Check((Pixel(target)-finger).sqrMagnitude<.001f,"pointer anchor moved after zooming into overview");
                    ZoomAtlas(.001f,finger-viewport.center); ClampAtlas();
                    Check(AtWorldOverview,"pinch cannot reach overview");
                    SelectAtlasPosition(viewport,Pixel(target));
                    Check(!StrategicView && (Pixel(target)-focus).sqrMagnitude<.001f,$"tap to focus missed ({target.x},{target.y}) point {WorldFocus.x},{WorldFocus.y} scale {_cellSize} dim {W},{H}");
                    foreach(float zoom in new[]{WorldFit,WorldFit*1.1f,WorldFit*2,8f,120f})
                    {
                        _cellSize=zoom;
                        WorldFocus=new Vector2(width/2,height/2);
                        var origin=WorldFocus;
                        BeginAtlasDrag(viewport,focus);
                        ContinueAtlasDrag(viewport,focus+(origin-target)*zoom);
                        ClampAtlas(); CancelAtlasInput(); ClampAtlas();
                        Check((WorldFocus-target).sqrMagnitude<.001f,"drag locked an axis or snapped off target");
                        BeginAtlasDrag(viewport,focus);
                        ContinueAtlasDrag(viewport,focus+new Vector2(-500000,500000));
                        ClampAtlas();
                        Check(_moving && !_dragPreview && Math.Abs(WorldFocus.x-width)<.001f && Math.Abs(WorldFocus.y)<.001f,"drag crossed map boundary");
                        CancelAtlasInput();
                    }
                }
            }
            SetPreviewCell(new Vector2(width+7,height+8));
            Check(_candidate.x==width-1 && _candidate.y==height-1,"preview truncated or out of bounds");
            SetPreviewCell(new Vector2(-5,-7));
            Check(_candidate.sqrMagnitude==0,"negative preview coordinates");
            var goal=new Vector2(width-12,height-18);
            Check((WorldMoveTarget(goal,0,1)-goal).sqrMagnitude<.001f,"march to far corner clipped");
            var edge=WorldMoveTarget(new Vector2(width,height),7,8);
            Check(edge.x<width && edge.y<height && edge.x>width-1 && edge.y>height-1,"formation escaped map");
            _cellSize=8; _atlasCenter=goal-new Vector2(190,90);
            var pointer=new Vector2(154,108);
            var before=_atlasCenter+pointer/_cellSize;
            ZoomAtlas(1.75f,pointer); ClampAtlas();
            Check((_atlasCenter+pointer/_cellSize-before).sqrMagnitude<.001f,"pinch anchor shifted");
        }
        void CheckGestures()
        {
            W=1100; H=540;
            _placingCapital=false;
            ResizeAtlas(new Rect(-50,-15,1160,590));
            CancelAtlasInput();
            _cellSize=8;
            var start=_worldFrame.center;
            WorldFocus=new Vector2(520,650);
            var first=WorldFocus;
            void Mouse(EventType type,Vector2 at,float wheel=0)
            {
                Event.current=new Event { type=type,mousePosition=at,delta=new Vector2(0,wheel) };
                AtlasInput(_worldViewport);
            }
            void Finger(WorldPhase phase,Vector2 a,Vector2? b=null)
            {
                Event.current=new Event {type=EventType.Repaint};
                Touch.activeTouches.Clear();
                Touch.activeTouches.Add(new Touch {touchId=1,phase=phase,screenPosition=a});
                if(b.HasValue) Touch.activeTouches.Add(new Touch {touchId=2,phase=phase,screenPosition=b.Value});
                AtlasInput(_worldViewport);
            }
            void Release()
            {
                Touch.activeTouches.Clear();
                Mouse(EventType.Repaint,start);
            }
            Check(_orders==0,"strategic tap issued an order");
            GUIUtility.hotControl=51;
            Finger(WorldPhase.Began,new Vector2(W-25,23));
            Mouse(EventType.MouseDrag,start);
            Check(Event.current.type==EventType.MouseDrag,"atlas stole a pressed button's drag");
            Mouse(EventType.MouseUp,start);
            Check(Event.current.type==EventType.MouseUp && _orders==0,"atlas stole the button release");
            GUIUtility.hotControl=0;
            Release();
            Mouse(EventType.MouseDown,start); Mouse(EventType.MouseUp,start);
            Check(_orders==1,"ordinary click suppressed");
            var delta=new Vector2(160,-64);
            Mouse(EventType.MouseDown,start);
            Mouse(EventType.MouseDrag,start+delta); Mouse(EventType.MouseUp,start+delta);
            Check((WorldFocus-(first-delta/8)).sqrMagnitude<.0001f && _orders==1,"mouse drag issued an order");
            Finger(WorldPhase.Began,start+delta);
            Finger(WorldPhase.Moved,start); Finger(WorldPhase.Ended,start); Release();
            Check((WorldFocus-first).sqrMagnitude<.0001f && _orders==1,"one-finger drag issued an order");
            Finger(WorldPhase.Began,start); Finger(WorldPhase.Ended,start); Release();
            Check(_orders==2,"ordinary tap suppressed");
            var span=new Vector2(70,0);
            var mid=start+new Vector2(50,40);
            var shift=new Vector2(18,-15);
            var anchor=_atlasCenter+(mid-_worldViewport.center)/_cellSize;
            Finger(WorldPhase.Began,mid-span,mid+span);
            Finger(WorldPhase.Moved,mid+shift-span*2,mid+shift+span*2);
            Check(Math.Abs(_cellSize-16)<.0001f &&
                (_atlasCenter+(mid+shift-_worldViewport.center)/_cellSize-anchor).sqrMagnitude<.0001f,
                "two-finger pinch drift");
            Finger(WorldPhase.Ended,mid+shift-span*2); Release();
            Check(_orders==2,"last pinch contact became a tap");
            _placingCapital=true;
            _candidate=WorldFocus;
            var keep=_candidate;
            ToggleWorldOverview();
            Mouse(EventType.MouseDown,start); Mouse(EventType.MouseDrag,start+delta); Mouse(EventType.MouseUp,start+delta);
            Check(AtWorldOverview && (_candidate-keep).sqrMagnitude==0 && _orders==2 &&
                (WorldFocus-new Vector2(1200,800)+delta/_cellSize).sqrMagnitude<.001f,"overview drag moved blueprint");
            Mouse(EventType.ScrollWheel,start,1);
            Check((WorldFocus-new Vector2(1200,800)).sqrMagnitude<.001f,"zoom-out failed to re-centre");
            ToggleWorldOverview();
            Check((WorldFocus-keep).sqrMagnitude<.0001f && _placingCapital && _orders==2,"return lost construction preview");
            Mouse(EventType.MouseDown,start); Mouse(EventType.MouseDrag,start+delta); Mouse(EventType.MouseUp,start+delta);
            Check((WorldFocus-keep).sqrMagnitude<.0001f && (_candidate-keep).sqrMagnitude>4 && _orders==2,"drag did not move preview exclusively");
            _placingCapital=false;
        }
        void CheckOpening()
        {
            var c=_realm.Cells[_realm.Local.Capital];
            foreach(var dim in new[]{new Vector2(920,490),new Vector2(1400,520),new Vector2(920,770)})
            foreach(var placing in new[]{false,true}) {
                W=dim.x; H=dim.y; _placingCapital=placing;
                _viewingRealm=_realm;
                ResizeAtlas(new Rect(-70,-12,W+96,H+56));
                FrameHome(c);
                Vector2 Pixel(Vector2 point)=>_worldViewport.center+(point-_atlasCenter)*_cellSize;
                var center=Pixel(WorldPoint(c));
                float radius=(_realm.FoundRadius+.5f)*_cellSize;
                Check(center.x-radius>=0 && center.x+radius<W && center.y-radius>70 &&
                      center.y+radius<H-(placing?80:0),"build area behind HUD");
                for(int j=0;j<3;j++) {
                    var point=Pixel(GatherPoint(c,j));
                    Check(AtlasAccepts(_worldViewport,point) && point.x>24 && point.x<W-24 &&
                          point.y>96 && point.y<H-(placing?80:0),$"resource {j} hidden at {point.x},{point.y} seed={_realm.LayoutIndex} safe={W}x{H} placing={placing}");
                }
                Check(!AtlasAccepts(_worldViewport,new Vector2(-40,100)) &&
                      !AtlasAccepts(_worldViewport,new Vector2(100,H+8)),"unsafe edge accepted a command");
            }
        }
        public static void Run(byte[] map,byte[] overview) {
            var t=new WorldHudProbe();
            t._worldView.Load(overview);
            t._realm=RealmState.CreateWorld(0,RealmState.CampaignWorld,0,0,1,map); t._realm.EnableDirectControl();
            Time.realtimeSinceStartupAsDouble=10;
            t.SelectWorldPawn(0);
            Check(t._worldSelectedPawns.Count==1 && t._worldWorker==0,"single click selects one farmer");
            Time.realtimeSinceStartupAsDouble=10.25;
            t.SelectWorldPawn(0);
            Check(t._worldSelectedPawns.Count==3 && !t._worldSelectedPawns.Contains(4) && !t._worldSelectedPawns.Contains(3),"double click includes wrong type or invisible unit");
            Time.realtimeSinceStartupAsDouble=11;
            t.SelectWorldPawn(4);
            Check(t._worldSelectedPawns.Count==1 && t._worldWorker==-1,"scout not independently selectable");
            Time.realtimeSinceStartupAsDouble=11.6;
            t.SelectWorldPawn(4);
            Check(t._worldSelectedPawns.Count==1,"slow repeat treated as double click");
            Check(t.AtlasAccepts(t._worldViewport,new Vector2(1000,300)),"removed right panel still consumes touches");
            Check(!t.AtlasAccepts(t._worldViewport,new Vector2(100,30)),"top HUD leaks taps");
            Check(t.AtlasAccepts(t._worldViewport,t.WorldContext.center),"selected unit still blocks the removed bottom bar");
            t._worldSiteSelected=true;
            Check(!t.AtlasAccepts(t._worldViewport,t.WorldContext.center),"building actions leak taps");
            t._worldSiteSelected=false;
            t._worldPawn=-1;
            Check(t.AtlasAccepts(t._worldViewport,t.WorldContext.center),"hidden actions still block map");
            t._worldBuildOpen=true;
            Check(!t.AtlasAccepts(t._worldViewport,new Vector2(10,200)),"modal construction menu issues world orders");
            var hits=new List<Hit>{new Hit{Id=1,Bounds=new Rect(10,10,42,70)},new Hit{Id=2,Bounds=new Rect(35,10,42,70)}};
            Check(Pick(hits,new Vector2(45,40))==2,"overlapping bodies choose wrong nearest center");
            Check(Pick(hits,new Vector2(11,11))==1 && Pick(hits,new Vector2(2,2))==-1,"body or empty hit mismatch");
            t._pawnHits.Add(new Hit{Id=4,Body=new Rect(0,0,10,10),Bounds=new Rect(0,0,42,42)});
            t._siteHits.Add(new Hit{Id=9,Body=new Rect(20,15,50,50),Bounds=new Rect(20,15,50,50)});
            Check(t.PickPawn(new Vector2(25,25))==-1,"farmer padded hit steals a visible main city tap");
            Check(t.PickPawn(new Vector2(4,4))==4,"actual farmer body is not selectable");
            t._worldBuildOpen=false;
            t.CheckEdges(2400,1600);
            t.CheckGestures();
            t._orders=0;
            for(uint seed=0;seed<12;seed++) {
                t._realm=RealmState.CreateWorld(seed,RealmState.CampaignWorld,0,0,1,map);
                t.CheckOpening();
            }
            t._realm=new RealmState {Sandbox=true,WorldIndex=RealmState.CampaignWorld,Width=1200,FoundRadius=5,WorldDistanceScale=5};
            t.CheckEdges(1200,800);
            Check(t._orders==0,"legacy overview tap issued an order");
        }
    }
}
'@
$source=$source.Replace('/* controls */',($controls -join "`n")).Replace('/* pick */',($pick -join "`n")).Replace('/* projection */',$project)
$files=@((Get-ChildItem "$scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$trees=@($files|ForEach-Object { [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_)) })
$trees+=[CSharpSyntaxTree]::ParseText($source)
$refs=@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('WorldHudProbe',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,[Microsoft.CodeAnalysis.MetadataReference[]]$refs,$options)
$buffer=[IO.MemoryStream]::new(); $result=$compiler.Emit($buffer)
if (!$result.Success) { $result.Diagnostics|Where-Object Severity -eq 'Error'|ForEach-Object {$_.ToString()}; throw 'world HUD compilation failed' }
[void][Reflection.Assembly]::Load($buffer.ToArray()); $buffer.Dispose()
[Zhulu.Presentation.WorldHudProbe]::Run([IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/Map4.bytes"),
    [IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/Stream/Overview4.bytes"))
Write-Host 'PASS picking, HUD input, 72 opening and placement views, 480 new/legacy drag destinations, pointer, touch, pinch, safe full map and march bounds'
