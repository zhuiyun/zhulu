using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
param([switch]$Mac)
$ErrorActionPreference='Stop'
$scripts=Join-Path $PSScriptRoot '../Assets/Scripts'
function Members($file,$names) {
    $tree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/$file.cs"))
    foreach($node in $tree.GetRoot().DescendantNodes()) {
        if(($node -is [MethodDeclarationSyntax] -or $node -is [PropertyDeclarationSyntax]) -and $names -contains $node.Identifier.ValueText) { $node.ToString() }
    }
}
$controls=Members 'Bootstrap/WorldHud' @('WorldNote','MarchScreen','DrawMarchTrail','DrawMarchPlan','DrawWorldContext','WorldContext','WorldBuildPanel','ManagementSheet','AtlasAccepts','DoubleWorldTap','SelectWorldPawn','ClearWorldSelection','KiteRetreatSelected')
$controls+=Members 'Bootstrap/WorldHud' @('OverviewHeader','LayerButton','OverviewHint','RadarArea','FocusRadar')
$controls+=Members 'Bootstrap/WorldHud' @('WatchMarchPoint','WatchNextConflict')
$controls+=Members 'Bootstrap/EmpirePages' @('DockArea','DrawRankHeading','RotationBar','RevealRotation','DrawPlacement','DrawRotationBar','DetailCard','GroupPanel','ArmyPickerBounds','SelectionHeader','PartyHeading','UnitAction','ScoutPanel','FarmerPanel','EndSelectedHarvests')
$controls+=Members 'Bootstrap/WorldHud' @('OpenWorldBuild','SuggestWorldPlot','DrawQuickGroupStrip','DrawThumbShortcuts','ActivityBar')
$controls+=Members 'Bootstrap/EmpireHud' @('SideDrawer','BuildDrawer','TrainBodyHeight','TrainToolbar','TrainDrawer','CancelOrderButton')
$deck=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/Bootstrap/WorldCommandDeck.cs"))
$deckClass=$deck.GetRoot().DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'RealmBootstrap' }
$controls+=@($deckClass.Members|ForEach-Object { $_.ToString() })
$controls+=Members 'Bootstrap/WorldMenu' @('MapBearing','CommandScale','WorldFit','FrameHome','WorldFocus','FitWorld','ResizeAtlas','AtWorldOverview','StrategicView','ToggleWorldOverview','FocusWorldPoint','FocusCapital','RememberWorldView','WorldPoint','GatherPoint','FormationOffset','MarchPitch','SpaceRanks','WorldMoveTargets','DispatchCount','MoveWorldPawn','AttackWorldSite','SendWorldParty','GatherResource')
$controls+=Members 'Bootstrap/RealmMenu' @('ClampAtlas','SetPreviewCell','SelectAtlasPosition','BeginAtlasDrag','ContinueAtlasDrag','CancelAtlasInput','AtlasTouch','AtlasInput')
$controls+=Members '../../../Tests/InspectionCamera' @('InspectZoom','InspectBearing')
$atlasTree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/Visuals/WorldAtlasView.cs"))
$bearing=($atlasTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [StructDeclarationSyntax] -and $_.Identifier.ValueText -eq 'AtlasBearing' }).ToString()
$radarTree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/Visuals/WorldTerritories.cs"))
$bearing+="`n"+($radarTree.GetRoot().DescendantNodes()|Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'AtlasRadar' }).ToString()
$project=@($atlasTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -in @('ProjectionSlope','Slope','CapitalSize','ArrowLength')
} | ForEach-Object { $_.ToString() })
$project+=Members 'Visuals/WorldAtlasView' @('Project','PreviewFoot','PlacementFootprint','RotationRing','RotationReach','HitRotationHandle','DragRotationDegrees','WatchFoot','WatchInView','OnScreen','ScreenPoint','DepositScale','SiteCaption','LabelWidth')
$androidProbe=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/WorldAndroidProbe.cs"))
$project+=($androidProbe.GetRoot().DescendantNodes()|Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'OpeningDepositSize' }).ToString()
$project+=Members 'Visuals/WorldPawnView' @('GroundPoint','SetSelections','CopySelection','ShowPawnRing','EnteringGarrison')
$pawnTree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/Visuals/WorldPawnView.cs"))
$hitType=($pawnTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [StructDeclarationSyntax] -and $_.Identifier.ValueText -eq 'Hit' }).ToString()
$pick=Members 'Visuals/WorldPawnView' @('Pick','PickPawn','PickTargets','ResolveTargets','BuildingTarget','PickBuilding','PickSite','PickResource')
$actorTree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/Visuals/WorldActorView.cs"))
$motion=($actorTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [StructDeclarationSyntax] -and $_.Identifier.ValueText -eq 'ActorMotion' }).ToString()
$motion+="`n"+($actorTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [StructDeclarationSyntax] -and $_.Identifier.ValueText -eq 'GarrisonWalk' }).ToString()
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
    public enum TextAnchor { MiddleCenter, MiddleLeft }
    public struct Color { public static implicit operator Color(Color32 c)=>default; }
    public struct Color32 {
        public Color32(byte r,byte g,byte b,byte a) {}
        public static implicit operator int(Color32 c)=>0;
    }
    public enum UiMark { None=-1,Clear,Party,Hammer,Home,Compass,Close,Swords,Shield,Grain,Coin,Retreat,Select,People,Army,Fold,ChevronUp,Route,Patrol,Map }
    public static class ChibiTheme {
        public const int Danger=9,Pine=3,SeaGlass=4,Rule=5,Mint=6,Muted=7;
        public static bool closeNext;
        public static bool Tap(Rect r,bool enabled,out bool down)
        {
            down=false;
            if(!enabled || !closeNext)return false;
            closeNext=false;return true;
        }
        public static UiMark lastMark;
        public static void Mark(Rect r,UiMark mark){lastMark=mark;}
        public static void Shadow(Rect r,float radius){}
        public static void Toolbar(Rect r){}
        public static float Slider(Rect r,float value)=>value;
        public static void Panel(Rect r){}
        public const int Ink=0, Gold=1, Porcelain=2;
        public static int Caption(bool active=false)=>0;
        public static float Jewel(Rect r,bool down,int tone,bool disabled=false,bool selected=false)=>0;
        public static void ResourcePlate(Rect r){}
        public static void Fill(Rect r,int color,float radius){}
    }
    public enum TouchPhase { Began, Moved, Ended, Canceled }
    public struct Touch {
        public static List<Touch> activeTouches=new();
        public Vector2 screenPosition;
        public int touchId;
        public TouchPhase phase;
    }
    public static class GUIUtility { public static int hotControl; }
    public enum KeyCode { None, W, A, S, D, UpArrow, DownArrow, LeftArrow, RightArrow, Q, E, N,
        Plus, Equals, KeypadPlus, Minus, KeypadMinus, M, H, Home, B, R, V, G,
        Alpha0, Alpha1, Alpha2, Alpha3, Alpha4, Alpha5, Alpha6, Alpha7, Alpha8, Alpha9, Space, Escape }
    public static class QualitySettings { public static int vSyncCount=1; }
    public static class Application { public static int targetFrameRate=60; }
    public enum EventType { KeyUp, KeyDown, Ignore, MouseDown, MouseDrag, MouseUp, ScrollWheel, Repaint, Used }
    public class Event {
        public static Event current;
        public EventType type;
        public KeyCode keyCode;
        public bool command,control,alt,shift;
        public Vector2 mousePosition,delta;
        public int button;
        public bool isMouse=>type==EventType.MouseDown || type==EventType.MouseDrag || type==EventType.MouseUp;
        public void Use()=>type=EventType.Used;
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b) {x=a;y=b;}
        public static Vector2 zero=>new Vector2(0,0);
        public static Vector2 one=>new Vector2(1,1);
        public static Vector2 Lerp(Vector2 a,Vector2 b,float t)=>a+(b-a)*t;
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
        public Vector2 position=>new Vector2(x,y);
        public float xMax=>x+width;
        public float yMax=>y+height;
        public Vector2 center=>new Vector2(x+width/2,y+height/2);
        public static bool operator ==(Rect a,Rect b)=>a.x==b.x && a.y==b.y && a.width==b.width && a.height==b.height;
        public static bool operator !=(Rect a,Rect b)=>!(a==b);
        public override bool Equals(object o)=>o is Rect r && this==r;
        public override int GetHashCode()=>HashCode.Combine(x,y,width,height);
        public bool Overlaps(Rect r)=>r.xMax>x && r.x<xMax && r.yMax>y && r.y<yMax;
        public bool Contains(Vector2 p)=>p.x>=x && p.x<x+width && p.y>=y && p.y<y+height;
    }
    public static class Mathf {
        public const float Rad2Deg=(float)(180/Math.PI);
        public static float Atan2(float y,float x)=>(float)Math.Atan2(y,x);
        public static float Abs(float a)=>Math.Abs(a);
        public static float Sqrt(float a)=>(float)Math.Sqrt(a);
        public static float Pow(float a,float b)=>(float)Math.Pow(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
        public static int Clamp(int a,int b,int c)=>Math.Clamp(a,b,c);
        public static int FloorToInt(float a)=>(int)Math.Floor(a);
        public static int RoundToInt(float a)=>(int)Math.Round(a);
    }
    public static class Time {public static int frameCount=8; public static double realtimeSinceStartupAsDouble; public static float unscaledTime,unscaledDeltaTime=.02f;}
}
namespace Zhulu.Presentation {
    using UnityEngine;
    public class WorldHudProbe {
        RealmState _realm,_viewingRealm;
        enum TrainPicker { None, Quantity, Group }
        TrainPicker _trainPicker;
        enum DetailStep { Summary, Facing, Domains, Upgrade, Dismantle }
        bool _manualOutcome,_queueOpen,_radarOpen,_layerMenu,_economyDetail;
        int _panelId=-99;
        Production _pressedOrder;
        int _pressedOrderControl;
        DetailStep _detailStep;
        int _buildFacing,_facingPreview;
        bool _watchClean,_buildRotating,_dragRotate;
        class WorldAtlasView {
            readonly HashSet<int> _selectedPawnIds=new(),_selectedBuildingIds=new(),_arrivalRings=new();
            RealmJob _markedAssault;
            bool _streamChanged,_planning;
            public bool InOrders(int id)=>_selectedPawnIds.Contains(id);
            public double _clock;
            public readonly Dictionary<int,(WorldPawn Pawn,GarrisonWalk Occupation)> _actors=new();
            public WorldAtlasView() {}
            public WorldAtlasView(RealmState realm,object catalog) { _realm=realm; }
            public const float OverviewScale=1.25f;
            public int Highlight=-1;
            public AtlasBearing Bearing;
            public RealmState _realm;
            public Rect obstruction;
            public Rect PreviewOffsets(string kind)=>new Rect(-3.65f,-12.41f,7.3f,16.06f);
            public bool PreviewObstructed(Rect area)=>area.Overlaps(obstruction);
            public float elevation;
            float Height(float x,float y,float fallback)=>elevation;
            public bool HitPreview(Vector2 point,Vector2 candidate,float scale)=>(point-PreviewFoot(candidate)).sqrMagnitude<1;
            public void PushRipple(Vector2 p,Color c){}
            public Vector2 _rotateHandleScreen,_rotateCenterScreen;
            public int _rotateGuideFrame=-1,BuildFacing,PreviewFacing=-1;
            public void CheckCaptions()
            {
                int trials=0;
                foreach(var viewport in new[]{new Vector2(928,390),new Vector2(1024,640),new Vector2(1280,646)})
                foreach(float x in new[]{8,60,viewport.x*.35f,viewport.x*.6f,viewport.x-40,viewport.x-4})
                foreach(float y in new[]{23,76,115,135,185,viewport.y-68})
                foreach(float width in new[]{LabelWidth("三江市"),LabelWidth("平桥会 · 旧报"),LabelWidth("东南白石城 · 2级分城")})
                foreach(float size in new[]{24,52,100,256})
                {
                    var foot=new Vector2(x,y);
                    var body=new Rect(x-size*.5f,y-size*.70f,size,size*.83f);
                    var center=SiteCaption(body,foot,width,viewport);
                    var pick=new Rect(center.x-width*.5f,center.y-13,width,26);
                    if(pick.x<0 || pick.xMax>viewport.x || pick.y<71 || pick.yMax>viewport.y ||
                        pick.Overlaps(body) || pick.Overlaps(new Rect(x-21,y-31.5f,42,7)))
                        throw new Exception($"site label outside window or covering model / bar {x},{y} at size {size}");
                    if(y>=160 && size<100 && (pick.yMax>body.y || pick.Contains(new Vector2(x,y+15))))
                        throw new Exception("site caption steals a garrison tap");
                    trials++;
                }
                Console.WriteLine($"PASS {trials} campaign labels clear the entrance, HUD and garrison bar");
            }
            public void CheckFacing()
            {
                var origin=new Vector2(1200,800);
                _rotateCenterScreen=new Vector2(511,321);
                int trials=0;
                foreach(float zoom in new[]{1.25f,6f,12f,24f,96f})
                for(int angle=0;angle<360;angle+=5)
                {
                    _scale=zoom;
                    Bearing=new AtlasBearing(angle,origin);
                    for(int facing=0;facing<360;facing++)
                    {
                        double a=facing*Math.PI/180;
                        var point=origin+new Vector2(-(float)Math.Sin(a),(float)Math.Cos(a))*13;
                        var screen=_rotateCenterScreen+AtlasBearing.Pixels(Bearing.Forward(point)-Bearing.Forward(origin),zoom);
                        int actual=DragRotationDegrees(screen);
                        if(actual!=facing)throw new Exception($"rotation {angle}°, zoom {zoom}, expected {facing}°, got {actual}°");
                        trials++;
                    }
                }
                Console.WriteLine($"PASS {trials} projected facings at 72 map rotations and 5 zooms");
            }
            class Surface {
                public float level;
                public float FootHeight(float x,float y,float fallback)=>level;
            }
            readonly Surface _art=new Surface();
            Vector2 _middle=new Vector2(480,220),_center;
            public float _scale=36;
            public void CheckWatch()
            {
                for(int i=0;i<3;i++) {
                    float width=DepositScale(i,.625f,true)*(i==0?2.88f:9.268f);
                    Check(i==0 ? width>3.3f && width<3.6f : width>5.36f && width<5.39f,
                        "incorrect grain or stall width");
                    Check(DepositScale(i,1,false)==(i==1?1.78f:1.93f),"legacy deposit scale");
                }
                // Reference measurements in Unity HUD pixels (landscape GLES).
                float zoom=(89.67f-8)/(18.61733f*.56f*.72f);
                var sheaf=OpeningDepositSize(0,zoom);
                var stall=OpeningDepositSize(1,zoom);
                var west=OpeningDepositSize(2,zoom);
                Check((sheaf-new Vector2(52.46f,71.5f)).sqrMagnitude<.25f &&
                    (stall-new Vector2(75.95f,112.92f)).sqrMagnitude<.25f && west.x<stall.x &&
                    west.x>5.8f*zoom+8,"rotated deposit reference bounds");
                float narrow=(80.24f-8)/(18.61733f*.56f*.72f);
                Check((OpeningDepositSize(0,narrow)-new Vector2(47.33f,67.72f)).sqrMagnitude<.25f &&
                    (OpeningDepositSize(1,narrow)-new Vector2(68.11f,106.66f)).sqrMagnitude<.25f,
                    "ultrawide Vulkan deposit projection");
                var land=new Vector2(1180,755);
                _art.level=24;
                var old=Bearing;
                for(int i=0;i<360;i+=15)
                {
                    Bearing=new AtlasBearing(i,new Vector2(1200,800));
                    _center=Project(land,24);
                    Check(!OnScreen(ScreenPoint(Project(land,0)),203),"high-ground fixture must fail sea-level culling");
                    Check(WatchInView(land,203,out float height)&&height==24,"visible march culled on high ground");
                    Check((ScreenPoint(WatchFoot(land,out _))-_middle).sqrMagnitude<.001f,"watch label and camera drift");
                    _center.y+=60;
                    Check(!WatchInView(land,203,out _),"distant actor occupied watch budget");
                }
                Bearing=old;
                var slots=new WatchJobSlots();
                var one=new RealmJob{Side=4,At=5};
                var two=new RealmJob{Side=4,At=5};
                int first=slots.First(one);
                Check(slots.First(two)>=first+16,"simultaneous marches share actors");
                one.At=7;
                Check(slots.First(one)==first,"actor changed on next leg");
            }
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
            public float BlockedX=float.NaN;
            public bool TraversableGround(float x,float y)=>x!=BlockedX;
            public Vector2 DisplayedPawn(WorldPawn p)=>new Vector2(p.X,p.Y);
            public int BlockedMarcher=-1;
            public float[] Route(WorldPawn p,Vector2 v)=>v.x<0||p.Id==BlockedMarcher?null:new[]{p.X,p.Y,v.x,v.y};
            public bool InSight(int id)=>id!=hidden;
            public int hidden=-1;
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
        bool _hasReturnFocus;
        bool _panPair;
        int _atlasFinger;
        bool _moving,_dragPreview,_grabbed,_multiTouch,_atlasUiGesture;
        string _worldBlueprint="base";
        void ObserveAtlasTouch(string phase,int id,int count,Vector2 point){}
        static Vector2 AtlasPointer(Vector2 p)=>p; // Pixel mapping exercised by fullscreen.ps1.
        Vector2 _atlasMid;
        bool _rightDrag;
        /* bearing */
        /* motion */
        static void CheckGarrisonWalk()
        {
            var walk=new GarrisonWalk(new float[]{5,3,5,5,2,5},21.32,1.85f);
            foreach(int fps in new[]{15,24,30,60,120})
            {
                var previous=new Vector2(5,3);
                float total=0;
                for(int i=0;i<=fps*4;i++)
                {
                    double time=21+(double)i/fps;
                    var pos=new Vector2(2,5);
                    bool active=walk.Sample(time,ref pos,out var face,out float travel);
                    Check(walk.InProgress(time)==active,"garrison label out of phase");
                    float step=Vector2.Distance(pos,previous);
                    Check(step<=1.85f/fps+.0001f && (pos.x==5 || pos.y==5),"garrison skipped corner or jumped");
                    if(time<21.32)Check(step==0 && active,"moved on final impact");
                    if(active)
                    {
                        Check(travel>=total && (face.x<0 || face.y>0),"backwards recovery");
                        var paused=new Vector2(2,5);
                        walk.Sample(time,ref paused,out _,out _);
                        Check(Vector2.Distance(pos,paused)==0,"regroup continued during pause");
                        total=travel;
                    }
                    else Check(Vector2.Distance(pos,new Vector2(2,5))==0 && total>4.9f,"missed final position");
                    previous=pos;
                }
                previous=new Vector2(5,3);
                for(int i=0;i<=fps*4;i++)
                {
                    float age=(float)i/fps;
                    var next=new Vector2(2,5+Math.Max(0,age-.7f));
                    bool active=walk.Sample(21+age,ref next,out _,out _);
                    Check(Vector2.Distance(next,previous)<4f/fps+.0001f,"new order teleported survivor");
                    if(i==fps*4)Check(!active && next.y==8.3f,"order lost during regroup");
                    previous=next;
                }
            }
        }

