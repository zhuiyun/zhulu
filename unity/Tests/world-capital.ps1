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
function CheckMotion($r,$p) {
    [float]$x=0;[float]$y=0
    for($step=0;$step -le 120;$step++) {
        $t=$r.Time+([math]::Max([long]0,($p.Arrives-$r.Time)) * $step / 120.0)
        $r.PawnPosition($p,$t,[ref]$x,[ref]$y)
        Check (!$r.InCapitalFootprint($x,$y)) "layout $($r.LayoutIndex) pawn $($p.Id) entered wall at $x,$y"
    }
}
foreach($seed in 0..11) {
    $r=NewCampaign $seed
    $c=$r.Cells[$r.Local.Capital]
    Check ($r.HasCampaignPlots -and $r.BuildRadius -eq 14 -and $r.ValidWorld()) "bad plot packet $seed"
    Check ($r.CanFound($c.X,$c.Y) -eq '') "default seat is blocked $seed"
    if($seed -eq 6) {
        Check ($c.X -eq 372 -and $c.Y -eq 900) 'reviewed capital moved'
        Check ($r.CanFound($c.X+3,$c.Y) -eq '' -or $r.CanFound($c.X-3,$c.Y) -eq '') 'preview cannot be dragged'
    }
    # Existing gathering orders must survive both construction and reload.
    foreach($i in 0..2) { Check ($r.AssignWorker($i,$i) -eq '') "order $seed/$i" }
    Check ($r.PlaceWorldBuilding('base',$c.X,$c.Y) -eq '') "cannot reserve palace $seed"
    Check ($r.InCapitalFootprint($c.X,$c.Y) -and !$r.InCapitalFootprint($c.X,$c.Y+11)) "pending site collision $seed"
    foreach($p in $r.Pawns) { CheckMotion $r $p }
    $copy=Load (Save $r)
    Check ($copy.ValidWorld() -and $copy.HasCampaignPlots) 'invalid palace in progress'
    $r.Advance(30)
    $copy.Advance(30)
    Check ((Save $copy) -ceq (Save $r)) "build changed after reload $seed"
    Check ($r.Local.Founded -and $r.BuildRadius -eq 28 -and $r.ValidWorld()) "town did not expand $seed"
    Check ($r.CanBuildWorld('camp',$c.X+8,$c.Y+8) -ne '') 'wall occupied'
    Check ($r.CanBuildWorld('farm',$c.X,$c.Y+12) -ne '') 'gate occupied'
    foreach($p in $r.Pawns) { CheckMotion $r $p }
    $scout=$r.Pawns.Find([Predicate[WorldPawn]]{param($p) $p.Kind -eq [WorldPawnKind]::Scout})
    Check ($r.MovePawn($scout.Id,$c.X,$c.Y-15) -eq '') 'detour rejected'
    Check ($scout.Route.Length -gt 4) 'direct motion still crosses the city'
    $straight=[single[]]@($scout.FromX,$scout.FromY,$scout.ToX,$scout.ToY)
    Check ($r.SetPawnRoute($scout.Id,$straight) -ne '') 'external route ignored city walls'
    CheckMotion $r $scout
    Check ($r.MovePawn($scout.Id,$c.X,$c.Y) -eq '' -and $scout.ToY -gt $c.Y+10) 'return order enters keep'
    $open=0; $outside=0
    for($y=-28;$y -le 28;$y++) {
        for($x=-28;$x -le 28;$x++) {
            if(!$r.IsBuildable($c.Id,$c.X+$x,$c.Y+$y)) {continue}
            $open++
            Check ($x*$x+$y*$y -le 784) "ordinary plot out of bounds $seed"
            if($x*$x+$y*$y -gt 196) { $outside++; $px=$c.X+$x; $py=$c.Y+$y }
        }
    }
    Check ($open -gt 100 -and $outside -gt 50) "not enough room $seed open=$open expanded=$outside"
    Check ($r.PlaceWorldBuilding('farm',$px,$py) -eq '') "cannot claim expanded plot $seed"
    Check (!$r.IsFreePlot($c.Id,$px,$py)) 'construction preview still marks an occupied site'
    Check ((Load (Save $r)).ValidWorld()) 'expanded town save invalid'
    $r.Advance(90)
    foreach($i in 0..2) { Check ($r.GatherLeft($i) -lt 60) "gathering failed after construction $seed/$i" }
    $r=NewCampaign $seed
    $off=0
    foreach($d in 3,-3,2,-2,1,-1) { if($r.CanFound($c.X+$d,$c.Y) -eq '') { $off=$d;break } }
    Check ($off -ne 0) "no alternative location $seed"
    Check ($r.PlaceWorldBuilding('base',$c.X+$off,$c.Y) -eq '') 'cannot move palace'
    Check ($r.CancelWorldBuilding(0) -eq '' -and !$r.InCapitalFootprint($c.X,$c.Y)) 'cancel left a wall'
    Check ($r.PlaceWorldBuilding('base',$c.X+$off,$c.Y) -eq '') 'cannot retry shifted site'
    $r.Advance(30)
    Check ($r.Local.HomeX -eq $c.X+$off -and $r.ValidWorld()) 'shifted castle save invalid'
    foreach($p in $r.Pawns) { CheckMotion $r $p }
    Write-Host "layout $seed valid plots $open including $outside outside the initial clearing"
}
$bad=Load (Save $r)
$bad.CampaignPlots=[int[]]@(0,1)
Check (!$bad.ValidWorld()) 'truncated placement data accepted'
$legacy=[RealmState]::CreateWorld(6,4,0,0,1,$map)
$legacy.EnableDirectControl()
Check (!$legacy.HasCampaignPlots -and $legacy.ValidWorld() -and $legacy.BuildRadius -eq 14) 'old save changed'
$corrupt=$plots.Clone()
$corrupt[0]=0
$failed=$false
try { $legacy.InstallCampaignPlots($corrupt) } catch { $failed=$true }
Check ($failed -and !$legacy.HasCampaignPlots) 'invalid data partially installed'
Write-Host 'PASS 12 campaign layouts, gate/worker routes, displaced city, cancellation, extension and save replay'
