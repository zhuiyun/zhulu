# Preview should warn only about a newly severed passage, including a plan that
# joins an unfinished wall. It must not disclose buildings in the enemy fog.
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $src -Recurse -Filter '*.cs').FullName -CompilerOptions '/langversion:9'
$game = [FordGameHost]::new()
$game.CreateMatch([MatchConfig]@{ Mode='Base'; AiMask=0; InitialArmy=0; Seed=2718 })
function Assert-Preview([bool]$ok, [string]$why) {
    if (!$ok) { throw "Fort preview regression: $why" }
}
$single = [Vec2[]]@([Vec2]::new(5,5))
$line = [Vec2[]]@(1,3,5,7,9 | ForEach-Object { [Vec2]::new(5,$_) })
Assert-Preview (!$game.EnclosesFort(0,'palisade',$line)) 'unobstructed plain'
# A corner pixel alone is not a closed fort. A four-cell square with
# the same corners must still warn, even on a completely open plain.
$corner = [Vec2[]]@([Vec2]::new(8,3), [Vec2]::new(10,3), [Vec2]::new(8,5))
Assert-Preview (!$game.EnclosesFort(0,'wall',$corner)) 'isolated right-angle join'
$square = [Vec2[]]($corner + @([Vec2]::new(12,3), [Vec2]::new(12,5),
    [Vec2]::new(12,7), [Vec2]::new(10,7), [Vec2]::new(8,7)))
Assert-Preview ($game.EnclosesFort(0,'wall',$square)) 'sealed four-cell square'
foreach ($x in 5,7,9,11,13) {
    foreach ($y in 1,3,5,7,9) {
        if ($x -eq 5 -or ($x -ne 13 -and $y -notin 1,9)) { continue }
        $b = [SimBuilding]@{ Pos=[Vec2]::new($x,$y); Side=0; Kind='wall'; Id="w$x-$y"
            Ready=$true; MaxHp=900; Hp=900; Level=1 }
        $game.State.Buildings.Add($b)
        if ($x -eq 13 -and $y -eq 5) { $gate = $b; $gate.Kind='gate' }
    }
}
Assert-Preview (!$game.EnclosesFort(0,'wall',$line)) 'automatic gate should keep an exit'
$gate.GateLocked = $true
Assert-Preview ($game.EnclosesFort(0,'wall',$line)) 'locked gate and wall should enclose'
Assert-Preview (!$game.EnclosesFort(0,'wall',$single)) 'gaps remain'
foreach ($pos in $line) {
    if ($pos.Y -eq 5) { continue }
    $game.State.Buildings.Add([SimBuilding]@{Pos=$pos;Side=0;Kind='palisade';Id="p$($pos.Y)";Hp=100;MaxHp=270})
}
Assert-Preview ($game.EnclosesFort(0,'palisade',$single)) 'last gap with adjacent foundations'
Assert-Preview (!$game.EnclosesFort(0,'house',$single)) 'non-blocking construction'
$gate.Side=1
$game.State.Units.Clear()
$game.State.Buildings.RemoveAll([Predicate[SimBuilding]]{param($b) $b.Kind -eq 'base'}) | Out-Null
$game.State.Buildings | ForEach-Object { $_.Ready = $false }
$game.RefreshVision()
Assert-Preview (!$game.IsVisible(0,$gate.Pos)) 'fog fixture'
Assert-Preview (!$game.EnclosesFort(0,'wall',$single)) 'hidden enemy gate leaked'
Write-Output 'PASS fort preview: open and locked exits, gaps, planned foundations, fog privacy'
