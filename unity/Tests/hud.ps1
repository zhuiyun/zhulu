# Run with pwsh -NoProfile -File unity/Tests/hud.ps1
# Exercise the real button handlers, layout and economy without an Editor.
# Uses geometry and device stand-ins to exercise the real gestures, route, map and HUD paths.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts'
$files = @((Get-ChildItem "$root/Simulation" -Recurse -Filter '*.cs').FullName)
$files += @('Input/Construction.cs','UI/ConstructionHud.cs','UI/BattleActions.cs','UI/BattleMap.cs','UI/SpectatorHud.cs','Input/SpectatorCamera.cs') |
    ForEach-Object { Join-Path "$root/Presentation" $_ }
$files += @((Get-ChildItem "$root/Presentation/Input" -Filter 'Deck*.cs').FullName)
$files += Join-Path $root 'Presentation/UI/CommandDeck.cs'
$files += Join-Path $PSScriptRoot 'DeckFrontsProbe.cs'
$files += Join-Path $PSScriptRoot 'DeckPlayProbe.cs'
$files += Join-Path $PSScriptRoot 'DeckSupplyProbe.cs'
$files += Join-Path $PSScriptRoot 'DeckTacticsProbe.cs'
$trees = @($files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_))
})

# Pull controller state and gameplay methods from the production partial class.
# Camera, input and GUI calls are outside this test.
function Get-HudMembers([string]$path, [string[]]$methods, [switch]$state) {
    $source = Get-Content -Raw -LiteralPath "$root/Presentation/$path"
    $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    foreach ($member in $syntax.GetRoot().Members[0].Members[0].Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
            if ($methods -contains $member.Identifier.ValueText) { $member.ToString() }
        } elseif ($state -and ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -or $member.Identifier.ValueText -in "Pick","Contact")) {
            $member.ToString()
        }
    }
}
$members = Get-HudMembers 'Input/RtsInputController.cs' -state -methods @(
    'ResetBattle','ShowReport','Notice','Friendly','Visible','DisplayBuilding','Find','HasWorker','Choose','EndPlan','SetPlan','Send','SelectedCue',
    'Direct','Pin','FinishPins','Line','UseGroup','SelectAllArmy','RefreshSelection','BuildingLabelHeight','Nearest','WaterHit','SelectedBoats','ForceSize','IndexSelection'
)
$members += Get-HudMembers 'UI/BattleHud.cs' -state -methods @(
    'RefreshBudget','GuildReserve','PlanHint','DrawDock','DrawPanel','DrawSupplies','DrawSelection','DrawHeader','Stat','DrawMessages',
    'ButtonFace','Button','HeaderButton'
) | Where-Object { $_ -notmatch 'private (GUIStyle _textStyle|readonly List<.*> _buttons)' }
$members += Get-HudMembers 'Input/RtsGestures.cs' -state -methods @(
    'Ui','ScreenPoint','Begin','Drag','Release','GrabSite','CancelPointer','InBox','Back','CanOpenSites','TouchFrame','MouseFrame','Shortcuts','OrderKeys'
)

$han = Get-HudMembers 'Visuals/HanStyle.cs' -state -methods @('Text','FactionColor')
$driver = @'
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace UnityEngine
{
    public enum Phase { Began, Moved, Stationary, Ended, Canceled }
    public class Camera {}
    public enum TextureFormat { RGBA32 }
    public enum FilterMode { Point }
    public enum TextureWrapMode { Clamp }
    public class Texture2D
    {
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public Texture2D() {}
        public Texture2D(int width,int height,TextureFormat format,bool mip) {}
        public void SetPixels32(Color32[] pixels) {}
        public void Apply(bool mip,bool discard) {}
    }
    public struct Vector3
    {
        public float x,y,z;
        public static Vector3 one => new Vector3(1,1,1);
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static implicit operator Vector3(Vector2 p) => new Vector3(p.x,p.y,0);
    }
    public struct Matrix4x4
    {
        public static Matrix4x4 operator *(Matrix4x4 a,Matrix4x4 b)=>a;
        public static Matrix4x4 TRS(Vector3 p,Quaternion q,Vector3 s)=>default;
    }
    public struct Quaternion { public static Quaternion Euler(float x,float y,float z)=>default; }
    public static class GUI
    {
        public static Matrix4x4 matrix;
        public static void DrawTexture(Rect rect,Texture2D image) {}
        public static readonly HashSet<int> Portraits = new HashSet<int>();
        public static readonly List<Rect> PortraitAreas = new List<Rect>();
        public static void DrawTextureWithTexCoords(Rect area, Texture2D texture, Rect uv)
        {
            if (area.width!=area.height || uv.x<=0 || uv.y<=0 || uv.xMax>=1 || uv.yMax>=1 ||
                Math.Abs(uv.width*4-.94)>.001 || Math.Abs(uv.height*3-.94)>.001)
                throw new Exception("Invalid portrait crop");
            Portraits.Add((int)(uv.x*4)+4*(2-(int)(uv.y*3)));
            PortraitAreas.Add(area);
        }
    }
    public struct RaycastHit {}
    public struct Color32
    {
        public Color32(byte a,byte b,byte c,byte d) {}
        public static implicit operator Color32(Color p)=>default;
        public static implicit operator Color(Color32 p)=>default;
    }
    public struct Color
    {
        public readonly int Tag;
        public Color(int tag) { Tag=tag; }
        public Color(float a,float b,float c,float d) { Tag=0; }
        public static Color Lerp(Color a,Color b,float t)=>a;
    }
    public enum TextAnchor { MiddleLeft, MiddleRight, MiddleCenter }
    public static class Time { public static float unscaledTime = 20; }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float a,float b,float c,float d) { x=a; y=b; width=c; height=d; }
        public float xMax => x+width;
        public float yMax => y+height;
        public Vector2 center => new Vector2(x+width/2, y+height/2);
        public float xMin=>x;
        public float yMin=>y;
        public static Rect MinMaxRect(float a,float b,float c,float d)=>new Rect(a,b,c-a,d-b);
        public bool Contains(Vector2 p)=>p.x>=x && p.x<xMax && p.y>=y && p.y<yMax;
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a,float b) { x=a; y=b; }
        public float sqrMagnitude=>x*x+y*y;
        public float magnitude=>(float)Math.Sqrt(sqrMagnitude);
        public static float SignedAngle(Vector2 a,Vector2 b)=>0;
        public static float Dot(Vector2 a,Vector2 b)=>a.x*b.x+a.y*b.y;
        public static float Distance(Vector2 a,Vector2 b)=>(a-b).magnitude;
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new Vector2(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y);
        public static Vector2 operator /(Vector2 a,float f)=>new Vector2(a.x/f,a.y/f);
        public static Vector2 operator *(Vector2 a,float f)=>new Vector2(a.x*f,a.y*f);
        public static bool operator ==(Vector2 a,Vector2 b)=>a.x==b.x && a.y==b.y;
        public static bool operator !=(Vector2 a,Vector2 b)=>!(a==b);
    }
    public static class Mathf
    {
        public const float Rad2Deg=57.29578f;
        public static float Atan2(float y,float x)=>(float)Math.Atan2(y,x);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float InverseLerp(float a,float b,float n)=>Clamp01((n-a)/(b-a));
        public static int Clamp(int x,int a,int b) => Math.Clamp(x,a,b);
        public static float Clamp(float x,float a,float b) => Math.Clamp(x,a,b);
        public static float Clamp01(float x) => Math.Clamp(x,0,1);
        public static float Min(float a,float b) => Math.Min(a,b);
    }
}

