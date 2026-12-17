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
$starts = [Collections.Generic.HashSet[int]]::new()
foreach ($map in [Enum]::GetValues([MapKind])) {
    foreach ($seed in 0..15) {
        foreach ($mode in 'Lords','Base') {
            $scenario = [MatchConfig]@{ Map=$map; Seed=$seed; Mode=$mode; AiMask=0; InitialArmy=12 }
            $game.CreateMatch($scenario)
            $left = $game.Home(0)
            $right = $game.Home(1)
            $null = $starts.Add([FordMapSim]::Index($left))
            $tag = "$map/$seed/$mode"
            Assert-Match ($left.Equals([FordGameHost]::RollWestHome($scenario)) -and
                $left.X+$right.X -eq 84 -and $left.Y -eq $right.Y) "$tag base symmetry"
            Assert-Match ($game.Map.TerrainAt($left.X,$left.Y,0) -eq 'Plain') "$tag bad starting terrain"
            $west = $game.State.Units.Where({$_.Side -eq 0})
            $east = $game.State.Units.Where({$_.Side -eq 1})
            for ($i=0; $i -lt $west.Count; $i++) {
                $a = $west[$i].Pos
                $b = $east[$i].Pos
                Assert-Match ([Math]::Abs($a.X+$b.X-84) -lt .001 -and $a.Y -eq $b.Y -and
                    $game.Map.WalkSegment($a,$left,$west[$i].Role,0)) "$tag unbalanced or stranded unit $i"
            }
            if ($mode -eq 'Lords') {
                $lordsStart = $left
                for ($i=0; $i -lt 6; $i++) {
                    $a = $game.State.Resources[$i]
                    $b = $game.State.Resources[$i+6]
                    Assert-Match ($a.Left -eq $b.Left -and $a.Kind -eq $b.Kind -and
                        $a.Pos.X+$b.Pos.X -eq 84 -and $a.Pos.Y -eq $b.Pos.Y -and
                        $game.Map.WalkSegment($a.Pos,$left,'Builder',0)) "$tag resource $i"
                }
                foreach ($side in 0,1) {
                    $reason = $game.Submit($side,[SimCommand]@{Type='Build';Kind='camp'})
                    Assert-Match ($reason -eq '') "$tag cannot open with a military camp: $reason"
                }
            } else {
                Assert-Match ($left.Equals($lordsStart)) "$tag seed not reproducible"
                foreach ($side in 0,1) {
                    $reason = $game.PreviewBuild($side,'mine',$game.Plots($side,$true)[0])
                    Assert-Match ($reason -eq '') "$tag inaccessible first mine: $reason"
                }
            }
        }
    }
}
Assert-Match ($starts.Count -ge 40) 'insufficient starting location variation'
Write-Host "Verified $($starts.Count) distinct mirrored starts across 12 maps, 16 seeds and 2 modes"

