# Run with pwsh -NoProfile -File unity/Tests/match.ps1
using namespace Zhulu.Simulation
param([switch] $Balance)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName
function Assert-Match([bool]$ok, [string]$why) { if (-not $ok) { throw $why } }
function Send-Order([string]$type, [int[]]$ids, [Vec2[]]$points = @(), [hashtable]$extra = @{}) {
    $cmd = [SimCommand]::new()
    $cmd.Type = $type
    $cmd.UnitIds = $ids
    $cmd.Points = $points
    foreach ($pair in $extra.GetEnumerator()) { $cmd.($pair.Key) = $pair.Value }
    $result = $game.Submit(0, $cmd)
    Assert-Match ($result -eq '') "$type rejected $result"
}
function Step-Match([int]$ticks) { for($tick=0; $tick -lt $ticks; $tick++) { $game.Step() } }

$game = [FordGameHost]::new()
$config = [MatchConfig]::new()
$config.AiMask = 0
$config.InitialArmy = 12
foreach ($map in [Enum]::GetValues([MapKind])) {
    $config.Map = $map
    $game.CreateMatch($config)
    $squad = @($game.State.Units | Where-Object Side -eq 0)
    $destination = [Vec2]::new(42,17)
    Send-Order Move $squad.Id @($destination)
    for($step=0; $step -lt 600; $step++) {
        $game.Step()
        foreach ($unit in $squad) {
            if (-not $game.Map.CanWalk($unit.Pos.X,$unit.Pos.Y,$unit.Role,$game.State.Tick)) {
                throw "$map unit $($unit.Id) crossed impassable terrain at $($unit.Pos)"
            }
        }
    }
    foreach($unit in $squad) {
        Assert-Match ([Vec2]::Distance($unit.Pos,$destination) -lt 5.0) "$map stuck at $($unit.Pos)"
    }
}
Write-Host "All eight maps passed mixed formation crossing"
$config.InitialArmy = 2
$config.Map = 'Valley'
$game.CreateMatch($config)
$u = $game.State.Units[0]
$ally = $game.State.Units[1]
$enemy = $game.State.Units[2]
$mid = [Vec2]::new(42,25)
Assert-Match (-not $game.IsVisible(0,$enemy.Pos) -and -not $game.IsExplored(0,$mid)) 'initial fog'
$bad = [SimCommand]@{Type='Focus';UnitIds=@($u.Id);TargetId=$enemy.Id}
Assert-Match ($game.Submit(0,$bad) -ne '') 'hidden focus'
$bad = [SimCommand]@{Type='Stop';UnitIds=@($enemy.Id)}
Assert-Match ($game.Submit(0,$bad) -ne '') 'enemy command'
Send-Order Move $u.Id @($mid) @{FormationLine=@([Vec2]::new(42,18),[Vec2]::new(42,30))}
Send-Order Undo @()
Assert-Match ($game.State.PendingOrders.Count -eq 0) 'undo pending'
Send-Order Move $u.Id @($mid) @{FormationLine=@([Vec2]::new(42,18),[Vec2]::new(42,30))}
Step-Match 5
Send-Order Stop $u.Id
Step-Match 1
$position = $u.Pos
Send-Order Undo @()
Assert-Match ($u.Order -eq 'Move' -and $u.Pos.Equals($position)) 'undo without time rewind'
Step-Match 350
Assert-Match ($game.State.Points[1].Active -eq 0 -and $game.IsVisible(0,$mid)) 'capture after march'
Send-Order Return $u.Id
Step-Match 350
Assert-Match ($game.IsExplored(0,$mid) -and -not $game.IsVisible(0,$mid)) 'explored persists'
Send-Order Patrol $u.Id @([Vec2]::new(9,25),[Vec2]::new(12,25))
Step-Match 70
Assert-Match ($u.Order -eq 'Patrol' -and $u.Pos.X -lt 11 -and $u.Pos.X -gt 7) 'patrol return'
Send-Order Guard $u.Id
Send-Order Face $u.Id @() @{HasFacing=$true;Facing=1.2}
Step-Match 5
Assert-Match ($u.Order -eq 'Guard' -and $u.Facing -eq 1.2) 'hold facing'
Send-Order Escort $u.Id @() @{TargetId=$ally.Id}
Send-Order Move $ally.Id @($mid)
Step-Match 400
Assert-Match ([Vec2]::Distance($u.Pos,$ally.Pos) -lt 2.2) 'follow'
Send-Order Group @($u.Id,$ally.Id) @() @{Slot=2}
Send-Order Station $u.Id @() @{Slot=0}
Step-Match 220
Assert-Match ($game.State.Groups[0].Ids.Length -eq 2 -and $game.State.Points[0].Owner -eq 0) 'station group'
$enemy.Pos = [Vec2]::new(43,7)
$game.RefreshVision()
Send-Order Focus $u.Id @() @{TargetId=$enemy.Id}
Step-Match 5
Assert-Match ($enemy.Hp -lt $enemy.MaxHp) 'direct focus hit'
Write-Host 'Commands, fog, ownership and undo passed'

$config.AiMask = 3
$config.InitialArmy = 12
foreach($mode in @('Points','Trade','Base','Lords','Front')) {
    $config.Front = $mode -eq 'Front'
    $config.Mode = if ($config.Front) { 'Points' } else { $mode }
    $config.FrontAttack = 48
    $config.FrontDefense = 37
    $game.CreateMatch($config)
    if ($config.Front) { Assert-Match ($game.State.Units.Count -eq 85) 'front count truncated' }
    Step-Match 500
    # Simulate save/load through public fields, including live routes and remembered contacts.
    $clone = [FordGameHost]::new()
    $copy = $game.State | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
    $clone.Restore([SimState]$copy)
    while ($game.State.Winner -eq -2 -and $game.State.Tick -le 18000) {
        $game.Step()
        $clone.Step()
    }
    $state = $game.State
    Assert-Match ($state.Winner -ne -2 -and $state.ResultReason) "$mode failed to finish"
    Assert-Match ($state.Winner -eq $clone.State.Winner -and $state.Tick -eq $clone.State.Tick) "$mode save diverged"
    Assert-Match ($state.Units.Count -eq $clone.State.Units.Count -and ($state.Score -join ',') -eq ($clone.State.Score -join ',')) "$mode mismatch"
    Write-Host "$mode tick=$($state.Tick) winner=$($state.Winner) reason=$($state.ResultReason)"
}

if ($Balance) {
    $config.Front = $false
    $config.Mode = 'Points'
    foreach ($era in @('Kingdom','Industry')) {
        $config.Era = $era
        $wins = @(0,0,0)
        for ($n = 0; $n -lt 32; $n++) {
            $config.Seed = 119 + $n
            $config.Map = $n % 8
            $game.CreateMatch($config)
            while ($game.State.Winner -eq -2 -and $game.State.Tick -lt 12000) { $game.Step() }
            Assert-Match ($game.State.Winner -ne -2) 'points timeout'
            $wins[$game.State.Winner+1]++
        }
        Assert-Match ($wins[1] -gt 0 -and $wins[2] -gt 0) "$era always favors the same starting side"
        Write-Host "$era draw=$($wins[0]) west=$($wins[1]) east=$($wins[2])"
    }
}