        static void CheckActorMotion()
        {
            var step=new ActorMotion();
            var at=new Vector2(1,2);
            Check(step.Step(at,10,.25f,1,0,.5f,1)==.25f,"slow initial travel");
            Check(step.Step(at,10,1.25f,1,0,0,1)==.25f,"paused stride");
            Check(step.Step(at,11,0,1,0,.1f,1)==.25f,"new route snaps foot");
            Check(step.Step(at,11,2.5f,1,0,.5f,1)==.75f,"catch-up burst after dropped frames");
            Check(step.Step(at+new Vector2(.5f,0),12,.1f,1,0,.5f,1)==.25f,"stride at patrol turn");
            step.Stop();
            Check(step.Step(at,13,0,1,.125f,0,1)==.125f,"stationary restart");
            foreach(int fps in new[]{24,30,60,120})
            foreach(float duration in new[]{.67f,1.07f,1.6f})
            {
                step.Stop();
                float last=0,cycles=0;
                for(int f=0;f<=5*fps;f++)
                {
                    float d=f*2.5f/fps;
                    float now=step.Step(new Vector2(d,0),77,d,.38f,0,1f/fps,duration);
                    float delta=now-last;
                    if(delta<0)delta++;
                    Check(delta<=1.001f/(fps*duration),"accelerated walk");
                    cycles+=delta;
                    last=now;
                }
                Check(Math.Abs(cycles-5/duration)<.001,"frame-dependent gait");
                Check(step.Step(at,77,12.5f,.38f,0,.1f,duration)==last,"stored motion after stopping");
            }
            Check(ActorMotion.Crowd(16,false,false) && ActorMotion.Crowd(22,false,true) &&
                !ActorMotion.Crowd(22,false,false) && !ActorMotion.Crowd(26,false,true) &&
                !ActorMotion.Crowd(8,true,true),"crowd hysteresis and selected actor detail");
        }
        int _orders,_marchIndex;
        bool _watchFollow,_watchDirector;
        RealmJob _following;
        double _accumulator;
        Rect _layerBar=default,_layerInfo=default;
        bool InspectTerritory(Vector2 cell)=>false;
        Vector2 lastTap;
        void SelectWorldPosition(Vector2 p) { lastTap=p; _orders++; }
        void InspectLand(int i) {
#if UNITY_STANDALONE_OSX
            if(i==_realm.Local.Capital){_land=i;return;}
#endif
            throw new Exception("world tap leaked to old map");}
        int _worldPawn=-1,_worldWorker=-1,_worldBuilding=-1,_lastWorldTap=-1,_lastWorldTapClass=-1;
        double _lastWorldTapAt=-10;
        bool _worldBuildOpen,_placingCapital,_worldSiteSelected;
        string _notice;
        List<int> _worldSelectedPawns=new(),_worldSelectedBuildings=new();
        void SelectCue() {}
        string heard;
        void MenuCue(string key)=>heard=key;
        static class Soundscape {
            public static int Calls;
            public static string Reply;
            public static void Say(string role,int id,string evt){Calls++;Reply=$"{role}:{id}:{evt}";}
            public static void Fx(string key,float volume=1,float pan=0,string bus="combat"){}
        }
        bool LeftHanded,IsNetworked;
        string click;
        readonly List<Rect> _probeButtons=new List<Rect>();
        const int Brown=3,PineText=4;
        int _hintStage;
        bool TutorialEnabled=true,_hintDismissed=false;
        void UnitPortrait(Rect r,int unit){Check(RealmState.Soldier(unit),"unknown unit portrait");}
        void ResourceText(Rect r,string value,int size,int color,bool left=false) {}
        void TreasuryResult(string error,string text)=>_notice=error==""?text:error;
        bool _checkingDrawers,_repeatBuild;
        Vector2 _wallStart;
        int Dock(string title,string a,string b,string c)=>-1;
        bool ToggleItem(Rect r,string label,bool value)=>ActionItem(r,label,UiMark.None);
        void EmpireResult(string err,string message)=>throw new Exception("unexpected order");
        float cardX;
        int _land=0,contextButtons,_autoSaves;
        bool Paused {get=>_realm.Paused;set=>_realm.Pause(value);}
        void AutoSave(){_autoSaves++;}
        void ConfirmSettlement() => throw new Exception("unexpected construction");
#if !UNITY_STANDALONE_OSX
        void WorldHome(){}
        void EmpireClose()=>ClearWorldSelection();
#endif
        bool ActionItem(Rect r,string name,UiMark mark,bool selected=false,bool stacked=false)
            =>JewelButton(r.x,r.y,r.width,r.height,name,selected:selected);
        void ChooseWorldBlueprint(string kind) {_worldBlueprint=kind;}
        bool JewelButton(float x,float y,float w,float h,string label,bool active=false,bool disabled=false,bool warm=false,bool selected=false,int icon=-1)
        {
            Check(x>=0 && x+w<=W && y>=(_planning?0:70) && y+h<=H && h>=(_checkingDrawers?38:48) && w>=48,"unsafe deck target");
            if(_checkingDrawers)_probeButtons.Add(new Rect(x,y,w,h));
            if(_worldBuilding>=0) {
                Check(label=="招募 +2","unexpected building control");
                contextButtons++;
            }
            if(label.StartsWith("1队")) cardX=x;
            if(label!=click || disabled) return false;
            click=null;
            return true;
        }
        void Press(string key)
        {
            click=key; DrawWorldOrders(); Check(click==null,"unreachable order "+key);
        }
        void Label(Rect r,string label,int size,int color,TextAnchor align) {}
        void Result(string e,string ok) { _notice=e==""?ok:e; }
        // HIT_TYPE
        bool _placing;
        float _scale=8;
        List<Hit> _pawnHits=new(),_buildingHits=new(),_buildingLabels=new(),_siteHits=new(),_resourceHits=new(),_campLabels=new(),_siteLabels=new(),_resourceLabels=new();
#if UNITY_STANDALONE_OSX
        bool _choosingTarget;
        object Catalog;
        enum Page { World, Home, Pause, Sound, Help, Slots, WorldSetup, Setup, Network, Watch, Lobby, WatchLobby }
        Page _page=Page.World,_resume;
        bool _exitPrompt,_retireConfirm;
        bool RemoteViewer,IsSpectating,WaitingForRecoveryChoice,_skipResumeDelta;
        bool InRealm=>_realm!=null;
        int _audioPage,_guideTab,_overwrite=-1;
        object _store=new object();
        class Link {public bool Server;}
        Link _link=new Link();
        void AutoSave(bool asyncDisk)=>AutoSave();
        bool _needHouse,_training,_batchMode;
        int _confirmDistrict=-1,_levySite=-1;
        void ResetBatch()=>_batchMode=false;
        void Leave()=>_page=Page.Home;
        const string CampaignPrefix="campaign";
        readonly string[] _titles=new string[7],_readKeys=new string[7];
        readonly HashSet<string> existingSlots=new();
        int _slotTab;
        bool _savePage;
        string CampaignTitle(string key)=>existingSlots.Contains(key)?key:"";
        Page _previous;
        bool _setupFromWatch;
        enum WatchRole { None, Remote }
        WatchRole _watchRole;
        string _pin="",_ip="",_watchPin="";
        int closes,searchStops;
        void StopDiscovery()=>searchStops++;
        void CloseNetwork(){closes++;IsNetworked=false;}
        void CloseAudience()=>_watchPin="";
        void BackSoundPage()=>_audioPage=0;
        void ShowMenu(){_resume=_page;_page=Page.Pause;}

