# Run with pwsh -NoProfile -File unity/Tests/fort-build.ps1
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    Add-Type -Path (Get-ChildItem -Recurse "$PSScriptRoot/../Assets/Scripts/Simulation" -Filter '*.cs').FullName -CompilerOptions '/langversion:9'
}

function Assert-Fort([bool]$ok, [string]$message) {
    if (!$ok) { throw "Fort construction at tick $($game.State.Tick) — $message" }
}
function New-Fort([string]$mode = 'Base') {
    $g = [FordGameHost]::new()
    $army = if ($mode -eq 'Lords') { 4 } else { 2 }
    $g.CreateMatch([MatchConfig]@{ Mode = $mode; InitialArmy = $army; AiMask = 0; Seed = 2718 })
    foreach ($p in $g.State.Players) { $p.Food = 2000; $p.Metal = 500; $p.Level = 2 }
    return $g
}
function New-Line($x, $y, $toX, $toY, $turn = 0) {
    return [SimCommand]@{ Type='Build'; Kind='wall'; QuarterTurns=$turn
        Points=@([Vec2]::new($x,$y),[Vec2]::new($toX,$toY)) }
}
function Send-Fort([SimCommand]$order) {
    $errorText = $game.Submit(0,$order)
    Assert-Fort ($errorText -eq '') "Unexpected rejection of $($order.Type) $($order.Kind) — $errorText"
    $game.Step()
}

# Orthogonal layout and its inverse have identical cost and distinct corners.
$game = New-Fort
$s = $game.State
$p = $s.Players[0]
$sites = $turns = $null
$line = New-Line 11 26 15 30
$next = $s.NextBuildingId
$p.CreditKind = 'wall'; $p.CreditMetal = 6; $p.CreditUntil = 40
$reason = $game.PreviewConstruction(0,$line,[ref]$sites,[ref]$turns)
Assert-Fort ($reason -eq '' -and $sites.Count -eq 5 -and $sites[2].Equals([Vec2]::new(15,26)) -and
    ($turns -join '') -eq '11000') "Horizontal first $reason"
$line.QuarterTurns = 1
$reason = $game.PreviewConstruction(0,$line,[ref]$sites,[ref]$turns)
Assert-Fort ($reason -eq '' -and $sites[2].Equals([Vec2]::new(11,30)) -and ($turns -join '') -eq '00111') 'Vertical first'
Assert-Fort ($s.NextBuildingId -eq $next -and $p.Food -eq 2000 -and $p.CreditMetal -eq 6) 'Preview mutated state'
$p.Metal = 43
$reason = $game.PreviewConstruction(0,$line,[ref]$sites,[ref]$turns)
Assert-Fort ($reason -like '*1金属*' -and $sites.Count -eq 5 -and $game.Submit(0,$line) -eq $reason) 'Whole order budget and red preview'
$p.Metal = 44
Send-Fort $line
Assert-Fort ($s.NextBuildingId -eq $next + 5 -and $p.Food -eq 1675 -and $p.Metal -eq 0 -and
    $p.CreditMetal -eq 0 -and $s.Buildings[-5].PaidMetal -eq 4 -and $s.Buildings[-4].PaidMetal -eq 10) 'One credit per order'
for ($i = 0; $i -lt 5; $i++) {
    $b = $s.Buildings[$i-5]
    Assert-Fort ($sites[$i].Equals($b.Pos) -and $turns[$i] -eq $b.QuarterTurns) "Ghost and foundation mismatch $i"
}
Assert-Fort ($game.Submit(0,[SimCommand]@{Type='Demolish';BuildingId=$b.Id}) -ne '') 'Cannot demolish an unfinished wall'

# Even a single invalid segment must reject the complete operation.
$game = New-Fort
$s = $game.State
$p = $s.Players[0]
$bad = New-Line 2 32 12 32
Assert-Fort ($game.Submit(0,$bad) -like '*已有建筑*') 'Center segment overlapped the base'
Assert-Fort ($game.Submit(0,(New-Line 11 29 39 29)) -match '视野|照亮') 'Line into fog'
Assert-Fort ($game.Submit(0,(New-Line 1 26 65 26)) -like '*24*') 'Line length cap'
$null = $game.SpawnUnit(0,'scout',[Vec2]::new(37,14))
$game.RefreshVision()
Assert-Fort ($game.Submit(0,(New-Line 34 14 42 14)) -like '*平地*') 'Surveyed unsuitable terrain'
$bad.Kind = 'house'
Assert-Fort ($game.Submit(0,$bad) -ne '') 'Unexpected line of ordinary buildings'
$next = $s.NextBuildingId
$p.Food = 200
$straight = New-Line 11 26 15 26
Assert-Fort ($game.Submit(0,[SimCommand]@{Type='Train';Kind='guard';BuildingId=$s.Buildings[1].Id}) -eq '' -and
    $game.Submit(0,$straight) -eq '') 'Two pending orders'
$game.Step()
Assert-Fort ($p.Food -eq 120 -and $p.Metal -eq 500 -and $s.NextBuildingId -eq $next -and
    $s.Events[-1].Code -eq 'rejected') 'Execution must revalidate full cost before paying'
Assert-Fort ($game.Submit(0,[SimCommand]@{Type='Demolish';BuildingId=$s.Buildings[1].Id}) -ne '') 'Queue protection'

