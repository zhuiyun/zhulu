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
Send-Economy @{Type='Train';Kind='guard';BuildingId=$camp.Id;Count=2}
Send-Economy @{Type='Dispatch';BuildingId=$camp.Id;TargetId=0;Slot=1;OrderId=$camp.Queue[0].Id}
Assert-Economy ($camp.Queue[0].Site -eq 0 -and $camp.Queue[1].Site -lt 0) 'dispatch by order ID, ignoring stale slot'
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

# Free placement must preserve the requested position on both banks. Preview
# and execution share all checks, including the outer cells of the footprint.
foreach ($mode in 'Lords','Base') {
    foreach ($side in 0,1) {
        $game = New-EconomyMatch $mode
        $state = $game.State
        $p = $state.Players[$side]
        $p.Food = 1000
        $worker = $state.Units.Where({$_.Side -eq $side})[0]
        $ids = if ($mode -eq 'Lords') { @($worker.Id) } else { $null }
        $origin = $game.Home($side)
        $dx = if ($side) { -1 } else { 1 }
        $at = $null
        foreach ($y in -6..6) {
            foreach ($x in 0..7) {
                $point = [Vec2]::new($origin.X+$dx*$x,$origin.Y+$y)
                if ($game.Plots($side,$false) -contains $point -or [Vec2]::Distance($worker.Pos,$point) -le 3) {continue}
                if ($game.PreviewBuild($side,'camp',$point,$ids) -eq '') {
                    $at = [Vec2]::new($point.X+$dx*.24,$point.Y+.26)
                    break
                }
            }
            if ($at) {break}
        }
        Assert-Economy ($null -ne $at) 'no non-pad site available'
        $pos = [FordEconomySim]::SnapSite($at)
        $order = [SimCommand]@{ Type='Build'; Kind='camp'; UnitIds=$ids; Points=@($at) }
        $reason = $game.PreviewBuild($side,'camp',$at,$ids)
        Assert-Economy ($reason -eq '' -and $p.Food -eq 1000 -and !$state.PendingOrders.Count) "preview changed $mode economy or refused off-pad site: $reason"
        if ($side -eq 1) {
            # Client-side previews must work from the guest's fog-filtered view.
            $guest = [FordGameHost]::new()
            $guest.Restore($game.GuestView())
            Assert-Economy ($guest.PreviewBuild(1,'camp',$at,$ids) -eq '') "guest rejected valid $mode site"
            if ($mode -eq 'Lords') {
                $base = $state.Buildings.Where({$_.Side -eq 1 -and $_.Kind -eq 'base'})[0]
                Assert-Economy ($guest.PreviewTrain(1,$base.Id,'builder',10) -eq '') 'guest rejected farmer batch'
            }
        }
        $edge = if ($origin.Y -le 16) {9} elseif ($origin.Y -lt 25) {23} elseif ($origin.Y -le 34) {27} else {41}
        Assert-Economy ($game.PreviewBuild($side,'camp',[Vec2]::new($origin.X+1,$edge),$ids) -like '*道路*') 'edge of foundation on road'
        Assert-Economy ($game.PreviewBuild($side,'camp',[Vec2]::new(42,28),$ids) -ne '') 'unexplored territory'
        Assert-Economy ($game.PreviewBuild($side,'camp',$at,@(9999)) -ne '') 'missing named worker'
        Assert-Economy ($game.Submit($side,$order) -eq '' -and $game.Submit($side,$order) -eq '') 'queue competing foundations'
        Step-Economy
        $site = $state.Buildings[-1]
        Assert-Economy ($site.Pos.Equals($pos) -and $p.Food -eq 880) 'snap or duplicate site charged'
        Assert-Economy ($game.PreviewBuild($side,'tower',$pos,$ids) -ne '') 'overlapping site'
        if ($mode -eq 'Lords') {
            Assert-Economy ($site.WorkerId -eq $worker.Id -and $site.Paused -and $site.Progress -eq 0 -and $worker.Route.Count) 'construction before worker arrival'
        }
        Step-Economy 360
        Assert-Economy ($site.Ready -and $site.WorkerId -eq 0) 'named site unfinished'
    }
}