        /* desktop */
        void CheckDesktop(byte[] map,byte[] overview)
        {
            _realm=RealmState.CreateWorld(0,RealmState.CampaignWorld,0,0,1,map);
            _realm.EnableDirectControl();
            _realm.Empire=true;
            _realm.Local.Founded=true;
            _viewingRealm=_worldView._realm=_realm;
            _worldView.Load(overview);
            ResizeAtlas(new Rect(0,0,W,H));
            _cellSize=16;
            WorldFocus=new Vector2(900,700);
            var pt=_worldFrame.center;
            bool Key(KeyCode k,EventType type=EventType.KeyDown,bool command=false,bool waiting=false)=>
                DesktopInput(new Event{type=type,keyCode=k,command=command},waiting);
            void PressKey(KeyCode k){
                Check(Key(k),"Mac did not handle "+k);
                Key(k,EventType.KeyUp);
            }
            void Mouse(EventType type,Vector2 point,bool shift=false,bool alt=false,float wheel=0){
                Event.current=new Event{type=type,mousePosition=point,shift=shift,alt=alt,delta=new Vector2(0,wheel)};
                AtlasInput(_worldViewport);
            }
            Check(!Key(KeyCode.M,command:true) && !Key(KeyCode.Space,waiting:true),"Mac system shortcut or waiting blocked");
            _page=Page.Home;
            Check(!Key(KeyCode.A) && !Key(KeyCode.H),"typed text changed game");
            _page=Page.World;
            var locked=WorldFocus;
            foreach(var key in new[]{KeyCode.N,KeyCode.E,KeyCode.Q,KeyCode.Plus,KeyCode.Minus,KeyCode.KeypadMinus,KeyCode.Equals,KeyCode.KeypadPlus})
                Check(!Key(key) && _cellSize==16 && MapBearing.Degrees==0 && (WorldFocus-locked).sqrMagnitude<.001f,
                    "retired camera key changed command view "+key);
            var offset=new Vector2(88,55);
            var cursor=pt+offset;
            Mouse(EventType.ScrollWheel,cursor,wheel:-.4f);
            Mouse(EventType.ScrollWheel,cursor,true,wheel:3);
            var step=AtlasBearing.Units(new Vector2(36,-4.8f),16);
            Check((WorldFocus-locked-step).sqrMagnitude<.001f,"wheel did not pan");
            Mouse(EventType.MouseDown,pt,alt:true);
            Mouse(EventType.MouseDrag,pt+offset);
            Mouse(EventType.MouseUp,pt+offset);
            Check(!_rightDrag && _orders==0 && _cellSize==16 && MapBearing.Degrees==0 &&
                (WorldFocus-locked-step+AtlasBearing.Units(offset,16)).sqrMagnitude<.001f,"Option drag changed command view");
            foreach(bool swap in new[]{false,true}) {
                _dragBox=swap;
                var center=_atlasCenter;
                Mouse(EventType.MouseDown,pt,!swap);
                Mouse(EventType.MouseDrag,pt+offset);
                Check(_mapTool==MapTool.Box && (_atlasCenter-center).sqrMagnitude<.0001f,"Mac box panned");
                Mouse(EventType.MouseUp,pt+offset);
                Check(!_grabbed && _mapTool==MapTool.Pan,"box stuck after mouse up");
                int orders=_orders;
                Mouse(EventType.MouseDown,pt);
                Mouse(EventType.MouseUp,pt);
                Check(_orders==orders+1,"Mac box preference ate normal click");
            }
            var before=WorldFocus;
            Key(KeyCode.D);
            DesktopInput(new Event{type=EventType.Repaint},false);
            Check((WorldFocus-before).sqrMagnitude>.001f,"keyboard movement");
            Mouse(EventType.MouseDown,pt);
            int prior=_orders;
            OnApplicationFocus(false);
            Check(!_grabbed && _desktopHeld.Count==0 && Application.targetFrameRate==15 &&
                !Key(KeyCode.M) && _autoSaves==1,"lost focus");
            OnApplicationFocus(true);
            Mouse(EventType.MouseUp,pt);
            Check(_orders==prior && _skipResumeDelta && Application.targetFrameRate==60 &&
                QualitySettings.vSyncCount==1,"background click or cap");
            IsNetworked=true;
            Check(!Key(KeyCode.Space) && !Paused,"guest paused host");
            _link.Server=true;
            PressKey(KeyCode.Space);Check(Paused,"host pause");
            PressKey(KeyCode.Space);Check(!Paused,"host resume");
            IsNetworked=false;
            _realm.WatchWorld=true;
            Check(!Key(KeyCode.H) && !Key(KeyCode.B),"watch issued order");
            _realm.WatchWorld=false;
            PressKey(KeyCode.M);
            Check(AtWorldOverview,"M overview");
            PressKey(KeyCode.H);
            Check(!AtWorldOverview && Math.Abs(_cellSize-16)<.001f,"H lost command zoom");
            _worldPawn=_realm.Pawns.Find(p=>p.Kind==WorldPawnKind.Farmer).Id;
            _worldSelectedPawns.Add(_worldPawn);
            foreach(var worker in _realm.Pawns)
                if(worker.Id!=_worldPawn && worker.Kind==WorldPawnKind.Farmer)_worldSelectedPawns.Add(worker.Id);
            Check(!Key(KeyCode.G)&&!Key(KeyCode.R)&&!Key(KeyCode.V)&&!_inlineFormations,"farmer took a military shortcut");
            ClearWorldSelection();
            PressKey(KeyCode.B);Check(_worldBuildOpen,"B build");
            PressKey(KeyCode.B);Check(!_worldBuildOpen,"B should close its own picker");
            OpenCapitalUpgrade();
            Check(_worldSiteSelected && _panelId==-1 && _detailStep==DetailStep.Upgrade,"upgrade shortcut lost the capital");
            PressKey(KeyCode.Escape);
            Check(_detailStep==DetailStep.Summary && _worldSiteSelected,"Escape lost the parent card");
            _training=_queueOpen=_batchMode=true;
            Check(!Key(KeyCode.M) && !Key(KeyCode.B) && !AtlasAccepts(_worldViewport,pt),"queue leaked input");
            PressKey(KeyCode.Escape);Check(!_batchMode&&_queueOpen,"batch back");
            _pressedOrder=new Production();GUIUtility.hotControl=_pressedOrderControl=27;
            var release=new Event{type=EventType.MouseUp};
            ValidateOrderPress(release);
            Check(GUIUtility.hotControl==0 && release.type==EventType.Used && _pressedOrder==null,
                "completed order retained IMGUI ownership");
            PressKey(KeyCode.Escape);Check(!_queueOpen&&_training,"queue back");
            _trainPicker=TrainPicker.Quantity;
            PressKey(KeyCode.Escape);Check(_trainPicker==TrainPicker.None && _training,"quantity back");
            _trainPicker=TrainPicker.Group;
            PressKey(KeyCode.Escape);Check(_trainPicker==TrainPicker.None && _training,"group picker back");
            PressKey(KeyCode.Escape);Check(!_training&&_worldSiteSelected,"recruitment back");
            PressKey(KeyCode.Escape);Check(!_worldSiteSelected && _page==Page.World,"building back");
            _groups=_quickSelect=true;
            PressKey(KeyCode.Escape);Check(_groups&&!_quickSelect,"picker back");
            PressKey(KeyCode.Escape);Check(!_groups,"groups back");
            _groups=_quickSelect=_subsetOnly=true;
            PressKey(KeyCode.Escape);Check(!_groups&&!_subsetOnly,"subset back");
            PressKey(KeyCode.Escape);Check(_page==Page.Pause,"Escape menu");
            PressKey(KeyCode.Escape);Check(_page==Page.World,"Escape resume");
            Paused=true;ShowMenu();PressKey(KeyCode.Escape);
            Check(Paused && _page==Page.World,"Escape restarted a paused battle");
            Paused=false;
            OpenRoomBrowser();
            _ip="127.0.0.1";_pin="137159";
            OpenSub(Page.Watch);
            _watchRole=WatchRole.Remote;_page=Page.WatchLobby;
            _watchPin="268435";
            PressKey(KeyCode.Escape);
            Check(_watchRole==WatchRole.None && _page==Page.Watch && _watchPin=="" && _pin=="137159",
                "spectator cancel leaked an audience or lost the player code");
            PressKey(KeyCode.Escape);
            Check(_page==Page.Network && _ip=="127.0.0.1" && _pin=="137159" && searchStops==0,"watch lost LAN origin");
            _page=Page.WorldSetup;OpenSub(Page.Watch);
            PressKey(KeyCode.Escape);
            Check(_page==Page.WorldSetup && searchStops==1,"watch lost campaign origin");
            _page=Page.Lobby;_link.Server=false;IsNetworked=true;
            PressKey(KeyCode.Escape);
            Check(_page==Page.Network && _pin=="137159" && !IsNetworked,"guest could not edit a failed join");
            _page=Page.Lobby;_link.Server=true;IsNetworked=true;
            PressKey(KeyCode.Escape);
            Check(_page==Page.Setup && _pin=="" && !IsNetworked && closes==2,"host code survived room cancellation");
            PressKey(KeyCode.Escape);
            Check(_page==Page.Network,"room setup did not return to LAN");
            OpenSub(Page.Watch);_setupFromWatch=true;_page=Page.Setup;
            PressKey(KeyCode.Escape);Check(_page==Page.Watch,"creation lost the selected tab");
            PressKey(KeyCode.Escape);Check(_page==Page.Network,"watch did not return to LAN");
            _setupFromWatch=false;
            PressKey(KeyCode.Escape);
            Check(_page==Page.Home,"LAN did not return to main menu");
            OpenShelf(false);
            Check(_page==Page.Slots && !ShelfHasSaves() && _slotTab==0,"empty shelf");
            PressKey(KeyCode.Escape);
            existingSlots.Add("worldD6");
            OpenShelf(false);
            Check(ShelfHasSaves() && _slotTab==2 && _readKeys[6]=="worldD6","missing legacy day");
            PressKey(KeyCode.Escape);
            existingSlots.Add("campaignA2");
            OpenShelf(false);
            Check(_slotTab==1 && _readKeys[2]=="campaignA2","empty manual tab hid the auto save");
            _slotTab=0;RefreshTitles();
            Check(_slotTab==0 && !ShelfHasSaves(),"manual selection redirected");
            PressKey(KeyCode.Escape);
            _page=Page.Pause;_overwrite=3;OpenShelf(true);
            Check(_slotTab==0 && _savePage && _overwrite==-1,"write mode escaped the manual slots");
            PressKey(KeyCode.Escape);
            existingSlots.Add("campaignM4");
            OpenShelf(false);
            Check(_slotTab==0 && !_savePage && _readKeys[4]=="campaignM4","manual saves should open first");
            PressKey(KeyCode.Escape);
            Check(_page==Page.Pause,"read shelf lost the originating screen");
            _page=Page.World;
            Console.WriteLine("PASS shelf priority, manual write isolation, legacy days, fixed tab choice and back");
            Console.WriteLine("PASS LAN tabs, spectator origins, failed join, host close and address retention");
            Console.WriteLine("PASS macOS camera, keys, modifiers, box, clicks, LAN authority, focus and overview");
        }
#endif
        /* controls */
        /* pick */
        static void Check(bool ok,string why) {if(!ok) throw new Exception(why);}
        void CheckEdges(int width,int height)
        {
            _worldView._realm=_realm;
            Check(_realm.Width==width && _realm.WorldHeight==height,"wrong campaign bounds");
            _viewingRealm=_realm;
            _placingCapital=false;
            foreach(var dim in new[]{new Vector2(1024,640),new Vector2(1090,550),new Vector2(1700,490),new Vector2(920,1620),new Vector2(920,490)})
            {
                W=dim.x; H=dim.y;
                var viewport=new Rect(-96,-20,W+144,H+44);
                ResizeAtlas(viewport);
                _cellSize=16; WorldFocus=new Vector2(200,400);
                ToggleWorldOverview();
                var focus=_worldFrame.center;
                Vector2 Pixel(Vector2 p)=>viewport.center+AtlasBearing.Pixels(p-_atlasCenter,_cellSize);
                Check(AtWorldOverview && StrategicView,"full map not active");
                Check(OverviewHeader && LayerButton.y+LayerButton.height<_worldFrame.y &&
                    LayerButton.xMax<OverviewHint.x && OverviewHint.xMax+12<=W-297,
                    "overview controls cover names or collide with title");
                Check(!AtlasAccepts(viewport,LayerButton.center),
                    "overview controls leaked taps");
                Check((Pixel(new Vector2(width/2,height/2))-focus).sqrMagnitude<.001f,"full map not centered");
                var topLeft=Pixel(new Vector2(-12,-56)); var bottomRight=Pixel(new Vector2(width+12,height+56));
                Check(topLeft.x>=7.99f && topLeft.y>=73.99f && bottomRight.x<=W-7.99f && bottomRight.y<=H-7.99f,"map or northern relief cropped");
                Check(topLeft.x<8.01f || topLeft.y<74.01f,"overview too small");
                SelectAtlasPosition(viewport,Pixel(new Vector2(-10,500)));
                Check(AtWorldOverview,"tap outside map accepted");
                ToggleWorldOverview();
                Check(_cellSize==16 && (WorldFocus-new Vector2(200,400)).sqrMagnitude<.001f,"previous camera not restored");
                Check(!OverviewHeader && LayerButton.y==76,"close-up controls moved");
                foreach(float x in new[]{0f,width*.1f,width*.7f,(float)width})
                foreach(float y in new[]{0f,height*.5f,(float)height})
                {
                    var target=new Vector2(x,y);
                    ToggleWorldOverview();
                    var finger=Pixel(target);
                    InspectZoom(1.25f,finger-viewport.center); ClampAtlas();
                    Check((Pixel(target)-finger).sqrMagnitude<.001f,"pointer anchor moved after zooming into overview");
                    InspectZoom(.001f,finger-viewport.center); ClampAtlas();
                    Check(AtWorldOverview,"inspection fit failed");
                    SelectAtlasPosition(viewport,Pixel(target));
                    Check(!StrategicView && _cellSize==16 && (Pixel(target)-focus).sqrMagnitude<.001f,$"tap to focus missed ({target.x},{target.y}) point {WorldFocus.x},{WorldFocus.y} scale {_cellSize} dim {W},{H}");
                    foreach(float zoom in new[]{WorldFit,WorldFit*1.1f,WorldFit*2,8f,120f})
                    {
                        _cellSize=zoom;
                        WorldFocus=new Vector2(width/2,height/2);
                        var origin=WorldFocus;
                        BeginAtlasDrag(viewport,focus);
                        ContinueAtlasDrag(viewport,focus+AtlasBearing.Pixels(origin-target,zoom));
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
            Check((WorldMoveTargets(goal,1)[0]-goal).sqrMagnitude<.001f,"march to far corner clipped");
            var edge=WorldMoveTargets(new Vector2(width,height),8)[7];
            Check(edge.x<width && edge.y<height && edge.x>width-1 && edge.y>height-1,"formation escaped map");
            _cellSize=8; _atlasCenter=goal-new Vector2(190,90);
            var pointer=new Vector2(154,108);
            var before=_atlasCenter+AtlasBearing.Units(pointer,_cellSize);
            InspectZoom(1.75f,pointer); ClampAtlas();
            Check((_atlasCenter+AtlasBearing.Units(pointer,_cellSize)-before).sqrMagnitude<.001f,"pinch anchor shifted");
        }
        void CheckMarchCamera(byte[] map,byte[] plots,byte[] overview)
        {
            _realm=RealmState.CreateWorld(2718,RealmState.CampaignWorld,0,0,1,map);
            _realm.InstallCampaignPlots(plots);
            _realm.WatchWorld=_realm.AllAI=true;
            _realm.Advance(900);
            _worldView.Load(overview);
            _viewingRealm=_worldView._realm=_realm;
            _watchFollow=true;
            _accumulator=.47;
            foreach(var size in new[]{new Vector2(1260,540),new Vector2(1536,864),new Vector2(960,700)})
            {
                W=size.x; H=size.y;
                ResizeAtlas(new Rect(0,0,W,H));
                _marchIndex=0;
                WatchNextConflict();
                Check(_following!=null && _realm.Jobs.Contains(_following) && _cellSize==16 && MapBearing.Degrees==0,"no fixed march view");
                _realm.FieldPosition(_following,_realm.Time+_accumulator,out float x,out float y);
                var target=_worldView.WatchFoot(new Vector2(x,y),out _);
                Check((WorldFocus-target).sqrMagnitude<.0025f,"observer framed an empty midpoint");
            }
            _watchDirector=true;
            var delta=new Vector2(80,48);
            var original=WorldFocus;
            BeginAtlasDrag(_worldViewport,_worldFrame.center);
            ContinueAtlasDrag(_worldViewport,_worldFrame.center+delta);
            CancelAtlasInput();
            Check(!_watchFollow && !_watchDirector && _cellSize==16 && MapBearing.Degrees==0 &&
                (WorldFocus-original+AtlasBearing.Units(delta,16)).sqrMagnitude<.001f,"observer drag fought the follow camera");
            Check(_orders==0 && _realm.Time==900,"watch camera changed simulation");
        }
        void CheckGestures()
        {
            W=1100; H=540;
            _placingCapital=false;
            ResizeAtlas(new Rect(-50,-15,1160,590));
            CancelAtlasInput();
            _cellSize=16;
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
            OpenWorldBuild();
            Check(!AtlasAccepts(_worldViewport,start)&&AtlasAccepts(_worldViewport,start,true) &&
                !AtlasAccepts(_worldViewport,BuildDrawer.center,true),"picker should own taps but allow camera motion");
            var pan=new Vector2(108,-20);
            Mouse(EventType.MouseDown,start);
            Mouse(EventType.MouseDrag,start+pan);Mouse(EventType.MouseUp,start+pan);
            Check(_worldBuildOpen && _orders==0 && (WorldFocus-(first-AtlasBearing.Units(pan,16))).sqrMagnitude<.001f,"build pan");
            Finger(WorldPhase.Began,start+pan);
            Finger(WorldPhase.Moved,start);Finger(WorldPhase.Ended,start);Release();
            Check(_worldBuildOpen && _orders==0 && (WorldFocus-first).sqrMagnitude<.001f,"build touch pan");
            Finger(WorldPhase.Began,start);Finger(WorldPhase.Ended,start);Release();
            Check(!_worldBuildOpen && _orders==0,"dismissing build picker issued an order");
            OpenWorldBuild();
            Mouse(EventType.MouseDown,start);Mouse(EventType.MouseUp,start);
            Check(!_worldBuildOpen && _orders==0,"click through build picker");
            _economyDetail=_placingCapital=true;_buildFacing=75;
            var originalPlot=_candidate;
            Finger(WorldPhase.Began,start);Finger(WorldPhase.Ended,start);Release();
            Check(!_economyDetail && _placingCapital && _buildFacing==75 && _orders==0 &&
                (_candidate-originalPlot).sqrMagnitude==0,"closing ledger changed placement");
            _placingCapital=false;_buildFacing=0;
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
            Check((WorldFocus-(first-AtlasBearing.Units(delta,16))).sqrMagnitude<.0001f && _orders==1,"mouse drag issued an order");
            Finger(WorldPhase.Began,start+delta);
            Finger(WorldPhase.Moved,start); Finger(WorldPhase.Ended,start); Release();
            Check((WorldFocus-first).sqrMagnitude<.0001f && _orders==1,"one-finger drag issued an order");
            var tapTarget=_atlasCenter+AtlasBearing.Units(start-_worldViewport.center,_cellSize);
            Finger(WorldPhase.Began,start); Finger(WorldPhase.Moved,start+new Vector2(8,5));
            Finger(WorldPhase.Ended,start+new Vector2(11,6)); Release();
            Check(_orders==2 && (lastTap-tapTarget).sqrMagnitude<.0001f,"finger drift lost the initial target");
            Finger(WorldPhase.Began,start); Finger(WorldPhase.Moved,start+new Vector2(15,0));
            Finger(WorldPhase.Ended,start); Release();
            Check(_orders==2,"drag returning to the start fired a tap");
            var span=new Vector2(70,0);
            var mid=start+new Vector2(50,40);
            var shift=new Vector2(18,-15);
            var anchor=_atlasCenter+AtlasBearing.Units(mid-_worldViewport.center,_cellSize);
            Finger(WorldPhase.Began,mid-span,mid+span);
            Finger(WorldPhase.Moved,mid+shift-span*2,mid+shift+span*2);
            Check(Math.Abs(_cellSize-16)<.0001f &&
                (_atlasCenter+AtlasBearing.Units(mid+shift-_worldViewport.center,_cellSize)-anchor).sqrMagnitude<.0001f,
                "two-finger midpoint drift or changed magnification");
            Finger(WorldPhase.Ended,mid+shift-span*2); Release();
            Check(_orders==2,"last pinch contact became a tap");
            // Carry full input phases through AtlasTouch, including synthetic
            // mouse suppression, with the actual production gesture handlers.
            _realm.Empire=true;
            // A low frame rate can put the release of an immediate system tap
            // in the next repaint, long after both events reached Android.
            var slowStart=WorldFocus;
            _touchDragBox=true;
            int beforeBox=_orders;
            Finger(WorldPhase.Began,start);
            Finger(WorldPhase.Moved,start+delta);
            Check(_mapTool==MapTool.Box && _moving && (WorldFocus-slowStart).sqrMagnitude<.001f,"opt-in box panned");
            Finger(WorldPhase.Ended,start+delta); Release();
            Check(_orders==beforeBox && !_wheel && _mapTool==MapTool.Pan && (WorldFocus-slowStart).sqrMagnitude<.001f,
                "touch box leaked an order or moved camera");
            Finger(WorldPhase.Began,start);
            Finger(WorldPhase.Moved,start+delta);
            Finger(WorldPhase.Moved,start+delta,start-span);
            Finger(WorldPhase.Ended,start+delta); Release();
            Check(_orders==beforeBox && _mapTool==MapTool.Pan && _stroke.Count==0,"second finger did not cancel box");
            Finger(WorldPhase.Began,start);
            Finger(WorldPhase.Moved,start+delta);
            Finger(WorldPhase.Canceled,start+delta); Release();
            Check(_orders==beforeBox && _mapTool==MapTool.Pan && _stroke.Count==0,"cancellation left a box");
            Finger(WorldPhase.Began,start);
            Finger(WorldPhase.Ended,start+new Vector2(3,5)); Release();
            Check(_orders==beforeBox+1 && !_wheel && _mapTool==MapTool.Pan,"box preference swallowed a tap");
            _touchDragBox=false;
            foreach(double delay in new[]{.02,.39,.75,2.4})
            {
                int beforeTap=_orders;
                var contact=_atlasCenter+AtlasBearing.Units(start-_worldViewport.center,_cellSize);
                Finger(WorldPhase.Began,start);
                Time.realtimeSinceStartupAsDouble+=delay;
                Finger(WorldPhase.Ended,start+new Vector2(8,4)); Release();
                Check(_orders==beforeTap+1&&!_wheel&&!_moving&&_mapTool==MapTool.Pan&&
                    (lastTap-contact).sqrMagnitude<.0001f,"tap swallowed by long press on release at "+delay);
                Finger(WorldPhase.Began,start);
                Time.realtimeSinceStartupAsDouble+=delay;
                Finger(WorldPhase.Canceled,start); Release();
                Check(_orders==beforeTap+1&&!_wheel,"canceled touch selected a target");
            }
            var camp=new WorldBuilding {Id=_realm.NextBuildingId++,Kind="camp",Ready=true};
            _realm.Buildings.Add(camp);
            _worldBuilding=camp.Id;
            Check(CanCampRallyHold(),"rally test needs a ready facility");
            var beforeRally=_orders;
            int savedBeforeRally=_autoSaves;
            Finger(WorldPhase.Began,start);
            Time.realtimeSinceStartupAsDouble+=.85;
            Finger(WorldPhase.Ended,start); Release();
            Check(_orders==beforeRally+1&&_autoSaves==savedBeforeRally&&!camp.RallyEnabled,"release planted an unintended rally flag");
            Finger(WorldPhase.Began,start);
            Time.realtimeSinceStartupAsDouble+=.45;
            Finger(WorldPhase.Moved,start);
            Finger(WorldPhase.Ended,start); Release();
            Check(_orders==beforeRally+1&&_autoSaves==savedBeforeRally+1&&camp.RallyEnabled,"held rally should place one flag and consume release");
            _worldBuilding=-1;
            _realm.Buildings.Remove(camp);
            var beforePan=_orders;
            Finger(WorldPhase.Began,start);
            Time.realtimeSinceStartupAsDouble+=.9;
            Finger(WorldPhase.Moved,start+delta);
            Check(!_wheel&&_moving,"late first pan sample opened the wheel");
            Finger(WorldPhase.Ended,start+delta); Release();
            Check(_orders==beforePan && (WorldFocus-(slowStart-AtlasBearing.Units(delta,_cellSize))).sqrMagnitude<.0001f,
                  "low frame rate pan issued a command or lost the drag");
            WorldFocus=slowStart;
            void Hold()
            {
                Finger(WorldPhase.Began,start);
                Time.realtimeSinceStartupAsDouble+=.42;
                Finger(WorldPhase.Moved,start);
                Check(_wheel,"held finger did not open wheel");
            }
            Hold();
            Finger(WorldPhase.Ended,start-new Vector2(0,76)); Release();
            Check(_mapTool==MapTool.Box&&_orders==beforePan,"wheel selection issued an order");
            Finger(WorldPhase.Began,start);
            Finger(WorldPhase.Moved,start+delta);
            Finger(WorldPhase.Canceled,start+delta); Release();
            Check(!_wheel&&_mapTool==MapTool.Pan&&_orders==beforePan,"canceled box leaked");
            Hold();
            Finger(WorldPhase.Moved,start,start+span);
            Finger(WorldPhase.Ended,start); Release();
            Check(!_wheel&&_mapTool==MapTool.Pan&&_orders==beforePan,"second finger issued a command");
            Hold();
            Finger(WorldPhase.Ended,start-span); Release();
            Check(_mapTool==MapTool.Rope,"left sector should arm lasso");
            Finger(WorldPhase.Began,start);
            Finger(WorldPhase.Moved,start+span);
            Finger(WorldPhase.Moved,start+span+new Vector2(0,66));
            Finger(WorldPhase.Moved,start+new Vector2(0,66));
            Check(InsideTrace(start+new Vector2(20,20))&&!InsideTrace(start-span),"lasso bounds");
            Finger(WorldPhase.Ended,start); Release();
            Check(_orders==beforePan&&_mapTool==MapTool.Pan,"lasso sent a march");
            _realm.Empire=false;
            _placingCapital=true;
            _candidate=WorldFocus;
            var keep=_candidate;
            ToggleWorldOverview();
            Mouse(EventType.MouseDown,start); Mouse(EventType.MouseDrag,start+delta); Mouse(EventType.MouseUp,start+delta);
            Check(AtWorldOverview && (_candidate-keep).sqrMagnitude==0 && _orders==beforePan &&
                (WorldFocus-new Vector2(1200,800)+delta/_cellSize).sqrMagnitude<.001f,"overview drag moved blueprint");
            var shifted=WorldFocus;
            Mouse(EventType.ScrollWheel,start,1);
            Check(AtWorldOverview && (WorldFocus-shifted).sqrMagnitude<.001f,"wheel moved the atlas");
            ToggleWorldOverview();
            Check((WorldFocus-keep).sqrMagnitude<.0001f && _placingCapital && _orders==beforePan,"return lost construction preview");
            Mouse(EventType.MouseDown,start); Mouse(EventType.MouseDrag,start+delta); Mouse(EventType.MouseUp,start+delta);
            Check((WorldFocus-keep).sqrMagnitude<.0001f && (_candidate-keep).sqrMagnitude>4 && _orders==beforePan,"drag did not move preview exclusively");
            _placingCapital=false;

            // A moving two-finger pivot on elevated terrain, followed by a
            // surviving finger, must never become a construction or unit order.
            _worldView.elevation=7;
            _cellSize=16;
            WorldFocus=first;
            Vector2 Under(Vector2 p)=>_worldView.GroundPoint(_atlasCenter+AtlasBearing.Units(p-_worldViewport.center,_cellSize));
            var pinned=Under(mid);
            var vertical=new Vector2(0,84);
            Finger(WorldPhase.Began,mid-span,mid+span);
            Finger(WorldPhase.Moved,mid+shift-vertical,mid+shift+vertical);
            Check(MapBearing.Degrees==0 && _cellSize==16 &&
                  (Under(mid+shift)-pinned).sqrMagnitude<.00001f,"twist changed lens or shifted elevated anchor");
            Finger(WorldPhase.Ended,mid+shift-vertical); Release();
            Check(_orders==beforePan,"twist leaked an order");
            var origin=_worldView.GroundPoint(WorldFocus);
            _placingCapital=true;
            _candidate=new Vector2(520,650);
            var at=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(_candidate)-_atlasCenter,_cellSize);
            BeginAtlasDrag(_worldViewport,at);
            ContinueAtlasDrag(_worldViewport,at+new Vector2(96,0));
            Check(_candidate.x==526 && _candidate.y==650,"north-up blueprint drag missed");
            _placingCapital=false;
            CancelAtlasInput();
            ToggleWorldOverview();
            for(int i=0;i<72;i++)
            {
                InspectBearing(5,Vector2.zero);
                foreach(float x in new[]{0f,2400f}) foreach(float y in new[]{0f,1600f})
                {
                    var q=new Vector2(x,y);
                    var pixel=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(q)-_atlasCenter,_cellSize);
                    Check(_worldFrame.Contains(pixel),"rotated map corner clipped");
                    var flat=MapBearing.Inverse(MapBearing.Forward(q));
                    Check((flat-q).sqrMagnitude<.00001f,"inverse missed corner");
                }
            }
            InspectBearing(-MapBearing.Degrees,Vector2.zero);
            ToggleWorldOverview();
            Check((origin-_worldView.GroundPoint(WorldFocus)).sqrMagnitude<.0001f,"return from rotated overview moved focus");
            _worldView.elevation=0;
        }
        void CheckPlannerTray(byte[] map)
        {
            _realm=RealmState.CreateWorld(1,RealmState.CampaignWorld,0,0,1,map);
            _realm.EnableDirectControl();_realm.EnableEmpire();
            _realm.Local.Founded=true;
            _realm.Pawns.Clear();
            _realm.Pause(true);
            _worldView._realm=_realm;
            Event.current=new Event{type=EventType.Repaint};
            BeginPlan();
            Check(_planning,"planner not open");
            var savedBearing=_worldView.Bearing;
            _worldView.Bearing=new AtlasBearing(57,new Vector2(1200,800));
            for(int i=1;i<=10;i++)
                _realm.Pawns.Add(new WorldPawn{Id=i,CommandGroup=i,Kind=WorldPawnKind.Army,Soldiers=1,Troop="guard"});
            foreach(bool left in new[]{false,true})
            foreach(int width in new[]{920,1024,1440})
            foreach(bool sparse in new[]{false,true})
            {
                W=width;H=490;LeftHanded=left;
                _worldViewport=new Rect(0,0,W,H);
                foreach(var p in _realm.Pawns)p.Detached=sparse && p.CommandGroup!=10;
                _checkingDrawers=true;_probeButtons.Clear();_hudBlocks.Clear();
                DrawMarchPlan();
                _checkingDrawers=false;
                Check(_probeButtons.Count==(sparse?5:14),"wrong number of planning buttons");
                for(int j=0;j<_probeButtons.Count;j++)
                {
                    var r=_probeButtons[j];
                    Check(!AtlasAccepts(_worldViewport,r.center) && !AtlasAccepts(_worldViewport,r.center,true),"plan click leaked");
                    for(int k=0;k<j;k++)Check(!r.Overlaps(_probeButtons[k]),"overlapping plan controls");
                }
                Check(AtlasAccepts(_worldViewport,_worldViewport.center),"plan blocks map");
                click="10 队";DrawMarchPlan();
                Check(click==null && _worldPawn==10 && _worldSelectedPawns.Count==1,"group 10 not selectable");
                click="全军";DrawMarchPlan();
                Check(click==null && _worldSelectedPawns.Count==10 && _marchPlan.Count==0,"all army dropped a marker");
                for(int count=0;count<=9;count++)
                foreach(bool subset in new[]{false,true})
                {
                    var card=ArmyPickerBounds(count,subset);
                    Check(card.width<=W-24 && card.height<=H-144 && card.y>=72,"unsafe filter card");
                    Check(!subset || count>2 || card.width*card.height<W*H*.16f,"sparse army picker covers map");
                }
            }
#if UNITY_STANDALONE_OSX
            _page=Page.World;
            Check(DesktopInput(new Event{type=EventType.KeyDown,keyCode=KeyCode.Alpha0},false) &&
                _worldPawn==10 && _worldSelectedPawns.Count==1 && _planning && Paused,"planner key 0 lost draft");
            Check(!DesktopInput(new Event{type=EventType.KeyDown,keyCode=KeyCode.Space},false) && Paused,"space committed a plan");
#endif
            click="放弃";DrawMarchPlan();
            _worldView.Bearing=savedBearing;
            Check(click==null && !_planning && Paused && _notice=="","discard left a stale plan");
        }

        void CheckTacticalPause(byte[] map)
        {
            int savedBeforePlan=_autoSaves;
            _realm=RealmState.CreateWorld(1,RealmState.CampaignWorld,0,0,1,map);
            _realm.EnableDirectControl();_realm.EnableEmpire();
            var c=_realm.Cells[_realm.Local.Capital];
            Check(_realm.Found(c.X,c.Y)=="","plan founding");
            _realm.Advance(31);
            var troops=_realm.Pawns.FindAll(p=>_realm.PawnSoldiers(p)>0);
            Check(troops.Count>=2,"plan fixture");
            var a=troops[0];var b=troops[1];
            ClearWorldSelection();
            _realm.Pause(true);
            long at=_realm.Time;
            BeginPlan();
            Check(_planning,"plan unavailable");
            SelectWorldPawn(a.Id);
            PlanMark(new Vector2(c.X+14,c.Y+14));
            PlanMark(new Vector2(c.X+13,c.Y+16));
            Check(PreviewMarch(a.Id,out int blocked,out string steps)==3 && blocked==0 && steps=="1 → 2",
                "lead route missing or rejected");
            var firstLeg=_marchPlan[0].Preview;
            var nextLeg=_marchPlan[1].Preview;
            Check(firstLeg.Length>=4 && nextLeg.Length>=4 && nextLeg[0]==c.X+14 && nextLeg[1]==c.Y+14,
                "second leg does not start at first mark");
            SelectWorldPawn(b.Id);
            Check(PreviewMarch(b.Id,out blocked,out steps)==0 && steps=="" && blocked==0,"unrelated team inherited route");
            PlanMark(new Vector2(c.X-14,c.Y+14));
            Check(PreviewMarch(b.Id,out blocked,out steps)==4 && steps=="3" && blocked==0,"wrong branch selected");
            Check(PreviewMarch(a.Id,out blocked,out steps)==3 && blocked==0 && steps=="1 → 2" &&
                firstLeg==_marchPlan[0].Preview && nextLeg==_marchPlan[1].Preview,"route changed on selection");
            click="撤一步";DrawMarchPlan();
            Check(click==null&&_marchPlan.Count==2&&_marchPlan[0].Ids[0]==a.Id&&_notice.Contains("撤销"),"undo removed wrong waypoint");
            PlanMark(new Vector2(c.X-14,c.Y+14));
            _realm.Advance(10);
            Check(_realm.Time==at && a.Order==WorldPawnOrder.Idle&&b.Order==WorldPawnOrder.Idle,"plan advanced clock");
            _realm.WatchWorld=true;
            Check(CommitPlan()!=""&&_realm.Paused,"spectator committed plan");
            _realm.WatchWorld=false;
            _worldView.BlockedX=c.X-14;
            Check(PreviewMarch(b.Id,out blocked,out steps)==4 && blocked==3 && _marchPlan[2].Preview==null,
                "blocked preview crossed water");
            Check(CommitPlan()!=""&&a.Order==WorldPawnOrder.Idle&&b.Order==WorldPawnOrder.Idle,"water destination ignored");
            _worldView.BlockedX=float.NaN;
            _marchPlan[2].Goals[0]=new Vector2(-1,0);
            Check(CommitPlan()!=""&&_realm.Paused&&a.Order==WorldPawnOrder.Idle,"failed plan partially dispatched");
            UndoMark();
            PlanMark(new Vector2(c.X-14,c.Y+14));
            LeftHanded=true;
            click="执行";DrawMarchPlan();
            LeftHanded=false;
            Check(!_realm.Paused&&_autoSaves==savedBeforePlan+1&&click==null&&a.Order==WorldPawnOrder.Move&&b.Order==WorldPawnOrder.Move&&a.Route.Length>=6&&
                  a.Started==at&&b.Started==at&&a.ToX==c.X+13&&b.ToX==c.X-14,"simultaneous plan "+_notice);
            Check(!_planning&&_marchPlan.Count==0&&_realm.ValidWorld(),"stale plan or bad state");
        }
        void CheckCloseProjection()
        {
            _worldView.CheckWatch();
            var d=new Vector2(12.25f,-7.5f);
            float previous=0;
            for(int i=1;i<=360;i++)
            {
                float zoom=i*.1f;
                var pixels=AtlasBearing.Pixels(d,zoom);
                foreach(var viewport in new[]{new Vector2(1536,1088),new Vector2(960,680),new Vector2(2400,1080)})
                {
                    var extent=AtlasBearing.Pixels(AtlasBearing.Units(viewport,zoom),zoom);
                    Check((viewport-extent).sqrMagnitude<.00001f,"clipped map frame");
                }
                float sy=AtlasBearing.VerticalScale(zoom);
                Check(sy>previous && sy<=zoom && (zoom>8 || sy==zoom),"non-monotonic zoom");
                previous=sy;
                Check((AtlasBearing.Units(pixels,zoom)-d).sqrMagnitude<.000001f,"screen round trip");
            }
            double ideal=36/Math.Sqrt(1+WorldAtlasView.ProjectionSlope*WorldAtlasView.ProjectionSlope);
            Check(Math.Abs(previous-ideal)<.03,"tilted camera stretches buildings");
            _worldView.elevation=4;
            _cellSize=8;
            var focus=new Vector2(1200,800);
            WorldFocus=focus;
            var offset=new Vector2(143,-91);
            var target=_worldView.GroundPoint(_atlasCenter+offset/8);
            InspectZoom(4.5f,offset);
            for(int i=0;i<72;i++)
            {
                InspectBearing(5,offset);
                var projected=_worldView.PreviewFoot(target);
                var error=AtlasBearing.Pixels(projected-_atlasCenter,_cellSize)-offset;
                Check(error.sqrMagnitude<.25f,"close rotation moved anchor");
            }
            _worldView.elevation=0;
        }
        void CheckAssaultSelection(byte[] map)
        {
            var field=RealmState.CreateWorld(2718,RealmState.CampaignWorld,0,0,1,map);
            field.EnableDirectControl();field.EnableEmpire();
            var home=field.Cells[field.Local.Capital];
            Check(field.Found(home.X,home.Y)=="","assault camera capital");
            field.Advance(31);
            Province target=null;
            float best=float.MaxValue;
            foreach(var c in field.Cells)
            {
                if(c.Owner>=0 || c.Capital || c.Garrison!=2)continue;
                float dx=c.X-home.X,dy=c.Y-home.Y;
                if(dx*dx+dy*dy>=best)continue;
                best=dx*dx+dy*dy;target=c;
            }
            Check(target!=null,"missing assault target");
            var ids=new List<int>();
            long arrival=field.Time;
            field.FieldPoint(target.Id,out float x,out float y);
            foreach(var p in field.Pawns)
            {
                if(field.PawnSoldiers(p)==0 || field.MovePawn(p.Id,x,y,target.Id)!="")continue;
                ids.Add(p.Id);
                arrival=Math.Max(arrival,p.Arrives);
            }
            Check(ids.Count>=4,"assault muster");
            WorldHudProbe Arm(bool subset=false)
            {
                var panel=new WorldHudProbe{_realm=field,_viewingRealm=field};
                panel._worldView._realm=field;
                panel.ResizeAtlas(new Rect(0,0,panel.W,panel.H));
                panel._cellSize=12;
                panel.ClearWorldSelection();
                panel._worldSelectedPawns.AddRange(ids);
                panel._worldSelectedPawns.Reverse();
                if(subset)panel._worldSelectedPawns.RemoveAt(0);
                panel.SyncWorldLeader();
                panel.RefreshWorldRoster();
                Check(panel.PartyActivity(field.Pawn(panel._worldPawn),out bool moving,out _)=="进攻中" && moving,
                    "attack status");
                return panel;
            }
            var follow=Arm();
            var dismiss=Arm();
            var choose=Arm();
            var subset=Arm(true);
            var reset=Arm();
            var lost=Arm();
            var build=Arm();
            var all=new[]{follow,dismiss,choose,subset,reset,lost,build};
            void CheckRings(WorldHudProbe panel,bool arrivals)
            {
                var view=panel._worldView;
                view.SetSelections(panel._worldSelectedPawns,panel._worldSelectedBuildings,panel._selectedAssault,false);
                foreach(int id in ids)
                {
                    Check(view.ShowPawnRing(id)==arrivals,"missing or stale handoff ring");
                    Check(!view.InOrders(id),"retired soldier acquired orders");
                }
            }
            follow._worldView.SetSelections(follow._worldSelectedPawns,follow._worldSelectedBuildings,null,false);
            foreach(int id in ids)Check(follow._worldView.ShowPawnRing(id) && follow._worldView.InOrders(id),"march ring");
            field.Advance(arrival-field.Time);
            var job=field.Jobs.Find(j=>j.Side==field.Player && j.To==target.Id && j.Arrival(0)!=null);
            Check(job!=null && job.Number==ids.Count,"missing assault");
            foreach(var panel in all)
            {
                panel.RefreshWorldRoster();
                Check(panel._worldPawn<0 && panel._worldSelectedPawns.Count==0 &&
                    panel._selectedAssault==(panel==subset?null:job),"wrong party followed");
                CheckRings(panel,panel!=subset);
            }
            Event.current=new Event{type=EventType.Repaint};
            foreach(bool left in new[]{false,true})
            {
                follow.LeftHanded=left;
                follow._hudBlocks.Clear();
                follow.DrawThumbShortcuts();
                Check(follow._hudBlocks.Contains(follow.ActivityBar) &&
                    !follow.AtlasAccepts(follow._worldViewport,follow.ActivityBar.center),"battle card leaked to map");
            }
            dismiss.ClearWorldSelection();
            int worker=field.Pawns.Find(p=>p.Kind==WorldPawnKind.Farmer).Id;
            choose.SelectWorldPawn(worker);
            CheckRings(dismiss,false);
            CheckRings(choose,false);
            Check(choose._worldView.ShowPawnRing(worker),"lost replacement selection");
            reset.ResetWorldCommands();
            build._worldBuildOpen=true;
            build.RefreshWorldRoster();
            build._worldBuildOpen=false;
            field.Jobs.Remove(job);
            lost.RefreshWorldRoster();
            Check(lost._selectedAssault==null && lost._worldPawn==-1,"retired defeat kept selection");
            field.Jobs.Add(job);
            field.Advance(1);
            follow.RefreshWorldRoster();
            Check(follow._selectedAssault==job && job.LastExchange>0,"first exchange lost selection");
            CheckRings(follow,false);
            for(int i=0;i<12 && field.Jobs.Contains(job);i++)field.Advance(2);
            foreach(var panel in all)
            {
                panel.RefreshWorldRoster();
                Check(panel._selectedAssault==null,"stale battle card");
                if(panel!=follow)Check(panel._worldPawn==(panel==choose?worker:-1),"victory stole another selection");
            }
            Check(target.Owner==field.Player && job.Occupant(0)!=null && job.Number==follow._worldSelectedPawns.Count,
                "missing victory selection");
            for(int i=0;i<job.Number;i++)Check(follow._worldSelectedPawns[i]==job.Occupant(i).Id,"wrong veteran");
            var survivor=job.Occupant(0);
            var screen=follow._worldView;
            screen._clock=job.LastExchange;
            var approach=new GarrisonWalk(new float[]{5,3,5,5,2,5},job.LastExchange+.28,1.85f);
            screen._actors[survivor.Id]=(survivor,approach);
            Check(follow.PartyActivity(survivor,out bool walking,out bool guard)=="进驻中" && !walking && guard,
                "capture frame flashed the final guard status");
            screen._clock+=1;
            Check(follow.PartyActivity(survivor,out _,out guard)=="进驻中" && guard,"lost offscreen walk");
            screen._actors[survivor.Id]=(new WorldPawn{Id=survivor.Id},approach);
            Check(!screen.EnteringGarrison(survivor),"reused pawn id inherited garrison status");
            screen._actors[survivor.Id]=(survivor,approach);
            screen._clock+=4;
            Check(follow.PartyActivity(survivor,out _,out guard)=="已驻防" && guard,"stale offscreen walk");
            screen._clock=job.LastExchange+1;
            follow.SendWorldParty(new Vector2(target.X+9,target.Y+8));
            Check(follow.PartyActivity(survivor,out walking,out guard)=="行军中" && walking && !guard &&
                follow._acceptedOrders.Count==job.Number,"redirect ignored survivors");
            Console.WriteLine($"PASS battle selection on both hands, {ids.Count} attackers, {job.Number} redirected, no stolen input");
        }

        void CheckWorldGroups()
        {
            W=920; H=490;
            ResizeAtlas(new Rect(0,0,W,H));
            ResetWorldCommands(); ClearWorldSelection();
            _cellSize=6;
            Event.current=new Event{type=EventType.Repaint};
            var c=_realm.Cells[_realm.Local.Capital];
            Check(!_realm.Local.Founded && !WorldCardsVisible,"cards covered workers");
            Check(_realm.PlaceWorldBuilding("base",c.X,c.Y,360)!="","invalid facing accepted");
            Check(_realm.PlaceWorldBuilding("base",c.X,c.Y,137)=="","cannot place test city");
            _worldBuilding=_realm.Buildings.Find(b=>b.Kind=="base").Id;
            _worldSelectedBuildings.Add(_worldBuilding);
            RefreshWorldRoster();
            Check(_worldBuilding>=0 && !WorldCardsVisible,"construction panel lost selection");
            _realm.Advance(30);
            RefreshWorldRoster();
            Check(_realm.Local.HomeFacing==137,"lost base facing");
            Check(_worldBuilding<0 && _worldSelectedBuildings.Count==0,"completed scaffold hides army cards");
            _layerBar=new Rect(12,76,100,44);
            _layerInfo=new Rect(12,126,330,240);
            Check(!AtlasAccepts(_worldViewport,_layerBar.center)&&!AtlasAccepts(_worldViewport,_layerInfo.center),"territory controls leak taps");
            _layerBar=_layerInfo=default;
            Check(!_ordersOpen && AtlasAccepts(_worldViewport,WorldCommandArea.center),"idle deck blocks map");
            Check(!AtlasAccepts(_worldViewport,WorldOrderToggle.center),"toggle leaks taps");
            _groups=true;
            Check(!AtlasAccepts(_worldViewport,_worldFrame.center),"modal leaked a tap");
            ReadWorldCards();
            BeginNewGroup();
            Check(!_groups && _ordersOpen && _worldAction==WorldAction.Store && _worldStoreSlot==1 && _worldSelectedPawns.Count==c.Garrison-1,"new group did not pick idle troops");
            ClearWorldSelection();
            Press("编队"); Press("收起");
            Check(AtlasAccepts(_worldViewport,WorldCommandArea.center),"collapsed deck blocks map");
            Press("编队");
            Check(WorldCardsVisible && !AtlasAccepts(_worldViewport,WorldCommandArea.center),"cards leaked to map");
            Check(AtlasAccepts(_worldViewport,_worldFrame.center),"deck covered play area");
            Press("快速分队");
            Check(!AtlasAccepts(_worldViewport,_worldFrame.center),"split confirmation allowed map orders");
            Press("保存");
            DrawWorldOrders();
            Check(cardX>W/2 && WorldOrderToggle.center.x>W/2,"right hand deck not at right");
            LeftHanded=true; DrawWorldOrders();
            Check(cardX<W/2 && WorldOrderToggle.center.x<W/2,"left hand deck did not mirror");
            LeftHanded=false;
            WorldFocus=new Vector2(250,250);
            Time.realtimeSinceStartupAsDouble=15;
            Press("1队 · 2");
            Check(_worldSelectedPawns.Count==2 && (WorldFocus-new Vector2(250,250)).sqrMagnitude<.01f,"first tap must only select");
            Time.realtimeSinceStartupAsDouble+=.2;
            Press("1队 · 2");
            Check((WorldFocus-new Vector2(250,250)).sqrMagnitude>1,"double tap failed to focus");
            Press("合选"); Press("2队 · 2"); Press("3队 · 1"); Press("3队 · 1"); Press("完成");
            Check(_worldSelectedPawns.Count==4 && new HashSet<int>(_worldSelectedPawns).Count==4,"merge duplicates or toggle failed");
            Press("半队 2");
            Check(_worldSelectedPawns.Count==2 && c.Garrison==6,"half selection should not mobilize anyone");
            var assigned=_realm.Pawn(_worldPawn);
            Check(!assigned.Detached,"preselection detached a soldier");
            MoveWorldPawn(assigned.Id,new Vector2(-1,c.Y));
            Check(!assigned.Detached && c.Garrison==6,"blocked march detached a soldier");
            MoveWorldPawn(assigned.Id,new Vector2(c.X+18,c.Y+12));
            Check(assigned.Detached && c.Garrison==5,"march did not detach its subject");
            Press("1队 1·派1"); Check(!_worldSelectedPawns.Contains(assigned.Id),"team command recalled detached member");
            Press("军令"); Press("归队"); Press("1队 · 1");
            Press("1队 · 2"); Check(_worldSelectedPawns.Contains(assigned.Id),"explicit rejoin failed");
            Press("军令"); Press("存入 3 队"); Press("追加");
            Press("3队 · 3"); Check(_worldSelectedPawns.Count==3,"append failed");
            int leader=_worldPawn;
            WorldFocus=new Vector2(250,250);
            float scale=_cellSize;
            Time.realtimeSinceStartupAsDouble+=1;
            HandleWorldHome(false,true,true,false);
            Time.realtimeSinceStartupAsDouble+=.7;
            HandleWorldHome(false,true,false,false);
            Check(_peekScale>0 && !AtlasAccepts(_worldViewport,_worldFrame.center),"peek leaks commands");
            Check(!HandleWorldHome(true,false,false,false) && (WorldFocus-new Vector2(250,250)).sqrMagnitude<.01f &&
                _cellSize==scale && leader==_worldPawn && _worldSelectedPawns.Count==3,"long press did not restore camera and selection");
            HandleWorldHome(false,true,true,false);
            Time.realtimeSinceStartupAsDouble+=.7;
            HandleWorldHome(false,true,false,false);
            HandleWorldHome(false,true,false,true);
            Check(!HandleWorldHome(true,false,false,false) && _peekScale==0 &&
                (WorldFocus-new Vector2(250,250)).sqrMagnitude<.01f,"canceled hold became a visit");
            HandleWorldHome(false,true,true,false);
            Check(HandleWorldHome(true,false,false,false),"short tap did not open city");
            FrameHome(c);
            HandleWorldHome(false,true,true,false);
            Check(HandleWorldHome(true,false,false,false),"repeat tap must always return home");
            var capitalFoot=WorldPoint(c);
            foreach(float previous in new[]{WorldFit,5f,43f,96f})
            {
                _cellSize=previous;
                FocusCapital(capitalFoot);
                Check(_cellSize==16f && (WorldFocus-capitalFoot+new Vector2(0,4.7f)).sqrMagnitude<.001f,
                      "capital zoom or framing changed with previous view");
            }
            Press("编队"); Press("平移"); PreviewWorldShift(new Vector2(c.X+18,c.Y+14),false);
            Press("返回"); Check(c.Garrison==5,"preview changed garrison");
            Press("平移"); PreviewWorldShift(new Vector2(c.X+18,c.Y+14),false); Press("移动");
            Check(c.Garrison==3 && _realm.Pawn(leader).Order==WorldPawnOrder.Move,"move confirmation did not mobilize selected group");
            Press("军令"); Press("驻守");
            Check(_realm.Pawn(leader).Order==WorldPawnOrder.Idle,"hold command not executed");
            Press("回营"); Press("回营");
            Check(_realm.Pawn(leader).Order==WorldPawnOrder.Move && c.Garrison==3,"rally double-counted soldiers");
            _realm.Pawns.Remove(_realm.Pawn(leader));
            RefreshWorldRoster();
            Check(_worldSelectedPawns.Count==2 && _worldPawn!=leader,"consumed pawn kept control of group");
            Press("军令"); Press("清选");
            Check(_worldSelectedPawns.Count==0 && _worldPawn==-1,"clear failed");
            Press("编队"); Press("招募"); Press("招募 +2");
            Check(_realm.Jobs.Exists(j=>j.Kind=="raise" && j.Side==_realm.Player),"recruit unreachable");
            _placingCapital=true;
            Check(!WorldCardsVisible,"build preview must own bottom bar");
            _placingCapital=false;
            ClearWorldSelection(); ResetWorldCommands();
            var camp=new WorldBuilding { Id=_realm.NextBuildingId++, Kind="camp" };
            _realm.Buildings.Add(camp);
            _worldBuilding=camp.Id;
            DrawWorldContext();
            Check(contextButtons==0,"unfinished camp can recruit");
            camp.Ready=true;
            foreach(bool left in new[]{false,true}) {
                LeftHanded=left;
                contextButtons=0;
                DrawWorldContext();
                Check(contextButtons==1 && (WorldContext.center.x<W/2)==left,"camp action not mirrored");
                Check(AtlasAccepts(_worldViewport,new Vector2(W/2,H-50)),"camp blocks bottom center");
                Check(!AtlasAccepts(_worldViewport,WorldContext.center),"camp tap leaks to map");
            }
            LeftHanded=false;
            _realm.Buildings.Remove(camp);
            ClearWorldSelection();
            _realm.Empire=true;
            var army=_realm.Pawns.FindAll(v=>v.Kind==WorldPawnKind.Army&&_realm.PawnSoldiers(v)>0);
            Check(army.Count>=3,"test needs three soldiers");
            army[0].Troop=army[2].Troop="bow";
            army[1].Troop="guard";
            _worldSelectedPawns.Add(army[0].Id);
            _worldSelectedPawns.Add(army[1].Id);
            SyncWorldLeader();
            var order=army[1].Order;
            var pt=_worldFrame.center;
            BeginAtlasDrag(_worldViewport,pt);
            Time.realtimeSinceStartupAsDouble+=.42;
            ContinueAtlasDrag(_worldViewport,pt-new Vector2(96,68));
            Check(WheelSector()==5&&ContextWheel()[5]=="筛兵","missing army sector");
            FinishTrace(_worldViewport);
            Check(_groups&&_quickSelect&&_subsetOnly,"scope lost");
            CountArmy(true);
            Check(_typeCount[2]==1&&_typeCount[RealmState.FarmerUnit]==2,"outside archer in local count");
            FilterArmy(2,true);
            Check(_worldPawn==army[0].Id&&_worldSelectedPawns.Count==1&&army[1].Order==order,"subset issued an order");
            FilterArmy(2,false);
            Check(_worldSelectedPawns.Contains(army[2].Id),"global mode lost outside archer");
            ClearWorldSelection();
            SelectWorldPawn(0);
            Check(ContextWheel()[1]=="采集","farmer commands missing");
            ClearWorldSelection();
            var neutral=_realm.Cells.Find(cell=>cell.Owner<0 && cell.Site!=WorldSite.Clearing);
            neutral.X=c.X+15; neutral.Y=c.Y+16;
            var idle=army.Find(unit=>unit.Order==WorldPawnOrder.Idle);
            SelectWorldPawn(idle.Id);
            _worldView.hidden=neutral.Id;
            AttackWorldSite(neutral.Id);
            Check(idle.Order==WorldPawnOrder.Idle,"attacked a hidden site");
            _worldView.hidden=-1;
            AttackWorldSite(neutral.Id);
            Check(idle.Order==WorldPawnOrder.Attack && idle.TargetSite==neutral.Id,"neutral tap did not target site");
            ClearWorldSelection();
            ClearWorldSelection();
            Check(army.Count>=4,"pager needs a full first row");
            foreach(var a in army){ a.CommandGroup=0;a.Detached=false; }
            for(int i=0;i<4;i++)army[i].CommandGroup=i<3?i+1:10;
            Press("编队");
            Press("翻页 1/2");Press("10队 · 1");
            Check(_worldPawn==army[3].Id,"fourth active group unreachable");
            Press("军令");Press("翻页 1/4");Press("翻页 2/4");Press("翻页 3/4");
            Press("存入 10 队");Check(_worldStoreSlot==10,"cannot save tenth group");Press("返回");
            foreach(var a in army)if(a.CommandGroup!=0)a.Detached=true;
            Press("军令");Press("归队");Press("翻页 1/2");Press("10队 · 1");
            Check(!army[3].Detached&&army[0].Detached,"rejoin pager lost target");
            ClearWorldSelection();
#if UNITY_STANDALONE_OSX
            _page=Page.World;
            Check(DesktopInput(new Event{type=EventType.KeyDown,keyCode=KeyCode.Alpha0},false)
                && _worldPawn==army[3].Id,"number 0 must select group 10");
#endif
            _realm.Empire=false;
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
                Vector2 Pixel(Vector2 point)=>_worldViewport.center+AtlasBearing.Pixels(point-_atlasCenter,_cellSize);
                var center=Pixel(WorldPoint(c));
                Check(_cellSize==16 && MapBearing.Degrees==0,"opening lens");
                float radius=(_realm.FoundRadius+.5f)*_cellSize;
                float ry=(_realm.FoundRadius+.5f)*AtlasBearing.VerticalScale(_cellSize);
                Check(center.x-radius>=0 && center.x+radius<W && center.y-ry>70 &&
                      center.y+ry<H-(placing?80:0),"build area behind HUD");
                int shown=0;
                for(int j=0;j<3;j++) {
                    var point=Pixel(GatherPoint(c,j));
                    if(AtlasAccepts(_worldViewport,point) && point.x>24 && point.x<W-24 &&
                       point.y>96 && point.y<H-(placing?80:0)){ shown++; continue; }
                    // Very short displays cannot fit all three at once at
                    // command scale. A short pan must reveal each deposit.
                    var before=WorldFocus;
                    var delta=_worldFrame.center-point;
                    var from=_worldFrame.center-delta*.5f;
                    Check(_worldFrame.Contains(from) && _worldFrame.Contains(from+delta),"resource too far to pan");
                    BeginAtlasDrag(_worldViewport,from);
                    ContinueAtlasDrag(_worldViewport,from+delta);
                    CancelAtlasInput();
                    point=Pixel(GatherPoint(c,j));
                    Check(AtlasAccepts(_worldViewport,point) && (point-_worldFrame.center).sqrMagnitude<.01f &&
                        _cellSize==16 && MapBearing.Degrees==0,$"deposit {j} unreachable at {point.x},{point.y} seed={_realm.LayoutIndex} safe={W}x{H} placing={placing}");
                    WorldFocus=before;
                }
                Check((placing || shown>=1) && (H<720 || shown==3),$"opening resources {shown} seed={_realm.LayoutIndex} safe={W}x{H}, placing={placing}");
                Check(!AtlasAccepts(_worldViewport,new Vector2(-40,100)) &&
                      !AtlasAccepts(_worldViewport,new Vector2(100,H+8)),"unsafe edge accepted a command");
            }
        }
        void CheckQuickControls(byte[] map)
        {
            _realm=RealmState.CreateWorld(0,RealmState.CampaignWorld,0,0,1,map);
            _realm.EnableDirectControl();
            var capital=_realm.Cells[_realm.Local.Capital];
            Check(_realm.PlaceWorldBuilding("base",capital.X,capital.Y)=="","quick controls need a capital");
            _realm.Advance(30);
            _realm.EnableEmpire();
            _checkingDrawers=true;
            var troops=_realm.Pawns.FindAll(p=>p.Kind==WorldPawnKind.Army);
            Check(troops.Count>0,"quick controls need an army");
            for(int i=0;i<troops.Count;i++)troops[i].CommandGroup=i%5+1;
            Event.current=new Event{type=EventType.Repaint};
            bool Overlap(Rect a,Rect b)=>a.x<b.xMax && b.x<a.xMax && a.y<b.y+b.height && b.y<a.y+a.height;
            foreach(float width in new[]{920f,1024f,1280f,1610f})
            foreach(bool left in new[]{false,true})
            foreach(bool selected in new[]{false,true})
            {
                ClearWorldSelection();
                W=width;H=490;LeftHanded=left;_worldViewport=new Rect(0,0,W,H);
                _cellSize=16;_hudBlocks.Clear();_probeButtons.Clear();
                if(selected){_worldSelectedPawns.Add(troops[0].Id);SyncWorldLeader();}
                DrawQuickGroupStrip();
                Check(_probeButtons.Count>2,"missing quick strip");
                int quickCount=_probeButtons.Count;
                DrawThumbShortcuts();
                Check(_probeButtons.Count-quickCount==(selected?0:3),"wrong actions for current selection");
                for(int k=quickCount;k<_probeButtons.Count;k++)
                {
                    var idleItem=_probeButtons[k];
                    Check(ActivityBar.Contains(idleItem.center) && !AtlasAccepts(_worldViewport,idleItem.center),
                        "idle action leaked through");
                    for(int j=0;j<k;j++)Check(!Overlap(idleItem,_probeButtons[j]),"idle toolbar overlap");
                }
                _probeButtons.RemoveRange(quickCount,_probeButtons.Count-quickCount);
                foreach(var r in _probeButtons)
                {
                    Check(!Overlap(r,selected?DockArea:ActivityBar)&&!Overlap(r,WorldNote(500)),
                        "quick actions overlap group toggle, orders or tutorial");
                    Check(!AtlasAccepts(_worldViewport,r.center),"quick action tap reached map");
                }
            }
            // The JSON round trip turns null troop names into empty strings.
            troops[0].Troop="";
            foreach(var t in troops.GetRange(1,troops.Count-1))t.Troop=null;
            CountArmy(false);
            Check(_typeCount[0]==troops.Count && WorldTroop(troops[0])=="guard","restored guard missing in roster");
            FilterArmy(0,false);
            Check(_worldSelectedPawns.Count==troops.Count,"guard filter missed a restored city soldier");
            var total=_worldSelectedPawns.Count;
            Check(total>1 && !_membersOpen,"uniform army should start with a compact tray");
            // IMGUI commits a button before EnhancedTouch reports that same
            // finger's Ended phase on the following map repaint.
            void TouchFrame(WorldPhase phase,Vector2 point)
            {
                Touch.activeTouches.Clear();
                Touch.activeTouches.Add(new Touch{touchId=7,phase=phase,screenPosition=point});
                Event.current=new Event{type=EventType.Repaint};
                AtlasInput(_worldViewport);
            }
            void NoFingers()
            {
                Touch.activeTouches.Clear();
                AtlasInput(_worldViewport);
            }
            void CheckTool(MapTool tool,Vector2 control,Action press)
            {
                Check(!AtlasAccepts(_worldViewport,control,true),"touch must start in the toolbar");
                var center=_worldViewport.center;
                int orders=_orders;
                TouchFrame(WorldPhase.Began,control);
                press();
                Check(_mapTool==tool,"toolbar did not arm "+tool);
                TouchFrame(WorldPhase.Ended,control);
                Check(_mapTool==tool && _orders==orders,"button release cleared "+tool);
                if(tool==MapTool.Box)
                {
                    NoFingers();
                    TouchFrame(WorldPhase.Began,control);
                    press();
                    TouchFrame(WorldPhase.Ended,control);
                    Check(_mapTool==MapTool.Pan,"second box tap did not toggle it off");
                    NoFingers();
                    TouchFrame(WorldPhase.Began,control);
                    press();
                    TouchFrame(WorldPhase.Ended,control);
                }
                // Begin a drag immediately without an empty repaint between fingers.
                var first=WorldFocus;
                TouchFrame(WorldPhase.Began,center);
                TouchFrame(WorldPhase.Moved,center+new Vector2(95,28));
                Check(_mapTool==tool && _stroke.Count>=2 && _moving && (WorldFocus-first).sqrMagnitude<.0001f,
                    "drawing tool panned the map "+tool);
                TouchFrame(WorldPhase.Canceled,center);
                NoFingers();
                Check(_mapTool==MapTool.Pan && _stroke.Count==0 && _orders==orders && _worldSelectedPawns.Count==total,
                    "canceled stroke leaked an order "+tool);
                CancelAtlasInput();
            }
            ResizeAtlas(new Rect(0,0,W,H));
            _cellSize=16;
            WorldFocus=new Vector2(capital.X,capital.Y);
            foreach(bool left in new[]{false,true})
            {
                LeftHanded=left;
                _hudBlocks.Clear();_probeButtons.Clear();
                DrawQuickGroupStrip();
                CheckTool(MapTool.Box,_probeButtons[0].center,()=>{click="框选";DrawQuickGroupStrip();});
                foreach(string label in new[]{"画路","巡逻"})
                {
                    _hudBlocks.Clear();_probeButtons.Clear();
                    ToggleArmyOptions();
                    DrawArmyOptions(DockArea,total);
                    var target=_probeButtons[label=="画路"?0:1].center;
                    CheckTool(label=="画路"?MapTool.Path:MapTool.Patrol,target,()=>{
                        click=label;
                        Check(DrawArmyOptions(DockArea,total) && click==null,"route toolbar "+label);
                    });
                }
            }
            Console.WriteLine("PASS both hands, box, route and patrol survive the button release, drag without pan and cancel safely");
            // The same direct commands are reachable from both hands. Opening
            // the tray, picking a route type or cancelling a preview is free.
            foreach(bool hand in new[]{false,true})
            {
                LeftHanded=hand;
                foreach(string tool in new[]{"画路","巡逻","平移","回营","定位"})
                {
                    _hudBlocks.Clear();
                    ToggleArmyOptions();
                    var row=DockArea;
                    click=tool;
                    Check(DrawArmyOptions(row,total) && click==null && !_ordersOpen && !_groups,"missing direct "+tool);
                    Check(!AtlasAccepts(_worldViewport,new Vector2(row.center.x,row.y-31)),"army command leaked");
                    if(tool=="画路" || tool=="巡逻")
                        Check(_mapTool==(tool=="画路"?MapTool.Path:MapTool.Patrol),"wrong route mode");
                    if(tool=="回营")Check(_worldTargets?.Length==total && _worldAction==WorldAction.Rally,"no rally preview");
                    if(tool=="平移")Check(_worldAction==WorldAction.Shift && _worldTargets==null,"premature move");
                    if(tool!="定位")
                    {
                        click="取消";
                        Check(DrawArmyOptions(row,total)&&click==null,"unreachable cancel "+tool);
                    }
                    Check(!ArmyOptions && _worldTargets==null && _worldSelectedPawns.Count==total &&
                        _worldSelectedPawns.TrueForAll(id=>_realm.Pawn(id).Order==WorldPawnOrder.Idle),"order on cancel "+tool);
                }
            }
            Console.WriteLine("PASS route, patrol, shift, focus, recall, map blocking and cancellation from either hand");
            ChibiTheme.closeNext=true;
            Check(PartyHeading(DockArea,"盾卫") && _membersOpen && total==_worldSelectedPawns.Count,
                "unit heading must expand portraits without issuing orders");
            Check(ChibiTheme.lastMark==UiMark.ChevronUp,"closed roster must point towards the portraits");
            ChibiTheme.closeNext=true;
            Check(PartyHeading(DockArea,"盾卫") && !_membersOpen,"portrait toggle did not close");
            Check(ChibiTheme.lastMark==UiMark.Fold,"collapse and deselect must have different symbols");
            _memberPage=1;
            Check(FirstMember(7)==6 && FirstMember(6)==0 && FirstMember(1)==0,"portrait page out of range");
            _memberPage=2;
            ClearWorldSelection();
            Check(FirstMember(17)==0,"new selection retained the previous portrait page");
            troops[0].Order=WorldPawnOrder.Move;
            click="全军";DrawQuickGroupStrip();
            Check(click==null && _worldSelectedPawns.Contains(troops[0].Id) &&
                _worldSelectedPawns.Count==troops.Count && troops[0].Order==WorldPawnOrder.Move,"all-army shortcut omitted moving units or issued orders");

            // The job at the same coordinates may finish between down and up.
            var button=new Rect(80,280,88,38);
            var original=new Production {Side=_realm.Player,Unit=0,Count=1};
            var replacement=new Production {Side=_realm.Player,Unit=0,Count=1};
            _realm.Orders.Add(original);
            void CancelEvent(Production job,EventType type)
            {
                Event.current=new Event{type=type,mousePosition=button.center};
                click=type==EventType.MouseUp?"撤销":null;
                CancelOrderButton(job,button);
            }
            CancelEvent(original,EventType.MouseDown);
            _realm.Orders.Remove(original);_realm.Orders.Add(replacement);
            CancelEvent(replacement,EventType.MouseUp);
            Check(_realm.Orders.Contains(replacement)&&_autoSaves==0,"replacement job cancelled");
            CancelEvent(replacement,EventType.MouseDown);CancelEvent(replacement,EventType.MouseUp);
            Check(!_realm.Orders.Contains(replacement)&&_autoSaves==1,"matching job could not be cancelled");
        }
        void CheckWorldNotes()
        {
            Event.current=new Event{type=EventType.Repaint};
            foreach(bool left in new[]{true,false})
            foreach(float width in new[]{920f,1000f,1230f,1540f})
            foreach(int count in new[]{0,1,4})
            foreach(bool placing in new[]{false,true})
            {
                W=width;H=490;LeftHanded=left;_placingCapital=placing;_hudBlocks.Clear();
                _worldViewport=new Rect(0,0,W,H);
                _worldSelectedPawns.Clear();
                for(int i=0;i<count;i++) _worldSelectedPawns.Add(i);
                _worldPawn=count==0?-1:0;
                var dock=DockArea;
                var cancel=CancelSelectionArea;
                Check(GroupPanel(0).height==174 && GroupPanel(4).height==336 &&
                    GroupPanel(1).height<GroupPanel(2).height && GroupPanel(4).width<=W-24 &&
                    GroupPanel(4).y>=72 && GroupPanel(0).width*GroupPanel(0).height<W*H*.22f,
                    "group sheet did not adapt to actual rows");
                foreach(var panel in new[]{DetailCard,BuildDrawer,TrainDrawer(1,false),TrainDrawer(2,true),TrainDrawer(6,true)})
                {
                    Check(panel.y>=70 && panel.y+panel.height<=H-10 && panel.x>=12 && panel.xMax<=W-12 &&
                        panel.width*panel.height<W*H*.33f && (panel.center.x<W/2)==left,"unsafe mirrored popup");
                    if(panel==DetailCard)Check(panel.width*panel.height<W*H*.22f && !panel.Contains(new Vector2(W/2,H/2)),"management obscures map centre");
                }
                foreach(int units in new[]{1,2,6})
                {
                    Rect busy=TrainDrawer(units,true),idle=TrainDrawer(units,false);
                    var bar=TrainToolbar(busy,units);
                    Check(bar==TrainToolbar(idle,units) && bar.y>=busy.y+48 && bar.yMax<busy.yMax-(units<=2?68:106),
                        "a new order displaced the controls or put cancel under close");
                    Check(idle.x==busy.x && idle.width==busy.width && idle.y+idle.height==busy.y+busy.height,"training targets moved on completion");
                }
                Check(cancel.y+cancel.height<=dock.y-(count>1?46:0)-6,"cancel covered unit filters");
                foreach(float widthNote in new[]{440f,500f})
                {
                    var bar=WorldNote(widthNote);
                    Check(bar.width==widthNote && bar.x>=14 && bar.xMax<=W-14 && bar.y>=70 &&
                        bar.y+bar.height<=H-(placing||count>0?16:62),"hint outside available play area");
                    Check(left ? bar.x>=dock.xMax+12 : bar.xMax<=dock.x-12,"dock occluded hint");
                    BlockHud(bar);
                    Check(!AtlasAccepts(_worldViewport,new Vector2(bar.xMax-41,bar.center.y)),"dismiss tap issued an order");
                }
                if(count>0&&!placing)
                {
                    Check(AtlasAccepts(_worldViewport,cancel.center),"invisible cancel blocked farmer tap");
                    BlockHud(cancel);
                    Check(!AtlasAccepts(_worldViewport,cancel.center),"cancel tap leaked to the map");
                }
            }
        }
        void CheckCivilianTray(byte[] map,bool left)
        {
            _realm=RealmState.CreateWorld(0,RealmState.CampaignWorld,0,0,1,map);
            _realm.EnableDirectControl();
            _worldViewport=new Rect(0,0,W,H);
            LeftHanded=left;
            _checkingDrawers=true;
            Event.current=new Event{type=EventType.Repaint};
            var worker=_realm.Pawns.Find(p=>p.Kind==WorldPawnKind.Farmer);
            var scout=_realm.Pawns.Find(p=>p.Kind==WorldPawnKind.Scout);
            SelectWorldPawn(worker.Id);
            void Act(string name)
            {
                click=name;
                _probeButtons.Clear();
                if(_worldPawn==worker.Id)FarmerPanel(worker);else ScoutPanel(scout);
                Check(click==null,"missing contextual action "+name);
                foreach(var button in _probeButtons)
                    Check(DockArea.Contains(button.center) && !AtlasAccepts(_worldViewport,button.center),
                        "civilian command escaped the dock");
            }
            Act("建造");
            Check(_worldBuildOpen && _worldPawn==worker.Id,"build swallowed worker selection");
            OpenWorldBuild();
            Act("采粮");
            Check(!_gatherPick && worker.Order==WorldPawnOrder.Gather && _realm.WorkerResource(worker.Worker)==0,
                "one tap grain order "+_notice);
            Act("收钱");
            Check(!_gatherPick && worker.Order==WorldPawnOrder.Gather && _realm.WorkerResource(worker.Worker)>0,
                "one tap money order "+_notice);
            ChibiTheme.closeNext=true;
            Act(null);
            Check(_worldPawn<0 && worker.Order==WorldPawnOrder.Gather,"dismissal cancelled gathering");
            SelectWorldPawn(scout.Id);
            Act("定位");
            Act("回城");
            Check(scout.Order==WorldPawnOrder.Move,"scout has no way home "+_notice);
            Act("停步");
            Check(scout.Order==WorldPawnOrder.Idle && _worldPawn==scout.Id,"stop should retain the scout");
            ChibiTheme.closeNext=true;
            Act(null);
            Check(_worldSelectedPawns.Count==0,"scout not dismissed");
        }
        void CheckPlotSuggestion(byte[] map,byte[] plots,string dir)
        {
            _realm=RealmState.CreateWorld(2718,RealmState.CampaignWorld,0,Era.Kingdom,1,map);
            _realm.InstallCampaignPlots(plots);
            byte[] Read(string file)=>System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir,file+".bytes"));
            _realm.AttachOpenPlots(Read("OpenPlots"));
            _realm.AttachClearance(Read("Clearance"));
            _realm.AttachLandscape(new Plains(Read("LivingPlains")));
            _realm.StartLivingWorld();
            _worldView._realm=_viewingRealm=_realm;
            var home=new Vector2(_realm.Local.HomeX,_realm.Local.HomeY);
            var c=_realm.Local.Capital;
            int money=_realm.Local.Coins,buildings=_realm.Buildings.Count,trials=0;
            foreach(var size in new[]{new Vector2(1280,720),new Vector2(960,490),new Vector2(1600,720)})
            foreach(bool left in new[]{false,true})
            foreach(var angle in new[]{0,45,90,135,180,225,270,315})
            {
                LeftHanded=left;W=size.x;H=size.y;
                ResizeAtlas(new Rect(0,0,W,H));
                _worldView.Bearing=new AtlasBearing(angle,home);
                _worldView.elevation=6;
                var keep=_worldView.PreviewFoot(home);
                _worldView.obstruction=new Rect(keep.x-4,keep.y-16,8,20);
                FocusCapital(keep);
                SetPreviewCell(_worldView.GroundPoint(WorldFocus));
                Vector2 from=_candidate,focus=WorldFocus;
                SuggestWorldPlot(c,"camp");
                var foot=_worldView.PreviewFoot(_candidate);
                var offset=_worldView.PreviewOffsets("camp");
                var body=new Rect(foot.x+offset.x,foot.y+offset.y,offset.width,offset.height);
                var pixel=_worldViewport.center+AtlasBearing.Pixels(foot-_atlasCenter,_cellSize);
                Check(_realm.CanBuildWorld("camp",(int)_candidate.x,(int)_candidate.y)=="" &&
                    Math.Abs(_candidate.x-from.x)<=12 && Math.Abs(_candidate.y-from.y)<=12,"invalid plot suggestion");
                Check(!_worldView.PreviewObstructed(body) && _worldFrame.Contains(pixel) && !DockArea.Contains(pixel),
                    $"plot obscured at {angle} degrees, left={left}, {W}x{H}");
                Check((WorldFocus-focus).sqrMagnitude<.0001f && _realm.Local.Coins==money &&
                    _realm.Buildings.Count==buildings,"suggestion moved the camera or ordered construction");
                CheckPlacementControls(foot,left,angle);
                SetPreviewCell(home);
                Check((_candidate-home).sqrMagnitude==0,"manual site snapped back");
                trials++;
            }
            Console.WriteLine($"PASS {trials} visible barracks plots, 8 angles, both hands, raised terrain and manual override");
        }

