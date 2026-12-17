# Run with pwsh -NoProfile -File unity/Tests/combat.ps1
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName
& (Join-Path $PSScriptRoot 'duels.ps1') -CheckShield

function Assert-Combat([bool]$ok, [string]$label) {
    if (-not $ok) { throw "Combat regression: $label" }
}
function Reset-Combat {
    $script:game = [FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{ Mode='Base'; AiMask=0; InitialArmy=0; Seed=2718 })
    $script:s = $game.State
    $s.Units.Clear()
}
function Add-Troop([int]$side,[string]$kind,[double]$x,[double]$y=3) {
    $game.SpawnUnit($side,$kind,[Vec2]::new($x,$y))
}
function Step-Combat([int]$n) { for ($i=0; $i -lt $n; $i++) { $game.Step() } }
function Send-March([SimUnit]$u,[double]$x,[double]$y=3,[string]$type='Move') {
    $errorText = $game.Submit($u.Side,[SimCommand]@{
        Type=$type; Points=@([Vec2]::new($x,$y)); UnitIds=@($u.Id) })
    Assert-Combat ($errorText -eq '') "$type rejected $errorText"
}
function Add-Defense([string]$kind, [double]$x=10) {
    $b = [SimBuilding]@{ Pos=[Vec2]::new($x,3); Side=1; Kind=$kind; Id="fixture$kind";
        Ready=$true; MaxHp=500; Hp=500; Level=1 }
    $s.Buildings.Add($b)
    $b
}

# Opposing marches must physically pass around each other. Attack-move still intercepts.
foreach ($type in 'Move','Advance') {
    Reset-Combat
    $a = Add-Troop 0 guard 6
    $b = Add-Troop 1 guard 14
    Send-March $a 15 3 $type
    Send-March $b 5 3 $type
    for ($i=0;$i -lt 80;$i++) {
        $game.Step()
        Assert-Combat ([Vec2]::Distance($a.Pos,$b.Pos) -ge .709) "$type overlap"
    }
    if ($type -eq 'Move') {
        Assert-Combat ($a.Pos.Equals([Vec2]::new(15,3)) -and $b.Pos.Equals([Vec2]::new(5,3)) -and
            !$a.FiredAt -and !$b.FiredAt) 'opposing move orders did not pass peacefully'
    } else {
        Assert-Combat ($a.Pos.X -lt $b.Pos.X -and $b.Hp -lt $b.MaxHp -and $a.Hp -lt $a.MaxHp) 'advance interception'
    }
}

# Engaging a blocker must not replace the original focus or escort target.
foreach ($type in 'Focus','Escort') {
    Reset-Combat
    $a = Add-Troop 0 guard 6
    $blocker = Add-Troop 1 guard 7
    $side = if ($type -eq 'Focus') { 1 } else { 0 }
    $target = Add-Troop $side guard 10
    $game.RefreshVision()
    $cmd = [SimCommand]@{Type=$type; UnitIds=@($a.Id); TargetId=$target.Id}
    Assert-Combat ($game.Submit(0,$cmd) -eq '') "$type rejected"
    Step-Combat 5
    Assert-Combat ($a.Order -eq $type -and $a.TargetId -eq $target.Id -and
        $a.EnemyId -eq $blocker.Id -and $blocker.Hp -lt $blocker.MaxHp) "$type lost target or ignored blocker"
}

