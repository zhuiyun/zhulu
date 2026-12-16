# Run with pwsh -NoProfile -File unity/Tests/economy.ps1
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
$files = @(Get-ChildItem -Recurse (Join-Path $PSScriptRoot '../Assets/Scripts/Simulation') -Filter '*.cs' | ForEach-Object FullName)
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    Add-Type -Path $files -CompilerOptions '/langversion:9'
}

function Assert-Economy([bool]$condition, [string]$reason) {
    if (-not $condition) { throw "Economy regression at tick $($game.State.Tick) — $reason" }
}
function New-EconomyMatch([string]$mode = 'Base', [string]$era = 'Kingdom', [int]$mask = 0) {
    $match = [FordGameHost]::new()
    $match.CreateMatch([MatchConfig]@{ Mode = $mode; Era = $era; InitialArmy = 1; AiMask = $mask })
    return $match
}
function Step-Economy([int]$ticks = 1) {
    for ($i = 0; $i -lt $ticks; $i++) { $game.Step() }
}
function Send-Economy([hashtable]$cmd, [bool]$accept = $true) {
    $reason = $game.Submit(0, [SimCommand]$cmd)
    Assert-Economy (($reason -eq '') -eq $accept) "submit $($cmd.Type) $($cmd.Kind) $reason"
    if ($accept) { Step-Economy }
}

$game = New-EconomyMatch
$state = $game.State
$p = $state.Players[0]
$camp = $state.Buildings[1]
Assert-Economy ([FordEconomySim]::Catalog.Count -eq 24) '24 unit lines'
foreach ($era in 'Kingdom','Industry') {
    $state.Config.Era = $era
    foreach ($faction in '河冠','赤岩','雾港','长原') {
        $p.Faction = $faction
        $available = 0
        foreach ($key in [FordEconomySim]::Catalog.Keys) {
            $c = [FordEconomySim]::GetCard($state, $key)
            Assert-Economy ($c.Name($era) -and $c.Upkeep($era) -gt 0 -and $c.TrainSeconds -gt 0) "$era $key card"
            if ([FordEconomySim]::Available($state, 0, $c)) { $available++ }
        }
        Assert-Economy ($available -eq 18) "$era $faction available catalogue"
    }
}
Assert-Economy ([FordEconomySim]::GetCard($state,'wind').Building -eq 'camp') 'industry wind'
$state.Config.Era = 'Kingdom'
$p.Faction = '河冠'
Assert-Economy ([FordEconomySim]::GetCard($state,'wind').Building -eq 'workshop') 'kingdom wind'
Send-Economy @{Type='Train';Kind='wind';BuildingId=$camp.Id} $false
Send-Economy @{Type='Train';Kind='pike';BuildingId=$camp.Id} $false
Step-Economy 600
Assert-Economy ($p.Food -eq 318 -and $p.Metal -eq 100) 'one minute +60 +20 upkeep 2'
$p.Food = 1000
$p.Metal = 500
Send-Economy @{Type='Train';Kind='guard';BuildingId=$camp.Id}
Send-Economy @{Type='Train';Kind='bow';BuildingId=$camp.Id}
Send-Economy @{Type='Cancel';BuildingId=$camp.Id;Slot=1}
Assert-Economy ($p.Food -eq 920 -and $p.Metal -eq 500) 'waiting refund'
Send-Economy @{Type='Cancel';BuildingId=$camp.Id}
Assert-Economy ($p.Food -eq 960 -and $camp.Queue.Count -eq 0) 'active refund'
Send-Economy @{Type='Upgrade';Kind='drill'}
Step-Economy 349
Assert-Economy ($p.Level -eq 2 -and $p.Branch -eq 'drill') 'upgrade'
Send-Economy @{Type='Rally';BuildingId=$camp.Id;Points=@([Vec2]::new(19,24))}
Send-Economy @{Type='Train';Kind='bow';BuildingId=$camp.Id}
Assert-Economy ($camp.Queue[0].TotalSeconds -eq 17) 'drill reduction 15 percent'
Step-Economy 169
Assert-Economy ($state.Units[-1].Kind -eq 'bow' -and $state.Units[-1].Route.Count -gt 0) 'spawn and rally'
Send-Economy @{Type='Build';Kind='workshop'}
Step-Economy 249
Assert-Economy ($state.Buildings[-1].Ready) 'construction time'
Send-Economy @{Type='Build';Kind='mine'}
$mine = $state.Buildings[-1]
Send-Economy @{Type='Cancel';BuildingId=$mine.Id}
Assert-Economy (-not $state.Buildings.Contains($mine)) 'cancel construction'