# A friendly gate bridges a wall. Both approaches stay open and enemy commands
# cannot target it. Repeated lock commands are idempotent, not toggles.
$game = New-Fort
$s = $game.State
$p = $s.Players[0]
Send-Fort @{Type='Build';Kind='gate';Points=@([Vec2]::new(13,26));QuarterTurns=3}
$gate = $s.Buildings[-1]
Assert-Fort ($game.PreviewBuild(0,'gate',[Vec2]::new(15,26)) -like '*3格*') 'Adjacent gate piers would overlap'
$lock = [SimCommand]@{ Type='SetGate';BuildingId=$gate.Id;GateLocked=$true }
Assert-Fort ($game.Submit(0,$lock) -ne '') 'Unfinished gate'
for ($i = 0; $i -lt 180; $i++) { $game.Step() }
Assert-Fort ($gate.Ready -and !$gate.GateLocked -and $gate.QuarterTurns -eq 3) 'Rotated automatic gate'
Assert-Fort ($game.SubmitGuest($lock) -ne '' -and $game.SubmitGuest([SimCommand]@{Type='Demolish';BuildingId=$gate.Id}) -ne '') 'Gate ownership'
Assert-Fort ($game.Submit(0,[SimCommand]@{Type='SetGate';BuildingId=$s.Buildings[1].Id}) -ne '' -and
    $game.Submit(0,[SimCommand]@{Type='Demolish';BuildingId=$s.Buildings[0].Id}) -ne '') 'Non-gate and base'
Send-Fort $lock
Send-Fort $lock
Assert-Fort ($gate.GateLocked) 'Double lock reopened the gate'
$lock.GateLocked = $false
Send-Fort $lock
Assert-Fort (!$gate.GateLocked) 'Reopen'
Assert-Fort ($game.Submit(0,(New-Line 13 26 13 30)) -like '*城门通道*') 'Blocked gate approach'
$reason = $game.PreviewConstruction(0,(New-Line 14 26 17 26),[ref]$sites,[ref]$turns)
Assert-Fort ($reason -eq '' -and $sites.Count -eq 2 -and $sites[0].X -eq 15) 'Join one cell beside the gate'
$reason = $game.PreviewConstruction(0,$straight,[ref]$sites,[ref]$turns)
Assert-Fort ($reason -eq '' -and $sites.Count -eq 2 -and $sites[1].X -eq 15) 'Link through a gate'
Send-Fort $straight
Assert-Fort ($game.Submit(0,$straight) -ne '') 'Repeating a completed layout'
$p.FoodCarry = $p.MetalCarry = 0
$food = $p.Food; $metal = $p.Metal
Send-Fort @{Type='Demolish';BuildingId=$gate.Id}
Assert-Fort (!$s.Buildings.Contains($gate) -and $p.Food -eq $food -and $p.Metal -eq $metal -and $p.Wrecks.Count -eq 0) 'Free land without salvage'
Send-Fort $straight
Assert-Fort ($s.Buildings[-1].Pos.Equals($gate.Pos) -and $p.Food -eq $food - 65) 'Repair one gap'

# A single named laborer works through the whole order, then resumes harvest.
$game = New-Fort Lords
$s = $game.State
$worker = $s.Units[1]
$line = New-Line 12 31 12 35
$line.Kind = 'palisade'
$line.UnitIds = @($worker.Id)
$line.Append = $true
Send-Fort $line
Assert-Fort ($worker.BuildSite -eq $s.Buildings[-3].Id -and $s.Buildings[-1].WaitingWorkers.Contains($worker.Id)) 'Future worker queue'
$snapshot = $s | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
$game.Restore([SimState]$snapshot)
$s = $game.State
$worker = $s.Units[1]
for ($i = 0; $i -lt 500; $i++) { $game.Step() }
Assert-Fort ($s.Buildings[-1].Ready -and $s.Buildings[-2].Ready -and $s.Buildings[-3].Ready -and
    $worker.Work -eq 'gather' -and $s.Buildings[-1].WaitingWorkers.Count -eq 0) 'Continuous crew or harvest failed'

# A guest's projected line has to match the host, with or without a named crew.
foreach ($named in $false, $true) {
    $game = New-Fort Lords
    $s = $game.State
    $client = [FordGameHost]::new()
    $client.Restore($game.GuestView())
    $line = New-Line 74 27 70 29 3
    $line.Kind = 'palisade'
    if ($named) { $line.UnitIds = @($s.Units.Where({$_.Side -eq 1}).Id) }
    $reason = $client.PreviewConstruction(1,$line,[ref]$sites,[ref]$turns)
    Assert-Fort ($reason -eq '' -and $game.SubmitGuest($line) -eq '') 'Guest construction refused'
    for ($i = 0; $i -lt 500; $i++) { $game.Step() }
    Assert-Fort ($sites.Length -eq 4 -and $s.Buildings.Count -eq 6) 'Guest line count'
    for ($i = 0; $i -lt 4; $i++) {
        $b = $s.Buildings[$i + 2]
        Assert-Fort ($b.Ready -and $b.Pos.Equals($sites[$i]) -and $b.QuarterTurns -eq $turns[$i]) "Guest segment $i"
    }
}
Write-Host 'Wall layout, atomic pricing, construction queues, locks and demolition passed.'
