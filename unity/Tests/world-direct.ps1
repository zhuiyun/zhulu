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
Check ($scout.Arrives -eq 4*$r.WorldDistanceScale) 'route duration ignored detour'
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
Check ($r.ApplyWorldGroups($r.PlanWorldGroups()) -eq '' -and $r.Pawn($ids[4]).CommandGroup -eq 3) 'fill empty slots'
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
$copy=Load $snapshot; $copy.Pawn($ids[0]).CommandGroup=4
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
function OpenSortie($realm,$members,$dest) {
    foreach($member in $members) {
        Check ($realm.MovePawn($member,$dest.X,$dest.Y,$dest.Id) -eq '') 'front: attack rejected'
    }
    $last=($realm.Pawns.Where({$_.Order -eq [WorldPawnOrder]::Attack}).Arrives | Measure-Object -Maximum).Maximum
    $realm.Advance($last-$realm.Time)
    $config=$null
    Check ($realm.OpenPawnBattle($realm.ReadyPawnBattle().Id,[ref]$config) -eq '') 'front: cannot start'
    $game=[FordGameHost]::new()
    $game.CreateMatch($config)
    return $game
}
$game=OpenSortie $r $ids $at
$state=$game.State
$units=@($state.Units | Where-Object Side -eq 0)
Check ($state.Config.Front -and $r.Population -eq $population -and $fort.Garrison -eq 1) 'sortie duplicated troops'
Check (($units.Kind -join ',') -eq 'guard,bow,pike,cavalry,guard' -and $units[0].Detached) 'front changed composition or detachment'
Check ($state.Groups.Count -eq 3 -and ($state.Groups[0].Ids -join ',') -eq $units[1].Id -and
    ($state.Groups[1].Ids -join ',') -eq $units[4].Id -and
    ($state.Groups[2].Ids -join ',') -eq (@($units[0].Id,$units[2].Id) -join ',')) 'slot or spawn order mismatch'
foreach($group in $state.Groups) {
    Check ($group.Side -eq 0 -and ($group.Roster.Holder -join ',') -eq ($group.Ids -join ',')) 'missing front formation posts'
}
$frontWorld=Save $r
$frontState=[JsonSerializer]::Serialize($state,[SimState],$options)
Check (!$frontState.Contains('FrontAssignments') -and $r.ValidWorld()) 'temporary roster leaked into save'
$r=Load $frontWorld
$game=[FordGameHost]::new()
$game.Restore([JsonSerializer]::Deserialize($frontState,[SimState],$options))
$game.Step()
$r.ResolveFront($game.State,$true)
$returned=@($r.Pawns | Where-Object Kind -eq Army)
Check ($r.ValidWorld() -and $r.Population -eq $population -and $returned[0].Detached -and
    ($returned.CommandGroup -join ',') -eq '3,1,3,0,2') 'withdrawal after save lost original teams'

# Reassignment and losses during a battle must override the outbound list.
$r=Load $frontWorld
$reassign=[SimCommand]::new()
$reassign.Type=[CommandType]::Group; $reassign.Slot=1; $reassign.Append=$true; $reassign.UnitIds=[int[]]@($units[1].Id)
Check ($game.Submit(0,$reassign) -eq '') 'front regroup rejected'
$game.State.Units[2].Hp=0
$game.Step()
$game.State.Winner=1
$r.ResolveFront($game.State,$false)
$returned=@($r.Pawns | Where-Object Kind -eq Army)
Check ($r.Population -eq $population-1 -and ($returned.CommandGroup -join ',') -eq '3,2,0,2' -and
    $returned[0].Detached -and $r.Cells[$at.Id].Owner -ne 0) 'defeat resurrected casualties or ignored regroup'

# The mandatory defender at a newly captured town is never a second pawn.
$r=Load $frontWorld
$state.Winner=0
$r.ResolveFront($state,$false)
$captured=@($r.Pawns | Where-Object Kind -eq Army)
Check ($r.Population -eq $population -and $r.Cells[$at.Id].Garrison -eq 5 -and
    ($captured.CommandGroup -join ',') -eq '3,1,3,2' -and $captured[0].Detached) 'capture did not reserve ungrouped defender'
$r=Load $rostered
$game=OpenSortie $r ([int[]]@($ids[0],$ids[1],$ids[2],$ids[4])) $at
$game.State.Winner=0
$r.ResolveFront($game.State,$false)
Check (($r.Pawns.Where({$_.Site -eq $at.Id}).CommandGroup -join ',') -eq '3,1,2' -and
    $r.Pawn($ids[3]).CommandGroup -eq 0) 'permanent defender took a singleton team or changed home troops'
$r=Load $empty
$game=OpenSortie $r $ids $at
Check ($game.State.Groups.Count -eq 0) 'legacy launch invented a team'
$game.State.Winner=0
$r.ResolveFront($game.State,$false)
Check ($r.Pawns.Where({$_.CommandGroup -ne 0}).Count -eq 0 -and $r.Population -eq $population) 'legacy settlement changed'
Write-Host 'PASS campaign sortie, live formation slots, detachment, restore, retreat, casualties, regroup, garrison and legacy settlement'

# An arrived vanguard and its slower reinforcement may not block another target.
$r=Load $rostered
$other=$targets[1]
foreach($i in 0..2) {
    $dest=if($i -lt 2) { $at } else { $other }
    Check ($r.MovePawn($ids[$i],$dest.X,$dest.Y,$dest.Id) -eq '') 'two-front launch'
}
$vanguard=$r.Pawn($ids[0]); $late=$r.Pawn($ids[1]); $second=$r.Pawn($ids[2])
$late.Arrives=[Math]::Max($vanguard.Arrives,$second.Arrives)+20
$r.Advance($vanguard.Arrives-$r.Time)
Check ($null -eq $r.ReadyPawnBattle()) 'first wave started before reinforcement'
$r.Advance($second.Arrives-$r.Time)
$config=$null
Check ($r.ReadyPawnBattle().Id -eq $second.Id -and $r.OpenPawnBattle($second.Id,[ref]$config) -eq '' -and
    $config.FrontAttack -eq 1 -and $r.FrontTo -eq $other.Id) 'second target blocked by first'
$game=[FordGameHost]::new()
$game.CreateMatch($config)
$r.ResolveFront($game.State,$true)
Check ($r.Pawn($vanguard.Id).Order -eq [WorldPawnOrder]::Attack -and $r.Pawn($vanguard.Id).Detached) 'other march overwritten'
$r.Advance($late.Arrives-$r.Time)
Check ($r.ReadyPawnBattle().Id -eq $vanguard.Id -and $r.OpenPawnBattle($vanguard.Id,[ref]$config) -eq '' -and
    $config.FrontAttack -eq 2 -and $r.FrontTo -eq $at.Id) 'first target did not resume'
$game=[FordGameHost]::new()
$game.CreateMatch($config)
foreach($u in $game.State.Units) { if($u.Side -eq 0) { $u.Hp=0 } }
$game.Step()
$r.ResolveFront($game.State,$false)
Check (!$r.InBattle -and $r.Population -eq $population-2 -and $r.ValidWorld()) 'wipe restored fallen attackers'
Write-Host 'PASS complete target bypasses late reinforcement, waiting front resumes and losses stay final'