$game = New-EconomyMatch 'Lords'
$state = $game.State
$p = $state.Players[0]
Assert-Economy ($state.Resources.Count -eq 12 -and $state.Camps.Count -eq 7) 'nodes and neutral camps'
Assert-Economy ([FordEconomySim]::TotalUpkeepPerMinute($state,0) -eq 0) 'civilian exemption'
$worker = $state.Units[0]
Send-Economy @{Type='Gather';UnitIds=@($worker.Id);TargetId=2}
Assert-Economy ($worker.ResourceId -eq 2) 'assign miner'
Step-Economy 200
Assert-Economy ($p.Food -gt 340 -and $p.Metal -gt 100) 'delivery'
Send-Economy @{Type='Build';Kind='camp';UnitIds=@($worker.Id);Points=@([Vec2]::new(0,0))} $false
Send-Economy @{Type='Build';Kind='camp';UnitIds=@($worker.Id)}
Assert-Economy ($worker.Work -eq 'build') 'assign laborer'
Step-Economy 350
Assert-Economy ($state.Buildings[-1].Ready -and $worker.Work -eq 'gather' -and $worker.ResourceId -eq 2) 'resume harvest'
$p.Plans = 1
Send-Economy @{Type='Research';Kind='march'}
Send-Economy @{Type='Research';Kind='craft'} $false
Step-Economy 299
Assert-Economy ($p.Techs.Contains('march') -and $p.Plans -eq 0) 'plan redemption'
Send-Economy @{Type='Research';Kind='care'} $false
$sentinel = $state.Units | Where-Object CampId -eq 5 | Select-Object -First 1
$sentinel.Hp = 0
$sentinel.LastHitSide = 0
Step-Economy 2
Assert-Economy ($p.Plans -eq 1 -and $p.Cleared -eq 1) 'neutral camp pays once'

$game = New-EconomyMatch 'Trade' 'Industry'
$p = $game.State.Players[0]
Send-Economy @{Type='Charter';Kind='guild'}
Send-Economy @{Type='Charter';Kind='relay'} $false
Step-Economy 300
Assert-Economy ($p.Food -eq 309 -and $p.Metal -eq 95) 'guild dividend'
$game.State.Tick = 3600
$p.Level = 2
$station = $game.State.Points[0]
$station.Active = 0
$station.Owner = 0
$camp = $game.State.Buildings[1]
Send-Economy @{Type='Train';Kind='guard';BuildingId=$camp.Id}
Send-Economy @{Type='Dispatch';BuildingId=$camp.Id;TargetId=0}
Step-Economy 148
Assert-Economy ([Vec2]::Distance($station.Pos,$game.State.Units[-1].Pos) -lt 4) 'station delivery'
$game = New-EconomyMatch 'Lords' 'Kingdom' 3
Step-Economy 1300
foreach ($p in $game.State.Players) {
    Assert-Economy ($p.Level -ge 2 -and $p.Food -ge 0 -and $p.Metal -ge 0) "side $($p.Side) AI development"
}
$game = New-EconomyMatch
for ($index = 0; $index -lt 150; $index++) { $null = $game.SpawnUnit(0,'guard',[Vec2]::new(4,20)) }
Assert-Economy ([FordEconomySim]::TotalUpkeepPerMinute($game.State,0) -eq 302) 'all 151 charged'
Send-Economy @{Type='Train';BuildingId=$game.State.Buildings[1].Id;Kind='guard'}
Assert-Economy ($game.State.Buildings[1].Queue.Count -eq 1) 'no population cutoff'
Write-Output 'PASS economy: 48 cards, upkeep, orders, refunds, technology, workers, neutral camps, trade, dispatch, AI'
