using namespace Zhulu.Simulation
using namespace Zhulu.Presentation
$ErrorActionPreference='Stop'
$scripts=Join-Path $PSScriptRoot '../Assets/Scripts'
$files=(Get-ChildItem "$scripts/Simulation" -Recurse -Filter '*.cs').FullName
# Compile the same timeline as the battle view, independent of a GPU.
$src=[IO.File]::ReadAllText("$scripts/Presentation/Visuals/CombatBeat.cs")
$probe=@'
public static class CombatTimingProbe
{
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    public static void Run()
    {
        var roles=new[]{"guard","pike","bow","cavalry","ram","breaker","medic"};
        var spaces=new CombatSlot[12];
        // Every four-unit combination as well as its full 12-unit formation.
        int layouts=0;
        for(int mask=0;mask<2401;mask++)
        {
            for(int i=0,bits=mask;i<4;i++,bits/=7)
                spaces[i].Role=spaces[i+4].Role=spaces[i+8].Role=roles[bits%7];
            foreach(int n in new[]{4,12})
            {
                CombatSlot.Arrange(spaces,n);
                for(int i=0;i<n;i++)
                {
                    var a=spaces[i];
                    Check(a.Depth>=CombatBeat.Distance(a.Role),"lost weapon reach");
                    if(CombatBeat.Support(a.Role))Check(a.Ready,"blocked support");
                    int near=CombatSlot.Nearest(spaces,n,a.Across);
                    Check(near>=0 && near<n,"invalid target");
                    for(int j=0;j<i;j++)
                    {
                        var b=spaces[j];
                        float width=(CombatSlot.Width(a.Role)+CombatSlot.Width(b.Role))*.5f;
                        float gap=CombatSlot.HalfLength(a.Role)+CombatSlot.HalfLength(b.Role);
                        Check(Math.Abs(a.Across-b.Across)+.001>=width ||
                            Math.Abs(a.Depth-b.Depth)+.001>=gap,"overlap in mixed formation");
                    }
                }
                layouts++;
            }
        }
        Check(spaces[0].Ready,"front rank inactive");
        for(int i=0;i<12;i++)spaces[i].Role="guard";
        CombatSlot.Arrange(spaces,12);
        for(int i=0;i<12;i++)Check(spaces[i].Ready==(i<3),"back rank swinging");
        int cases=0;
        foreach(string role in roles)
        for(int lane=0;lane<4;lane++)
        {
            var job=new RealmJob{LegStart=0,Due=100};
            Check(!CombatBeat.Ready(job,95,1) && !CombatBeat.Ready(job,99,9),"attacked at 95% march");
            Check(CombatBeat.Ready(job,99.7,1),"missed first contact");
            float last=0;
            float flight=role=="breaker"?.56f:role=="bow"?.30f:0;
            for(int i=0;i<=140;i++)
            {
                double now=98.6+i*.01;
                var beat=new CombatBeat(job,role,now,lane);
                Check(beat.Phase>=last && beat.Phase<=1,"non-monotone windup");
                Check(!beat.Struck && beat.Recoil==0,"damage before exchange");
                if(beat.Fired) Check(flight>0 && beat.Flight>=0 && beat.Flight<=1,"invalid trajectory");
                last=beat.Phase;
                cases++;
            }
            var release=new CombatBeat(job,role,100.0-flight,lane);
            Check(Math.Abs(release.Phase-CombatBeat.Release)<.0001,"wrong release phase "+role);
            if(flight>0)
            {
                var air=new CombatBeat(job,role,100-flight*.5,lane);
                Check(air.Fired && Math.Abs(air.Flight-.5f)<.0001,"wrong timing in flight");
            }
            job.ContactTime=job.LastExchange=100;job.Due=102;
            job.AttackLost=1;job.DefenseLost=2;
            var hit=new CombatBeat(job,role,100.16,lane);
            var block=new CombatBeat(job,role,100.16,lane,true);
            Check(hit.Struck==(lane==0) && block.Struck==(lane<2),"wrong casualty");
            Check(!hit.Fired && !block.Fired,"double release");
            Check(hit.Equals(new CombatBeat(job,role,100.16,lane)),"paused animation changed");
            job.LastExchange=0;
            Check(!new CombatBeat(job,role,100.16,lane).Struck,"replayed after restore");
            Check(Math.Abs(new CombatBeat(job,role,102.0-flight,lane).Phase-.55f)<.0001,"wrong next volley");
        }
        Check(CombatBeat.Fall(100.32,99.9,100,1,1,1,out float phase) && Math.Abs(phase-.5f)<.001,
            "missing rank fall");
        Check(!CombatBeat.Fall(100.32,99.9,100,0,1,1,out _) &&
              !CombatBeat.Fall(100.32,99.9,100,2,1,1,out _) &&
              !CombatBeat.Fall(100.32,100.1,100,1,1,1,out _) &&
              !CombatBeat.Fall(100.8,99.9,100,1,1,1,out _) &&
              !CombatBeat.Fall(100.32,98.8,100,1,1,1,out _) &&
              !CombatBeat.Fall(.1,0,0,1,1,1,out _), "replayed or unrelated fall");
        var intercept=new FieldImpact(100,5,8,1,true);
        Check(!intercept.Active(99.9) && intercept.Active(100.2) && !intercept.Active(102),"stale interception");
        var reaction=new CombatBeat(intercept,"guard",100.16,0);
        Check(reaction.Struck && reaction.Recoil>.99f && Math.Abs(reaction.Reaction-.5f)<.001f && reaction.Phase>.55f,"intercept recoil");
        Check(new CombatBeat(intercept,"bow",101.85,0).Fired,"intercept did not return fire");
        var lastImpact=new FieldImpact(100,5,8,1,false);
        Check(!lastImpact.Active(100.48) && !new CombatBeat(lastImpact,"bow",101.85,0).Fired,"phantom return fire");
        Check(!default(FieldImpact).Active(0),"uninitialized exchange");
        Check(CombatBeat.Distance("pike")>CombatBeat.Distance("guard") &&
            CombatBeat.Distance("breaker")>CombatBeat.Distance("ram"),"weapon spacing");
        Console.WriteLine($"PASS {cases} combat poses, {layouts} formations, 7 roles, release, projectile travel, casualties, pause and restore");
    }
}
'@
# Keep this internal type and its test in one compilation unit.
$temp=Join-Path ([IO.Path]::GetTempPath()) ("zhulu-combat-"+[Guid]::NewGuid()+".cs")
try {
    [IO.File]::WriteAllText($temp,"using Zhulu.Presentation;`n"+$src+"`n"+$probe)
    Add-Type -Path ($files+@($temp))
    [CombatTimingProbe]::Run()
} finally { [IO.File]::Delete($temp) }