namespace Zhulu.Presentation
{
    // Record style requests while exercising the production button, card and hit-area logic.
    static class ChibiTheme
    {
        public static readonly Color Ink=new Color(1), Muted=new Color(2), Porcelain=new Color(3),
            Gold=new Color(4), Edge=new Color(5), Pine=new Color(6), Danger=new Color(7), SeaGlass=new Color(8), Lagoon=new Color(9), LagoonPanel=new Color(10);
        public static readonly Dictionary<Rect,(bool active,bool down,bool disabled,bool warm,bool selected)> Faces = new();
        public static readonly Dictionary<int,Rect> Icons = new();
        public static void Icon(Rect r,int index) => Icons[index]=r;
        public static float Jewel(Rect r,bool down,int tone,bool disabled=false,bool selected=false)
            => Control(r,true,down,disabled,false,selected);
        public static float Control(Rect r,bool active=false,bool down=false,bool disabled=false,bool warm=false,bool selected=false)
        {
            Faces[r]=(active,down,disabled,warm,selected);
            return down && !disabled ? 2 : 0;
        }
        public static Color Caption(bool active=false,bool disabled=false) => disabled ? Muted : active ? Porcelain : Ink;
    }
    public static class HanStyle { /* label members */ }
    public static class TerrainMeshBuilder
    {
        public const float WaterY = -.35f;
        public static Vec2 WorldToSim(Vector3 p) => new Vec2(p.x/2,p.z/2);
    }
    public class RtsCameraController
    {
        public bool IsStrategicZoom;
        public Vector3 Pivot;
        public float Distance=45, Yaw;
        private bool overview;
        public struct View { public Vector3 Pivot; public float Distance,Yaw; public bool Overview; }
        public View CaptureView() => new View { Pivot=Pivot,Distance=Distance,Yaw=Yaw,Overview=overview };
        public void RestoreView(View view) { Pivot=view.Pivot; Distance=view.Distance; Yaw=view.Yaw; overview=view.Overview; }
        public void Focus(Vector3 p,float x=0) { Pivot=p; if(x>0) Distance=x; overview=false; }
        public int ViewChanges;
        public void TransformView(Camera c,Vector2 a,Vector2 b,float x,float y) { ViewChanges++; }
        public int Overviews;
        public void ToggleOverview() { Overviews++; overview=!overview; }
        public void Pan(float dx, float dy) { ViewChanges++; }
    }

    public class BattleBootstrap
    {
        public FordGameHost Host = new FordGameHost();
        public RtsCameraController CameraController = new RtsCameraController();
        public Texture2D OrdersArt = new Texture2D();
        public bool Paused, IsPlaying=true, IsNetworked, InRealm;
        public bool IsSpectating, CanSwitchPerspective=true, CanControlSpectatorTime=true, SpectatorPlaying=true;
        public int SpectatorPerspective = -1;
        public bool SpectatorOmniscient => IsSpectating && SpectatorPerspective==-1;
        public RtsInputController Input;
        public void SetSpectatorPerspective(int side)
        {
            if(!CanSwitchPerspective) return;
            SpectatorPerspective=side;
            Input.PlayerSide=Math.Max(0,side);
        }
        public int MenuCount;
        public bool LeftHanded, ColorAssist, TutorialEnabled=true, Haptics, DragToMarch;
        public int Quality;
        public void FinishTutorial() { TutorialEnabled=false; }
        public float TimeScale=1;
        public string Issue(SimCommand cmd) => Host.Submit(0,cmd);
        public void ShowMenu() { MenuCount++; }
        public void ReturnToRealm() {}
        public void SelectCue() {}
    }

    public sealed partial class RtsInputController
    {
        /* production members */
        Vector3 World(Vec2 p) => new Vector3((float)p.X*2,0,(float)p.Y*2);
        bool Project(Vec2 p,out Vector2 v,float h=0)
        {
            v = new Vector2(8*(float)p.X,50+5*(float)p.Y-h*5);
            return true;
        }
        bool groundFollowsPointer, groundUnavailable;
        bool Ground(Vector2 p,out Vec2 v)
        {
            v=groundFollowsPointer ? new Vec2(p.x/8,(p.y-50)/5) : Host.Home(0);
            return !groundUnavailable;
        }
        void Plate(Rect r) {}
        static void Fill(Rect r,Color c,float n=0) {}
        void Border(Rect r,Color c,float w=1) {}
        readonly List<(Rect rect,string text,Color color)> labels = new();
        HashSet<string> rendered = new HashSet<string>();
        string HudHit(Vector2 p)
        {
            for(int i=_buttons.Count-1;i>=0;i--)
                if(_buttons[i].rect.Contains(p)) return _buttons[i].key;
            return null;
        }
        void Text(Rect r,string s,int size,Color c,TextAnchor a=TextAnchor.MiddleCenter)
        {
            Check(r.width>0 && r.height>0,"bad text rect "+s);
            rendered.Add(s);
            labels.Add((r,s,c));
        }
        List<(Rect rect,string key)> _buttons = new List<(Rect,string)>();
        Rect Target(string key) => _buttons.First(b=>b.key==key).rect;
        // A hit area may be larger than the face drawn inside it. Match a hit area
        // to the theme face it contains or that contains it.
        static bool HasFace(Rect hit)
        {
            foreach(var face in ChibiTheme.Faces)
                if(hit.Contains(face.Key.center) || face.Key.Contains(hit.center)) return true;
            return false;
        }
        static (bool active,bool down,bool disabled,bool warm,bool selected) Face(Rect hit)
        {
            foreach(var face in ChibiTheme.Faces)
                if(hit.Contains(face.Key.center) || face.Key.Contains(hit.center)) return face.Value;
            throw new Exception("button bypassed the theme");
        }
        string Hint(string key) => labels.Last(l=>Target(key).Contains(l.rect.center)).text;

        void CheckPress(string key,string title)
        {
            var target=Target(key);
            float Top() => labels.First(l=>target.Contains(l.rect.center) && l.text==title).rect.y;
            float before=Top();
            Begin(ScreenPoint(target.center),true);
            Draw();
            Check(Target(key).Equals(target) && Face(target).down &&
                Top()==before+2,"pressed control moved its hit area or left its text behind: "+key);
            CancelPointer();
        }

        static void Check(bool ok,string reason)
        {
            if (!ok) throw new Exception("HUD regression: " + reason);
        }

        int draws;
        void Draw()
        {
            _buttons.Clear();
            labels.Clear();
            GUI.PortraitAreas.Clear();
            ChibiTheme.Faces.Clear();
            ChibiTheme.Icons.Clear();
            rendered.Clear();
            RefreshSelection();
            if (Bootstrap.IsSpectating) DrawSpectatorHud();
            else
            {
                DrawWorld();
                DrawHeader();
                DrawMini();
                DrawDock();
                DrawDeckFronts();
                DrawDeckGesture();
                if (_panel!=Panel.None) DrawPanel();
                DrawMessages();
            }
            draws++;
            for(int i=0; i<_buttons.Count; i++)
            {
                var (a,key)=_buttons[i];
                Check(key=="mini" || HasFace(a),"button bypassed the theme: "+key);
                Check(a.x>=0 && a.xMax<=_width && a.y>=0 && a.yMax<=_height &&
                    a.width>0 && a.height>0,"outside safe area " + key);
                for(int j=0; j<i; j++)
                {
                    var (b,other)=_buttons[j];
                    Check(a.x>=b.xMax || a.y>=b.yMax || a.xMax<=b.x || a.yMax<=b.y,
                        "overlapping targets " + key + " and " + other);
                }
            }
        }

        void Press(string key,bool hold=false)
        {
            Draw();
            Check(_buttons.Exists(button=>button.key==key),"missing " + key + " on " + _panel);
            OnButton(key,hold);
        }