# A wounded soldier can take damage on the way out without stopping to fight.
foreach ($type in 'Move','Return') {
    foreach ($case in 'front','side','behind') {
        Reset-Combat
        $baseSite = $game.Home(0)
        $a = Add-Troop 0 guard ($baseSite.X+9) $baseSite.Y
        $a.Hp = 30
        $dx = if ($case -eq 'behind') { 1 } else { -1 }
        $dy = if ($case -eq 'side') { 1 } else { 0 }
        $b = Add-Troop 1 guard ($a.Pos.X+$dx) ($a.Pos.Y+$dy)
        $game.RefreshVision()
        Send-March $a $baseSite.X $baseSite.Y $type
        for ($i=0;$i -lt 80;$i++) {
            $game.Step()
            Assert-Combat (!$a.Engaged -and !$a.Pursuing -and !$a.FiredAt -and
                [Vec2]::Distance($a.Pos,$b.Pos) -ge .709) "$type $case attacked or crossed an enemy"
        }
        Assert-Combat ($a.Hp -gt 0 -and $b.FiredAt -gt 0 -and $a.Order -eq 'Stop' -and
            $a.Pos.Equals($baseSite)) "$type $case failed to get home"
    }
}

# If no path is open, wait on the same order until the encirclement breaks.
Reset-Combat
$a = Add-Troop 0 guard 10
$start = $a.Pos
foreach ($i in 0..5) {
    $angle = $i*[math]::PI/3
    $b = Add-Troop 1 guard (10+.72*[math]::Cos($angle)) (3+.72*[math]::Sin($angle))
    $b.NextAttackTick = 100
}
$game.RefreshVision()
Send-March $a 16
Step-Combat 40
Assert-Combat ($a.Pos.Equals($start) -and !$a.FiredAt -and !$a.Engaged -and $a.Order -eq 'Move' -and
    $a.Waypoints.Count -eq 1) 'encircled soldier attacked, moved or lost its order'
$null = $s.Units.RemoveAll([System.Predicate[SimUnit]]{param($unit) $unit.Side -eq 1})
Step-Combat 50
Assert-Combat ($a.Pos.Equals([Vec2]::new(16,3))) 'did not resume after encirclement'

# A blocked destination must not drop the move order or cause endless circling.
Reset-Combat
$a = Add-Troop 0 guard 6
$b = Add-Troop 1 guard 10
Send-March $a 10
Step-Combat 30
$edge = $a.Pos
Step-Combat 30
Assert-Combat ($a.Pos.Equals($edge) -and !$a.FiredAt -and $a.Order -eq 'Move' -and
    [Vec2]::Distance($a.Pos,$b.Pos) -ge .709) 'enemy occupying destination'
$null = $s.Units.Remove($b)
Step-Combat 10
Assert-Combat ($a.Pos.Equals($b.Pos) -and $a.Order -eq 'Stop') 'vacated destination'

# A local sidestep cannot clear the whole line. Let the contact last long enough to replan.
Reset-Combat
$baseSite = $game.Home(0)
$a = Add-Troop 0 guard ($baseSite.X+9) $baseSite.Y
foreach ($offset in -3..3) {
    $b = Add-Troop 1 guard ($baseSite.X+8) ($baseSite.Y+$offset)
    $b.NextAttackTick = 200
}
$game.RefreshVision()
Send-March $a $baseSite.X $baseSite.Y Return
Step-Combat 140
Assert-Combat ($a.Pos.Equals($baseSite) -and !$a.FiredAt) 'failed to detour around a line of defenders'

# AI-issued recall follows exactly the same rules as the player's Return.
Reset-Combat
$s.Config.AiMask = 1
$baseSite = $game.Home(0)
$a = Add-Troop 0 guard ($baseSite.X+11) $baseSite.Y
$a.Hp = 18
$b = Add-Troop 1 builder ($baseSite.X+8) $baseSite.Y
$game.RefreshVision()
Step-Combat 10
Assert-Combat ($a.Order -eq 'Return') 'AI did not recall wounded soldier'
Step-Combat 90
Assert-Combat ($a.Pos.Equals($baseSite) -and $a.Hp -gt 0 -and !$a.FiredAt -and $b.FiredAt -gt 0) 'AI recall interrupted'

Reset-Combat
$a = Add-Troop 0 guard 6
$b = Add-Troop 0 guard 14
Send-March $a 10
Send-March $b 10
Step-Combat 70
Assert-Combat ([Vec2]::Distance($a.Pos,$b.Pos) -ge .709 -and $a.Route.Count+$b.Route.Count -eq 0) 'friendly separation'

