using namespace Zhulu.Simulation
# Exercise real, deterministic map/mode simulation without a Unity player.
$ErrorActionPreference='Stop'
Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Filter *.cs -Recurse).FullName -CompilerOptions /langversion:9
function Assert-Scenario([bool] $ok,[string] $why) { if(!$ok) {throw $why} }
$game=[FordGameHost]::new()
$patterns=[Collections.Generic.HashSet[string]]::new()
$campCounts=[Collections.Generic.HashSet[int]]::new()
$counts=[Collections.Generic.HashSet[int]]::new()
$doctrines=[Collections.Generic.HashSet[int]]::new()
foreach($map in [Enum]::GetValues([MapKind])){
    foreach($seed in 1..16){
        $cfg=[MatchConfig]@{Mode='Trade'; Map=$map; Seed=$seed; AiMask=0; InitialArmy=6}
        $game.CreateMatch($cfg)
        $m=$game.Map
        $null=$patterns.Add(($m.BridgeRows -join ','))
        $null=$counts.Add($m.BridgeRows.Length)
        $null=$doctrines.Add([FordGameHost]::Doctrine($cfg,1))
        foreach($i in 0..2){
            $p=$game.State.Points[$i].Pos
            $row=$m.CrossingFor($i)
            Assert-Scenario ($m.CanWalk($p.X,$p.Y,'Guard',0) -and $m.BridgeRows.Contains($row)) "inaccessible goal $map/$seed/$i"
            foreach($x in 27,57){
                Assert-Scenario ($m.TerrainAt($x,$row,0) -eq 'Bridge') "bridge disconnected $map/$seed"
            }
            Assert-Scenario ($m.WalkSegment([Vec2]::new(14,$row),[Vec2]::new(70,$row),'Cart',0)) "invalid convoy route $map/$seed/$i"
        }
        $copy=[FordGameHost]::new()
        $copy.Restore($game.State)
        Assert-Scenario (($copy.Map.BridgeRows -join ',') -eq ($m.BridgeRows -join ',')) 'loaded different layout'
        $game.CreateMatch([MatchConfig]@{Mode='Lords';Map=$map;Seed=$seed;AiMask=0})
        $camps=$game.State.Camps
        $null=$campCounts.Add($camps.Count)
        Assert-Scenario ($camps.Count -in 7,9,11) 'unexpected neutral camp count'
        for ($i=7; $i -lt $camps.Count; $i+=2) {
            $a=$camps[$i].Pos; $b=$camps[$i+1].Pos
            Assert-Scenario ($a.X+$b.X -eq 84 -and $a.Y -eq $b.Y -and $m.WalkSegment($a,$game.Home(0),'Guard',0) -and
                             $m.WalkSegment($b,$game.Home(1),'Guard',0)) "inaccessible pillage camp $map/$seed"
        }
    }
}
foreach($seed in 17..128) { $null=$doctrines.Add([FordGameHost]::Doctrine([MatchConfig]@{Seed=$seed},1)) }
Assert-Scenario ($campCounts.Count -eq 3 -and $counts.Count -eq 3 -and $patterns.Count -gt 20 -and $doctrines.Count -eq 7) 'insufficient variety'
$map=[FordMapSim]::new(); $map.Configure('Valley',1234,'Kingdom',0)
Assert-Scenario (($map.BridgeRows -join ',') -eq '7,25,43') 'lost legacy bridges'
$game.CreateMatch([MatchConfig]@{Mode='Base';AiMask=0;InitialArmy=12})
$group=[SimUnit[]]@($game.State.Units.Where({$_.Side -eq 0}))
$slots=[Collections.Generic.HashSet[string]]::new()
foreach ($formation in [Enum]::GetValues([FormationKind])){
    $pts=$game.Map.ComputeDeployment($group,[Vec2]::new(42,27),'Cart',0,$formation)
    $cells=@($pts|ForEach-Object {[FordMapSim]::Index($_)}|Sort-Object -Unique)
    Assert-Scenario ($cells.Count -eq $group.Count) "overlapping $formation"
    $null=$slots.Add(($pts -join '|'))
}
Assert-Scenario ($slots.Count -eq 8) 'duplicate formations'
foreach ($side in 0,1) {
    $game.CreateMatch([MatchConfig]@{Mode='Quick';AiMask=0;Seed=7})
    $game.State.Units.Where({$_.Side -eq $side})[0].Pos=$game.State.Points[1].Pos
    for ($i=0;$i -lt 102;$i++) { $game.Step() }
    $game.State.Tick=8999
    $game.Step()
    Assert-Scenario ($game.State.Winner -eq $side -and $game.State.Score[$side] -gt 0) 'quick score'
    $game.CreateMatch([MatchConfig]@{Mode='Siege';AiMask=0;Defender=$side})
    Assert-Scenario ($game.State.Buildings.Exists([Predicate[SimBuilding]]{param($b) $b.Kind -eq 'tower' -and $b.Side -eq $side})) 'no siege tower'
    Assert-Scenario ($game.State.Units.Where({$_.Kind -eq 'ram' -and $_.Side -ne $side}).Count -eq 1) 'no assault ram'
    $game.State.Tick=26999
    $game.Step()
    Assert-Scenario ($game.State.Winner -eq $side) 'siege defender deadline'
    $game.CreateMatch([MatchConfig]@{Mode='Survival';AiMask=0;Defender=$side})
    $before=$game.State.Units.Count
    $game.State.Tick=899; $game.Step()
    Assert-Scenario ($game.State.Units.Count -eq $before+6) 'missing wave'
    $game.State.Tick=26999; $game.Step()
    Assert-Scenario ($game.State.Winner -eq -2) 'premature survival timeout'
    $game.State.Buildings.Where({$_.Kind -eq 'base' -and $_.Side -ne $side})[0].Hp=0
    $game.Step()
    Assert-Scenario ($game.State.Winner -eq $side) 'defender victory'
}