# The whole training order is paid at once. A second command can extend
# the queue beyond three, but neither a bad count nor overspending is legal.
$game = New-EconomyMatch 'Lords'
$state = $game.State
$p = $state.Players[0]
$base = $state.Buildings[0]
$p.Food = 500
foreach ($count in -1,100,2147483647,11) {
    Send-Economy @{ Type='Train'; Kind='builder'; Count=$count; BuildingId=$base.Id } $false
}
Assert-Economy ($game.PreviewTrain(0,$base.Id,'builder',10) -eq '' -and $base.Queue.Count -eq 0 -and $p.Food -eq 500) 'preview spent resources'
Send-Economy @{Type='Train'; Kind='builder'; Count=6; BuildingId=$base.Id}
Send-Economy @{Type='Train'; Kind='builder'; Count=4; BuildingId=$base.Id}
Assert-Economy ($base.Queue.Count -eq 10 -and $p.Food -eq 0 -and $base.Queue[1].WorkSeconds -eq 10) 'farmer batch or work not serial'
Assert-Economy (@($base.Queue.Id | Sort-Object -Unique).Count -eq 10) 'duplicate order IDs'
$del = $base.Queue[7].Id
Send-Economy @{Type='Cancel';BuildingId=$base.Id;OrderId=$del;Slot=2}
Assert-Economy ($base.Queue.Count -eq 9 -and $p.Food -eq 50 -and $base.Queue.Id -notcontains $del) 'refund by ID'
Send-Economy @{Type='Cancel';BuildingId=$base.Id;OrderId=$del;Slot=2} $false
Send-Economy @{Type='Cancel';BuildingId=$base.Id;OrderId=$base.Queue[0].Id}
Assert-Economy ($base.Queue.Count -eq 8 -and $p.Food -eq 75) 'active batch refund'
$first = $base.Queue[0].Id
Step-Economy 99
Assert-Economy ($base.Queue.Count -eq 7) 'one worker completes at a time'
Send-Economy @{Type='Cancel';BuildingId=$base.Id;OrderId=$first;Slot=0} $false
Step-Economy 700
Assert-Economy ($base.Queue.Count -eq 0 -and $state.Units.Where({$_.Side -eq 0}).Count -eq 12) 'batch stalled on crowded exit'

$game = New-EconomyMatch
$camp = $game.State.Buildings[1]
$p = $game.State.Players[0]
$p.Food = 1000
$p.Metal = 150
Send-Economy @{Type='Train'; Kind='guard'; Count=4; BuildingId=$camp.Id}
Send-Economy @{Type='Train'; Kind='bow'; Count=3; BuildingId=$camp.Id}
Assert-Economy ($p.Food -eq 380 -and $p.Metal -eq 120 -and ($camp.Queue.Kind -join ',') -eq 'guard,guard,guard,guard,bow,bow,bow') 'mixed batch payment and order'
Step-Economy 148
Assert-Economy ($camp.Queue.Count -eq 6 -and $game.State.Units[-1].Kind -eq 'guard') 'first soldier trained'
$snapshot = $game.State | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
$game.Restore([SimState]$snapshot)
$camp = $game.State.Buildings[1]
$id = $camp.Queue[-1].Id
Send-Economy @{Type='Train'; Kind='guard'; BuildingId=$camp.Id}
Assert-Economy ($camp.Queue[-1].Id -gt $id) 'order ID not persisted'
Step-Economy 1199
Assert-Economy ($camp.Queue.Count -eq 0 -and $game.State.Units.Where({$_.Side -eq 0 -and $_.Kind -eq 'bow'}).Count -eq 3) 'mixed queue replay'

# Pre-batch saves have FIFO slots but no persistent order IDs.
$game = New-EconomyMatch
$camp = $game.State.Buildings[1]
Send-Economy @{Type='Train';Kind='guard';BuildingId=$camp.Id;Count=2}
$camp.NextProductionId = 0
foreach ($q in $camp.Queue) { $q.Id = 0 }
$game.Restore($game.State)
Assert-Economy (($camp.Queue.Id -join ',') -eq '1,2' -and $camp.NextProductionId -eq 3) 'legacy queue migration'

# Counter orders use only visible contacts and match the actual damage bonuses.
foreach ($raid in 'wind','pike','tide') {
    $game = New-EconomyMatch 'Base' 'Kingdom' 1
    $state = $game.State
    $p = $state.Players[0]
    $p.Level = 3
    $p.Food = 1000
    $p.Metal = 400
    $origin = $game.Home(0)
    $shop = [SimBuilding]@{Id='shop'; Side=0; Kind='workshop'; Ready=$true; Hp=500; MaxHp=500; Pos=$game.Plots(0,$false)[1]}
    $state.Buildings.Add($shop)
    $raiders = foreach ($dy in -2,2) { $game.SpawnUnit(1,$raid,[Vec2]::new($origin.X+5,$origin.Y+$dy)) }
    Step-Economy 11
    $expected = @{wind='pike'; pike='bow'; tide='cavalry'}[$raid]
    $queue = if ($raid -eq 'tide') { $shop.Queue } else { $state.Buildings[1].Queue }
    Assert-Economy (($queue.Kind -join ',') -eq "$expected,$expected") "no response to visible $raid"
    $cost = [FordEconomySim]::GetCard($state,$expected)
    # One whole unit of passive food income has accrued after eleven ticks.
    Assert-Economy ($p.Food -eq 1001-2*$cost.FoodCost -and $p.Metal -eq 400-2*$cost.MetalCost) 'AI bypassed payment'
    foreach ($u in $raiders) { $u.Pos = $game.Home(1); $u.Kind = 'guard' }
    Step-Economy 10
    Assert-Economy ($state.AiMemory.Count -eq 2 -and $state.AiMemory[0].Kind -eq $raid -and
        $state.AiMemory[0].Tick -eq 10) 'computer read hidden unit state'
}
Write-Output 'PASS economy: 48 cards, upkeep, free-site construction, batch training, stable refunds, queue replay, workers, technology, neutral camps, trade, dispatch, adaptive AI'