# Ordinary moves can skirt a wall, while attack-move engages it.
Reset-Combat
$a = Add-Troop 0 guard 6
$wall = Add-Defense wall
Send-March $a 14
for ($i=0;$i -lt 100;$i++) {
    $game.Step()
    Assert-Combat ([Vec2]::Distance($wall.Pos,$a.Pos) -ge 1.35) 'wall penetration'
}
Assert-Combat ($a.Pos.X -gt 13.9) 'route trapped at wall'
Reset-Combat
$a = Add-Troop 0 guard 6
$wall = Add-Defense wall
Send-March $a 14 3 Advance
Step-Combat 50
Assert-Combat ($a.Pos.X -lt 9 -and $wall.Hp -lt $wall.MaxHp) 'assault ignored wall'

# A convoy leaving friendly sight may not leak its subsequent route to guests or the AI.
Reset-Combat
$a = Add-Troop 0 guard 5
$cart = [SimCart]@{Id=9; Owner=1; Pos=[Vec2]::new(9,3)}
$s.Carts.Add($cart)
$game.RefreshVision()
$order = [SimCommand]@{Type='Convoy'; UnitIds=@($a.Id); TargetId=9}
Assert-Combat ($game.Submit(0,$order) -eq '') 'visible convoy'
$game.Step()
$cart.Pos=[Vec2]::new(72,3)
$game.RefreshVision()
$game.Step()
Assert-Combat ($a.Order -eq 'Stop' -and $a.Route.Count -eq 0 -and $game.Submit(0,$order) -ne '') 'hidden convoy'

# A shield has to face the incoming shot. Time on station and the drum are separate effects.
foreach ($case in 'ordinary','guard','bow','back','drum') {
    Reset-Combat
    $archer = Add-Troop 0 bow 5
    $guard = Add-Troop 1 guard 10
    if ($case -in 'guard','back') { $guard.Stationary = 20 }
    if ($case -eq 'back') { $guard.Facing = 0 }
    if ($case -eq 'bow') { $archer.Stationary = 30 }
    if ($case -eq 'drum') { $null = Add-Troop 0 drum 4 }
    $game.RefreshVision()
    $game.Step()
    $ratio = if ($case -eq 'guard') { .85 } elseif ($case -in 'bow','drum') { 1.15 } else { 1 }
    $loss = $guard.MaxHp - $guard.Hp
    Assert-Combat ([math]::Abs($loss-13*.85*$ratio) -lt .001) "arrow damage $case = $loss"
}
Reset-Combat
$horse = Add-Troop 0 cavalry 4
$pike = Add-Troop 1 pike 11
Send-March $horse 11 3 Advance
$maxRun = 0
for ($i=0;$i -lt 34;$i++) { $game.Step(); $maxRun=[math]::Max($horse.RunUp,[double]$maxRun) }
Assert-Combat ($maxRun -gt 3 -and $horse.RunUp -eq 0 -and $horse.Hp -lt $horse.MaxHp-20) 'mounted charge into braced spear'
Reset-Combat
$stone = Add-Troop 0 breaker 4
$target = Add-Troop 1 guard 11
$near = Add-Troop 1 guard 12
$far = Add-Troop 1 guard 14
$game.RefreshVision()
$game.Step()
Assert-Combat ($target.Hp -lt $near.Hp -and $near.Hp -lt $far.Hp -and $far.Hp -eq $far.MaxHp) 'local splash'
# A structure hit splashes nearby troops at a reduced rate, never another structure.
Reset-Combat
$stone = Add-Troop 0 breaker 4
$wall = Add-Defense wall 10
$adjacent = Add-Defense wall 12
$adjacent.Id = 'adjacent'
$near = Add-Troop 1 guard 10 5
$game.RefreshVision()
$reason = $game.Submit(0,[SimCommand]@{Type='Focus'; UnitIds=@($stone.Id); BuildingId=$wall.Id})
Assert-Combat ($reason -eq '') "focus on wall rejected $reason"
$game.Step()
Assert-Combat ([math]::Round($wall.MaxHp-$wall.Hp,4) -eq 70.4 -and $adjacent.Hp -eq $adjacent.MaxHp -and
    [math]::Round($near.MaxHp-$near.Hp,4) -eq 8.8) 'structural splash damaged the wrong target'
