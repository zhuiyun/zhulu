# Standalone, never a CI timing gate. Run from the repository root:
# pwsh -NoProfile -File unity/Tests/grand-battle.ps1 [-Ticks 900] [-SegmentTicks 300] [-PassThru]
# -PassThru also emits a record for each tick. Timings exclude reporting, assertions,
# compilation, JSON, transport, rendering and the device. One observer, full map.
using namespace System.Collections.Generic
using namespace System.Diagnostics
using namespace Zhulu.Simulation
param(
    [ValidateRange(1,2147483647)] [int]$Ticks = 900,
    [ValidateRange(1,2147483647)] [int]$SegmentTicks = 300,
    [switch]$PassThru
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName -CompilerOptions '/langversion:9','/optimize+'

function Assert-Frame([SimState]$source, [SimState]$received) {
    if ($source.Tick -ne $received.Tick -or $source.Winner -ne $received.Winner -or
        $source.ResultReason -ne $received.ResultReason -or $source.Units.Count -ne $received.Units.Count -or
        $received.SpectatorMask -ne 3 -or [object]::ReferenceEquals($source,$received)) {
        throw "Spectator clock, result or roster diverged at tick $($source.Tick)"
    }
    foreach ($side in 0,1) {
        $a = $source.Players[$side]
        $b = $received.Players[$side]
        if ($source.Score[$side] -ne $received.Score[$side] -or $a.Food -ne $b.Food -or
            $a.Metal -ne $b.Metal -or $a.Level -ne $b.Level -or $a.SupplyDebt -ne $b.SupplyDebt) {
            throw "Spectator economy diverged at tick $($source.Tick), side $side"
        }
    }
    for ($i = 0; $i -lt $source.Units.Count; $i++) {
        $a = $source.Units[$i]
        $b = $received.Units[$i]
        if ($a.Id -ne $b.Id -or $a.Side -ne $b.Side -or $a.Kind -ne $b.Kind -or $a.Hp -ne $b.Hp -or
            !$a.Pos.Equals($b.Pos) -or $a.Facing -ne $b.Facing -or $a.Engaged -ne $b.Engaged) {
            throw "Spectator unit $($a.Id) diverged at tick $($source.Tick)"
        }
    }
    $i = 0
    foreach ($a in $source.Buildings) {
        if ($a.Kind -eq 'trap' -or $a.Hp -le 0) { continue }
        $b = $received.Buildings[$i++]
        if (!$b -or $a.Id -ne $b.Id -or $a.Hp -ne $b.Hp -or $a.Side -ne $b.Side -or !$a.Pos.Equals($b.Pos)) {
            throw "Spectator building $($a.Id) diverged at tick $($source.Tick)"
        }
    }
    if ($i -ne $received.Buildings.Count) { throw "Unexpected structure in frame $($source.Tick)" }
}

function Measure-GrandBattle([int]$length, [bool]$warmup) {
    $game = [FordGameHost]::new()
    $viewer = [FordGameHost]::new()
    $room = [FordGameHost]::GrandBattle()
    if ($room.InitialArmy -ne 200 -or $room.AiMask -ne 3 -or $room.Era -ne 'Kingdom' -or $room.Front -or
        ![FordGameHost]::ValidSpectatorRoom($room) -or [FordGameHost]::ValidRoom($room)) {
        throw 'Invalid 200 vs 200 AI exhibition configuration'
    }
    $game.CreateMatch($room)
    $s = $game.State
    $seen = [HashSet[int]]::new()
    $joined = @(0,0)
    foreach ($u in $s.Units) {
        if ($u.Side -notin 0,1 -or $u.Hp -le 0 -or !$seen.Add($u.Id)) { throw 'Invalid starting roster' }
        $joined[$u.Side]++
    }
    if ($joined[0] -ne 200 -or $joined[1] -ne 200) { throw "Expected 200 vs 200, got $joined" }

    # Initial join at tick 0 sets up map geometry. Measure subsequent 5 Hz frames
    # separately from this one-off operation, including an early final frame.
    $start = $game.SpectatorView(-1)
    if (![FordGameHost]::ValidSpectatorView($start,$room,0,-1)) { throw 'Cannot join at tick 0' }
    $viewer.Restore($start)
    Assert-Frame $s $viewer.State
    $last = 0L
    $watch = [Stopwatch]::new()
    $records = [List[object]]::new()
    while ($s.Tick -lt $length -and $s.Winner -eq -2) {
        $watch.Restart()
        $game.Step()
        $watch.Stop()
        $step = $watch.Elapsed.TotalMilliseconds
        if ($s.Tick -ne $records.Count + 1) { throw "Simulation clock skipped tick $($records.Count + 1)" }
        $project = $validate = $restore = $receiver = $null
        if ($s.Tick % 2 -eq 0 -or $s.Winner -ne -2) {
            $watch.Restart()
            $frame = $game.SpectatorView(-1)
            $watch.Stop()
            $project = $watch.Elapsed.TotalMilliseconds
            $watch.Restart()
            $valid = [FordGameHost]::ValidSpectatorView($frame,$room,$last,-1)
            $watch.Stop()
            $validate = $watch.Elapsed.TotalMilliseconds
            if (!$valid) { throw "Invalid spectator projection at tick $($s.Tick)" }
            $watch.Restart()
            $viewer.Restore($frame)
            $watch.Stop()
            $restore = $watch.Elapsed.TotalMilliseconds
            $receiver = $validate + $restore
            Assert-Frame $s $viewer.State
            $last = $viewer.State.Tick
        }

        # Count unique arrivals so training cannot conceal earlier casualties.
        # Removals include supply desertions on extended runs.
        $alive = @(0,0)
        $moving = $engaged = 0
        foreach ($u in $s.Units) {
            if ($seen.Add($u.Id)) { $joined[$u.Side]++ }
            $alive[$u.Side]++
            if ($u.MovedAt -eq $s.Tick) { $moving++ }
            if ($u.Engaged) { $engaged++ }
        }
        $records.Add([pscustomobject]@{
            Tick=$s.Tick; StepMs=$step; ProjectMs=$project; ValidateMs=$validate; RestoreMs=$restore
            ReceiverMs=$receiver; HostMs=($step + $project)
            Live=$s.Units.Count; West=$alive[0]; East=$alive[1]; Moving=$moving; Engaged=$engaged
            WestLost=($joined[0]-$alive[0]); EastLost=($joined[1]-$alive[1])
        })
    }
    if ($warmup) { return }
    $count = $records.Where({$null -ne $_.ProjectMs}).Count
    if ($count -ne [Math]::Floor($s.Tick / 2) + [int]($s.Winner -ne -2 -and $s.Tick % 2 -ne 0)) {
        throw 'Spectator cadence diverged'
    }
    Write-Host "GrandBattle | $($room.Map) / $($room.Mode) / seed $($room.Seed) | 200 vs 200 | 10 Hz model + 5 Hz full-map observer"
    Write-Host "pwsh $($PSVersionTable.PSVersion), $([Environment]::OSVersion.VersionString) | timings in ms, no Unity/JSON/network"
    Write-Host 'Host = Step + projection when due. Receiver = validation + restore. Losses are cumulative removals including departures.'
    for ($offset = 0; $offset -lt $records.Count; $offset += $SegmentTicks) {
        $size = [Math]::Min($SegmentTicks,$records.Count-$offset)
        Write-Segment ($records.GetRange($offset,$size)) 'Window'
    }
    if ($records.Count -gt $SegmentTicks) { Write-Segment $records 'Overall' }
    $first = $records.Where({$_.Engaged -gt 0},'First')
    $contact = if ($first.Count) { $first[0].Tick } else { 'none' }
    $outcome = if ($s.Winner -eq -2) { 'ongoing' } else { "winner=$($s.Winner) $($s.ResultReason)" }
    Write-Host "PASS $($s.Tick) steps, $count synchronized frames after join, first contact tick=$contact, $outcome"
    if ($PassThru) { $records }
}

function Write-Segment($rows,[string]$title) {
    $end = $rows[-1]
    $live = ($rows | Measure-Object Live -Maximum).Maximum
    $march = ($rows | Measure-Object Moving -Maximum).Maximum
    $fight = ($rows | Measure-Object Engaged -Maximum).Maximum
    $peak = $rows.Where({$_.Engaged -eq $fight},'First')[0].Tick
    Write-Host ("{0} {1}-{2} | peak live {3}, moving {4}, engaged {5} @ {6} | remaining W/E {7}/{8}, lost {9}/{10}" -f
        $title,$rows[0].Tick,$end.Tick,$live,$march,$fight,$peak,$end.West,$end.East,$end.WestLost,$end.EastLost)
    Write-Host 'Metric            n      Mean       P50       P95       P99       Max   MaxTick'
    foreach ($metric in 'StepMs','ProjectMs','ValidateMs','RestoreMs','HostMs','ReceiverMs') {
        $values = [List[double]]::new()
        $sum = 0.0
        $max = -1.0
        foreach ($r in $rows) {
            $value = $r.$metric
            if ($null -eq $value) { continue }
            $values.Add($value)
            $sum += $value
            if ($value -gt $max) { $max = $value; $at = $r.Tick }
        }
        $n = $values.Count
        if (!$n) { continue }
        $values.Sort()
        # Nearest rank, including small windows and single-sample runs.
        Write-Host ('{0,-12} {1,6} {2,9:F3} {3,9:F3} {4,9:F3} {5,9:F3} {6,9:F3} {7,9}' -f
            $metric,$n,($sum/$n),$values[[Math]::Ceiling(.50*$n)-1],$values[[Math]::Ceiling(.95*$n)-1],
            $values[[Math]::Ceiling(.99*$n)-1],$max,$at)
    }
}

Measure-GrandBattle 30 $true
Measure-GrandBattle $Ticks $false
