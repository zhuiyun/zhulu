using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
$scripts=Join-Path $PSScriptRoot '../Assets/Scripts'
function Members($file,$names) {
    $tree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$scripts/Presentation/$file.cs"))
    foreach($node in $tree.GetRoot().DescendantNodes()) {
        if(($node -is [MethodDeclarationSyntax] -or $node -is [PropertyDeclarationSyntax]) -and
            $names -contains $node.Identifier.ValueText) { $node.ToString() }
    }
}
$view=Members 'Visuals/WorldAtlasView' @('Project','IsHome','Founder','WorldPos','SitePoint','ResourcePoint','WorkerPosition','WorkerPoint','PickWorker')
$controls=Members 'Bootstrap/WorldMenu' @('WorldPoint','GatherPoint','WorldHome','BeginSettlement','SelectWorldPosition','GatherResource','ConfirmSettlement','AssignOpeningWorkers','WorldFit')
$controls+=Members 'Bootstrap/RealmMenu' @('InspectLand','AtlasPos')
$controls+=Members 'Bootstrap/WorldHud' @('WorldPanel','AtlasAccepts','SelectWorldWorker')
$source=@'
using System;
using Zhulu.Simulation;
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b) { x=a;y=b; }
        public float magnitude=>(float)Math.Sqrt(x*x+y*y);
        public static Vector2 up=>new Vector2(0,1);
        public static Vector2 zero=>default;
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new Vector2(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float s)=>new Vector2(a.x*s,a.y*s);
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a;y=b;z=c; }
    }
    public struct Rect {
        public float x,y,width,height;
        public Rect(float a,float b,float c,float d) { x=a;y=b;width=c;height=d; }
        public bool Contains(Vector2 p)=>p.x>=x&&p.x<x+width&&p.y>=y&&p.y<y+height;
    }
    public static class Mathf {
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Abs(float a)=>Math.Abs(a);
        public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
        public static float RoundToInt(float a)=>(int)Math.Round(a);
    }
}
namespace Zhulu.Presentation {
    using UnityEngine;
    internal class WorldAtlasView {
        private const float Slope=.62f;
        private RealmState _realm;
        private bool _placing;
        private readonly bool[] _workersDrawn={true,true,true,true};
        private sealed class Art { public float Scale=1; }
        private Art _art=new Art();
        private float Height(float x,float y,float fallback)=>fallback;
        private bool Exists(int i)=>(uint)i<_realm.Cells.Count;
        public WorldAtlasView(RealmState realm) { _realm=realm; }
        public Vector2 Body(int worker)=>WorkerPoint(_realm.Cells[_realm.Local.Capital],worker)-Vector2.up*2.5f;
        public void HideWorkers(bool hidden) { for(int i=0;i<4;i++) _workersDrawn[i]=!hidden; }
        /* view */
    }
    public class WorldHudProbe {
        private enum RealmTab { Land,Relations,Council,News }
        private RealmTab _tab;
        private RealmState _realm;
        private WorldAtlasView _worldView;
        private bool _placingCapital,_pickPower,_choosingTarget,_worldPanelOpen;
        private int _land,_originLand,_troopCount,_otherSide,_worldWorker=-1,_saved;
        private Vector2 _atlasCenter,_candidate;
        private float _cellSize=8,W=1000,H=600;
        private const float MaxWorldScale=40;
        private Rect _worldViewport=new Rect(0,0,1000,600);
        private string _notice;
        private void SelectCue() {}
        private void AutoSave() { _saved++; }
        /* controls */
        static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
        public static void Run(byte[] map) {
            var t=new WorldHudProbe();
            t._realm=RealmState.CreateWorld(0,0,0,0,1,map);
            t._worldView=new WorldAtlasView(t._realm);
            t.WorldHome();
            var seat=t._realm.Cells[t._realm.Local.Capital];
            foreach(float zoom in new[]{4f,8f,16f,30f}) {
                t._cellSize=zoom;
                for(int worker=0;worker<4;worker++) {
                    t.SelectWorldPosition(t._worldView.Body(worker));
                    Check(t._worldWorker==worker&&t._worldPanelOpen,"farmer body could not be selected");
                }
            }
            t._worldView.HideWorkers(true);
            Check(t._worldView.PickWorker(t._worldView.Body(0),8)==-1,"hidden farmer steals taps");
            t._worldView.HideWorkers(false);
            t.BeginSettlement();
            Check(t._placingCapital&&!t._realm.Local.Founded,"cannot preview city before gathering");
            t.ConfirmSettlement();
            Check(!t._realm.Local.Founded&&t._saved==0&&t._placingCapital,"unfunded city confirmed");
            t.AssignOpeningWorkers();
            t._realm.Advance(24);
            t._candidate=new Vector2(seat.ResourceXY[0],seat.ResourceXY[1]);
            t.ConfirmSettlement();
            Check(!t._realm.Local.Founded&&t._realm.Local.Wood==60,"invalid site spent stock");
            t._candidate=new Vector2(seat.X,seat.Y);
            t.ConfirmSettlement();
            Check(t._realm.Local.Founded&&t._saved==1&&!t._placingCapital,"valid city did not confirm and save");
            t.SelectWorldWorker(1);
            t.GatherResource(2);
            Check(t._realm.WorkerResource(1)==2,"resource order missed selected farmer");
            t._worldPanelOpen=true;
            foreach(var p in new[]{new Vector2(15,20),new Vector2(20,570),new Vector2(900,200)})
                Check(!t.AtlasAccepts(t._worldViewport,p),"HUD tap passed through to map");
            Check(t.AtlasAccepts(t._worldViewport,new Vector2(200,200)),"map taps blocked");
            t._worldPanelOpen=false;
            Check(t.AtlasAccepts(t._worldViewport,new Vector2(900,200)),"collapsed panel still blocks map");
        }
    }
}
'@
$source=$source.Replace('/* view */',($view -join "`n")).Replace('/* controls */',($controls -join "`n"))
$sim=(Get-ChildItem "$scripts/Simulation" -Recurse -Filter '*.cs' | ForEach-Object { [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_)) })
$tree=[CSharpSyntaxTree]::ParseText($source)
$usings=@($tree.GetRoot().Usings | ForEach-Object ToString)
$usings+=@($sim | ForEach-Object { $_.GetRoot().Usings | ForEach-Object ToString })
$code=(($usings | Sort-Object -Unique) -join "`n")+"`n"
$code+=(($sim | ForEach-Object { $_.GetRoot().Members.ToString() }) -join "`n")+"`n"+$tree.GetRoot().Members.ToString()
Add-Type -TypeDefinition $code -IgnoreWarnings -WarningAction SilentlyContinue
[Zhulu.Presentation.WorldHudProbe]::Run([IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/Map0.bytes"))
Write-Host 'World HUD PASS: production worker hit testing at 4 zooms, opening preview, invalid/valid confirmation, collection orders and floating-panel input exclusion (Unity stand-ins)'