# The base in a legacy save is authoritative, including in a fog-filtered guest snapshot.
$game.State.Buildings[0].Pos = [Vec2]::new(6,25)
$game.State.Buildings[2].Pos = [Vec2]::new(78,25)
$game.Restore($game.GuestView())
Assert-Match ($game.Home(1).Equals([Vec2]::new(78,25)) -and
    $game.Plots(1,$true)[0].Equals([Vec2]::new(78,15))) 'legacy settlement migrated to a random location'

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
Write-Host "All twelve maps passed mixed formation crossing"
$config.InitialArmy = 2
$config.Map = 'Valley'
$game.CreateMatch($config)
$u = $game.State.Units[0]
$ally = $game.State.Units[1]
$enemy = $game.State.Units[2]
$mid = $game.State.Points[1].Pos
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
$origin = $game.Home(0)
Assert-Match ([Vec2]::Distance($origin,$u.Pos) -lt 1) 'return to randomized base'
Send-Order Patrol $u.Id @([Vec2]::new($origin.X+3,$origin.Y),[Vec2]::new($origin.X+6,$origin.Y))
Step-Match 70
Assert-Match ($u.Order -eq 'Patrol' -and $u.Pos.X -lt $origin.X+5 -and $u.Pos.X -gt $origin.X+1) 'patrol return'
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
Step-Match 420
Assert-Match ($game.State.Groups[0].Ids.Length -eq 2 -and $game.State.Points[0].Owner -eq 0) 'station group'
$enemy.Pos = [Vec2]::new($u.Pos.X+1,$u.Pos.Y)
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
    $config.Difficulty = 1
    $maps = [Enum]::GetValues([MapKind])
    $factions = [RealmState]::Nations
    $pairs = @('01','02','03','12','13','23')
    foreach ($era in @('Kingdom','Industry')) {
        $config.Era = $era
        $wins = @(0,0,0)
        $durations = @()
        $recruits = @{}
        $appearances = @{}
        $firstAt = @{}
        $victories = @(0,0,0,0)
        $sides = @{}
        # Every map receives three seeds. Swap only the factions, keeping terrain, AI and start positions fixed.
        for ($n = 0; $n -lt 3*$maps.Length; $n++) {
            $config.Seed = 119 + $n
            $config.Map = $maps[$n % $maps.Length]
            $pair = $pairs[($n + [int][Math]::Floor($n/$maps.Length)) % $pairs.Length]
            foreach ($swap in 0,1) {
                $west = [int][string]$pair[$swap]
                $east = [int][string]$pair[1-$swap]
                $config.Factions = @($factions[$west],$factions[$east])
                $game.CreateMatch($config)
                $state = $game.State
                $seen = @{}
                while ($state.Winner -eq -2 -and $state.Tick -lt 12000) {
                    $startId = $state.NextUnitId
                    $game.Step()
                    if ($state.NextUnitId -ne $startId) {
                        foreach ($new in $state.Units) {
                            if ($new.Id -ge $startId -and $new.Side -lt 2) {
                                $key = $new.Kind
                                $recruits[$key]++
                                if (!$seen.ContainsKey($key)) {
                                    $seen[$key] = $true
                                    $appearances[$key]++
                                    $firstAt[$key] += $state.Tick/10
                                }
                            }
                        }
                    }
                }
                Assert-Match ($state.Winner -ne -2) 'points timeout'
                $wins[$state.Winner+1]++
                if ($state.Winner -ge 0) { $victories[@($west,$east)[$state.Winner]]++ }
                $key = $config.Map.ToString()
                if (-not $sides.ContainsKey($key)) { $sides[$key] = @(0,0,0) }
                $sides[$key][$state.Winner+1]++
                $durations += $state.Tick/10
            }
        }
        Assert-Match ($wins[1] -gt 0 -and $wins[2] -gt 0) "$era always favors the same starting side"
        $mean = ($durations | Measure-Object -Average).Average
        $summary = $durations | Sort-Object
        Write-Host ("{0} n={1} draw={2} west={3} east={4} avg={5:F1}s min={6}s max={7}s cap={8}" -f $era,$durations.Count,$wins[0],$wins[1],$wins[2],$mean,$summary[0],$summary[-1],@($durations.Where({$_ -ge 1200})).Count)
        Write-Host "Wins Wei/Shu/Wu/Qun: $($victories -join '/')"
        Write-Host ("Recruitment: "+(($recruits.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object {"$($_.Key)=$($_.Value)"}) -join ' '))
        foreach ($unit in [FordEconomySim]::Catalog.Keys) {
            $played = [int]$appearances[$unit]
            $avg = if ($played) { '{0:F1}s' -f ($firstAt[$unit]/$played) } else { '-' }
            Write-Host ("{0} recruited={1} games={2}/{3} first={4}" -f $unit,[int]$recruits[$unit],$played,$durations.Count,$avg)
        }
        foreach ($map in $maps) { Write-Host "$map draw/west/east $($sides[$map.ToString()] -join '/')" }
    }
}