Reset-Combat
$ram = Add-Troop 0 ram 8
$wall = Add-Defense wall
$game.RefreshVision()
$game.Step()
Assert-Combat ($wall.Hp -lt 430) 'ram vs wall'
Reset-Combat
$horse = Add-Troop 0 cavalry 10
$null = Add-Defense trap
$game.Step()
Assert-Combat ($horse.Hp -eq $horse.MaxHp-48 -and !($s.Buildings.Kind -contains 'trap')) 'one-shot trap'
Reset-Combat
$horse = Add-Troop 0 cavalry 8.35
$stakes = Add-Defense stakes
Step-Combat 10
Assert-Combat ($horse.Hp -le $horse.MaxHp-24) 'stakes vs horse'

Reset-Combat
$s.Players[0].Level=2
$spot = $s.Points[1]
$a = Add-Troop 0 guard 41 $spot.Pos.Y
$b = Add-Troop 0 bow 42 $spot.Pos.Y
$game.Step()
Assert-Combat ($spot.FlagSide -eq 0 -and $spot.Progress -eq 1.25) 'flag'
$s.Units.Clear()
Step-Combat 79
Assert-Combat ($spot.Owner -eq 0) 'unattended capture'
$null = Add-Troop 1 scout 42 $spot.Pos.Y
$game.Step()
Assert-Combat ($spot.FlagSide -eq -1) 'flag removed by enemy'
# Only a banner still present at expiry grants protection, even if it raised the flag.
foreach ($alive in $true,$false) {
    Reset-Combat
    $spot = $s.Points[1]
    $banner = Add-Troop 0 banner 42 $spot.Pos.Y
    $guard = Add-Troop 0 guard 41 $spot.Pos.Y
    Step-Combat 10
    Assert-Combat ($spot.FlagSide -eq 0 -and $spot.FlagUntil -eq 210 -and $s.Players[0].RaiseFlagAt -eq 760) 'banner timing'
    if (!$alive) { $banner.Hp = 0 }
    Step-Combat 199
    Assert-Combat ($guard.ProtectedUntil -eq 0) 'premature banner protection'
    $game.Step()
    $until = if ($alive) { 250 } else { 0 }
    Assert-Combat ($spot.FlagSide -eq -1 -and $guard.ProtectedUntil -eq $until) "banner presence at expiry: $alive"
}
Reset-Combat
$baseSite = $game.Home(0)
$guard = Add-Troop 0 guard $baseSite.X $baseSite.Y
$guard.Hp -= 10
$before = $s.Players[0].Food
$game.Step()
Assert-Combat ($guard.Hp -gt $guard.MaxHp-10 -and $s.Players[0].Food -eq $before-1) 'paid recovery'
Reset-Combat
$watch = Add-Troop 0 watch 1
$watch.Stationary=19
$game.Step()
$eye = [Vec2]::new(14,3)
Assert-Combat ($game.IsVisible(0,$eye)) 'deployed watch cart'
$watch.Facing=[math]::PI
$game.RefreshVision()
Assert-Combat (-not $game.IsVisible(0,$eye)) 'watch cart field of view'
foreach ($kind in 'tower','base') {
    Reset-Combat
    $s.Buildings.RemoveAll([System.Predicate[SimBuilding]]{param($b) $b.Kind -ne 'base'}) | Out-Null
    $b = $s.Buildings.Where({$_.Side -eq 1})[0]
    if ($kind -eq 'tower') {
        $site=$game.Plots(1,$false)[2]
        $reason=$game.PreviewBuild(1,'tower',$site)
        Assert-Combat ($reason -eq '') "invalid siege site $reason"
        $b=Add-Defense tower
        $b.Pos=$site
        $b.Hp=$b.MaxHp=[FordEconomySim]::Cost['tower'].MaxHp
    }
    $squad = @(foreach($slot in 0..7) { Add-Troop 0 guard ($b.Pos.X-7) ($b.Pos.Y+1.45*($slot-3.5)) })
    $game.RefreshVision()
    $reason = $game.Submit(0,[SimCommand]@{Type='Focus'; UnitIds=$squad.Id; BuildingId=$b.Id})
    Assert-Combat ($reason -eq '') "invalid siege command $reason"
    for ($tick=0; $tick -lt 1200 -and $b.Hp -gt 0 -and $s.Units.Count -gt 0; $tick++) {
        $game.Step()
    }
    Assert-Combat ($s.Tick -gt 80 -and ($b.Hp -le 0 -or $s.Units.Count -eq 0)) "siege stalled or instant kill $kind"
    Write-Output ("8 guards (line 7 cells away), {0} HP {1:F0}/{2}, elapsed {3:F1}s, survivors={4}" -f $kind,[math]::Max(0.0,[double]$b.Hp),$b.MaxHp,($s.Tick*.1),$s.Units.Count)
}