        void CheckPlacementControls(Vector2 foot,bool left,int angle)
        {
            var plot=_candidate;
            var view=_worldViewport;
            var focus=_atlasCenter;
            float scale=_cellSize;
            _placingCapital=_checkingDrawers=true;
            _worldBlueprint="camp";
            Event.current=new Event{type=EventType.Repaint};
            foreach(float zoom in new[]{3f,16f,36f,96f})
            {
                // Atlas rendering fills the glass, while input starts in the safe area.
                _worldViewport=new Rect(left?-92:0,-8,W+92,H+8);
                _worldView._scale=_cellSize=zoom;
                _buildRotating=_repeatBuild=false;
                _buildFacing=0;
                _atlasCenter=foot-AtlasBearing.Units(DockArea.center-_worldViewport.center,zoom);
                void Tap(string name)
                {
                    _probeButtons.Clear();
                    click=name;
                    DrawPlacement();
                    Check(click==null,"unreachable placement action "+name);
                }
                Tap("连续建造");
                Check(_repeatBuild && !_buildRotating,"repeat changed bearing");
                Tap("旋转 0°");
                var framed=_atlasCenter;
                Tap("+15°");
                Check(_buildRotating && _buildFacing==15,"advance placement facing");
                Tap("-15°");
                Check(_buildFacing==0 && _repeatBuild && !AtlasAccepts(_worldViewport,RotationBar.center,true),
                    "rotation leaked a map command");
                var center=_worldViewport.center+AtlasBearing.Pixels(foot-_atlasCenter,zoom);
                var reach=_worldView.RotationReach("camp",zoom);
                Vector2 Tip(int facing)
                {
                    double a=(angle+facing)*Math.PI/180;
                    return center+new Vector2(-(float)Math.Sin(a)*reach.x,(float)Math.Cos(a)*reach.y);
                }
                for(int deg=0;deg<360;deg+=5)
                {
                    var p=Tip(deg);
                    Check(_worldFrame.Contains(p) && AtlasAccepts(_worldViewport,p,true) && !WorldNote(500).Contains(p),
                        $"handle hidden {angle}° / {deg}°, {W}x{H}, zoom {zoom}, left={left}");
                }
                _worldView._rotateGuideFrame=Time.frameCount;
                _worldView._rotateCenterScreen=center-_worldViewport.position;
                _worldView._rotateHandleScreen=Tip(0)-_worldViewport.position;
                BeginAtlasDrag(_worldViewport,Tip(0));
                Check(_dragRotate && !_dragPreview,"failed to grab arrow at cutout");
                ContinueAtlasDrag(_worldViewport,Tip(137),true);
                Check(_buildFacing==137,"dragging in a rotated view did not set requested angle");
                CancelAtlasInput();
                Tap("收起");
                Check(!_buildRotating && !_dragRotate && _buildFacing==137 && _repeatBuild &&
                    _cellSize==zoom && MapBearing.Degrees==new AtlasBearing(angle,plot).Degrees &&
                    (_atlasCenter-framed).sqrMagnitude==0 && (_candidate-plot).sqrMagnitude==0,
                    "placement changed during rotation");
            }
            _worldViewport=view;
            _atlasCenter=focus;
            _cellSize=scale;
            _placingCapital=_checkingDrawers=false;
            _overlayBlock=default;
        }

