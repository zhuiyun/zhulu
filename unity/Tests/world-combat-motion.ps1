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
        int cases=0;
        foreach(string role in new[]{"guard","pike","bow","cavalry","ram","breaker","medic"})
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
        var intercept=new FieldImpact(100,5,8,1,true);
        Check(!intercept.Active(99.9) && intercept.Active(100.2) && !intercept.Active(102),"stale interception");
        var reaction=new CombatBeat(intercept,"guard",100.16,0);
        Check(reaction.Struck && reaction.Recoil>.99f && reaction.Phase>.55f,"intercept recoil");
        Check(new CombatBeat(intercept,"bow",101.85,0).Fired,"intercept did not return fire");
        var lastImpact=new FieldImpact(100,5,8,1,false);
        Check(!lastImpact.Active(100.48) && !new CombatBeat(lastImpact,"bow",101.85,0).Fired,"phantom return fire");
        Check(!default(FieldImpact).Active(0),"uninitialized exchange");
        Check(CombatBeat.Distance("pike")>CombatBeat.Distance("guard") &&
            CombatBeat.Distance("breaker")>CombatBeat.Distance("ram"),"weapon spacing");
        Console.WriteLine($"PASS {cases} combat poses, 7 roles, release, projectile travel, casualties, pause and restore");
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