# A fourth bridge can overlap the low-tide band. The bridge deck must never
# be converted to a ford while a cart is crossing it.
Reset-Combat
$game.CreateMatch([MatchConfig]@{ Mode='Base'; AiMask=0; InitialArmy=0; Map='Valley'; Seed=1 })
$s=$game.State
$s.Tick=3599
Assert-Combat ($game.Map.TerrainAt(27,34,3599) -eq 'Bridge') 'low-tide fixture moved'
$cart=Add-Troop 0 breaker 27 34
Send-March $cart 34 34
Step-Combat 150
Assert-Combat ($game.Map.TerrainAt(27,34,3600) -eq 'Bridge' -and $cart.Pos.X -gt 33) 'cart stranded at low tide'

# A ship must stay in its own connected river. Check the north-to-south
# channel through every topology, including low tide and bridges over cliffs.
$chart=[FordMapSim]::new()
$way=[Collections.Generic.List[Vec2]]::new()
foreach($kind in [enum]::GetValues([MapKind])) {
    foreach($seed in 1..16) {
        $chart.Configure($kind,$seed,'Kingdom')
        if ($kind -in 'Ridge','Plateau','Qishan') {
            Assert-Combat (!$chart.HasWater -and !$chart.CanWalk(27,$chart.BridgeRows[0],'Boat',0)) "phantom river on $kind"
            continue
        }
        Assert-Combat ($chart.HasWater -and !$chart.CanWalk(-1,0,'Boat',0)) "navigation bounds $kind"
        foreach($tide in 0,3600) {
            $first=$chart.SnapToLand([Vec2]::new(27,1),'Boat',$tide)
            $end=$chart.SnapToLand([Vec2]::new(27,49),'Boat',$tide)
            Assert-Combat ($chart.PlanRoute($way,$first,$end,'Boat',$tide) -and $way[-1].Equals($end)) "river split $kind/$seed"
            foreach($bend in $way) {
                Assert-Combat ($chart.WalkSegment($first,$bend,'Boat',$tide)) "invalid bend $kind/$seed"
                $first=$bend
            }
        }
    }
}
Reset-Combat
$ship=Add-Troop 0 gunboat 27 1
$infantry=Add-Troop 0 guard 15 3
$bridge=$game.Map.BridgeRows[0]
$watchman=Add-Troop 0 guard 27 $bridge
$s.Tick=3350
$goal=[Vec2]::new(57,45)
$reason=$game.Submit(0,[SimCommand]@{Type='Move';UnitIds=@($ship.Id,$infantry.Id);Points=@($goal)})
Assert-Combat ($reason -eq '') "mixed command rejected: $reason"
for($step=0; $step -lt 750; $step++) {
    $game.Step()
    Assert-Combat ($game.Map.CanSail($ship.Pos,$s.Tick) -and $ship.Pos.X -lt 42) 'boat left own river'
    Assert-Combat ($game.Map.CanWalk($infantry.Pos.X,$infantry.Pos.Y,'Guard',$s.Tick)) 'infantry crossed deep water'
}
Assert-Combat ($ship.Pos.Y -gt 40 -and $infantry.Pos.X -gt 49 -and $watchman.Pos.Y -eq $bridge) 'bridge or shore deadlock'
$yard=Add-Defense shipyard
$yard.Side=0
$yard.Pos=[Vec2]::new(22,3)
$ship.Hp -= 12
$reason=$game.Submit(0,[SimCommand]@{Type='Return';UnitIds=@($ship.Id)})
Assert-Combat ($reason -eq '') 'naval recall'
Step-Combat 650
Assert-Combat ($ship.Hp -eq $ship.MaxHp -and [Vec2]::Distance($ship.Pos,$yard.Pos) -le 5 -and
    $game.Map.CanSail($ship.Pos,$s.Tick)) 'repair berth'

