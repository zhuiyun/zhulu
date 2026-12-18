# Exercise the actual mass-battle gate and lazy actor methods without a Unity player.
# Rig creation is the instrumented boundary. This checks counts, not device FPS.
$ErrorActionPreference='Stop'
$root="$PSScriptRoot/../Assets/Scripts/Presentation"
function Source-Nodes([string]$file) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$root/$file.cs"))
    $tree.GetRoot().DescendantNodes()
}
$methods=@(Source-Nodes 'Visuals/UnitVisualActor' | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -in 'Initialize','PrepareArmyView'
})
$limits=@(Source-Nodes 'Bootstrap/BattleScene' | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $_.Declaration.Variables[0].Identifier.ValueText -in 'armyWatch','standardRigs'
})
if ($methods.Count -ne 2 -or $limits.Count -ne 2) { throw 'Army presentation hooks missing' }
$probe=@'
using System;
public enum Era { Kingdom, Industry }
public struct Vector3 {
    public float x;
    public Vector3(float x,float y,float z) { this.x=x; }
}
public class SimUnit { public int Id,Side; public double Facing; public string Kind; public bool Engaged; }
public class ArtCatalog {}
public class Dummy {
    public bool activeSelf=true;
    public Vector3 position;
    public double rotation;
    public void SetActive(bool on) => activeSelf=on;
    public void SetPositions(Vector3[] points) {}
}
public static class HanStyle { public static int FactionColor(string faction,int side)=>side; }
public class ArmyProbe {
    public int AiMask,InitialArmy;
    public ArmyProbe Config=>this;
    public bool Mass() { var s=this; /* limits */ return armyWatch && standardRigs>0 && priorityRigs>0; }
    int UnitId, Side, _aidCooldown, _tint;
    Dummy gameObject=new(), transform=new(), _counter, _ring;
    float _elapsed, _swingTime, _stepHold;
    bool _boat,_awaitingRig,_missedPose,_lastWalking;
    long _lastAttack,_lastAbility;
    ArtCatalog _catalog;
    int rigs,rings;
    bool InView(Vector3 p)=>p.x>=0;
    double Heading(double value)=>value;
    void CreateRig(SimUnit unit,Era era,ArtCatalog catalog,string faction) { rigs++; }
    void CreateRing(SimUnit unit) { rings++; _ring=new Dummy(); }
    Dummy MakeOutline(string label,int tint,float width,int count)=>new();
    void UpdateCounter() {}
    void CancelFlight() {}
    /* methods */
    static void Check(bool ok,string why) { if(!ok) throw new Exception("Army view: "+why); }
    public static string Run() {
        var s=new ArmyProbe{AiMask=3,InitialArmy=200};
        Check(s.Mass() && !new ArmyProbe{AiMask=3,InitialArmy=60}.Mass() &&
            !new ArmyProbe{AiMask=2,InitialArmy=200}.Mass() && !new ArmyProbe{InitialArmy=200}.Mass(), "mode gate");
        var normal=new ArmyProbe();
        var art=new ArtCatalog();
        normal.Initialize(new SimUnit(),Era.Kingdom,art);
        Check(normal.rigs==1 && normal.rings==1,"ordinary match must create original models immediately");
        var actors=new ArmyProbe[400];
        var units=new SimUnit[400];
        for(int i=0;i<400;i++) {
            actors[i]=new ArmyProbe();
            units[i]=new SimUnit{Id=i+1,Side=i/200,Engaged=i>=350};
            actors[i].Initialize(units[i],Era.Kingdom,art,null,true);
        }
        int Frame(float x,bool overview=false,int selected=-1,bool snap=false) {
            /* limits */
            int built=0;
            for(int i=0;i<actors.Length;i++) {
                var a=actors[i];
                bool show=a.PrepareArmyView(units[i],Era.Kingdom,null,new Vector3(x,0,0),overview,
                    i==selected,false,snap,ref standardRigs,ref priorityRigs);
                Check(show==(x>=0) && show==a.gameObject.activeSelf,"frustum cull or restoration");
                if(snap && show) Check(a.transform.position.x==x,"paused snapshot retained stale position");
                Check(a.rigs<=1 && a.rings<=1,"duplicate rig or ring");
                built+=a.rigs;
            }
            return built;
        }
        Check(Frame(1,true)==0 && Frame(-1)==0,"overview or off-camera created rigs");
        int first=Frame(2);
        Check(first>0 && first<=24 && actors[0].rigs==1 && actors[350].rigs==1,
            "work cap, normal or combat priority");
        Frame(3,false,345,true);
        Check(actors[345].rigs==1 && actors[345].rings==1,"selection not shown immediately");
        int frames=2;
        while(frames<40) { frames++; if(Frame(4)==400) break; }
        Check(Frame(-1)==400 && Frame(5)==400 && Frame(6,true)==400 && Frame(7,false,345)==400,
            "visible army never resolved to real rigs or lost them after camera cuts");
        Check(actors[100].rings==0,"eager selection geometry");
        return $"PASS army view: 400 markers, no overview rigs, first frame {first}, all rigs by frame {frames}, camera cuts and paused relocation";
    }
}
'@
$probe=$probe.Replace('/* limits */',($limits -join [Environment]::NewLine)).Replace('/* methods */',($methods -join [Environment]::NewLine))
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:9','/nowarn:0414'
[ArmyProbe]::Run()
