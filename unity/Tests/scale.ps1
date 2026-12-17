# Standalone host benchmark. 10 Hz model only: no Unity render, touch, audio, device or transport.
using namespace Zhulu.Simulation
using namespace System.Diagnostics
param([int] $Ticks = 600)
$ErrorActionPreference='Stop'
if ($Ticks -lt 450) { throw 'Use at least 450 ticks to include contact after the march.' }
$root=Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName

function Test-Scale([int]$total, [int]$steps, [bool]$warmup=$false) {
    $hostGame=[FordGameHost]::new()
    $hostGame.CreateMatch([MatchConfig]@{
        Mode='Points'; AiMask=0; Map='Valley'; Seed=2718; Era='Kingdom'; InitialArmy=($total/2)
    })
    $s=$hostGame.State
    if($s.Units.Count -ne $total) { throw "Spawned $($s.Units.Count), expected $total" }
    foreach($side in 0,1) {
        $units=$s.Units.Where({$_.Side -eq $side})
        $errorText=$hostGame.Submit($side,[SimCommand]@{
            Type='Advance'; UnitIds=$units.Id; Points=@($s.Points[1].Pos); Formation='Compact'
        })
        if ($errorText) { throw $errorText }
    }
    $samples=[double[]]::new($steps)
    $watch=[Stopwatch]::new()
    $peakMarch=0; $peakFight=0
    for($i=0; $i -lt $steps; $i++) {
        $watch.Restart()
        $hostGame.Step()
        $watch.Stop()
        $samples[$i]=$watch.Elapsed.TotalMilliseconds
        if($s.Winner -ne -2 -and $i+1 -lt $steps) { throw "Match ended at $i. Use a shorter duration." }
        if($i%10 -ne 0) { continue }
        $march=0; $fight=0
        foreach($u in $s.Units) {
            if ($u.Engaged) { $fight++ }
            if ($u.MovedAt -eq $s.Tick) { $march++ }
            if (!$hostGame.Map.CanWalk($u.Pos.X,$u.Pos.Y,$u.Role,$s.Tick)) { throw "Invalid position $($u.Pos)" }
        }
        $peakMarch=[Math]::Max($peakMarch,$march)
        $peakFight=[Math]::Max($peakFight,$fight)
    }
    if($warmup) { return }
    if($peakMarch -lt $total/2 -or $peakFight -eq 0 -or $s.Units.Count -eq $total) {
        throw "${total}: insufficient action, marching=$peakMarch fighting=$peakFight survivors=$($s.Units.Count)"
    }
    $initial=$samples[0]
    [Array]::Sort($samples)
    $ms=($samples|Measure-Object -Sum).Sum
    $p95=$samples[[int][math]::Ceiling(.95*$steps)-1]
    Write-Output ("{0} units, {1} ticks, peak march={2} fight={3} survivors={4}, Step total={5:F1}ms avg={6:F3}ms p95={7:F3}ms max={8:F2}ms first={9:F2}ms" -f $total,$steps,$peakMarch,$peakFight,$s.Units.Count,$ms,($ms/$steps),$p95,$samples[-1],$initial)
}
Write-Output "C# host simulation on $([Environment]::OSVersion.VersionString), pwsh $($PSVersionTable.PSVersion), 10Hz; sampling movement and combat each second."
Test-Scale 24 425 $true
foreach ($size in 60,110,120,300,500) { Test-Scale $size $Ticks }
