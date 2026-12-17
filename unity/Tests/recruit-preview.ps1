# Run with pwsh -NoProfile -File unity/Tests/recruit-preview.ps1
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Filter '*.cs' -Recurse).FullName -CompilerOptions '/langversion:9'
}
function Assert-Preview([bool]$condition, [string]$reason) {
    if (-not $condition) { throw "Recruitment preview regression — $reason" }
}
function Get-Forecast {
    return [Zhulu.Simulation.FordEconomySim+RecruitmentForecast]::new($state, $camp,
        [FordEconomySim]::PassiveFoodPerMinute($state, 0), [FordEconomySim]::TotalUpkeepPerMinute($state, 0))
}

$game = [FordGameHost]::new()
$game.CreateMatch([MatchConfig]@{ Mode='Base'; AiMask=0; InitialArmy=1 })
$state = $game.State
$camp = $state.Buildings[1]
$capital = $game.Home(0)
$away = [Vec2]::new($capital.X+40,$capital.Y)
$guard = [FordEconomySim]::Catalog['guard']
$state.Units.Clear()
foreach ($kind in 'guard','bow','cavalry') {
    $count = @{ guard=10; bow=5; cavalry=2 }[$kind]
    for ($i=0; $i -lt $count; $i++) { $null = $game.SpawnUnit(0,$kind,$capital) }
}
Assert-Preview ((Get-Forecast).Active -eq 47) 'deployed base costs'
foreach ($u in $state.Units) { $u.Pos = $away }
$camp.HasRally = $true
$camp.Rally = $away
$camp.Queue.Add([SimProduction]@{ Kind='guard'; Blocked=$true })
$second = [SimBuilding]@{ Kind='workshop'; Pos=$capital; Side=0; Ready=$true; Hp=500 }
$state.Buildings.Add($second)
$second.Queue.Add([SimProduction]@{ Kind='breaker' })
$state.Buildings[3].Queue.Add([SimProduction]@{ Kind='cavalry' })
$before = $state.Players[0].Food
$f = Get-Forecast
Assert-Preview ($f.Active -eq 66 -and $f.Queued -eq 11 -and $f.Income -eq 60) 'transport, all friendly queues and blocked orders'
Assert-Preview ($f.BatchCost($guard,5) -eq 15 -and $f.NetAfter($guard,5) -eq -32) 'per-soldier rounding at rally and net'
Assert-Preview ($before -eq $state.Players[0].Food -and [FordEconomySim]::TotalUpkeepPerMinute($state,0) -eq 66) 'projection cannot bill queued orders'
$depot = [SimBuilding]@{ Kind='granary'; Pos=[Vec2]::new($away.X-22,$away.Y); Side=0; Ready=$true; Hp=420 }
$state.Buildings.Add($depot)
Assert-Preview ([FordEconomySim]::TransportSavings($state,$depot) -eq 19) 'newly covered army'
$depot.Level = 2
$f = Get-Forecast
Assert-Preview ($f.Active -eq 47 -and $f.Queued -eq 10 -and $f.NetAfter($guard,5) -eq -7) 'depot coverage includes exact boundary'
Assert-Preview ([FordEconomySim]::TransportSavings($state,$depot) -eq 0) 'already covered units'
$depot.Hp=0
$camp.HasRally=$false
$state.Config.Era='Industry'
$station = $state.Points[0]
$station.Pos=$away
$station.Owner=0
$station.Active=0
$camp.Queue[0].Site=0
Assert-Preview ((Get-Forecast).Queued -eq 12) 'controlled station and industrial upkeep'
$station.Contested=$true
Assert-Preview ((Get-Forecast).Queued -eq 11) 'fallback to camp when dispatch point contested'
$state.Config.Mode='Trade'
$state.Players[0].Charter='guild'
Assert-Preview ((Get-Forecast).Income -eq 100) 'average guild dividend'
$state.Players[0].Branch='drill'
$state.Buildings.Add([SimBuilding]@{Kind='drillGround'; Side=0; Pos=$camp.Pos; Ready=$true; Hp=100; Level=2})
$after = $game.ImprovedTrainingSeconds($camp,$guard)
Assert-Preview ($camp.Level -eq 1 -and [Math]::Abs($after - 15*.85/1.35) -lt .0001) 'drill branch, drill grounds and preview purity'
$camp.Level=2
Assert-Preview ($after -eq $game.TrainingSeconds($camp,$guard)) 'matches actual improved training rate'
foreach ($era in 'Kingdom','Industry') {
    $state.Config.Era=$era
    foreach ($key in [FordEconomySim]::Catalog.Keys) {
        $card=[FordEconomySim]::GetCard($state,$key)
        $advice=[FordEconomySim]::RecruitAdvice($card,$era)
        Assert-Preview ($advice.Item1 -and $advice.Item1.Length -le 4 -and $advice.Item2 -and $advice.Item2.Length -le 36) "$era $key mobile tactics"
    }
}
$state.Config.Mode='Lords'
$farmer=[FordEconomySim]::GetCard($state,'builder')
Assert-Preview ((Get-Forecast).BatchCost($farmer,99) -eq 0) 'zero-upkeep farmers'
Assert-Preview ([FordEconomySim]::RecruitAdvice($farmer,'Industry').Item1 -eq '采集营建') 'civilian card'
foreach ($kind in [FordEconomySim]::BuildableKinds) {
    $building = [SimBuilding]@{ Kind=$kind; Side=0; Ready=$true; Hp=100; MaxHp=[FordEconomySim]::Cost[$kind].MaxHp }
    foreach ($level in 1,2,3) {
        $building.Level=$level
        $hint=$game.ImprovementBenefit($building)
        Assert-Preview ([bool]$hint -eq ($level -lt 3 -and $kind -ne 'trap')) "$kind level $level improvement"
        if ($kind -eq 'farm' -and $level -eq 1) { Assert-Preview ($hint -eq '物28→46/分') 'farm production' }
    }
}
Write-Host 'PASS recruitment: 56 tactical cards, 24 improvement lines, drill timing, active + queued + batch net, transport, dispatch, guild and farmers'
