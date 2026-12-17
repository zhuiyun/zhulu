# Optional 56-battle diagnostic. Both sides use the same order policy and swap spawns.
using namespace Zhulu.Simulation
param([switch]$CheckShield)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    Add-Type -Path (Get-ChildItem $src -Recurse -Filter '*.cs').FullName
}

function Test-Matchup([string]$A,[int]$na,[string]$B,[int]$nb,[int]$swap,[string]$plan,[double]$spacing=1.2) {
    $game=[FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{Front=$true; Map='Valley'; Era='Kingdom'; AiMask=0; Seed=2718})
    $state=$game.State
    if ($state.Units.Count) { throw 'unexpected initial army' }
    $max=@(0.0,0.0)
    $sides=@($swap, (1-$swap))
    foreach ($side in 0,1) {
        $idx=$sides[$side]
        $n=@($na,$nb)[$idx]
        $kind=@($A,$B)[$idx]
        for($i=0;$i -lt $n;$i++) {
            $point=[Vec2]::new((6+7*$side),(16+$spacing*($i-($n-1)/2)))
            $u=$game.SpawnUnit($side,$kind,$point)
            $u.Pos=$point
            $u.Post=$point
            $max[$side]+=$u.MaxHp
        }
    }
    $game.RefreshVision()
    $marked=@(-1,-1)
    while($state.Winner -eq -2 -and $state.Tick -lt 600) {
        foreach ($u in $state.Units) {
            if ($game.Map.TerrainAt($u.Pos.X,$u.Pos.Y,$state.Tick) -ne 'Plain' -or
                [Vec2]::Distance($u.Pos,$game.Home($u.Side)) -lt 9) { throw "non-plain or healing zone at $($u.Pos)" }
        }
        foreach($side in 0,1) {
            if ($plan -eq 'Advance' -and $state.Tick -gt 0) {continue}
            if ($plan -eq 'Focus' -and $state.Units.Where({$_.Id -eq $marked[$side]},'First').Count) {continue}
            $ours=$state.Units.Where({$_.Side -eq $side})
            if ($plan -eq 'Advance') {
                # Individual attack-moves straight through the opposing line.
                foreach ($u in $ours) {
                    $cmd=[SimCommand]@{Type='Advance'; UnitIds=@($u.Id); Points=@([Vec2]::new((13-7*$side),$u.Pos.Y))}
                    $reason=$game.Submit($side,$cmd)
                    if($reason) {throw $reason}
                }
            } else {
                # Each side focuses the visible target nearest the line's center, then retargets on death.
                $targets=@($state.Units.Where({$_.Side -ne $side -and $game.IsVisible($side,$_.Pos)}) |
                    Sort-Object @{Expression={[Math]::Abs($_.Pos.Y-16)}},Id)
                if (!$targets.Count) {throw 'no visible target'}
                $marked[$side]=$targets[0].Id
                $reason=$game.Submit($side,[SimCommand]@{Type='Focus'; UnitIds=$ours.Id; TargetId=$marked[$side]})
                if ($reason) {throw $reason}
            }
        }
        $game.Step()
    }
    $w=$state.Winner
    $result=if($w -ge 0){@($A,$B)[$sides[$w]]}elseif($w -eq -1){'draw'}else{'timeout'}
    $remaining=if($w -ge 0){[math]::Round(100*($state.Units.Hp|Measure-Object -Sum).Sum/$max[$w],1)}else{'-'}
    [pscustomobject]@{armyA="$A x$na";armyB="$B x$nb";west=@($A,$B)[$swap];plan=$plan;spacing=$spacing;
        winner=$result;survivors=$state.Units.Count;winHPpct=$remaining;seconds=$state.Tick/10}
}
$cases=@('guard 8 bow 8','guard 8 crossbow 8','guard 8 pike 8','guard 8 cavalry 8',
    'pike 8 cavalry 8','cavalry 8 bow 8','bow 8 pike 8','lightHorse 8 bow 8','crossbow 8 cavalry 8',
    'guard 10 bow 8','guard 10 pike 6','guard 10 cavalry 4','guard 10 crossbow 5','pike 6 cavalry 4')
if ($CheckShield) { $cases=@($cases[0]) }
$rows=foreach($case in $cases) {
    $a,$na,$b,$nb=$case.Split(' ')
    foreach($plan in 'Advance','Focus') {
        foreach($swap in 0,1) {
            Test-Matchup $a $na $b $nb $swap $plan
        }
    }
}
if ($rows.Count -ne 4*$cases.Count -or $rows.winner -contains 'timeout') { throw 'Incomplete duel matrix' }
if ($CheckShield) {
    foreach ($row in $rows) {
        $expected=if ($row.plan -eq 'Advance') { 'guard' } else { 'bow' }
        if ($row.winner -ne $expected) { throw "8v8 balance changed: $row" }
    }
    Write-Host 'PASS 8 guards vs 8 bows from 7 cells on open ground, both sides: guard wins Advance, bow wins Focus'
    return
}
$rows|ConvertTo-Csv