        void CheckSpectator(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Points, Era=era, AiMask=3, InitialArmy=12 });
            Bootstrap.IsSpectating=true;
            Bootstrap.Input=this;
            PlayerSide=0;
            ResetBattle();
            Time.unscaledTime=30;
            State.Units.Clear();
            State.Buildings.Clear();
            var west=Host.SpawnUnit(0,"guard",new Vec2(33,29));
            var east=Host.SpawnUnit(1,"guard",new Vec2(55,29));
            var home = new SimBuilding { Id="w", Kind="base", Side=0, Hp=750, MaxHp=750, Ready=true, Pos=new Vec2(24,28) };
            State.Buildings.Add(home);
            State.Buildings.Add(new SimBuilding { Id="trap", Kind="trap", Side=1, Hp=50, MaxHp=50, Ready=true, Pos=new Vec2(46,29) });
            Host.RefreshVision();
            Host.Emit(1,"built","东部兵营建成",east.Pos);
            Host.Emit(1,"rejected","私有订单",east.Pos);
            Host.Emit(0,"trained","西岸招募",west.Pos);
            Draw();
            Check(_buttons.Any(x=>x.key=="mini") && !_buttons.Any(x=>new[]{"sites","orders","train","troops","undo","speed","pause","home","g1"}.Contains(x.key)),
                "spectator exposed player actions");
            Check(!_buttons.Any(x=>x.key.StartsWith("event/")) && HudHit(new Vector2(_width/2,_height-30))==null,"watch feed or dock blocked free pan");
            Press("watchStats");
            Draw();
            Check(_buttons.Count(x=>x.key.StartsWith("event/"))==2,"private event in watch feed");
            Press("watchStats");
            Draw();
            Check(Target("menu").Contains(ChibiTheme.Icons[9].center) && Face(Target("watchAuto")).selected,
                "spectator missing menu icon or director highlight");
            CheckPress("watchWest", BankName(0)+" 1");
            void Tap(Vector2 p, float hold=.08f)
            {
                var at=ScreenPoint(p);
                Begin(at,true);
                Release(at,hold);
            }
            Project(east.Pos,out var target);
            Tap(target);
            Check(_watchUnit==east.Id && !_directing && _follow<0,"tap visible opponent");
            Time.unscaledTime+=.15f;
            Tap(target);
            Check(_follow==east.Id,"spectator cannot follow");
            east.Pos=new Vec2(56,30);
            Draw();
            Check(Rig.Pivot.x==112,"follow ignored movement");
            State.Units.Remove(east);
            Draw();
            Check(_follow<0 && _watchUnit<0 && Rig.Pivot.x==112,"dead actor followed");
            State.Units.Add(east);
            Project(home.Pos,out var capital);
            Tap(capital,.8f);
            Draw();
            Check(_watchBuilding=="w" && _panel==Panel.None,"spectator opened player facilities");
            Project(new Vec2(46,29),out var trap);
            Tap(trap);
            Check(_watchBuilding==null && ObserveForce(1).Structures==0,"spectator revealed trap");
            Press("watchAuto");
            int before=Rig.ViewChanges;
            Begin(ScreenPoint(capital),true);
            Release(ScreenPoint(target),1);
            Check(!_directing && _motion==Motion.Idle && Rig.ViewChanges==before+1,"drag did not take over");
            Press("watchAuto");
            Tap(Mini.center);
            Check(!_directing,"minimap did not take over");
            Press("watchAuto");
            MouseFrame(ScreenPoint(target),1,false,false,false,false,false);
            Check(!_directing,"scroll did not take over");
            Press("watchAuto");
            TouchFrame(2,new Contact(1,Phase.Began,ScreenPoint(capital),1,1),new Contact(2,Phase.Began,ScreenPoint(target),1,1));
            TouchFrame(2,new Contact(1,Phase.Moved,ScreenPoint(capital),1,1.1),new Contact(2,Phase.Moved,ScreenPoint(trap),1,1.1));
            TouchFrame(1,new Contact(1,Phase.Ended,ScreenPoint(capital),1,1.2),default);
            TouchFrame(0,default,default);
            Check(!_directing && _watchBuilding==null && _watchUnit<0,"spectator pinch issued tap or retained director");
            Press("watchStats");
            Draw();
            Check(rendered.Any(t=>t.Contains("金属")),"missing public spectator totals");
            Press("watchView");
            Draw();
            Check(!Bootstrap.SpectatorOmniscient && _watchView==0 && rendered.Contains("对方库存与补给未公开"),"bank switch ignored");
            Check(ObserveForce(1).Total==0 && !DisplayUnit(east),"hidden army counted");
            Check(!_directing && Rig.Pivot.x==home.Pos.X*2,"manual perspective missed west base");
            var eastBase = new SimBuilding { Id="e", Kind="base", Side=1, Hp=750, MaxHp=750, Ready=true, Pos=new Vec2(65,26) };
            State.Buildings.Add(eastBase);
            Host.RefreshVision();
            Bootstrap.SpectatorPlaying=false;
            Bootstrap.Paused=true;
            Press("watchView");
            Draw();
            Check(_watchView==1 && Rig.Pivot.x==eastBase.Pos.X*2 && Bootstrap.Paused && !_directing,
                "paused manual switch stayed in western fog or changed camera mode");
            Press("watchWest");
            Check(Rig.Pivot.x==eastBase.Pos.X*2,"revealed hidden west base");
            Bootstrap.SetSpectatorPerspective(0);
            Draw();
            Check(Rig.Pivot.x==home.Pos.X*2,"external paused switch missed west base");
            east.Engaged=true;
            Press("watchAuto");
            Bootstrap.SetSpectatorPerspective(1);
            Draw();
            Check(_directing && Rig.Pivot.x==east.Pos.X*2 && Bootstrap.Paused,"paused director missed visible battle");
            Press("watchAuto");
            east.Engaged=false;
            State.Buildings.Remove(eastBase);
            Host.RefreshVision();
            Bootstrap.SetSpectatorPerspective(0);
            Draw();
            Bootstrap.Paused=false;
            Bootstrap.SpectatorPlaying=true;
            Press("watchStats");
            Draw();
            Check(!_buttons.Any(x=>x.key.StartsWith("event/")) && HudHit(new Vector2(_width/2,_height-30))==null,"watch feed or dock blocked free pan");
            Press("watchStats");
            Draw();
            Check(_buttons.Count(x=>x.key.StartsWith("event/"))==1,"other bank event disclosed");
            Press("watchStats");
            Draw();
            east.Pos=new Vec2(37,29);
            Host.RefreshVision();
            Project(east.Pos,out var contact);
            Tap(contact);
            Tap(contact);
            Check(_follow==east.Id,"visible enemy could not be followed");
            east.Pos=new Vec2(56,30);
            Host.RefreshVision();
            Draw();
            Check(_follow<0 && _watchUnit<0 && Rig.Pivot.x==74,"director followed enemy into fog");
            Bootstrap.CanSwitchPerspective=false;
            Bootstrap.CanControlSpectatorTime=false;
            Bootstrap.IsNetworked=true;
            Press("watchView");
            Check(_watchView==0 && Face(Target("watchView")).disabled,
                "locked perspective changed or looked enabled");
            OnButton("event/1",false);
            OnButton("orders",false);
            OnButton("sites",false);
            OnButton("stop",false);
            OnButton("pause",false);
            OnButton("speed",false);
            SelectAllArmy();
            OrderKeys(true,true,true,true);
            Shortcuts(false,false,false,false,false,true,true,false,false);
            Check(SelectedIds.Count==0 && State.PendingOrders.Count==0 && !HasBuildPreview && _panel==Panel.None &&
                _plan==Plan.Direct && Bootstrap.TimeScale==1 && !Bootstrap.Paused,"spectator sent player commands");
            Press("watchHide");
            Draw();
            Check(_buttons.Count==0 && rendered.Count==0,"cinema failed to hide HUD");
            Tap(target);
            Draw();
            Check(!_cleanScreen && _buttons.Count>0,"tap failed to restore cinema HUD");
            Time.unscaledTime=50;
            State.Events.Clear();
            east.Engaged=true;
            StartDirector(-1);
            Draw();
            Check(Rig.Pivot.x==home.Pos.X*2,"director pointed into fog");
            west.Engaged=true;
            Time.unscaledTime=52;
            Draw();
            Check(Rig.Pivot.x==home.Pos.X*2,"director cut too soon");
            Time.unscaledTime=57;
            Draw();
            Check(Rig.Pivot.x==west.Pos.X*2,"director missed visible combat");
            home.Hp=100;
            Time.unscaledTime=58;
            Draw();
            Check(Rig.Pivot.x==home.Pos.X*2,"base alarm not prioritized");
            Press("watchEast",true);
            Check(_watchSide==1 && _directing,"hold to follow team");
            var original=State.Config;
            State.Config=FordGameHost.GrandBattle();
            Host.Emit(0,"trained","招募完成",west.Pos);
            Host.Emit(0,"built","兵营建成",west.Pos);
            Draw();
            Press("watchStats");
            Draw();
            Check(rendered.Contains("可见交战 1") && _buttons.Count(x=>x.key.StartsWith("event/"))==1,"grand battle exposed a hidden fighter or flooded the feed");
            Bootstrap.CanSwitchPerspective=true;
            Bootstrap.SetSpectatorPerspective(-1);
            Draw();
            Check(rendered.Contains("大会战 · 交战 2"),"grand battle missing visible fighters");
            State.Config=original;
            int menus=Bootstrap.MenuCount;
            Press("menu");
            Check(Bootstrap.MenuCount==menus+1,"spectator menu inaccessible");
            Bootstrap.IsSpectating=false;
            ResetBattle();
            Check(!_directing && _watchUnit<0 && _watchBuilding==null && !_cleanScreen && !_watchStats,"spectator state survived exit");
        }

        void CheckFortControls(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, Era=era, AiMask=0, InitialArmy=6, Seed=2718 });
            ResetBattle();
            State.Units.Clear();
            Host.SpawnUnit(0,"guard",new Vec2(12,21));
            Host.RefreshVision();
            Local.Food=5000;
            Local.Metal=5000;
            Local.CreditKind="wall";
            Local.CreditMetal=6;
            Local.CreditUntil=300;
            groundFollowsPointer=true;
            OpenSites();
            StartSite("wall");
            Draw();
            Vector2 At(int x,int y) => ScreenPoint(new Vector2(8*x,50+5*y));
            Begin(At(12,19),true);
            Drag(At(16,19));
            Check(PreviewValid && PreviewCount==3,"straight wall preview");
            Release(At(16,21));
            Draw();
            Check(PreviewValid && PreviewCount==4 && PreviewPoint(1).Equals(new Vec2(14,19)) &&
                PreviewTurns(0)==1 && State.PendingOrders.Count==0,"wall drag issued order or bent incorrectly");
            Check(rendered.Any(t=>t.Contains("×4") && t.Contains("物资260") && t.Contains("金属34")),
                "wall line total or single credit");
            Press("rotate");
            Check(PreviewPoint(1).Equals(new Vec2(12,21)) && PreviewTurns(0)==0,"swap corner");
            Press("rotate");
            Check(PreviewPoint(1).Equals(new Vec2(14,19)) && PreviewTurns(0)==1,"corner facing after round trip");
            Press("rotate");
            Begin(At(16,21),true);
            Release(At(14,21));
            Check(PreviewCount==3 && PreviewPoint(0).Equals(new Vec2(12,19)),"edit endpoint");
            Local.Metal=0;
            Press("done");
            Check(!PreviewValid && State.PendingOrders.Count==0,"invalid route sent");
            Local.Metal=5000;
            Press("done",true);
            var cmd=State.PendingOrders.Single().Command;
            Check(cmd.Points.Length==2 && cmd.QuarterTurns==1 && !HasBuildPreview && PreviewCount==0,
                "repeated placement retained old geometry");
            Host.Step();
            Check(State.Buildings.Count(b=>b.Kind=="wall")==3,"confirmed wall count");
            Begin(At(10,19),true);
            Release(At(10,19));
            Check(PreviewCount==1 && PreviewTurns(0)==1,"single segment after repeating");
            Press("close");
            OpenSites();
            StartSite("gate");
            PositionSite(new Vec2(10,21));
            Check(PreviewTurns(0)==0,"rotation leaked across blueprints");
            Press("rotate");
            Check(PreviewTurns(0)==1,"single gate rotation");
            Press("close");
            var gate=new SimBuilding { Id="hud-gate", Side=0, Kind="gate", Pos=new Vec2(10,21),
                Ready=true, Hp=750, MaxHp=750 };
            State.Buildings.Add(gate);
            InspectBuilding(gate);
            Press("lockGate");
            Host.Step();
            Check(gate.GateLocked,"gate did not lock");
            Press("unlockGate");
            Host.Step();
            Check(!gate.GateLocked,"gate did not reopen");
            Press("demolish");
            var firstTap=_buttons.Find(b=>b.key=="demolish").rect.center;
            Draw();
            Check(Face(Target("confirmDemolish")).warm && !Face(Target("facility")).warm,
                "destructive confirmation needs a distinct face");
            Check(HudHit(firstTap)!="confirmDemolish" && State.PendingOrders.Count==0,
                "double tap could demolish a building");
            Back();
            Check(_panel==Panel.Facility && State.PendingOrders.Count==0,"dismiss demolition");
            Press("demolish");
            Press("confirmDemolish");
            Host.Step();
            Check(_panel==Panel.None && !State.Buildings.Contains(gate),"demolition confirmation");
            // Close a four-cell square using the first three foundations above.
            foreach(var p in new[]{new Vec2(12,17),new Vec2(14,17),new Vec2(16,17),new Vec2(16,21)})
                State.Buildings.Add(new SimBuilding { Id="hud-wall-"+p.X+"-"+p.Y, Side=0,
                    Kind="wall", Pos=p, Ready=true, Hp=900, MaxHp=900 });
            OpenSites();
            StartSite("palisade");
            PositionSite(new Vec2(16,19));
            Draw();
            Check(PreviewValid && rendered.Any(t=>t.Contains("建议留门")),"sealed fort warning");
            Press("done");
            Check(State.PendingOrders.Single().Command.Kind=="palisade","advisory blocked construction");
            groundFollowsPointer=false;
        }

        void CheckTouchClock()
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, AiMask=0, InitialArmy=2 });
            ResetBattle();
            Draw();
            Choose(State.Units.Find(u=>u.Side==0),false,true);
            Draw();
            var mini=ScreenPoint(Mini.center);
            const double epoch=123456.0;
            void Touch(Phase phase,Vector2 at,double elapsed) =>
                TouchFrame(1,new Contact(9,phase,at,epoch,epoch+elapsed),default);
            int before=Rig.Overviews;
            Time.unscaledTime=30;
            Touch(Phase.Began,mini,0);
            Time.unscaledTime=31;
            Touch(Phase.Ended,mini,.419);
            Check(Rig.Overviews==before && Math.Abs(Rig.Pivot.x-84)<.01,
                "slow frame turned a minimap tap into overview");
            Touch(Phase.Began,mini,0);
            Time.unscaledTime+=.01f;
            Touch(Phase.Ended,mini,.420);
            Check(Rig.Overviews==before+1,"420 ms minimap hold did not toggle overview");

            Bootstrap.DragToMarch=true;
            var unit=State.Units.Find(u=>u.Side==0);
            Project(unit.Pos,out var at);
            var start=ScreenPoint(at);
            var end=ScreenPoint(at+new Vector2(22,0));
            foreach(double seconds in new[]{.179,.180})
            {
                Touch(Phase.Began,start,0);
                Time.unscaledTime+=1;
                Touch(Phase.Moved,end,seconds);
                Check(_motion==(seconds<.180 ? Motion.Move : Motion.Box),"event-time box threshold");
                Touch(Phase.Canceled,end,seconds);
            }
            Bootstrap.DragToMarch=false;
            SelectAllArmy();
            SetPlan(Plan.Advance);
            Draw();
            var dest=ScreenPoint(new Vector2(400,175));
            Touch(Phase.Began,dest,0);
            Time.unscaledTime+=1;
            Touch(Phase.Ended,dest,.025);
            Check(State.PendingOrders.Count==1 && State.PendingOrders[0].Command.Type==CommandType.Advance,
                "slow frame cancelled attack-move tap");

            // Mouse and legacy input have no EnhancedTouch event clock.
            MouseFrame(mini,0,true,false,false,false,false);
            Time.unscaledTime+=.5f;
            MouseFrame(mini,0,false,false,false,true,false);
            Check(Rig.Overviews==before+2,"mouse hold lost frame-clock fallback");
            TouchFrame(1,new Contact {Id=7,State=Phase.Began,Pos=mini},default);
            Time.unscaledTime+=.5f;
            TouchFrame(1,new Contact {Id=7,State=Phase.Ended,Pos=mini},default);
            Check(Rig.Overviews==before+3,"legacy hold lost frame-clock fallback");
            Time.unscaledTime=20;
        }

        void CheckGestures()
        {
            ResetBattle();
            Bootstrap.TutorialEnabled=true;
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, AiMask=0, InitialArmy=2 });
            State.Units.Clear();
            var g=Host.SpawnUnit(0,"guard",new Vec2(36,25));
            var h=Host.SpawnUnit(0,"guard",new Vec2(38,25));
            var foe=Host.SpawnUnit(1,"guard",new Vec2(65,25));
            Host.RefreshVision();
            Check(!DisplayUnit(foe),"enemy markers leaked through fog");
            Draw();
            Check(_buttons.Exists(x=>x.key=="skipTutorial"),"no tutorial");
            Host.Emit(0,"supply","军需告急",Host.Home(0));
            Host.Emit(0,"cargo","运输完成",Host.Home(0));
            Host.Emit(1,"lost","敌军私有事件",Host.Home(1));
            DrawMessages();
            Check(rendered.Contains("军需告急") && !rendered.Contains("敌军私有事件"),"private notification leaked or hid supply warning");
            ShowReport("后台战报");
            Draw();
            Check(rendered.Contains("后台战报"),"no background report");
            groundFollowsPointer=true;
            var start=ScreenPoint(new Vector2(288,175));
            var goal=ScreenPoint(new Vector2(310,180));
            // A second contact owns the rest of the gesture, even after the first began over a soldier.
            Choose(h,false,false);
            Contact Finger(int id,Phase phase,Vector2 pos) => new Contact { Id=id,State=phase,Pos=pos };
            foreach(bool classic in new[]{false,true})
            {
                Bootstrap.DragToMarch=classic;
                Time.unscaledTime=0;
                TouchFrame(1,Finger(1,Phase.Began,start),default);
                Check(_origin==g.Id,"direct tap was stolen by previous selection");
                Check(Nearest(new Vector2(295,175),false).Unit==h,"selected unit did not win a close hit");
                var original=h.Pos;
                h.Pos=new Vec2(g.Pos.X,g.Pos.Y+1);
                Check(Nearest(new Vector2(288,175),false).Unit==g,"selected body covered another soldier's foot");
                h.Pos=original;
                Time.unscaledTime=.07f;
                TouchFrame(1,Finger(1,Phase.Moved,goal),default);
                Check(_motion==(classic ? Motion.Move : Motion.Box),"wrong drag gesture");
                var second=goal+new Vector2(64,0);
                int before=Rig.ViewChanges;
                TouchFrame(2,Finger(1,Phase.Stationary,goal),Finger(2,Phase.Began,second));
                var shift=new Vector2(20,0);
                TouchFrame(2,Finger(1,Phase.Moved,goal+shift),Finger(2,Phase.Moved,second+shift));
                TouchFrame(1,Finger(1,Phase.Ended,goal+shift),default);
                Check(Rig.ViewChanges==before+1 && _selected.SequenceEqual(new[]{h.Id}) &&
                    State.PendingOrders.Count==0,"two-finger pan changed selection or issued an order");
                // A new contact can begin on the frame immediately following
                // the last lifted finger, with no empty frame in between.
                Time.unscaledTime=.14f;
                TouchFrame(1,Finger(3,Phase.Began,start),default);
                Check(_origin==g.Id,"first tap after pinch was swallowed");
                TouchFrame(1,Finger(3,Phase.Ended,start),default);
                Check(_selected.SequenceEqual(new[]{g.Id}) && State.PendingOrders.Count==0,
                    "post-pinch tap was not a clean selection");
                TouchFrame(0,default,default);
                Choose(h,false,false);
                Time.unscaledTime=1;
                Begin(start,true);
                Time.unscaledTime=1.1f;
                Release(start+new Vector2(10,0));
                Check(_notice=="已取消拖动" && _selected.SequenceEqual(new[]{h.Id}) &&
                    State.PendingOrders.Count==0,"short drag replaced selection");
            }
            Bootstrap.DragToMarch=false;
            Begin(start,true);
            Release(goal);
            Check(_selected.Count==2 && State.PendingOrders.Count==0,"fast friendly drag must box-select");
            var right=ScreenPoint(new Vector2(304,175));
            Begin(right,true);
            Release(ScreenPoint(new Vector2(282,180)));
            Check(_selected.Count==2,"backward box lost the starting soldier");
            Begin(start,true);
            Release(right);
            Check(_selected.Count==2 && State.PendingOrders.Count==0,"horizontal box lost a soldier");
            Begin(ScreenPoint(new Vector2(261,151)),true);
            Release(goal);
            Check(_selected.Count==2 && State.PendingOrders.Count==0,"fast empty-ground drag must box-select");
            Bootstrap.DragToMarch=true;
            Time.unscaledTime=0;
            Begin(start,true);
            Time.unscaledTime=.17f;
            Drag(goal);
            Check(_motion==Motion.Move,"classic quick drag must march");
            CancelPointer();
            EndPlan();
            _selected.Clear();
            Time.unscaledTime=0;
            Begin(start,true);
            Time.unscaledTime=.18f;
            Drag(goal);
            Check(_motion==Motion.Box,"box did not arm at 180 ms");
            Release(goal);
            Check(_selected.Count==2,"box lost units");
            Time.unscaledTime=1;
            Begin(start,true);
            Time.unscaledTime=1.23f;
            Release(start);
            Check(_selected.Count==1 && _selected[0]==g.Id && _panel==Panel.None,"brief tap opened orders");
            Time.unscaledTime=2;
            Begin(start,true);
            Time.unscaledTime=2.5f;
            Drag(goal);
            Check(_motion==Motion.Box,"box needs a time window");
            Release(goal);
            Check(_selected.Count==2,"late drag lost units");
            Bootstrap.OrdersArt=new Texture2D();
            Draw();
            var portrait=Target("unit/"+g.Id);
            float PortraitTop() => GUI.PortraitAreas.Single(r=>portrait.Contains(r.center)).y;
            float oldTop=PortraitTop();
            Begin(ScreenPoint(portrait.center),true);
            Draw();
            Check(Face(portrait).down && PortraitTop()==oldTop+2,"pressed portrait detached from its button");
            CancelPointer();
            Press("unit/"+g.Id,true);
            Check(_selected.Count==1 && _selected[0]==h.Id,"individual removal");
            Press("orders");
            Draw();
            foreach(string item in new[]{"station","return","patrol","stop"})
                Check(_buttons.Exists(b=>b.key==item),"missing quick command "+item);
            Press("formation");
            Draw();
            Check(Face(Target("form/0")).selected && !Face(Target("form/7")).selected,
                "initial formation not distinguished");
            Press("form/7");
            Check(_formation==FormationKind.Ring,"formation picker");
            Press("orders");
            Press("formation");
            Draw();
            Check(!Face(Target("form/0")).selected && Face(Target("form/7")).selected &&
                labels.Any(l=>l.text=="当前 · 圆阵" && l.color.Tag==ChibiTheme.Porcelain.Tag),"ring highlight did not follow selection");
            EndPlan();
            for(int i=0;i<11;i++) Pin(new Vec2(28+i*2,25));
            Check(State.PendingOrders.Count==0,"early waypoint send");
            Pin(new Vec2(50,25));
            Check(State.PendingOrders.Count==1 && State.PendingOrders[0].Command.Points.Length==12,"12 points");
            Host.Step();
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, AiMask=0, InitialArmy=2 });
            ResetBattle();
            Bootstrap.TutorialEnabled=true;
            State.Units.Clear();
            var unit=Host.SpawnUnit(0,"guard",new Vec2(8,25));
            Host.RefreshVision();
            Draw();
            Time.unscaledTime=4;
            Begin(ScreenPoint(new Vector2(64,175)),true);
            for(int i=1;i<=11;i++) Drag(ScreenPoint(new Vector2(64+44*i,175)));
            Release(ScreenPoint(new Vector2(592,175)));
            Check(State.PendingOrders.Count==1 && State.PendingOrders[0].Command.Points.Length==12,"drag route");
            Press("g1",true);
            var camp=State.Buildings.Find(b=>b.Side==0 && b.Kind=="camp");
            InspectBuilding(camp);
            int pending=State.PendingOrders.Count;
            Press("train/guard",true);
            Check(State.PendingOrders.Count==pending && _notice.Contains("正面") &&
                rendered.Any(s=>s.Contains("预计净")), "long press trained instead of showing tactics and budget");
            Press("train/guard");
            Check(!Bootstrap.TutorialEnabled,"tutorial didn't finish");
            EndPlan();
            Bootstrap.DragToMarch=false;
            groundFollowsPointer=false;
            Time.unscaledTime=20;
        }

        void CheckDenseSelection(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, AiMask=0, Era=era });
            ResetBattle();
            Bootstrap.TutorialEnabled=false;
            State.Units.Clear();
            var expected=new List<int>();
            for(int row=0;row<10;row++)
                for(int col=0;col<11;col++)
                {
                    var pos=new Vec2(21+3*col,12+3*row);
                    var troop=Host.SpawnUnit(0,"guard",pos);
                    troop.Pos=pos;
                    if(row>=3 && row<=4 && col>=3 && col<=6) expected.Add(troop.Id);
                }
            Host.RefreshVision();
            groundFollowsPointer=true;
            Draw();
            Begin(ScreenPoint(new Vector2(235,144)),true);
            Release(ScreenPoint(new Vector2(323,176)));
            Check(_selected.SequenceEqual(expected) && State.PendingOrders.Count==0,"box did not select exactly 8 of 110");
            var dest=ScreenPoint(new Vector2(480,175));
            Begin(dest,true);
            Release(dest);
            Check(State.PendingOrders.Count==1 && State.PendingOrders[0].Command.Type==CommandType.Move &&
                State.PendingOrders[0].Command.UnitIds.SequenceEqual(expected),"tap did not order the selected eight");
            groundFollowsPointer=false;
        }

        void CheckDetailedHud(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Trade, AiMask=0, InitialArmy=12, Era=era });
            ResetBattle();
            Local.Food=80000;
            Local.Metal=50000;
            Local.SupplyDebt=19;
            Local.SupplyTicks=100;
            Local.Charter="guild";
            Press("supplies");
            Draw();
            Check(rendered.Any(s=>s.Contains("欠付 19") && s.Contains("宽限")) &&
                rendered.Any(s=>s.Contains("商会均值 40")),"budget detail");
            Local.SupplyDebt=0;
            Local.Food=0;
            Local.GuildNext=State.Tick+300;
            State.Units.Clear();
            for(int i=0; i<50; i++) Host.SpawnUnit(0,"guard",Host.Home(0));
            _budgetTick=-1;
            Draw();
            Check(GuildReserve()==20 && rendered.Contains("缺粮风险") &&
                rendered.Any(s=>s.Contains("预留 20 物资")),"guild average hid a shortfall");
            for(int i=0; i<5; i++) Host.SpawnUnit(0,"guard",Host.Home(0));
            Local.Food=10;
            _budgetTick=-1;
            Draw();
            Check(rendered.Any(s=>s.Contains("下次分红前可能欠粮")) &&
                !rendered.Any(s=>s.Contains("60秒 耗尽")),"negative net masked earlier guild shortfall");
            Local.Food=80000;
            Press("close");
            foreach(string kind in BuildableKinds)
            {
                var b=new SimBuilding { Kind=kind, Side=0, Pos=Host.Home(0), Id="hud-"+kind, Ready=true, Hp=100, MaxHp=100 };
                State.Buildings.Add(b);
                InspectBuilding(b);
                _batch=99;
                bool improve=false;
                bool training=false;
                while(true)
                {
                    Draw();
                    improve|=_buttons.Exists(button=>button.key=="improve");
                    if (_buttons.Exists(button=>button.key=="improve"))
                        Check(Hint("improve")==PriceText(ImprovementCost(kind)),"improvement price "+kind);
                    training|=_buttons.Exists(button=>button.key.StartsWith("train/"));
                    if(!_buttons.Exists(button=>button.key=="next"))break;
                    OnButton("next",false);
                }
                Check(improve==(kind!="trap"),"improvement access "+kind);
                bool expected=Catalog.Values.Any(card=>Available(State,0,card) && CanTrain(kind,card));
                Check(training==expected,"production access "+kind);
                EndPlan();
                State.Buildings.Remove(b);
            }
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Lords, AiMask=0, Era=era });
            ResetBattle();
            State.Units.Clear();
            for(int i=0; i<10; i++) Host.SpawnUnit(0,"guard",Host.Home(0));
            Local.Food=Host.CostOfRecovery(0);
            Press("supplies");
            Draw();
            Check(Local.Food>0 && rendered.Any(s=>s.Contains("可用军粮不足")) &&
                rendered.Any(s=>s.Contains("重募农民，军需可用 0")),"worker reserve counted as spendable supply");
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, Front=true, FrontAttack=4, FrontDefense=4, AiMask=0, Era=era });
            ResetBattle();
            Draw();
            Bootstrap.InRealm=true;
            Draw();
            Check(!_buttons.Exists(b=>b.key=="sites" || b.key=="supplies"),"front should use world economy");
            Check(Target("realm").Contains(ChibiTheme.Icons[12].center),"missing return-to-map icon");
            Press("pause");
            Draw();
            Check(Target("pause").Contains(ChibiTheme.Icons[14].center) && Face(Target("pause")).selected,
                "missing resume icon or pause highlight");
            Press("pause");
            Bootstrap.InRealm=false;
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, AiMask=0, InitialArmy=12, Era=era });
            ResetBattle();
            Bootstrap.IsNetworked=true;
            Draw();
            Check(!_buttons.Exists(b=>b.key=="pause" || b.key=="speed"),"client can pause LAN");
            var unit=State.Units.Find(u=>u.Side==0);
            State.Groups.Add(new SimGroup {Side=0,Slot=0,Ids=new[]{unit.Id}});
            State.Tick++;
            Draw();
            Check(_groups[0].Count==1 && _groups[0][0]==unit.Id,"authoritative group missing");
        }

        void CheckFleet(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, Map=MapKind.Ridge, AiMask=0, InitialArmy=12, Era=era });
            ResetBattle();
            Press("sites");
            void ToShipyard()
            {
                Draw();
                while(!_buttons.Exists(b=>b.key=="build/shipyard") && _buttons.Exists(b=>b.key=="next"))
                { OnButton("next",false); Draw(); }
                Check(_buttons.Exists(b=>b.key=="build/shipyard"),"missing shipyard");
            }
            ToShipyard();
            Check(rendered.Contains("本图没有通航水域"),"dry map warning");
            Press("build/shipyard");
            Check(_panel==Panel.Site && _plan==Plan.Direct,"dry map placement");
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, Map=MapKind.River, AiMask=0, InitialArmy=12, Era=era });
            ResetBattle();
            Press("sites");
            ToShipyard();
            Press("build/shipyard");
            Check(_plan==Plan.Build && _blueprint=="shipyard","shipyard placement missing");
            EndPlan();
            groundFollowsPointer=true;
            State.Units.Clear();
            Local.Food=20000;
            Local.Metal=5000;
            Vec2 Water(int y)
            {
                for(int row=y;row<=y+3;row++)
                    for(int x=18;x<40;x++)
                        if(Host.Map.TerrainAt(x,row,0)==TerrainType.Water && Host.Map.CanSail(new Vec2(x,row),0))
                            return new Vec2(x,row);
                throw new Exception("no water at row "+y);
            }
            var first=Water(16);
            var second=Water((int)first.Y+2);
            var goal=Water(33);
            Check(WaterHit(new Vector3((float)first.X*2-5,10+TerrainMeshBuilder.WaterY,(float)first.Y*2),
                new Vector3(.5f,-1,0),out var at) && Vec2.Distance(first,at)<.001,"ray missed water surface");
            Check(!WaterHit(new Vector3(8,20,10),new Vector3(0,-1,0),out _),"dry land treated as sea");
            var dock=new SimBuilding{Kind="shipyard",Pos=new Vec2(first.X-3,first.Y),Side=0,
                Id="dock",Ready=true,Hp=100,MaxHp=100};
            State.Buildings.Add(dock);
            Host.RefreshVision();
            InspectBuilding(dock);
            Press("five");
            Press("train/gunboat");
            Host.Step();
            Check(dock.Queue.Count==5,"fleet queue");
            Press("queue");
            Draw();
            Check(rendered.Any(s=>s.Contains("造船队列")),"fleet queue title");
            Press("facility");
            Press("rally");
            Draw();
            Check(rendered.Any(s=>s.Contains("河道")),"rally help");
            void Tap(Vec2 p)
            {
                Draw();
                Project(p,out var screen);
                Time.unscaledTime++;
                Begin(ScreenPoint(screen),true);
                Release(ScreenPoint(screen));
            }
            Tap(Host.Home(0));
            Check(!dock.HasRally && _plan==Plan.Rally,"land rally accepted");
            Tap(goal);
            Host.Step();
            Check(dock.HasRally && Vec2.Distance(dock.Rally,goal)<.01,"water rally");
            var a=Host.SpawnUnit(0,"gunboat",first);
            var b=Host.SpawnUnit(0,"gunboat",second);
            var foot=Host.SpawnUnit(0,"guard",new Vec2(first.X-1,first.Y));
            Host.RefreshVision();
            Tap(first);
            Check(_selected.SequenceEqual(new[]{a.Id}),"ship tap");
            Draw();
            Time.unscaledTime=90;
            Begin(ScreenPoint(new Vector2(144,115)),true);
            Time.unscaledTime=90.2f;
            Release(ScreenPoint(new Vector2(264,174)));
            Check(SelectedBoats()==2 && _selected.Count==3,"mixed shore box");
            Press("orders");
            Press("next");
            Press("boats");
            Check(SelectedBoats()==2 && _selected.Count==2,"naval filter");
            Tap(goal);
            Check(State.PendingOrders.Last().Command.Type==CommandType.Move &&
                State.PendingOrders.Last().Command.UnitIds.Length==2,"fleet move");
            Host.Step();
            SelectAllArmy();
            Tap(goal);
            Check(State.PendingOrders.Last().Command.UnitIds.Length==3 &&
                Vec2.Distance(State.PendingOrders.Last().Command.Points.Last(),goal)<.01,"land and water move");
            Press("orders");
            Press("next");
            Press("land");
            Check(_selected.SequenceEqual(new[]{foot.Id}),"land filter");
            groundFollowsPointer=false;
        }

        public string Exercise(Era era,float width,float height,bool left)
        {
            _safe=new Rect(0,0,width,height);
            _scale=1;
            _width=width;
            _height=height;
            Bootstrap=new BattleBootstrap();
            MainCamera=new Camera();
            Bootstrap.LeftHanded=left;
            Bootstrap.ColorAssist=left;
            Time.unscaledTime=20;
            GUI.Portraits.Clear();
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Lords, Era=era, AiMask=0, Seed=(uint)(width*height) });
            var home=State.Buildings.Find(b=>b.Side==0 && b.Kind=="base");
            var worker=State.Units.Find(u=>u.Side==0 && u.Kind=="builder");
            Draw();
            Check(!_buttons.Any(b=>b.key=="g3" || b.key=="mini"),"unselected scene has persistent controls");
            float menuIcon=ChibiTheme.Icons[9].y;
            CheckPress("menu","菜单");
            Check(ChibiTheme.Icons[9].y==menuIcon+2,"menu icon did not depress with label");
            CheckPress("supplies","账簿");
            Choose(worker,false,true); Draw();
            float g3=_buttons.Find(x=>x.key=="g3").rect.x;
            Check((Mini.x>width/2)==left,"map position");
            Choose(worker,false,true);
            Draw();
            groundFollowsPointer=true;
            Project(home.Pos,out var centerHome);
            var atHome=ScreenPoint(centerHome);
            Check(HudHit(centerHome)==null && Nearest(centerHome,false).Building==home,"main base fixture not reachable");
            Begin(atHome,true);
            Time.unscaledTime+=.5f;
            Draw();
            Check(rendered.Any(t=>t.Contains("松手查看军令")),"long press on main base promised construction");
            Release(atHome);
            Check(_panel==Panel.Orders,"hold action disagreed with hint");
            EndPlan();
            Draw();
            foreach(bool noGround in new[]{false,true})
            {
                var empty=new Vector2(310,175);
                groundUnavailable=noGround;
                Check(HudHit(empty)==null && Nearest(empty,false).Empty,"empty ground fixture obstructed");
                Begin(ScreenPoint(empty),true);
                Time.unscaledTime+=.5f;
                Draw();
                Check(rendered.Any(t=>t.Contains("松手建造"))==!noGround,"ground construction hint");
                Release(ScreenPoint(empty));
                Check(_panel==(noGround ? Panel.Orders : Panel.Site),"ground hold action disagreed with hint");
                groundUnavailable=false;
                EndPlan();
                Draw();
            }
            groundFollowsPointer=false;
            Check(_buttons.Find(x=>x.key=="g3").rect.x==g3,"dock moved");
            Press("supplies");
            Draw();
            Check(rendered.Contains("军需账簿"),"supply panel");
            Press("close");
            Press("sites");
            var kinds = new HashSet<string>();
            while(true)
            {
                Draw();
                foreach(var b in _buttons)
                    if(b.key.StartsWith("build/"))kinds.Add(b.key.Substring(6));
                if(!_buttons.Exists(b=>b.key=="next"))break;
                Press("next");
            }
            Check(kinds.SetEquals(BuildableKinds),"unreachable buildings");
            while(_page>0)Press("prev");
            Draw();
            var card=Target("build/camp");
            var cost=labels.Single(l=>card.Contains(l.rect.center) && l.text.StartsWith("物") && l.text.Contains("金"));
            Check(cost.color.Tag==ChibiTheme.Caption(disabled:Face(card).disabled).Tag,
                "building cost must use readable caption color");
            CheckPress("build/camp",cost.text);
            Press("build/camp");
            Check(HasBuildPreview && !PreviewValid,"occupied starting site");
            Press("done");
            Check(State.PendingOrders.Count==0 && Face(Target("done")).disabled,"invalid confirmation");
            for(int i=-10; i<=10 && !PreviewValid; i++)
                for(int j=-10; j<=10 && !PreviewValid; j++)
                    PositionSite(new Vec2(home.Pos.X+i,home.Pos.Y+j));
            var p=PreviewPosition;
            Check(PreviewValid,"no free site");
            Draw();
            var confirm=Face(Target("done"));
            Check(confirm.active && !confirm.warm && !confirm.disabled,"valid construction needs primary action");
            CheckPress("done","长按继续建");
            Press("reselect");
            Press("build/tower");
            Check(PreviewPosition.Equals(p),"site lost on changing blueprint");
            Press("close");
            Check(State.PendingOrders.Count==0,"cancel sent a command");
            Press("sites");
            Press("build/camp");
            PositionSite(p);
            Press("done",true);
            Check(_plan==Plan.Build && !_hasPlot && State.PendingOrders[0].Command.Append,"continuous build");
            Press("close");
            Check(State.PendingOrders.Count==1 && State.PendingOrders[0].Command.UnitIds[0]==worker.Id,
                "wrong worker assigned");
            Host.Step();
            var camp=State.Buildings.Find(b=>b.Side==0 && b.Kind=="camp");
            Check(camp!=null && camp.Pos.Equals(p),"wrong construction site");
            for(int i=0; i<2000 && !camp.Ready; i++) Host.Step();
            Check(camp.Ready,"camp not completed");

            Local.Food=20000;
            Local.Metal=5000;
            InspectBuilding(home);
            ListOptions();
            Check(_options.Exists(o=>o.Key=="upgrade/expand" && o.Title.Contains("交付+25%")) &&
                _options.Exists(o=>o.Key=="upgrade/drill" && o.Title.Contains("+8%") && o.Title.Contains("-15%")),
                "upgrade branches lost their economic or military effects");
            Press("five");
            Draw();
            Check(Face(Target("five")).selected && !Face(Target("once")).selected,
                "batch highlight missing");
            CheckPress("train/builder",_options.First(o=>o.Key=="train/builder").Title);
            Press("train/builder");
            Host.Step();
            Check(home.Queue.Count==5,"farmer batch");
            Press("queue");
            Press("next");
            int cancel=home.Queue[4].Id;
            Press("cancel/4/"+cancel);
            Host.Step();
            Check(home.Queue.Count==4 && !home.Queue.Exists(q=>q.Id==cancel),"cancel on page two");
            Press("facility");

            InspectBuilding(camp);
            Press("ten");
            Press("more");
            Press("train/guard");
            Host.Step();
            Check(camp.Queue.Count==11,"soldier batch");
            Press("queue");
            int firstId=camp.Queue[0].Id;
            int later=camp.Queue[2].Id;
            Press("prioritize/2/"+later);
            Host.Step();
            Check(camp.Queue[0].Id==firstId && camp.Queue[1].Id==later,"order prioritization");
            if(era==Era.Industry)
            {
                Local.Level=2;
                State.Tick=DispatchOpenTick;
                State.Points[0].Owner=State.Points[0].Active=0;
                State.Points[0].Contested=false;
                Draw();
                Check(Hint("north/0/"+firstId)=="可调度" && Hint("south/0/"+firstId)=="需控"+State.Points[2].Name,"wrong station hint");
                Press("north/0/"+firstId);
                Host.Step();
                Check(camp.Queue[0].Site==0,"controlled station order");
            }
            for(int i=0; i<3; i++) Press("next");
            Press("facility");
            Press("next");
            Press("prev");
            Press("bulk");
            Press("train/bow");
            Host.Step();
            Check(camp.Queue.Count==32 && camp.Queue[11].Kind=="bow","mixed queue");
            for(int i=0; i<10; i++) Press("bulk");
            Check(_batch==BatchSize,"batch size limit");
            Local.Food=1;
            Press("train/guard",true);
            Check(Face(Target("train/guard")).disabled && _notice.Contains("正面") &&
                State.PendingOrders.Count==0,"muted recruits lost long-press tactics");
            Press("train/guard");
            Check(State.PendingOrders.Count==0,"insufficient budget accepted");
            foreach (int slot in new[] {0,1,2,3,7,8,9,10,11})
                Check(GUI.Portraits.Contains(slot),"missing portrait "+slot);
            Local.Food=1000;
            while(!_buttons.Exists(b=>b.key=="improve") && _buttons.Exists(b=>b.key=="next")) { Press("next"); Draw(); }
            Press("improve");
            Host.Step();
            Check(camp.Level==2,"upgrade missing");
            Bootstrap.OrdersArt=null;
            Draw();
            EndPlan();
            _selected.Clear();
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, Era=era, AiMask=0, Seed=(uint)(width*height) });
            Press("sites");
            Press("build/mine");
            Vec2 mine = Host.Plots(0,true)[0];
            PositionSite(new Vec2(mine.X+1,mine.Y));
            Check(PreviewPosition.Equals(mine),"snap to the mine near the random home");
            Press("close");
            Choose(State.Units.Find(u=>u.Side==0 && u.Kind=="guard"),false,false);
            Draw();
            Check(_buttons.Find(x=>x.key=="g3").rect.x==g3,"soldier dock moved");
            SelectAllArmy();
            Press("nextUnits");
            Press("prevUnits");
            Rig.IsStrategicZoom=true;
            Draw();
            Check(_clusters.Count>0,"strategic markers missing");
            Rig.IsStrategicZoom=false;
            foreach(var mode in new[]{MatchMode.Quick,MatchMode.Siege,MatchMode.Survival})
            {
                Host.CreateMatch(new MatchConfig { Mode=mode, InitialArmy=36, AiMask=0, Defender=0 });
                ResetBattle();
                Draw();
                if(mode==MatchMode.Survival)Check(rendered.Contains("坚守时间"),"no wave clock");
                if(mode==MatchMode.Siege)Check(rendered.Contains("45:00"),"no siege clock");
                if(mode==MatchMode.Quick)Check(rendered.Contains("15:00"),"no quick clock");
            }
            CheckFortControls(era);
            Host.CreateMatch(new MatchConfig {Mode=MatchMode.Base,AiMask=0,InitialArmy=2}); ResetBattle();
            var b1=new SimBuilding {Id="multi-one",Kind="camp",Side=0,Hp=500,MaxHp=500,Ready=true,Pos=new Vec2(12,15)};
            var b2=new SimBuilding {Id="multi-two",Kind="camp",Side=0,Hp=500,MaxHp=500,Ready=true,Pos=new Vec2(16,15)};
            var b3=new SimBuilding {Id="multi-enemy",Kind="camp",Side=1,Hp=500,MaxHp=500,Ready=true,Pos=new Vec2(18,15)};
            State.Buildings.Add(b1); State.Buildings.Add(b2); State.Buildings.Add(b3);
            Time.unscaledTime=100; InspectBuilding(b1);
            Check(_selectedFacilities.Count==1,"single building click selected extras");
            Time.unscaledTime=100.2f; InspectBuilding(b1);
            Check(_selectedFacilities.Contains(b1.Id) && _selectedFacilities.Contains(b2.Id) && !_selectedFacilities.Contains(b3.Id),"building double click ownership/type mismatch");
            EndPlan(); Check(_selectedFacilities.Count==0,"closed building selection retained markers");
            CheckTouchClock();
            CheckGestures();
            CheckDenseSelection(era);
            CheckFleet(era);
            CheckDetailedHud(era);
            CheckCommandDeck(era);
            CheckDeckFronts(era);
            CheckDeckSupply(era);
            CheckDeckTactics(era);
            if (era==Era.Kingdom) { CheckBridgeDrill(false); CheckBridgeDrill(true); }
            CheckSpectator(era);
            return era+" "+width+"x"+height+" left="+left+": "+draws+" layouts and gesture checks passed";
        }
    }
}
'@
$driver = $driver.Replace('/* label members */', ($han -join [Environment]::NewLine))
$driver = $driver.Replace('/* production members */', ($members -join [Environment]::NewLine))
$trees += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($driver)
$refs = @(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    "ZhuluHudTest", [Microsoft.CodeAnalysis.SyntaxTree[]]$trees,
    [Microsoft.CodeAnalysis.MetadataReference[]]$refs, $options)
$buffer = [IO.MemoryStream]::new()
$result = $compiler.Emit($buffer)
if (!$result.Success) {
    $result.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object { $_.ToString() }
    throw "HUD compilation failed"
}
[void][Reflection.Assembly]::Load($buffer.ToArray())
$buffer.Dispose()
foreach ($era in 'Kingdom','Industry') {
    foreach ($size in @(@(690,390),@(844,390),@(690,520))) {
        foreach ($left in $false,$true) {
            [Zhulu.Presentation.RtsInputController]::new().Exercise($era,$size[0],$size[1],$left)
        }
    }
}
