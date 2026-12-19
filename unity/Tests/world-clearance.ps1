using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$options=[JsonSerializerOptions]::new()
$options.IncludeFields=$true
$options.IgnoreReadOnlyProperties=$true
function Check($ok,$why) { if(!$ok) { throw $why } }
function Save($r) { [JsonSerializer]::Serialize($r,[RealmState],$options) }
function Load($json) { [JsonSerializer]::Deserialize($json,[RealmState],$options) }
$map=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes")
$plots=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/CampaignPlots.bytes")
function NewCampaign($seed) {
    $r=[RealmState]::CreateWorld($seed,4,0,0,1,$map)
    $r.InstallCampaignPlots($plots)
    $r.EnableDirectControl()
    return $r
}
$open=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/OpenPlots.bytes")
$land=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Clearance.bytes")
function Attach($r) { $r.AttachOpenPlots($open); $r.AttachClearance($land) }
$r=NewCampaign 0
Attach $r
$c=$r.Cells[$r.Local.Capital]
$farmer=$r.Pawns[0]
$found=@{}
for($i=480004;$i -lt $land.Length;$i+=8) {
    $k=[BitConverter]::ToInt32($land,$i)
    $x=[RealmState]::PropX($k); $y=[RealmState]::PropY($k)
    if([math]::Abs($x-$farmer.X)+[math]::Abs($y-$farmer.Y) -gt 65) {continue}
    $type=[math]::Sign($r.ObjectSize($k))
    if($found.ContainsKey($type) -or $r.PickObstacle($x,$y) -ne $k){continue}
    $route=[single[]]@($farmer.X,$farmer.Y,($x+2),$y)
    if($r.SendFarmerToClear($farmer.Id,$k,$route) -ne '') {continue}
    $found[$type]=$k
    $job=$r.Buildings[0]
    Check ($r.ValidWorld() -and $job.Due -gt $farmer.Arrives) 'travel was skipped'
    Check ($r.SendFarmerToClear($r.Pawns[1].Id,$k,$route) -ne '') 'duplicate job'
    Check ($r.StopPawn($farmer.Id) -eq '' -and !$r.RemovedAt($x,$y) -and !$r.Buildings.Count) 'cancel removed object'
    Check ($r.SendFarmerToClear($farmer.Id,$k,$route) -eq '') 'retry failed'
    $r.Advance($job.Due-$r.Time-1)
    Check (!$r.RemovedAt($x,$y)) 'removed too early'
    $copy=Load (Save $r); Attach $copy; $copy.EnableDirectControl()
    Check ($copy.ValidWorld()) 'failed to restore manual clear'
    $before=$r.Local.Wood
    $r.Advance(1); $copy.Advance(1)
    Check ($r.RemovedAt($x,$y) -and $r.Local.Wood -eq $before+$job.Salvage -and $farmer.Order -eq 'Idle') 'wrong completion'
    Check ((Save $r) -ceq (Save $copy)) 'replay mismatch'
    if($found.Count -eq 3){break}
}
Check ($found.Count -eq 3) 'missing grass, rock or tree test'
Write-Host 'PASS manual grass/tree/stone, arrival, cancellation, duplicate prevention, reload and salvage'
$r=NewCampaign 0; $r.AttachOpenPlots($open)
$old=NewCampaign 0; $old.AttachOpenPlots($open)
foreach($s in @($r,$old)) {Check ($s.Found($c.X,$c.Y) -eq '') 'found'}
$r.AttachClearance($land)
$found=$false
for($x=200;$x -lt 2200;$x++){
    $y=800
    if($old.IsBuildable($c.Id,$x,$y) -or $r.CanBuildWorld('farm',$x,$y) -ne ''){continue}
    $plan=$r.Survey('farm',$x,$y)
    if($plan.Trees+$plan.Rocks -gt 0){$found=$true;break}
}
Check $found 'no new foundation'
$before=$r.Local.Wood
Check ($r.PlaceWorldBuilding('farm',$x,$y) -eq '') 'auto clear refused'
$b=$r.Buildings[0]
Check ($b.ClearDue -gt 0 -and $b.Due -gt $b.ClearDue -and $r.ValidWorld()) 'sequence'
Check ($r.PlaceWorldBuilding('clear',$x,$y) -ne '') 'double reserve'
Check ($r.CancelWorldBuilding($b.Id) -eq '' -and $r.Local.Wood -eq $before) 'refund'
Check ($r.PlaceWorldBuilding('clear',$x,$y) -eq '') 'batch clear'
$r.Advance($r.Buildings[0].Due)
$copy=Load (Save $r); Attach $copy
Check ($copy.ValidWorld() -and $copy.ClearedProps.Count -gt 0 -and $copy.Survey('clear',$x,$y).Count -eq 0) 'regrowth'
Check ($copy.PlaceWorldBuilding('farm',$x,$y) -eq '') 'rebuild'
$copy.Advance($copy.Buildings[0].Due-$copy.Time)
Check ($copy.Buildings[0].Ready -and $copy.CanBuildWorld('farm',0,0) -ne '') 'farm completion or water guard'
Write-Host 'PASS expansion, batch, order conflict, refund, save, construction and water protection'
Check ($r.PlaceWorldBuilding('farm',$x,$y) -eq '') 'build after clearing'
$auto=NewCampaign 0; Attach $auto
Check ($auto.PlaceWorldBuilding('base',$c.X,$c.Y) -eq '') 'base clear order'
$auto.Advance($auto.Buildings[0].Due)
Check ($auto.Local.Founded -and $auto.ValidWorld()) 'automatic city'
Check ($auto.PlaceWorldBuilding('farm',$x,$y) -eq '') 'linked order'
$job=$auto.Buildings[0]
$copy=Load (Save $auto); Attach $copy
Check ($copy.ValidWorld()) 'invalid pending clearance snapshot'
$copy.Advance($job.ClearDue-$copy.Time)
Check (!$copy.Buildings[0].Ready -and $copy.Survey('farm',$x,$y).Count -eq 0) 'clearing phase'
$copy.Advance($job.Due-$copy.Time)
Check ($copy.Buildings[0].Ready -and $copy.ValidWorld()) 'construction phase'
$copy.WatchWorld=$true
Check ($copy.PlaceWorldBuilding('clear',$x,$y) -ne '') 'observer issued order'
Write-Host 'PASS linked clear-then-build across save and read-only watch'

# A manual job takes priority over automatic gathering until the job is done.
$r=NewCampaign 0
Attach $r
$r.EnableEmpire()
$farmer=$r.Pawns[0]
Check ($farmer.Order -eq 'Gather') 'opening work'
$sent=$false
for($i=480004;$i -lt $land.Length;$i+=8) {
    $k=[BitConverter]::ToInt32($land,$i)
    $x=[RealmState]::PropX($k); $y=[RealmState]::PropY($k)
    if([math]::Abs($x-$farmer.X)+[math]::Abs($y-$farmer.Y) -gt 65){continue}
    $route=[single[]]@($farmer.X,$farmer.Y,($x+2),$y)
    if($r.SendFarmerToClear($farmer.Id,$k,$route) -ne ''){continue}
    $sent=$true
    $r.Advance($r.Buildings[0].Due-$r.Time-1)
    Check ($farmer.Order -eq 'Build' -and $r.WorkerResource(0) -eq -1) 'auto replaced manual job'
    $r.Advance(1)
    Check ($farmer.Order -eq 'Gather' -and $r.WorkerResource(0) -ge 0) 'idle after clearance'
    break
}
Check $sent 'no manual job exercised'
Write-Host 'PASS automatic work after manual clearance'