        void CheckFormationGoals(byte[] map)
        {
            _realm=RealmState.CreateWorld(0,RealmState.CampaignWorld,0,0,1,map);
            _realm.EnableDirectControl();
            _realm.Pawns.Clear();
            _worldSelectedPawns.Clear();
            var center=new Vector2(328,917);
            var roles=new[]{"guard","guard","bow","breaker","cavalry","pike","medic","guard"};
            int layouts=0;
            Check(WorldMoveTargets(center,0).Length==0,"empty order");
            foreach(int count in new[]{1,2,3,4,5,7,8,10,19,32,65})
            {
                while(_worldSelectedPawns.Count<count)
                {
                    int id=_worldSelectedPawns.Count;
                    _worldSelectedPawns.Add(id);
                    _realm.Pawns.Add(new WorldPawn{Id=id,Kind=WorldPawnKind.Army,Soldiers=1,Troop=roles[id%roles.Length]});
                }
                float Diameter(int i) => roles[i%roles.Length] switch
                {
                    "breaker"=>3.10f, "cavalry"=>1.9f, _=>1.0f
                };
                foreach(int angle in new[]{0,37,90,179,243,315})
                {
                    _worldView.Bearing=new AtlasBearing(angle,new Vector2(1777,1234));
                    for(int shape=0;shape<=8;shape++)
                    {
                        _formationKind=shape;
                        var goals=WorldMoveTargets(center,count);
                        if(count==1)Check((goals[0]-center).sqrMagnitude<1e-5,"single soldier displaced");
                        foreach(var anchor in new[]{center,Vector2.zero,new Vector2(2400,0),new Vector2(0,1600),new Vector2(2400,1600)})
                        {
                            var pos=WorldMoveTargets(anchor,count);
                            for(int i=0;i<count;i++)
                            {
                                var pt=pos[i];
                                Check(pt.x>=0 && pt.y>=0 && pt.x<2400 && pt.y<1600,"march formation outside map");
                                Check(((pt-pos[0])-(goals[i]-goals[0])).sqrMagnitude<.00001f,"border distorted formation");
                                for(int j=0;j<i;j++)
                                {
                                    float d=(Diameter(i)+Diameter(j))*.5f;
                                    Check((pt-pos[j]).sqrMagnitude>=d*d,"soldiers shared a formation slot");
                                }
                                if(shape==3||shape==2)
                                {
                                    var delta=MapBearing.Forward(pt)-MapBearing.Forward(pos[0]);
                                    Check(Math.Abs(shape==3?delta.y:delta.x)<.002,"formation ignored bearing");
                                }
                            }
                            layouts++;
                        }
                        foreach(var pt in WorldMoveTargets(center,count,rally:true))
                            Check(pt.y>=center.y,"recall placed units behind the gate");
                    }
                }
            }
            _formationKind=3;
            _worldView.Bearing=default;
            _realm.Pawns.ForEach(p=>p.Troop="guard");
            var baseFocus=WorldFocus;
            float scaleBefore=_cellSize;
            int ordersBefore=_orders;
            foreach(bool left in new[]{false,true})
            {
                LeftHanded=left;
                var strip=new Rect(DockArea.x+7,DockArea.y-134,DockArea.width-14,48);
                for(int turn=0;turn<8;turn++)
                {
                    _checkingDrawers=true; _probeButtons.Clear();click="右转 45°";
                    DrawRankHeading(strip);
                    _checkingDrawers=false;
                    Check(click==null && _formationFacing==45*(turn+1)%360 && _probeButtons.Count==3,"turn command");
                    for(int b=0;b<3;b++)
                    {
                        var r=_probeButtons[b];
                        Check(r.height>=44 && strip.Contains(r.center) && !r.Overlaps(DockArea),"turn target bounds");
                        if(b>0)Check(r.x>=_probeButtons[b-1].xMax,"turn targets overlap");
                    }
                    var dir=WorldMoveTargets(center,5);
                    var icon=RankPreview(3,4,5)-RankPreview(3,0,5);
                    var rank=dir[4]-dir[0];
                    Check(Math.Abs(icon.x*rank.y-icon.y*rank.x)<.002 && icon.x*rank.x+icon.y*rank.y>0,"rank preview");
                    Check(_orders==ordersBefore && (WorldFocus-baseFocus).sqrMagnitude<.001f && _cellSize==scaleBefore &&
                        MapBearing.Degrees==0,"rotating ranks changed camera or issued order");
                }
                click="左转 45°";DrawRankHeading(strip);
                Check(_formationFacing==315 && RankHeading=="西北","left turn");
                click="朝西北";DrawRankHeading(strip);
                Check(_formationFacing==0 && RankHeading=="正北","rank reset");
            }
            LeftHanded=false;
            var line=WorldMoveTargets(center,5);
            Check((line[2]-center).sqrMagnitude<.00001f && line[4].x-line[0].x>=4,"shield line overlapped");
            var chase=WorldMoveTargets(center,5,pursuing:true);
            Check((chase[2]-center).sqrMagnitude<.00001f && chase[4].x-chase[0].x<1.5f,"pursuit lost contact");
            _formationKind=0;
            var two=WorldMoveTargets(center,2);
            Check(((two[0]+two[1])*.5f-center).sqrMagnitude<.00001f,"two guards missed tap center");
            _realm=RealmState.CreateWorld(1,RealmState.CampaignWorld,0,0,1,map);
            _realm.EnableDirectControl();_realm.EnableEmpire();
            var c=_realm.Cells[_realm.Local.Capital];
            Check(_realm.Found(c.X,c.Y)=="","march feedback capital");
            _realm.Advance(31);
            _worldSelectedPawns.Clear();
            foreach(var p in _realm.Pawns)
                if(_realm.PawnSoldiers(p)>0 && _worldSelectedPawns.Count<3)_worldSelectedPawns.Add(p.Id);
            SyncWorldLeader();
            Check(_worldSelectedPawns.Count==3,"party for partial march");
            foreach(int blocked in new[]{0,2})
            {
                _worldView.BlockedMarcher=_worldSelectedPawns[blocked];
                SendWorldParty(new Vector2(c.X+16,c.Y+15));
                Check(_acceptedOrders.Count==2 && !_acceptedOrders.Contains(_worldView.BlockedMarcher) &&
                    _notice.Contains("2/3") && _notice.Contains("1 人未出发"),"missed partial move "+_notice);
            }
            _worldView.BlockedMarcher=-1;
            SendWorldParty(new Vector2(c.X+14,c.Y+17));
            Check(_acceptedOrders.Count==3 && _notice=="已下令 3 人移动","stale partial move notice");
            Console.WriteLine($"PASS {layouts} formation layouts, mixed march spacing, rotated ranks, all four edges, tight pursuit and partial dispatch");
        }
        void CheckRadar(byte[] map,byte[] terrain)
        {
            _realm=RealmState.CreateWorld(1,RealmState.CampaignWorld,0,0,2718,map);
            _realm.EnableDirectControl();_realm.EnableEmpire();
            var home=_realm.Cells[_realm.Local.Capital];
            Check(_realm.Found(home.X,home.Y)=="","found for radar");
            _realm.Advance(31);
            _worldView._realm=_realm;
            _viewingRealm=_realm;
            var radar=new AtlasRadar();
            var provinces=new TerritoryMap(terrain,_realm.Cells.Count);
            provinces.Observe(_realm,true);
            var far=_realm.Cells.Find(c=>!provinces.Visible[c.Id] && c.Owner>=0 && _realm.Powers[c.Owner].Capital==c.Id);
            Check(far!=null && provinces.Visible[home.Id],"missing fog fixture");
            _realm.Jobs.Add(new RealmJob{To=home.Id,ContactTime=21});
            _realm.Jobs.Add(new RealmJob{To=far.Id,ContactTime=21});
            radar.Refresh(_realm,null,true,210,140);
            Check(radar.Pins.Count==0,"radar disclosed missing fog table");
            radar.Refresh(_realm,provinces,true,210,140);
            Check(radar.Pins.TrueForAll(p=>provinces.Visible[p.Site]) &&
                radar.Pins.Exists(p=>p.Type==AtlasRadar.Kind.Home && p.Site==home.Id) &&
                radar.Pins.Exists(p=>p.Type==AtlasRadar.Kind.Battle && p.Site==home.Id) &&
                !radar.Pins.Exists(p=>p.Site==far.Id),"radar disclosed hidden movements");
            var off=new Vector2(far.X+8,far.Y+3);
            Check((radar.Destination(_realm,radar.Project(off))-off).sqrMagnitude<.001f,"invisible marker captured tap");
            provinces.Observe(_realm,false);
            radar.Refresh(_realm,provinces,true,210,140);
            Check(radar.Pins.Count==0,"stale map during fog toggle");
            radar.Refresh(_realm,provinces,false,210,140);
            Check(radar.Pins.Exists(p=>p.Type==AtlasRadar.Kind.Foreign && p.Site==far.Id) &&
                radar.Pins.Exists(p=>p.Type==AtlasRadar.Kind.Battle && p.Site==far.Id) &&
                radar.Pins.Count<=_realm.Powers.Count+_realm.Jobs.Count+5,"neutral clutter or missing capital");
            Check((radar.Destination(_realm,radar.Project(off))-new Vector2(far.X,far.Y)).sqrMagnitude<.001f,"city snap");
            int cases=0;
            _worldSelectedPawns.Add(_realm.Pawns.Find(p=>_realm.PawnSoldiers(p)>0).Id);
            SyncWorldLeader();
            int selected=_worldSelectedPawns[0];
            var order=_realm.Pawn(selected).Order;
            foreach(bool hand in new[]{false,true})
            foreach(var dim in new[]{new Vector2(920,460),new Vector2(1280,646),new Vector2(1580,544)})
            foreach(int angle in new[]{0,23,90,179,270})
            foreach(float zoom in new[]{2f,16f,72f})
            {
                W=dim.x;H=dim.y;LeftHanded=hand;
                ResizeAtlas(new Rect(-32,-10,W+64,H+21));
                _cellSize=zoom;
                _worldView.Bearing=new AtlasBearing(angle,new Vector2(1200,800));
                var destination=new Vector2(1240,790);
                var rect=RadarArea;
                Check(rect.x>=12 && rect.y>LayerButton.yMax && rect.xMax<=W-12 &&
                    rect.yMax+29<ActivityBar.y && (rect.center.x>W/2)==hand,"radar geometry");
                radar.Refresh(_realm,provinces,false,rect.width,rect.height);
                Event.current=new Event{type=EventType.Repaint};
                _hudBlocks.Clear();BlockHud(rect);
                Check(!AtlasAccepts(_worldViewport,rect.center,true),"map accepted radar tap");
                FocusRadar(destination);
                Check(_cellSize==zoom && MapBearing.Degrees==new AtlasBearing(angle,Vector2.zero).Degrees &&
                    (_worldView.GroundPoint(WorldFocus)-destination).sqrMagnitude<.005f,"radar shifted zoom, angle or aim");
                Check(_worldSelectedPawns.Count==1 && _worldPawn==selected && _worldSelectedPawns[0]==selected &&
                    order==_realm.Pawn(selected).Order,"navigation issued order");
                radar.Frame(destination,MapBearing,_worldFrame,zoom);
                var corners=radar.Corners;
                Check(((corners[2]+corners[0])*.5f-radar.Project(destination)).sqrMagnitude<.0001f,"radar center");
                var side=MapBearing.Forward(corners[1])-MapBearing.Forward(corners[0]);
                Check(side.x>=21.99f && Math.Abs(side.y)<.001f,"wrong rotated view direction");
                cases++;
            }
            Console.WriteLine($"PASS {cases} radar views, hidden battles, fog toggle, marker snap, selection and zoom");
        }

