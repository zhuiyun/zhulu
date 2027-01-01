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
        var roles=new[]{"guard","pike","bow","cavalry","breaker","medic"};
        // The front guard dies. The tail archer takes the vacated index
        // but must keep the same living model, including at final capture.
        var order=ExchangeOrder.Initial;
        order.ReplaceWithLast(2,3);
        Check(order.SurvivingRank(2,3)==-1 && order.SurvivingRank(3,3)==2,"falling archer");
        order.ReplaceWithLast(1,2);
        Check(order.SurvivingRank(3,2)==1 && order.SurvivingRank(1,2)<0,"second replacement");
        int remaps=0;
        foreach(bool shift in new[]{false,true})
        for(int n=1;n<=32;n++)
        for(int first=0;first<n;first++)
        {
            var prior=new System.Collections.Generic.List<int>();
            for(int i=0;i<n;i++)prior.Add(i);
            order=ExchangeOrder.Initial;
            while(prior.Count>0)
            {
                int at=first%prior.Count,last=prior.Count-1;
                if(shift){order.RemoveAt(at);prior.RemoveAt(at);}
                else{order.ReplaceWithLast(at,last);prior[at]=prior[last];prior.RemoveAt(last);}
                for(int i=0;i<Math.Min(12,n);i++)
                {
                    Check(order.SurvivingRank(i,prior.Count)==prior.IndexOf(i),"wrong surviving rank");
                    remaps++;
                }
            }
        }
        Console.WriteLine($"PASS {remaps} old ranks after mixed removals, tail swaps and shifts");
        Check(CombatSlot.EngineHeight("breaker")==2.4f,
            "siege scale changed on contact");
        Check(CombatSlot.FrontWidth("cavalry")>CombatSlot.Width("cavalry") &&
            CombatSlot.Width("cavalry")==1.95f && CombatSlot.Width("breaker")==3.55f,"front vs march widths");
        float progress=0;
        for(int f=0;f<=60;f++)
        {
            float next=CombatSlot.Reform(f/30d);
            Check(next>=progress && next-progress<.09f,"regroup jumped or reversed");
            if(f/30d<=CombatSlot.FallSeconds)Check(next==0,"advanced over a casualty");
            progress=next;
        }
        Check(progress==1,"still moving on next exchange");
        foreach(int fps in new[]{24,30,60,120})
        foreach(string role in roles)
        foreach(float distance in new[]{.5f,8f,14f,42f,130f})
        {
            float depth=CombatBeat.Distance(role)*.625f;
            float span=Math.Min(distance,depth+8);
            float lastDistance=distance;
            for(int f=0;f<=fps*4;f++)
            {
                float left=distance*(1-f/(4f*fps));
                float t=CombatSlot.Approach(left,span);
                float gap=left>span ? left : span+(depth-span)*t;
                Check(gap>=Math.Min(depth,distance)-.0001f,"ran through defender");
                Check(distance<depth || gap<=lastDistance+.0001f,"stepped back before first exchange");
                Check(f==0 || Math.Abs(gap-lastDistance)<1.34f*Math.Max(distance,depth)/(4*fps)+.0001f,
                    "jumped into formation");
                lastDistance=gap;
            }
            Check(Math.Abs(lastDistance-depth)<.0001f,"different arrival and strike positions");
        }
        Console.WriteLine("PASS 120 approach sequences at 24/30/60/120 Hz incl. close starts and siege ranks");
        var spaces=new CombatSlot[12];
        for(int i=0;i<8;i++)spaces[i].Role="cavalry";
        CombatSlot.Arrange(spaces,8);
        for(int i=0;i<8;i++)Check(spaces[i].Ready==(i<3),"rear cavalry attacked");
        spaces[1].Role="guard";
        CombatSlot.Arrange(spaces,8);
        Check(spaces[2].Ready && !spaces[3].Ready,"split cavalry escort");
        // Every four-unit combination as well as its full 12-unit formation.
        int layouts=0;
        for(int mask=0;mask<1296;mask++)
        {
            for(int i=0,bits=mask;i<4;i++,bits/=6)
                spaces[i].Role=spaces[i+4].Role=spaces[i+8].Role=roles[bits%6];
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
                        float width=(CombatSlot.FrontWidth(a.Role)+CombatSlot.FrontWidth(b.Role))*.5f;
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
        Check(CombatSlot.Width("guard")==1.65f && spaces[1].Across-spaces[0].Across>2,"shield line or march width");
        for(int i=0;i<12;i++)Check(spaces[i].Ready==(i<3),"back rank swinging");
        float rear=CombatSlot.Arrange(spaces,12);
        for(int batch=0;batch<4;batch++)
        {
            for(int i=0;i<12;i++)spaces[i].Role=roles[(i+batch)%roles.Length];
            int count=batch==3?1:12;
            float next=CombatSlot.Arrange(spaces,count,rear);
            for(int i=0;i<count;i++)
                Check(spaces[i].Depth-CombatSlot.HalfLength(spaces[i].Role)>=rear-.001f,"reserve passed a deployed rank");
            Check(next>rear,"missing reserve row");
            rear=next;
        }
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
            CombatBeat.Distance("breaker")>CombatBeat.Distance("bow"),"weapon spacing");
        Console.WriteLine($"PASS {cases} combat poses, {layouts} formations, 6 roles, release, projectile travel, casualties, pause and restore");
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
