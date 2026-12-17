# Run with pwsh -NoProfile -File unity/Tests/hud.ps1
# Exercise the real button handlers, layout and economy without an Editor.
# The small stand-ins below skip rendering, physics and device gestures.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts'
$files = @((Get-ChildItem "$root/Simulation" -Recurse -Filter '*.cs').FullName)
$files += @('Input/Construction.cs','UI/ConstructionHud.cs','UI/BattleActions.cs') |
    ForEach-Object { Join-Path "$root/Presentation" $_ }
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
        } elseif ($state -and $member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) {
            $member.ToString()
        }
    }
}
$members = Get-HudMembers 'Input/RtsInputController.cs' -state -methods @(
    'Notice','Friendly','Visible','Find','HasWorker','Choose','EndPlan','SetPlan','Send'
)
$members += Get-HudMembers 'UI/BattleHud.cs' -methods 'PlanHint','DrawDock','DrawPanel'

$driver = @'
using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace UnityEngine
{
    public class Camera {}
    public class Texture2D {}
    public static class GUI
    {
        public static readonly HashSet<int> Portraits = new HashSet<int>();
        public static void DrawTextureWithTexCoords(Rect area, Texture2D texture, Rect uv)
        {
            if (area.width!=area.height || uv.x<=0 || uv.y<=0 || uv.xMax>=1 || uv.yMax>=1 ||
                Math.Abs(uv.width*4-.94)>.001 || Math.Abs(uv.height*3-.94)>.001)
                throw new Exception("Invalid portrait crop");
            Portraits.Add((int)(uv.x*4)+4*(2-(int)(uv.y*3)));
        }
    }
    public struct RaycastHit {}
    public struct Color {}
    public enum TextAnchor { MiddleLeft, MiddleRight, MiddleCenter }
    public static class Time { public static float unscaledTime = 20; }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float a,float b,float c,float d) { x=a; y=b; width=c; height=d; }
        public float xMax => x+width;
        public float yMax => y+height;
        public Vector2 center => new Vector2(x+width/2, y+height/2);
        public bool Contains(Vector2 p) => false;
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a,float b) { x=a; y=b; }
    }
    public static class Mathf
    {
        public static int Clamp(int x,int a,int b) => Math.Clamp(x,a,b);
        public static float Clamp01(float x) => Math.Clamp(x,0,1);
        public static float Min(float a,float b) => Math.Min(a,b);
    }
}

namespace Zhulu.Presentation
{
    public class RtsCameraController
    {
        public void Focus(Vec2 p,float x=0) {}
        public void ToggleOverview() {}
    }

    public class BattleBootstrap
    {
        public FordGameHost Host = new FordGameHost();
        public RtsCameraController CameraController = new RtsCameraController();
        public Texture2D OrdersArt = new Texture2D();
        public bool Paused, IsPlaying=true, IsNetworked, InRealm;
        public float TimeScale;
        public string Issue(SimCommand cmd) => Host.Submit(0,cmd);
        public void ShowMenu() {}
        public void ReturnToRealm() {}
        public void SelectCue() {}
    }

    public sealed partial class RtsInputController
    {
        /* production members */
        enum Motion { Hud }
        Motion _motion;
        string _pressed;
        Vector2 _at;
        float _width, _height;
        static Color Jade, Accent, Ink, Danger, Muted, Paper, Stroke, Slate, Pine, Scroll, Seal;
        Vec2 World(Vec2 p) => p;
        bool Project(Vec2 p,out Vector2 v) { v=default; return false; }
        bool Ground(Vector2 p,out Vec2 v)
        {
            v=Host.Home(0);
            return true;
        }
        void UseGroup(int x,bool y) {}
        void SelectAllArmy() {}
        void FinishPins() {}
        void Plate(Rect r) {}
        static void Fill(Rect r,Color c,float n=0) {}
        void Border(Rect r,Color c) {}
        void Text(Rect r,string s,int size,Color c,TextAnchor a=TextAnchor.MiddleCenter) {}
        List<(Rect rect,string key)> _buttons = new List<(Rect,string)>();
        void Button(Rect r,string key,string title,bool selected=false,string hint=null,bool muted=false)
            => _buttons.Add((r,key));

        static void Check(bool ok,string reason)
        {
            if (!ok) throw new Exception("HUD regression: " + reason);
        }

        int draws;
        void Draw()
        {
            _buttons.Clear();
            DrawDock();
            if (_panel!=Panel.None) DrawPanel();
            draws++;
            for(int i=0; i<_buttons.Count; i++)
            {
                var (a,key)=_buttons[i];
                Check(a.x>=164 && a.xMax<=_width && a.y>=90 && a.yMax<=_height &&
                    a.width>0 && a.height>0,"outside safe area " + key);
                for(int j=0; j<i; j++)
                {
                    var (b,other)=_buttons[j];
                    Check(a.x>=b.xMax || a.y>=b.yMax || a.xMax<=b.x || a.yMax<=b.y,
                        "overlapping targets " + key + " and " + other);
                }
            }
        }

        void Press(string key)
        {
            Draw();
            Check(_buttons.Exists(button=>button.key==key),"missing " + key + " on " + _panel);
            OnButton(key,false);
        }

        public string Exercise(Era era,float width,float height)
        {
            _width=width;
            _height=height;
            Bootstrap=new BattleBootstrap();
            MainCamera=new Camera();
            GUI.Portraits.Clear();
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Lords, Era=era, AiMask=0, Seed=(uint)(width*height) });
            var home=State.Buildings.Find(b=>b.Side==0 && b.Kind=="base");
            var worker=State.Units.Find(u=>u.Side==0 && u.Kind=="builder");
            Choose(worker,false,true);
            Press("sites");
            Press("build/camp");
            Check(HasBuildPreview && !PreviewValid,"occupied starting site");
            Press("done");
            Check(State.PendingOrders.Count==0,"invalid confirmation");
            for(int i=-10; i<=10 && !PreviewValid; i++)
                for(int j=-10; j<=10 && !PreviewValid; j++)
                    PositionSite(new Vec2(home.Pos.X+i,home.Pos.Y+j));
            var p=PreviewPosition;
            Check(PreviewValid,"no free site");
            Press("reselect");
            Press("build/tower");
            Check(PreviewPosition.Equals(p),"site lost on changing blueprint");
            Press("close");
            Check(State.PendingOrders.Count==0,"cancel sent a command");
            Press("sites");
            Press("build/camp");
            PositionSite(p);
            Press("done");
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
            Press("five");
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
            Press("train/guard");
            Check(State.PendingOrders.Count==0,"insufficient budget accepted");
            foreach (int slot in new[] {0,1,2,3,7,8,9,10,11})
                Check(GUI.Portraits.Contains(slot),"missing portrait "+slot);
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
            return era+" "+width+"x"+height+": "+draws+" layouts passed";
        }
    }
}
'@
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
        [Zhulu.Presentation.RtsInputController]::new().Exercise($era,$size[0],$size[1])
    }
}
