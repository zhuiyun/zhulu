using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$options=[JsonSerializerOptions]::new(); $options.IncludeFields=$true; $options.IgnoreReadOnlyProperties=$true
function Check($ok,$why) { if(!$ok) { throw $why } }
function Save($r) { [JsonSerializer]::Serialize($r,[RealmState],$options) }
function Load($json) { [JsonSerializer]::Deserialize($json,[RealmState],$options) }
foreach($map in 0..4) { foreach($seed in 0..11) {
    $r=[RealmState]::CreateWorld($seed,$map,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map$map.bytes"))
    Check ($r.Local.Food -eq 1200 -and $r.Local.Wood -eq 900 -and $r.Local.Metal -eq 400 -and $r.Local.Coins -eq 200 -and $r.Local.Horses -eq 10) 'opening allowance missing'
    $r.EnableDirectControl(); $openingSite=$r.Cells[$r.Local.Capital]
    Check ($r.Pawns.Count -eq 5 -and $r.Population -eq 5 -and $r.ValidWorld()) "invalid direct start $map/$seed"
    Check ($r.GatherLeft(0) -eq 60 -and $r.GatherLeft(1) -eq 60 -and $r.GatherLeft(2) -eq 60) 'allowance depleted deposits'
    $farmer=$r.Pawns.Find([Predicate[WorldPawn]]{param($p) $p.Kind -eq [WorldPawnKind]::Farmer -and $p.Worker -eq 0})
    if($map -eq [RealmState]::CampaignWorld) {
        Check ($r.Width -eq 2400 -and $r.WorldHeight -eq 1600 -and $r.WorldDistanceScale -eq 5) 'campaign geometry or speed changed'
        Check ($r.FoundRadius -eq 14 -and $r.SiteRadius -eq 5 -and $openingSite.BuildRows.Length -eq 29) 'construction radius changed asset scale'
        Check ($farmer.X -eq $openingSite.X-2.5 -and $farmer.Y -eq $openingSite.Y+3.125) 'farmer spacing tied to expanded mask'
        Check ($r.IsBuildable($openingSite.Id,$openingSite.X+10,$openingSite.Y)) 'expanded clearing is unusable'
        Check (!$r.IsBuildable($openingSite.Id,$openingSite.X+15,$openingSite.Y)) 'past edge of clearing'
    }
    $iron=$r.Local.Metal
    Check ($r.AssignWorker(0,2) -eq '') 'farmer could not receive mine order'
    Check ($farmer.Order -eq [WorldPawnOrder]::Gather -and $farmer.Arrives -gt $r.Time) 'mine order does not move farmer'
    $due=$r.Local.Gathering[0].Due
    $r.Advance($due-$r.Time-1)
    Check ($r.Local.Metal -eq $iron) 'gather credited before arrival and work'
    $copy=Load (Save $r); Check ($copy.ValidWorld()) 'in-flight save invalid'
    $r.Advance(1); $copy.Advance(1)
    Check ($r.Local.Metal -eq $iron+15 -and (Save $r) -ceq (Save $copy)) 'gather arrival/save mismatch'
    $r.StopPawn($farmer.Id) | Out-Null
    $iron=$r.Local.Metal; $r.Advance(20)
    Check ($r.Local.Metal -eq $iron) 'stopped farmer still collecting'
    Check ($r.PlaceWorldBuilding('base',$openingSite.X,$openingSite.Y) -eq '') 'automatic main city rejected'
    Check ($r.CanBuildWorld('base',$openingSite.X,$openingSite.Y) -ne '') 'duplicate main city accepted'
    Check ($farmer.Order -eq [WorldPawnOrder]::Idle) 'main city occupied a farmer'
    $copy=Load (Save $r); Check ($copy.ValidWorld()) 'unfinished main city save invalid'
    $costFood=$r.Local.Food; $r.Advance(30); $copy.Advance(30)
    Check ((Save $r) -ceq (Save $copy) -and $r.Local.Food -eq $costFood) 'automatic main city replay or double charge'
    Check ($r.Local.Founded -and $openingSite.Garrison -eq 6 -and $r.Population -eq 11) 'city not completed after timer'
    if($map -eq [RealmState]::CampaignWorld) {
        Check ($r.CanBuildWorld('farm',$openingSite.X+2,$openingSite.Y) -ne '') 'capital footprint collapsed'
        Check ($r.CanBuildWorld('farm',$openingSite.X+3,$openingSite.Y) -eq '') 'capital footprint grew with expanded mask'
    }
    $guards=@($r.Pawns | Where-Object Kind -eq Army)
    Check ($guards.Count -eq 5) 'soldiers must be individually selectable'
    $scout=$r.Pawns.Find([Predicate[WorldPawn]]{param($p) $p.Kind -eq [WorldPawnKind]::Scout})
    Check ($r.MovePawn($scout.Id,$openingSite.X+10,$openingSite.Y+10) -eq '') 'scout movement rejected'
    $r.Advance(1); $population=$r.Population
    foreach($guard in $guards) { Check ($r.MovePawn($guard.Id,$openingSite.X+10,$openingSite.Y+8) -eq '') 'soldier movement rejected' }
    Check ($openingSite.Garrison -eq 1 -and $r.Population -eq $population) 'moving soldiers duplicated or lost population'
    $r.Advance(10)
    Check ($r.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army}).Count -eq 5) 'army respawned while marching'
    $copy=Load (Save $r); Check ($copy.ValidWorld()) 'moving army save invalid'
    # Farmers remain free while construction proceeds independently.
    $bx=-1; $by=-1
    for($x=$openingSite.X-$r.FoundRadius;$x -le $openingSite.X+$r.FoundRadius -and $bx -lt 0;$x++) {
        for($y=$openingSite.Y-$r.FoundRadius;$y -le $openingSite.Y+$r.FoundRadius;$y++) {
            if($r.CanBuildWorld('farm',$x,$y) -eq '') { $bx=$x; $by=$y; break }
        }
    }
    Check ($bx -ge 0) "no room for a second building $map/$seed"
    $food=$r.Local.Food; $wood=$r.Local.Wood; $iron=$r.Local.Metal
    Check ($r.PlaceWorldBuilding($farmer.Id,'farm',$bx,$by) -eq '') 'farm order failed'
    $r.StopPawn($farmer.Id) | Out-Null
    Check ($r.Buildings.Count -eq 1 -and $r.Buildings[0].Automatic -and $r.Buildings[0].Worker -eq -1) 'farmer stop cancelled independent construction'
    Check ($r.CancelWorldBuilding($r.Buildings[0].Id) -eq '') 'explicit cancellation rejected'
    Check ($r.Buildings.Count -eq 0 -and $r.Local.Food -eq $food -and $r.Local.Wood -eq $wood -and $r.Local.Metal -eq $iron) 'cancelled construction lost resources'
    Check ($r.PlaceWorldBuilding($farmer.Id,'farm',$bx,$by) -eq '') 'farm retry failed'
    $building=$r.Buildings[0]; $r.Advance($building.Due-$r.Time)
    Check ($building.Ready -and $farmer.Order -eq [WorldPawnOrder]::Idle -and $r.ValidWorld()) 'farm not completed'
    Check ($r.CanBuildWorld('farm',$bx,$by) -ne '') 'overlapping buildings accepted'
    $copy=Load (Save $r); $r.Advance(90)
    foreach($i in 1..90) { $copy.Advance(1) }
    Check ((Save $copy) -ceq (Save $r)) 'direct control diverged with segmented time'
} }
Write-Host 'PASS 60 direct starts: allowance, deposits, travel before harvest, individual soldiers/scout, construction cancellation, collision and save replay'
# Route around an impassable strip, keep a gap and never cut across a blocked corner.
$route=[WorldRouting]::Find(11,11,39,11,[Func[single,single,bool]]{param($x,$y) !($x -ge 20 -and $x -le 26 -and $y -lt 24)})
Check ($null -ne $route -and $route.Length -gt 4) 'route failed to go around blocked ground'
for($i=2;$i -lt $route.Length;$i+=2) {
    for($step=0;$step -le 20;$step++) {
        $t=$step/20; $x=$route[$i-2]+($route[$i]-$route[$i-2])*$t; $y=$route[$i-1]+($route[$i+1]-$route[$i-1])*$t
        Check (!($x -ge 20 -and $x -le 26 -and $y -lt 24)) 'simplified route crossed blocked ground'
    }
}
$blocked=[WorldRouting]::Find(11,11,39,11,[Func[single,single,bool]]{param($x,$y) $x -lt 20})
Check ($null -eq $blocked) 'unreachable route accepted'
$r=[RealmState]::CreateWorld(0,2,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map2.bytes")); $r.EnableDirectControl()
$scout=@($r.Pawns|Where-Object Kind -eq Scout)[0]; $sx=$scout.X; $sy=$scout.Y
Check ($r.MovePawn($scout.Id,$sx+10,$sy) -eq '') 'route fixture'
Check ($r.SetPawnRoute($scout.Id,[single[]]@($sx,$sy,$sx,($sy+10),($sx+10),($sy+10),($sx+10),$sy)) -eq '') 'route rejected'
Check ($scout.Arrives -eq [Math]::Ceiling(30.0/(5*1.5*0.75*0.75*$r.WorldUnit))) 'route duration ignored detour'
$half=$scout.Arrives/2
$copy=Load (Save $r); $r.Advance($half); $copy.Advance($half)
Check ((Save $copy) -ceq (Save $r)) 'route lost on reload'
[float]$x=0;[float]$y=0; $r.PawnPosition($scout,$half,[ref]$x,[ref]$y)
Check ([Math]::Abs($x-$sx-5) -lt .01 -and [Math]::Abs($y-$sy-10) -lt .01) 'route interpolation skipped corner'
$copy.Pawns[4].Route[0]=[single]::NaN
Check (!$copy.ValidWorld()) 'malformed route save accepted'
Write-Host 'PASS terrain detours, blocked destination, corner preservation, route duration, interpolation and reload validation'

$legacy=Load (Save $r); $legacy.WorldDistanceScale=0
Check ($legacy.WorldUnit -eq 1 -and $legacy.ValidWorld()) 'legacy map metric rejected'

# Exercise the expanded half, non-divisible edge cells and the bounded A* budget.
$r=[RealmState]::CreateWorld(4,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
$r.EnableDirectControl()
$scout=@($r.Pawns|Where-Object Kind -eq Scout)[0]
$inside=[Func[single,single,bool]]{ param($x,$y)
    if($x -lt 0 -or $x -ge 2400 -or $y -lt 0 -or $y -ge 1600){throw 'routing sampled past edge'}
    return $true
}
Check ($null -eq [WorldRouting]::Find(1,1,1300,900,$inside)) 'legacy bounds lost'
Check ($null -eq [WorldRouting]::Find(1,1,2400,900,$inside,1,2400,1600)) 'far edge accepted'
Check ($null -ne [WorldRouting]::Find(.01,.01,2399.9,1599.9,$inside,.4,2400,1600)) 'long open-ground route exhausted budget'
Check ($r.MovePawn($scout.Id,2399.9,1599.9) -eq '') 'new southeast corner unreachable'
$route=[WorldRouting]::Find($scout.FromX,$scout.FromY,$scout.ToX,$scout.ToY,$inside,1.7,$r.Width,$r.WorldHeight)
Check ($r.SetPawnRoute($scout.Id,$route) -eq '') 'new quadrant route rejected'
$copy=Load (Save $r)
Check ($copy.ValidWorld()) 'new quadrant route lost on save'
$copy.Pawn($scout.Id).Route[1]=1600
Check (!$copy.ValidWorld()) 'out-of-bounds route on new map'
Check ($r.MovePawn($scout.Id,2400,1500) -ne '' -and $r.MovePawn($scout.Id,2399,1600) -ne '') 'pawn left map'
$copy=Load (Save $r); $copy.Width=1200
Check (!$copy.ValidWorld()) 'expanded grid accepted with legacy bounds'
Write-Host 'PASS 2400x1600 movement and save validation, long-range routes, independent building footprints'

# Persist assignments by pawn id; issuing or editing a group never charges resources.
$r=[RealmState]::CreateWorld(1,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
$r.EnableDirectControl()
$spawnSite=$r.Cells[$r.Local.Capital]
Check ($r.PlaceWorldBuilding('base',$spawnSite.X,$spawnSite.Y) -eq '') 'command fixture: cannot found'
$r.Advance(30)
$ids=[int[]]@($r.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army}).Id)
Check ($ids.Length -eq 5) 'command fixture: no guards'
$preview=$r.PlanWorldGroups()
Check ($preview.Length -eq 10 -and $r.Pawn($ids[0]).CommandGroup -eq 0) 'preview modified army'
Check ($r.SaveWorldGroup(1,[int[]]@($ids[0],$ids[1]),$false) -eq '') 'create squad'
Check ($r.ApplyWorldGroups($preview) -ne '' -and $r.Pawn($ids[2]).CommandGroup -eq 0) 'outdated preview changed old group'
Check ($r.ApplyWorldGroups($r.PlanWorldGroups()) -eq '' -and $r.Pawn($ids[4]).CommandGroup -eq 4) 'fill empty slots'
Check ($r.SaveWorldGroup(1,[int[]]@($ids[4]),$true) -eq '' -and $r.Pawn($ids[1]).CommandGroup -eq 1 -and $r.Pawn($ids[4]).CommandGroup -eq 1) 'append retained old group or lost original soldiers'
Check ($r.SaveWorldGroup(2,[int[]]@($ids[0]),$false) -eq '' -and $r.Pawn($ids[2]).CommandGroup -eq 0) 'replace leaked old members'
$snapshot=Save $r
foreach($invalid in @([int]0,[int]4,[int]$r.NextPawnId)) {
    Check ($r.SaveWorldGroup(1,[int[]]@($ids[2],$invalid),$false) -ne '' -and (Save $r) -ceq $snapshot) 'mixed or expired member damaged roster'
}
$copy=Load $snapshot
Check ($copy.ValidWorld() -and $copy.Pawn($ids[0]).CommandGroup -eq 2) 'lost army group in save'
$copy.Pawn($ids[0]).Detached=$true
$copy=Load (Save $copy)
Check ($copy.ValidWorld() -and $copy.Pawn($ids[0]).Detached) 'detached member missing after reload'
$copy.RejoinWorldGroup(2)
Check (!$copy.Pawn($ids[0]).Detached -and $copy.Pawn($ids[0]).CommandGroup -eq 2) 'rejoin lost the original roster'
$copy.Pawn(0).CommandGroup=1
Check (!$copy.ValidWorld()) 'farmer in army roster'
$copy=Load $snapshot; $copy.Pawn($ids[0]).CommandGroup=11
Check (!$copy.ValidWorld()) 'invalid roster index in save'
$legacy=Load ($snapshot -replace '"CommandGroup":\d+,','')
Check ($legacy.ValidWorld() -and $legacy.Pawn($ids[0]).CommandGroup -eq 0) 'old saves must start unassigned'
$routes=[float[][]]::new(2)
for($i=0;$i -lt 2;$i++) {
    $p=$r.Pawn($ids[$i]); $routes[$i]=[float[]]@($p.X,$p.Y,($p.X+8),($p.Y+3))
}
$pair=[int[]]@($ids[0],$ids[1])
Check ($r.MarchWorldFormation([int[]]@($ids[0],$ids[0]),$routes) -ne '' -and (Save $r) -ceq $snapshot) 'one soldier received two orders'
$tx=$routes[1][2]; $routes[1][2]=-1
Check ($r.MarchWorldFormation($pair,$routes) -ne '' -and (Save $r) -ceq $snapshot) 'blocked second position issued partial move'
$routes[1][2]=$tx
$pop=$r.Population
Check ($r.MarchWorldFormation($pair,$routes) -eq '' -and $spawnSite.Garrison -eq 4 -and $r.Population -eq $pop) 'formation changed population or left soldiers behind'
Check ($r.Pawn($ids[0]).CommandGroup -eq 2 -and $r.Pawn($ids[2]).Order -eq [WorldPawnOrder]::Idle) 'march changed group membership or idle orders'
$copy=Load (Save $r); $r.Advance(40); $copy.Advance(40)
Check ((Save $r) -ceq (Save $copy) -and $r.ValidWorld()) 'march reload diverged'
Write-Host 'PASS army group edit, stale previews, legacy saves, invalid groups, membership, atomic march, population and replay'

# Start as the campaign menu does, with a real palace footprint and a visible target.
$r=[RealmState]::CreateWorld(1,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
$r.InstallCampaignPlots([IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/CampaignPlots.bytes"))
$r.EnableDirectControl()
$fort=$r.Cells[$r.Local.Capital]
Check ($r.PlaceWorldBuilding('base',$fort.X,$fort.Y) -eq '') 'front: founding failed'
$r.Advance(30)
$ids=[int[]]@($r.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army}).Id)
$targets=@($r.Cells.Where({$_.Visible -and !$_.Capital -and $_.Owner -eq -1 -and $_.Site -ne [WorldSite]::Clearing}) |
    Sort-Object {($_.X-$fort.X)*($_.X-$fort.X)+($_.Y-$fort.Y)*($_.Y-$fort.Y)})
$at=$targets[0]
$empty=Save $r
Check ($r.SaveWorldGroup(3,[int[]]@($ids[0],$ids[2]),$false) -eq '') 'front group 3'
Check ($r.SaveWorldGroup(1,[int[]]@($ids[1]),$false) -eq '') 'front group 1'
Check ($r.SaveWorldGroup(2,[int[]]@($ids[4]),$false) -eq '') 'front group 2'
$r.Pawn($ids[0]).Detached=$true
$rostered=Save $r
$population=$r.Population
foreach($id in $ids) {
    Check ($r.MovePawn($id,$at.X,$at.Y,$at.Id) -eq '') 'attack rejected'
}
$incoming=@($r.Pawns.Where({$_.Order -eq [WorldPawnOrder]::Attack}))
$last=($r.Pawns.Where({$_.Order -eq [WorldPawnOrder]::Attack}).Arrives | Measure-Object -Maximum).Maximum
$r.Advance($last-$r.Time)
$r.JoinFieldBattles()
$job=$r.Jobs.Find({param($j)$j.Kind -eq 'move' -and $j.Side -eq $r.Player})
Check (!$r.HasLegacyFront -and $job.Number -eq 5 -and $job.FieldGroups[0] -eq -3 -and $r.Population -eq $population) 'march lost group or troops'
Check ($job.Arrival(4) -and !$job.Arrival(5)) 'lost march identities'
foreach($i in 0..4){
    Check ([object]::ReferenceEquals($job.Arrival($i),$incoming[$i]) -and !$r.Pawn($incoming[$i].Id)) 'duplicate actor or wrong arrival order'
}
Check ((Save $r) -cnotmatch '"Arrivals"') 'visual handoff entered save data'
$copy=Load (Save $r)
$r.Advance(30);$copy.Advance(30)
Check ((Save $copy) -ceq (Save $r) -and !$copy.HasLegacyFront) 'world replay diverged'

# These two fast legs would be eighteen units apart, on the wrong sides,
# by the next volley. The lock must ignore another column of the same side.
function CollisionCase([bool]$auto) {
    $field=[RealmState]::CreateWorld(2718,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
    $field.EnableDirectControl()
    $field.Time=100
    $seat=$field.Local.Capital
    $from=$field.Powers[1].Capital
    $p=[WorldPawn]@{Id=$field.NextPawnId++;Kind='Army';Order='Move';Soldiers=1;Site=$seat;Troop='guard';
        X=100;Y=90;FromX=100;FromY=90;ToX=136;ToY=102;Started=100;Arrives=108;
        Route=[single[]](100,90,136,90,136,102);RouteLength=48}
    $field.Pawns.Add($p)
    $j=[RealmJob]@{Side=1;Kind='move';At=$from;From=$from;Next=$seat;To=$seat;LegStart=100;Due=106;
        Track=[single[]](114,90,72,90,72,108);Distance=60;Number=5;Units=[int[]](0,0,0,0,0)}
    $field.Jobs.Add($j)
    if($auto){$field.SetPawnAttackMove($p.Id,$true)}
    else {
        $field.SetPawnChase($p.Id,1,$from,$seat)
        $bystander=[RealmJob]@{Side=1;Kind='move';At=$from;From=$from;Next=3;To=3;LegStart=100;Due=108;
            Track=[single[]](112,90,48,90);Distance=64;Number=5;Units=[int[]](0,0,0,0,0)}
        $field.Jobs.Add($bystander)
    }
    # Other ranks share the same charge and take real casualties.
    foreach($dy in @(.35,-.35,.7,-.7)){
        $yy=90+$dy
        $rank=[WorldPawn]@{Id=$field.NextPawnId++;Kind='Army';Order='Move';Soldiers=1;Site=$seat;Troop='guard';
            X=100;Y=$yy;FromX=100;FromY=$yy;ToX=148;ToY=$yy;Started=100;Arrives=108}
        $field.Pawns.Add($rank)
        if($auto){$field.SetPawnAttackMove($rank.Id,$true)}
        else{$field.SetPawnChase($rank.Id,1,$from,$seat)}
    }
    $hits=[RealmState+FieldContacts]::new()
    [single]$px=[single]$py=[single]$ex=[single]$ey=0
    $last=14
    foreach($f in 0..120){
        $time=100+$f/60
        $field.FindContacts($hits,100,$time)
        $field.PawnPosition($p,$hits.Clock($p,$time),[ref]$px,[ref]$py)
        $field.FieldPosition($j,$hits.Clock($j,$time),[ref]$ex,[ref]$ey)
        Check ($ex-$px -gt 0.8 -and $ex-$px -le $last+.001 -and $py -eq 90 -and $ey -eq 90) "overrun or retreat on frame $f"
        $last=$ex-$px
    }
    $holdX=$px; $holdEnemy=$ex
    $field.Advance(2)
    Check ($j.Number -lt 5 -and $j.Number -gt 0 -and $j.Impact.Tick -eq 102) 'missed field volley'
    Check ($auto -or ($bystander.Number -eq 5 -and $bystander.Impact.Tick -eq 0)) 'struck the wrong column'
    Check ($j.Track[-4] -eq 72 -and $j.Track[-3] -eq 90 -and $p.Route[-4] -eq 136 -and $p.Route[-3] -eq 90) 'lost turn during contact'
    foreach($t in 102,102.25,103,103.9,104) {
        $field.PawnPosition($p,$t,[ref]$px,[ref]$py)
        $field.FieldPosition($j,$t,[ref]$ex,[ref]$ey)
        Check ([Math]::Abs($px-$holdX) -lt .002 -and [Math]::Abs($ex-$holdEnemy) -lt .002) 'sliding during exchange'
    }
    # Save during the hold. Route tails, lock and second exchange must
    # survive a restore without serializing transient frame samples.
    $restored=Load (Save $field)
    $mirror=$restored.Pawn($p.Id)
    if($null -ne $mirror){
        Check ($mirror.ChaseSide -eq 1 -and $mirror.ChaseFrom -eq $from -and $mirror.ChaseTo -eq $seat) 'lost pursuit on restore'
        Check ($mirror.AttackMove -eq $auto) 'lost attack-move intent on restore'
    }
    $before=$j.Number
    $field.Advance(2)
    $restored.Advance(2)
    Check ((Save $restored) -ceq (Save $field)) 'field replay diverged after contact'
    Check ($j.Number -lt $before -and $j.Impact.Tick -eq 104) "exchange stopped early: $before -> $($j.Number), tick $($j.Impact.Tick)"
    foreach($rank in $field.Pawns.Where({$_.Kind -eq 'Army'})){ $field.StopPawn($rank.Id) | Out-Null }
    $field.Advance(3)
    $field.FieldPosition($j,$field.Time,[ref]$ex,[ref]$ey)
    Check ($ex -lt $holdEnemy -and $p.Order -eq 'Idle') 'column did not resume after player stop'
}
CollisionCase $false
CollisionCase $true
Write-Host 'PASS 242 pursuit and attack-move frames, lock, hold, second volley, route continuation'


# Cover a leg finishing between volleys and a fresh soldier joining while
# the column is stopped, including reload at the end of the first exchange.
function ReliefCase([long]$due) {
    $f=[RealmState]::CreateWorld(2718,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
    $f.EnableDirectControl()
    $f.Time=100
    $from=$f.Powers[1].Capital; $seat=$f.Local.Capital
    $tx=106-6*($due-100)
    $j=[RealmJob]@{Side=1;Kind='move';At=$from;From=$from;Next=$seat;To=$seat;LegStart=100;Due=$due;
        Track=[single[]](106,90,$tx,90);Distance=106-$tx;Number=12;Units=[int[]]::new(12)}
    $f.Jobs.Add($j)
    foreach($i in 1..10){
        $a=[WorldPawn]@{Id=$f.NextPawnId++;Kind='Army';Order='Move';Soldiers=1;Site=$seat;Troop='guard';
            X=100;Y=90;FromX=100;FromY=90;ToX=124;ToY=90;Started=100;Arrives=104;AttackMove=$true}
        $f.Pawns.Add($a)
    }
    $f.Advance(1)
    Check ($f.Jobs.Contains($j) -and $j.Number -eq 12 -and $j.Impact.Tick -eq 0) 'early arrival consumed the column or fired too soon'
    $f.Advance(1)
    Check ($j.Number -lt 12 -and $j.Impact.Tick -eq 102) 'first volley missed'
    $before=$j.Due
    $r=[WorldPawn]@{Id=$f.NextPawnId++;Kind='Army';Order='Move';Soldiers=1;Site=$seat;Troop='guard';
        X=103.45;Y=84;FromX=103.45;FromY=84;ToX=103.45;ToY=108;Started=102;Arrives=106;AttackMove=$true}
    $f.Pawns.Add($r)
    $copy=Load (Save $f)
    $hits=[RealmState+FieldContacts]::new()
    $f.FindContacts($hits,102,104)
    Check ([Math]::Abs($hits.Clock($r,104)-102.849) -lt .002) 'reinforcement ran through stationary column'
    $f.Advance(2);$copy.Advance(2)
    Check ($j.Due -eq $before+2 -and $r.Impact.Tick -eq 104) 'second contact extended remaining route'
    Check ((Save $copy) -ceq (Save $f)) 'saved reinforcement diverged'
}
ReliefCase 106
ReliefCase 101
Write-Host 'PASS interception before an odd arrival, reinforcements against a stopped column and replay'
