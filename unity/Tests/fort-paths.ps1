# Headless gate, detour, construction and breach checks.
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName

function Assert-Fort([bool]$ok, [string]$why) {
    if (!$ok) { throw "Fort movement regression: $why" }
}
function New-Fort {
    $script:game = [FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{ Mode='Base'; AiMask=0; InitialArmy=0; Seed=2718 })
    $script:s = $game.State
    $s.Units.Clear()
}
function Add-Fort([int]$side, [string]$kind, [int]$x, [int]$y) {
    $b = [SimBuilding]@{ Pos=[Vec2]::new($x,$y); Side=$side; Kind=$kind; Id="fort-$x-$y"
        Ready=$true; MaxHp=900; Hp=900; Level=1 }
    $s.Buildings.Add($b)
    $b
}
function Add-Enclosure([int]$side, [int]$gateY=5) {
    foreach ($y in 1,3,5,7,9) {
        foreach ($x in 5,7,9,11,13) {
            if ($x -eq 13 -and $y -eq $gateY) { $script:gate = Add-Fort $side gate $x $y }
            elseif ($x -in 5,13 -or $y -in 1,9) { $null = Add-Fort $side wall $x $y }
        }
    }
    $game.RefreshVision()
}
function Send-Unit([SimUnit]$unit, [string]$order='Move') {
    $why = $game.Submit($unit.Side, [SimCommand]@{Type=$order; UnitIds=@($unit.Id); Points=@([Vec2]::new(17,3))})
    Assert-Fort ($why -eq '') "$order rejected $why"
}
function Set-FortGate([bool]$locked) {
    $why = $game.Submit(0,[SimCommand]@{Type='SetGate'; BuildingId=$gate.Id; GateLocked=$locked})
    Assert-Fort ($why -eq '') "gate command rejected $why"
}
function Step-Fort([int]$n) { for ($i=0; $i -lt $n; $i++) { $game.Step() } }

# Physical contact and route shortcuts must both respect friendly walls, including
# when the attack-move order could otherwise hit a blocking structure.
foreach ($kind in 'wall','palisade','gate') {
    New-Fort
    $u = $game.SpawnUnit(0,'guard',[Vec2]::new(6,3))
    $b = Add-Fort 0 $kind 10 3
    $b.GateLocked = $kind -eq 'gate'
    Send-Unit $u Advance
    for ($i=0; $i -lt 120; $i++) {
        $game.Step()
        Assert-Fort ([Vec2]::Distance($u.Pos,$b.Pos) -ge 1.354) "$kind penetration"
    }
    Assert-Fort ($u.Pos.X -gt 16.9 -and $b.Hp -eq 900 -and !$u.FiredAt) "$kind detour or friendly fire"
}

# The sole gate is offset from the direct march. Even the widest ground unit
# must find the opening between two adjacent segments spaced two cells apart.
foreach ($kind in 'guard','cavalry','ram','builder') {
    New-Fort
    Add-Enclosure 0
    $u = $game.SpawnUnit(0,$kind,[Vec2]::new(9,3))
    Send-Unit $u
    $nearest = 100.0
    for ($i=0; $i -lt 180; $i++) {
        $game.Step()
        $nearest = [Math]::Min($nearest,[Vec2]::Distance($u.Pos,$gate.Pos))
    }
    Assert-Fort ($u.Pos.X -gt 16.9 -and $nearest -lt .75) "$kind missed the gate, x=$($u.Pos.X)"
}

# A dense formation shares a route corridor; large carts must queue and leave
# space to clear the aperture rather than locking shoulder to shoulder.
New-Fort
Add-Enclosure 0
foreach ($x in 7,8.3,9.6,10.9) {
    foreach ($y in 3,4.3,5.6,6.9) {
        $null = $game.SpawnUnit(0,'ram',[Vec2]::new($x,$y))
    }
}
$why = $game.Submit(0,[SimCommand]@{Type='Move'; UnitIds=$s.Units.Id; Points=@([Vec2]::new(20,4)); Formation='Compact'})
Assert-Fort ($why -eq '') "convoy command rejected $why"
Step-Fort 450
Assert-Fort ($s.Units.Where({$_.Pos.X -lt 13}).Count -eq 0) 'cart queue deadlocked in the gate'

# Lock while marching. There must be no command loss or escape through a corner.
New-Fort
Add-Enclosure 0
$u = $game.SpawnUnit(0,'builder',[Vec2]::new(9,3))
$site = [Vec2]::new(17,3)
Assert-Fort ($game.PreviewBuild(0,'palisade',$site,@($u.Id)) -eq '') 'site behind open gate'
Send-Unit $u
Step-Fort 4
Set-FortGate $true
Step-Fort 140
Assert-Fort ($u.Pos.X -lt 13 -and $u.Waypoints.Count -gt 0) 'lock failed to stop the march'
Assert-Fort ($game.PreviewBuild(0,'palisade',$site,@($u.Id)) -ne '') 'builder assigned through sealed perimeter'
Set-FortGate $false
Step-Fort 160
Assert-Fort ($u.Pos.X -gt 16.9) 'opening failed to release the march'

# A hostile wall is a valid attack destination. It must not invalidate the
# planned route out through an offset gate in our own perimeter.
New-Fort
Add-Enclosure 0 7
$u = $game.SpawnUnit(0,'ram',[Vec2]::new(9,3))
$target = Add-Fort 1 wall 17 3
$game.RefreshVision()
$why = $game.Submit(0,[SimCommand]@{Type='Focus'; UnitIds=@($u.Id); BuildingId=$target.Id})
Assert-Fort ($why -eq '') "siege command rejected $why"
Step-Fort 180
Assert-Fort ($u.Pos.X -gt 13 -and $target.Hp -lt $target.MaxHp) 'ram trapped inside friendly walls'

# Enemy gates stay shut. Once a panel is gone the original move can finish.
New-Fort
Add-Enclosure 1
$u = $game.SpawnUnit(0,'guard',[Vec2]::new(9,3))
$game.RefreshVision()
Send-Unit $u
Step-Fort 160
Assert-Fort ($u.Pos.X -lt 13 -and !$u.FiredAt) 'enemy gate pass or move started attacking'
$panel = $s.Buildings.Find([Predicate[SimBuilding]]{param($b) $b.Id -eq 'fort-13-3'})
$panel.Hp = 0
Step-Fort 160
Assert-Fort ($u.Pos.X -gt 16.9) 'breach did not release the march'
# Opposing pikes can stand just within weapon reach across a wall seam.
# They should have to destroy it first, while archers may still fire over it.
foreach ($kind in 'pike','bow') {
    New-Fort
    $a = $game.SpawnUnit(0,$kind,[Vec2]::new(9,3))
    $b = $game.SpawnUnit(1,'pike',[Vec2]::new(11,3))
    $left = Add-Fort 0 wall 10 2
    $right = Add-Fort 0 wall 10 4
    $game.RefreshVision()
    Step-Fort 5
    Assert-Fort ($a.Hp -eq $a.MaxHp -and $left.Hp + $right.Hp -lt 1800) 'hostile pike struck through a seam'
    Assert-Fort (($b.Hp -lt $b.MaxHp) -eq ($kind -eq 'bow')) "$kind failed wall line-of-attack rule"
}
Write-Host 'PASS fort paths: friendly walls, gates, carts, closure while marching, worksite reachability, breach, melee and archery'