# A hostile boat blocks the route to the repair berth, but leaves room on its flank.
Reset-Combat
$ship=Add-Troop 0 gunboat 27 15
$foe=Add-Troop 1 gunboat 26 12
$yard=Add-Defense shipyard
$yard.Side=0
$yard.Pos=[Vec2]::new(22,3)
$game.RefreshVision()
$reason=$game.Submit(0,[SimCommand]@{Type='Return';UnitIds=@($ship.Id)})
Assert-Combat ($reason -eq '') 'contested naval recall'
$contact=$false
for ($i=0;$i -lt 120;$i++) {
    $game.Step()
    $contact=$contact -or $ship.BlockedTicks -gt 0
    Assert-Combat (!$ship.FiredAt -and $game.Map.CanSail($ship.Pos,$s.Tick) -and
        [Vec2]::Distance($ship.Pos,$foe.Pos) -ge 1.199) 'recalling ship fought or crossed blocker'
}
Assert-Combat ($contact -and $ship.Order -eq 'Stop' -and $ship.Hp -gt 0 -and
    [Vec2]::Distance($ship.Pos,$yard.Pos) -le 5) 'ship failed to return past hostile vessel'
$firePower=@{}
foreach($other in 'guard','ram','porter','bow','crossbow','breaker') {
    Reset-Combat
    $row=$game.Map.BridgeRows[0]
    $ship=Add-Troop 0 gunboat 27 $row
    $foe=Add-Troop 1 $other 23 $row
    $game.RefreshVision()
    if($other -eq 'guard') {
        $reason=$game.Submit(1,[SimCommand]@{Type='Focus';UnitIds=@($foe.Id);TargetId=$ship.Id})
        Assert-Combat ($reason -ne '') 'melee attacks submerged lane'
    }
    $game.Step()
    $firePower[$other]=$foe.MaxHp-$foe.Hp
    if($other -in 'bow','crossbow','breaker') {
        Assert-Combat ($ship.Hp -lt $ship.MaxHp) "$other cannot counter fleet"
    }
}
Assert-Combat ($firePower.guard -gt 0 -and $firePower.ram -gt $firePower.guard -and $firePower.porter -gt $firePower.guard) 'coastal fire support'
Write-Host 'PASS water: 12 maps, 16 seeds, both tides, mixed orders, coastal support and ranged counters'

Write-Host 'PASS combat: move and recall, AI retreat, attack-move interception, slots, walls, convoy fog, shields, archery, charge, spear defense, splash, siege, traps, flags, healing, vision'