# A large starting formation can occupy every candidate on the original tower rows.
foreach($mode in 'Siege','Survival') {
    foreach($side in 0,1) {
        foreach($size in 12,36,60) {
            foreach($map in [Enum]::GetValues([MapKind])) {
                $game.CreateMatch([MatchConfig]@{ Mode=$mode; Defender=$side; Map=$map; Era='Industry'
                    InitialArmy=$size; Seed=(1+[int]$map); AiMask=0 })
                $state=$game.State
                $towers=$state.Buildings.Where({$_.Kind -eq 'tower' -and $_.Side -eq $side})
                $why="$mode $map $size defender=$side"
                Assert-Scenario ($towers.Count -eq 2) "missing towers $why"
                $keep=$game.Home($side)
                Assert-Scenario ($towers[0].Pos.Y -lt $keep.Y -and $towers[1].Pos.Y -gt $keep.Y) "wrong flank $why"
                foreach($tower in $towers) {
                    $pos=$tower.Pos
                    $radius=[FordEconomySim]::BuildRadius('tower')
                    Assert-Scenario ($game.Map.CanWalk($pos.X,$pos.Y,'Builder',0)) "invalid terrain $why"
                    if($size -eq 12) {
                        Assert-Scenario ([Math]::Abs($pos.Y-$keep.Y) -eq 5) "changed small formation $why"
                    }
                    foreach($b in $state.Buildings) {
                        if($b -eq $tower) { continue }
                        Assert-Scenario ([Vec2]::Distance($pos,$b.Pos) -ge $radius+[FordEconomySim]::BuildRadius($b.Kind)+.5) "tower overlaps building $why"
                    }
                    foreach($u in $state.Units) {
                        Assert-Scenario ([Vec2]::Distance($pos,$u.Pos) -ge $radius+[FordGameHost]::BodyRadius($u.Role)) "tower overlaps unit $why"
                    }
                }
            }
        }
    }
}

# Drop the new field from a serialized battle, as in a pre-supply Siege save.
function Get-LegacySiegeState([SimState]$state) {
    $old=$state | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
    foreach($u in $old.Units) { $u.Remove('SiegeProvisioned') }
    return [SimState]$old
}
foreach($side in 0,1) {
    $attack=1-$side
    $game.CreateMatch([MatchConfig]@{Mode='Siege'; Defender=$side; Era='Industry'; InitialArmy=12; AiMask=2})
    $old=Get-LegacySiegeState $game.State
    $old.Players[$attack].Food=113
    $old.Players[$attack].Metal=17
    $old.Tick=1234
    $game.Restore($old)
    $game.Restore($old)
    $ids=$game.State.Units.Where({$_.SiegeProvisioned}).Id
    Assert-Scenario (($ids -join ',') -eq '25,26' -and [FordEconomySim]::SiegeSupplyPerMinute($old,$attack) -eq 16) 'legacy engine supply'
    Assert-Scenario ($old.Players[$attack].Food -eq 113 -and $old.Players[$attack].Metal -eq 17) 're-issued starting stock'
    $different=Get-LegacySiegeState $old
    $different.Units.Where({$_.Id -eq 25})[0].Side=$side
    $different.Units.Where({$_.Id -eq 26})[0].Kind='breaker'
    $copy=[FordGameHost]::new()
    $copy.Restore($different)
    Assert-Scenario ($different.Units.Where({$_.SiegeProvisioned}).Count -eq 0) 'wrong faction or engine kind received supply'
    $old.Units.Where({$_.Id -eq 26})[0].Hp=0
    $null=$game.SpawnUnit($attack,'ram',$game.Home($attack))
    $game.Restore((Get-LegacySiegeState $old))
    Assert-Scenario (($game.State.Units.Where({$_.SiegeProvisioned}).Id -join ',') -eq '25') 'dead engine or replacement matched'
    $game.State.Units.RemoveAll([Predicate[SimUnit]]{param($u) $u.Id -eq 25}) | Out-Null
    $null=$game.SpawnUnit($attack,'breaker',$game.Home($attack))
    $game.Restore((Get-LegacySiegeState $game.State))
    Assert-Scenario ([FordEconomySim]::SiegeSupplyPerMinute($game.State,$attack) -eq 0) 'substitute or roster engine matched'
}
$game.CreateMatch([MatchConfig]@{Mode='Siege'; Defender=0; InitialArmy=12; AiMask=0})
$guest=Get-LegacySiegeState ($game.GuestView())
$game.Restore($guest)
Assert-Scenario ($guest.Units.Where({$_.SiegeProvisioned}).Count -eq 0) 'inferred hidden flags on a guest snapshot'
Write-Host "PASS 12 maps x 16 seeds, $($patterns.Count) lane layouts, 7/9/11 neutral camps, legacy map and siege supply, 8 formations, 7 doctrines, 3 new modes, 144 tower layouts"