        public static void Run(byte[] map,byte[] overview,byte[] plots,byte[] terrain,string dir) {
            new WorldHudProbe().CheckRadar(map,terrain);
            new WorldHudProbe().CheckPlotSuggestion(map,plots,dir);
            new WorldHudProbe().CheckFormationGoals(map);
            new WorldHudProbe().CheckAssaultSelection(map);
            foreach(bool left in new[]{false,true})new WorldHudProbe().CheckCivilianTray(map,left);
            Console.WriteLine("PASS both hands, one-tap harvesting, build return, scout recall, stop and dismiss");
            CheckActorMotion();
            CheckGarrisonWalk();
            new WorldHudProbe().CheckMarchCamera(map,plots,overview);
            var t=new WorldHudProbe();
            t._worldView.Load(overview);
            t._realm=RealmState.CreateWorld(0,RealmState.CampaignWorld,0,0,1,map); t._realm.EnableDirectControl();
            new WorldHudProbe{_realm=t._realm}.CheckWorldNotes();
            new WorldAtlasView().CheckCaptions();
            new WorldAtlasView().CheckFacing();
            new WorldHudProbe().CheckQuickControls(map);
            t._realm.WatchWorld=true;
            Check(t.AtlasAccepts(t._worldViewport,new Vector2(400,25)) &&
                !t.AtlasAccepts(t._worldViewport,new Vector2(1030,25)),"spectator touch targets");
            t._watchClean=true;
            t.SelectAtlasPosition(t._worldViewport,t._worldViewport.center);
            Check(!t._watchClean && t._orders==0,"restoring spectator HUD sent an order");
            t._realm.WatchWorld=false;
            Time.realtimeSinceStartupAsDouble=10;
            Soundscape.Calls=0;
            t.SelectWorldPawn(0);
            Check(t.heard=="select"&&Soundscape.Calls==1&&Soundscape.Reply=="farmer:0:select","farmer voice");
            Check(t._worldSelectedPawns.Count==1 && t._worldWorker==0,"single click selects one farmer");
            Time.realtimeSinceStartupAsDouble=10.25;
            t.SelectWorldPawn(0);
            Check(t.heard=="group"&&Soundscape.Calls==2,"group must answer once");
            t._realm.WatchWorld=true;
            t.WorldAck("move");
            Check(Soundscape.Calls==2&&t.heard=="group","observer issued an order cue");
            t._realm.WatchWorld=false;
            Check(t._worldSelectedPawns.Count==3 && !t._worldSelectedPawns.Contains(4) && !t._worldSelectedPawns.Contains(3),"double click includes wrong type or invisible unit");
            Time.realtimeSinceStartupAsDouble=11;
            t.SelectWorldPawn(4);
            Check(t._worldSelectedPawns.Count==1 && t._worldWorker==-1,"scout not independently selectable");
            Time.realtimeSinceStartupAsDouble=11.6;
            t.SelectWorldPawn(4);
            Check(t._worldSelectedPawns.Count==0 && t._worldPawn==-1,"slow repeat did not deselect");
            t.SelectWorldPawn(4);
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
            var rotated=new Hit{Id=8,Body=new Rect(-50,-40,100,80),Bounds=new Rect(-64,-54,128,108)};
            rotated.ProjectEdges(new Vector2(39,27),new Vector2(0,6),new Vector2(-7,3),4);
            Check(rotated.OnModel(new Vector2(38,26),1) && !rotated.OnModel(new Vector2(38,-26),1),
                  "rotated building counted the empty corner as its model");
            t._scale=1;
            t._buildingHits.Add(rotated);
            t._pawnHits.Add(new Hit{Id=5,Body=new Rect(36,-28,6,6),Bounds=new Rect(10,-50,52,52)});
            Check(t.PickPawn(new Vector2(38,-26))==5 && t.PickBuilding(new Vector2(42,22))==8 &&
                t.PickBuilding(new Vector2(-51,-32))==8,"overlap priority or thumb padding");
            var column=new List<Hit>{
                new Hit{Id=0,Body=new Rect(149,-38,46,74),Bounds=new Rect(146,-38,52,74)},
                new Hit{Id=1,Body=new Rect(37,-25,9,13),Bounds=new Rect(17,-45,52,52)}
            };
            t.ResolveTargets(new Vector2(175,-34),column,out int member);
            Check(member==0,"outer mounted model missed beyond column center");
            t.ResolveTargets(new Vector2(43,-18),column,out member);
            Check(member==1,"enemy model inside projected empty corner");
            var other=t.ResolveTargets(new Vector2(38,-26),column,out member);
            Check(member<0 && other.Pawn==5,"march padding took a soldier");
            other=t.ResolveTargets(new Vector2(25,5),column,out member);
            Check(member<0 && other.Building==8,"march padding took a wall");
            t._siteLabels.Add(new Hit{Id=6,Bounds=new Rect(150,-45,43,25)});
            other=t.ResolveTargets(new Vector2(175,-34),column,out member);
            Check(member<0 && other.Site==6,"march stole a visible name");
            t._siteLabels.Clear();
            t._buildingHits.Clear(); t._pawnHits.Clear();
            var hits=new List<Hit>{new Hit{Id=1,Bounds=new Rect(10,10,42,70)},new Hit{Id=2,Bounds=new Rect(35,10,42,70)}};
            Check(t.Pick(hits,new Vector2(45,40))==2,"overlapping bodies choose wrong nearest center");
            Check(t.Pick(hits,new Vector2(11,11))==1 && t.Pick(hits,new Vector2(2,2))==-1,"body or empty hit mismatch");
            var overlap=new List<Hit>{new Hit{Id=1,Bounds=new Rect(-4,-10,20,20)},new Hit{Id=2,Bounds=new Rect(-10,-2,20,20)}};
            Check(t.Pick(overlap,Vector2.zero)==1,"overview pick");
            t._scale=36;
            Check(t.Pick(overlap,Vector2.zero)==2,"close pick must use screen distance");
            t._pawnHits.Add(new Hit{Id=4,Body=new Rect(0,0,10,10),Bounds=new Rect(0,0,42,42)});
            t._siteHits.Add(new Hit{Id=9,Body=new Rect(20,15,50,50),Bounds=new Rect(20,15,50,50)});
            Check(t.PickPawn(new Vector2(25,25))==-1,"farmer padded hit steals a visible main city tap");
            Check(t.PickPawn(new Vector2(4,4))==4,"actual farmer body is not selectable");
            foreach(float zoom in new[]{2f,8f,40f,120f})
            {
                var rect=BuildingTarget(new Rect(0,0,1,1),zoom);
                var px=AtlasBearing.Pixels(new Vector2(rect.width,rect.height),zoom);
                Check(px.x>=75.99f && px.y>=75.99f && px.x>=zoom+35.99f,"building touch size");
            }
            t._scale=2;
            var near=new Rect(10,13,6,5);
            t._buildingHits.Add(new Hit{Id=7,Body=near,Bounds=BuildingTarget(near,2)});
            Check(t.PickBuilding(new Vector2(17,23))==7,"building rim lost");
            Check(t.PickBuilding(new Vector2(4,4))<0,"building stole unit");
            Check(t.PickBuilding(new Vector2(23,17))<0 && t.PickSite(new Vector2(23,17))==9,"building rim stole site");
            Check(t.PickPawn(new Vector2(17,23))<0,"unit padding intercepted the building rim");
            t._resourceHits.Add(new Hit{Id=2,Body=new Rect(7,17,2,2),Bounds=new Rect(0,0,27,27)});
            Check(t.PickResource(new Vector2(8,18))==2 && t.PickBuilding(new Vector2(8,18))<0,"resource body lost");
            Check(t.PickResource(new Vector2(17,23))<0 && t.PickBuilding(new Vector2(17,23))==7,"resource padding stole building");
            t._resourceHits.Clear();
            foreach(float angle in new[]{0f,45f,90f,180f,271f})
            {
                var bearing=new AtlasBearing(angle,new Vector2(1200,800));
                var center=bearing.Forward(new Vector2(310,220));
                var frame=new Rect(center.x-480,center.y-150,960,300);
                var edge=bearing.Inverse(center+new Vector2(475,145));
                Check(bearing.NearView(frame,310,220) && bearing.NearView(frame,edge.x,edge.y),"visible target culled after rotation");
                Check(!bearing.NearView(frame,2110,1420),"offscreen target survived broad phase");
            }
            t._campLabels.Add(new Hit{Id=9,Bounds=near});
            Check(t.PickSite(near.center)==9 && t.PickBuilding(near.center)<0,"label priority");
            t._buildingLabels.Add(new Hit{Id=7,Bounds=near});
            Check(t.PickBuilding(near.center)==7 && t.PickSite(near.center)<0,"building name priority");
            t._buildingLabels.Clear(); t._campLabels.Clear(); t._buildingHits.Clear(); t._scale=8;
            t._worldBuildOpen=false;
            t._realm.Empire=true;
            t.ClearWorldSelection();
            t._cellSize=8;
            var pt=new Vector2(440,300);
            t.BeginAtlasDrag(t._worldViewport,pt);
            Time.realtimeSinceStartupAsDouble+=.45;
            t.ContinueAtlasDrag(t._worldViewport,pt);
            Check(t._wheel,"long press");
            t.ContinueAtlasDrag(t._worldViewport,pt-new Vector2(0,68));
            t.FinishTrace(t._worldViewport);
            Check(t._mapTool==MapTool.Box,"box sector");
            t.BeginAtlasDrag(t._worldViewport,pt);
            t.ContinueAtlasDrag(t._worldViewport,pt+new Vector2(60,60));
            Check(t.InsideTrace(pt+new Vector2(20,10))&&!t.InsideTrace(pt-new Vector2(2,2)),"box containment");
            t.CancelAtlasInput();
            Check(t._mapTool==MapTool.Pan&&!t._wheel,"cancel drawing");
            t._realm.WatchWorld=true;
            t.BeginAtlasDrag(t._worldViewport,pt);
            Time.realtimeSinceStartupAsDouble+=.5;
            t.ContinueAtlasDrag(t._worldViewport,pt);
            Check(!t._wheel,"observer opened wheel");
            t.CancelAtlasInput();
            t._realm.WatchWorld=t._realm.Empire=false;
            t.CheckEdges(2400,1600);
            t.CheckGestures();
#if UNITY_STANDALONE_OSX
            new WorldHudProbe().CheckDesktop(map,overview);
#endif
            t.CheckCloseProjection();
            t.CheckWorldGroups();
            t._hudBlocks.Clear(); // Repaint clears the deck before the next session.
            new WorldHudProbe().CheckPlannerTray(map);
            t.CheckTacticalPause(map);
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
if ($Mac) {
    $controls+=Members 'Bootstrap/WorldMenu' @('WorldHome')
    $controls+=Members 'Bootstrap/GameMenu' @('MenuBack')
    $controls+=Members 'Bootstrap/EmpireHud' @('CloseQueue','EmpireClose','ValidateOrderPress')
    $controls+=Members 'Bootstrap/EmpirePages' @('CloseGroupPicker','OpenSub','ReturnPage','OpenShelf','ShelfHasSaves')
    $controls+=Members 'Bootstrap/Archives' @('SlotKey','SlotCount','RefreshTitles','Slots')
    $controls+=Members 'Bootstrap/LanRoom' @('CloseWaitingRoom','OpenRoomBrowser')
    $controls+=Members 'Bootstrap/WorldHud' @('OpenCapitalUpgrade')
    $pages=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/Bootstrap/EmpirePages.cs"))
    $controls+=@($pages.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -eq 'Lessons'
    } | ForEach-Object { $_.ToString() })
    $inputFile=[IO.File]::ReadAllText("$scripts/Presentation/Bootstrap/DesktopInput.cs")
    $start=$inputFile.IndexOf('readonly HashSet<KeyCode>')
    $body=$inputFile.Substring($start,$inputFile.LastIndexOf('    }')-$start)
    $source="#define UNITY_STANDALONE_OSX`n"+$source.Replace('/* desktop */',$body)
}
$source=$source.Replace('// HIT_TYPE',$hitType)
$source=$source.Replace('/* controls */',($controls -join "`n")).Replace('/* pick */',($pick -join "`n")).Replace('/* projection */',($project -join "`n")).Replace('/* bearing */',$bearing).Replace('/* motion */',$motion)
$files=@((Get-ChildItem "$scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$files+="$scripts/Presentation/Visuals/WatchJobSlots.cs"
$trees=@($files|ForEach-Object { [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_)) })
$trees+=[CSharpSyntaxTree]::ParseText($source)
$refs=@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('WorldHudProbe',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,[Microsoft.CodeAnalysis.MetadataReference[]]$refs,$options)
$buffer=[IO.MemoryStream]::new(); $result=$compiler.Emit($buffer)
if (!$result.Success) { $result.Diagnostics|Where-Object Severity -eq 'Error'|ForEach-Object {$_.ToString()}; throw 'world HUD compilation failed' }
[void][Reflection.Assembly]::Load($buffer.ToArray()); $buffer.Dispose()
[Zhulu.Presentation.WorldHudProbe]::Run([IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/Map4.bytes"),
    [IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/Stream/Overview4.bytes"),
    [IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/CampaignPlots.bytes"),
    [IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/Territories.bytes"),"$scripts/../Resources/ZhuluWorld")
Write-Host 'PASS 48 dock layouts, 16 quick strips, build camera gestures, order identity, 360 zoom levels, 72 close rotations, 12 mirrored planner layouts, 10 group slots, army filters, tactical pause, simultaneous dispatch, subset, wheel, lasso, 10 group slots, full-page navigation, merge/half, peek, regroup, rally controls, march, recruitment, picking, HUD input, 72 opening and placement views, 600 new/legacy drag destinations, fitted overview header, pointer, touch, delayed tap/pan, rally hold, locked touch and desktop cameras, 72 inspection bearings, elevated pivot, rotated blueprint, safe full map and march bounds'
