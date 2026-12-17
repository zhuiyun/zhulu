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
$controls+=Members 'Bootstrap/WorldMenu' @('WorldFit')
$controls+=Members 'Bootstrap/RealmMenu' @('ClampAtlas')
$pick=Members 'Visuals/WorldPawnView' @('Pick','PickPawn')
$source=@'
using System;
using System.Collections.Generic;
using Zhulu.Simulation;
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b) {x=a;y=b;}
        public float sqrMagnitude=>x*x+y*y;
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y);
    }
    public struct Rect {
        public float x,y,width,height;
        public Rect(float a,float b,float c,float d) {x=a;y=b;width=c;height=d;}
        public Vector2 center=>new Vector2(x+width/2,y+height/2);
        public bool Contains(Vector2 p)=>p.x>=x && p.x<x+width && p.y>=y && p.y<y+height;
    }
    public static class Mathf {
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
    }
    public static class Time {public static double realtimeSinceStartupAsDouble;}
}
namespace Zhulu.Presentation {
    using UnityEngine;
    public class WorldHudProbe {
        RealmState _realm;
        class View {public bool PawnVisible(int id)=>id!=3;}
        View _worldView=new View();
        float W=1090,H=550,_cellSize=8;
        const float MaxWorldScale=120;
        Rect _worldViewport=new Rect(0,0,1090,550);
        Vector2 _atlasCenter;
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
        public static void Run(byte[] map) {
            var t=new WorldHudProbe();
            t._realm=RealmState.CreateWorld(0,2,0,0,1,map); t._realm.EnableDirectControl();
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
            foreach(var dim in new[]{new Vector2(1090,550),new Vector2(1400,550),new Vector2(700,520)})
            foreach(float zoom in new[]{.1f,1f,8f,40f,120f})
            foreach(var center in new[]{new Vector2(-500,-500),new Vector2(1700,1300)}) {
                t._worldViewport=new Rect(0,0,dim.x,dim.y); t._cellSize=zoom; t._atlasCenter=center; t.ClampAtlas();
                float hw=dim.x/(2*t._cellSize),hh=dim.y/(2*t._cellSize);
                Check(t._atlasCenter.x-hw>=-.01 && t._atlasCenter.x+hw<=1200.01 &&
                    t._atlasCenter.y-hh>=-.01 && t._atlasCenter.y+hh<=800.01,"map edge exposed exterior");
            }
        }
    }
}
'@
$source=$source.Replace('/* controls */',($controls -join "`n")).Replace('/* pick */',($pick -join "`n"))
$files=@((Get-ChildItem "$scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$trees=@($files|ForEach-Object { [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_)) })
$trees+=[CSharpSyntaxTree]::ParseText($source)
$refs=@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('WorldHudProbe',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,[Microsoft.CodeAnalysis.MetadataReference[]]$refs,$options)
$buffer=[IO.MemoryStream]::new(); $result=$compiler.Emit($buffer)
if (!$result.Success) { $result.Diagnostics|Where-Object Severity -eq 'Error'|ForEach-Object {$_.ToString()}; throw 'world HUD compilation failed' }
[void][Reflection.Assembly]::Load($buffer.ToArray()); $buffer.Dispose()
[Zhulu.Presentation.WorldHudProbe]::Run([IO.File]::ReadAllBytes("$scripts/../Resources/ZhuluWorld/Map2.bytes"))
Write-Host 'PASS model body picking, same-type double tap, transient panel hit regions and 30 viewport edge poses'
