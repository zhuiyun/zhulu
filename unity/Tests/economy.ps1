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
Assert-Economy ([FordEconomySim]::Catalog.Count -eq 28) '28 unit lines'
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
        Assert-Economy ($available -eq 22) "$era $faction available catalogue"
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
# Heavy fog can shorten home vision before the inner mine is placed.
$deposit = $game.Plots(0,$true)[0]
if (!$game.IsVisible(0,$deposit)) {
    Send-Economy @{Type='Move';UnitIds=@($state.Units[0].Id);Points=@($deposit)}
    Step-Economy 150
}
Send-Economy @{Type='Build';Kind='mine'}
$mine = $state.Buildings[-1]
Send-Economy @{Type='Cancel';BuildingId=$mine.Id}
Assert-Economy (-not $state.Buildings.Contains($mine)) 'cancel construction'

$game = New-EconomyMatch 'Lords'
$state = $game.State
$p = $state.Players[0]
Assert-Economy ($state.Resources.Count -eq 12 -and $state.Camps.Count -in 7,9,11) 'nodes and neutral camps'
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
$p.Level = 2
$game.State.Tick = [FordEconomySim]::DispatchOpenTick-1
Assert-Economy ([FordEconomySim]::DispatchHint($game.State,0,0) -eq '6分钟开驿' -and
    [FordEconomySim]::Cost['relayPost'].KingdomName -eq '驿馆') 'dispatch time and building name'
$game.State.Tick++
$station = $game.State.Points[0]
$station.Active = 0
$station.Owner = 0
Assert-Economy ([FordEconomySim]::DispatchHint($game.State,0,0) -eq '' -and
    [FordEconomySim]::DispatchHint($game.State,0,2) -eq ('需控'+$game.State.Points[2].Name) -and
    [FordEconomySim]::DispatchHint($game.State,0,-1) -ne '' -and
    [FordEconomySim]::DispatchHint($game.State,0,3) -ne '') 'per-station dispatch preview'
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
# With 80 food the next planned pike is not yet affordable. Buying a guide
# every time food crosses 70 would keep the AI from ever filling that role.
$game = New-EconomyMatch 'Base' 'Kingdom' 1
$game.State.Config.Personality = 3
$p = $game.State.Players[0]
$p.Level = 2
$p.Food = 80
$p.Metal = 100
$p.ProductionIndex = 1
$camp = $game.State.Buildings[1]
$null = $game.SpawnUnit(0,'bow',$game.Home(0))
$game.State.Buildings.Add([SimBuilding]@{Id='ore';Side=0;Kind='mine';Ready=$true;Hp=300;MaxHp=300;Pos=$game.Plots(0,$true)[0]})
Step-Economy 11
Assert-Economy ($camp.Queue.Count -eq 0 -and $p.Food -ge 80 -and $p.ProductionIndex -eq 1) 'do not spend savings on the cheapest available unit'
Step-Economy 350
Assert-Economy ($camp.Queue[0].Kind -eq 'pike' -and $p.SupplyDebt -eq 0 -and $p.ProductionIndex -eq 2) 'resume recruitment with a funded pike'

# Starvation uses actual unpaid rations, not the cash balance. Place the same
# guard force close to home on every run to isolate the supply ledger.
function Set-EconomyGuards([int]$count) {
    $state = $game.State
    for ($i = $state.Units.Count-1; $i -ge 0; $i--) {
        if ($state.Units[$i].Side -eq 0) { $state.Units.RemoveAt($i) }
    }
    for ($i=0; $i -lt $count; $i++) {
        $null = $game.SpawnUnit(0, 'guard', [Vec2]::new(2 + $i%10, 19 + [Math]::Floor($i/10)))
    }
    $game.RefreshVision()
}
$game = New-EconomyMatch
$p = $game.State.Players[0]
$p.Food = 0
Set-EconomyGuards 30
Step-Economy 600
Assert-Economy ($p.Food -eq 0 -and $p.SupplyDebt -eq 0 -and [FordEconomySim]::SupplyEfficiency($p) -eq 1) 'balanced zero balance'
Set-EconomyGuards 60
Step-Economy 150
Assert-Economy ($p.SupplyDebt -eq 15 -and [FordEconomySim]::SupplyEfficiency($p) -eq 1) 'grace period'
Step-Economy 450
Assert-Economy ($p.SupplyDebt -eq 60 -and [FordEconomySim]::SupplyEfficiency($p) -lt 1) 'unpaid rations persist'
$snapshot = $game.State | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
$game.Restore([SimState]$snapshot)
$p = $game.State.Players[0]
Assert-Economy ($p.SupplyDebt -eq 60 -and $p.SupplyPenalty -gt 0) 'shortage round trip'
Set-EconomyGuards 0
Step-Economy 600
Assert-Economy ($p.Food -eq 0 -and $p.SupplyDebt -eq 0 -and $p.SupplyPenalty -eq 749) 'arrears paid before surplus'
Step-Economy 748
Assert-Economy ($p.SupplyPenalty -eq 1) 'recovery cannot exceed one point per tick'
Step-Economy
Assert-Economy ($p.Food -eq 74 -and $p.SupplyTicks -eq 0 -and [FordEconomySim]::SupplyEfficiency($p) -eq 1) 'full recovery'

# One payment does not grant a new grace period or reset an imminent desertion.
$game = New-EconomyMatch
$p = $game.State.Players[0]
$p.Food = 0
Set-EconomyGuards 60
Step-Economy 150
$p.Food = $p.SupplyDebt
Step-Economy 20
Assert-Economy ($p.SupplyTicks -gt 150 -and $p.SupplyPenalty -gt 0) 'grace exploit'
Step-Economy 1230
$warning = $p.DesertionTicks
$p.Food = $p.SupplyDebt
Step-Economy 4
Assert-Economy ($warning -gt 0 -and $p.DesertionTicks -eq $warning -and $p.SupplyPenalty -eq 746) 'brief repayment'
Step-Economy
Assert-Economy ($p.SupplyDebt -gt 0 -and $p.DesertionTicks -eq $warning+1 -and $p.SupplyPenalty -eq 745) 'shortage resumed without a free reset'

# Eighty-eight soldiers and two distant workers count as 88 eligible troops, not 90.
$game = New-EconomyMatch
$game.State.Players[0].Food = 0
Set-EconomyGuards 88
foreach ($kind in 'builder','mason') { $null = $game.SpawnUnit(0,$kind,[Vec2]::new(23,32)) }
Step-Economy 1501
Assert-Economy ($game.State.Players[0].DesertionTicks -eq 299) 'two minutes of shortage plus warning'
$tied = $game.State.Units.Where({$_.Side -eq 0 -and $_.Kind -eq 'guard'},'First',3)
$farY = if ($game.Home(0).Y -lt 25) { 36 } else { 14 }
foreach ($u in $tied) { $u.Pos = [Vec2]::new(21,$farY) }
foreach ($u in $game.State.Units.Where({$_.Side -eq 0 -and $_.Kind -ne 'guard'})) {
    $u.Pos = [Vec2]::new(24,$farY)
}
Step-Economy
Assert-Economy ($game.State.Units.Where({$_.Side -eq 0 -and $_.Kind -eq 'guard'}).Count -eq 86 -and
    $game.State.Units.Where({$_.Side -eq 0}).Count -eq 88) 'workers exempt from both wave size and losses'
Assert-Economy ($tied[0].Hp -eq 0 -and $tied[1].Hp -eq 0 -and $tied[2].Hp -gt 0) 'lowest IDs leave first on a distance tie'
Step-Economy 300
Assert-Economy ($game.State.Units.Where({$_.Side -eq 0}).Count -eq 86) 'second wave'

$game = New-EconomyMatch 'Lords'
$p = $game.State.Players[0]
$p.Food = 50
Set-EconomyGuards 60
Step-Economy 600
Assert-Economy ($p.Food -eq 50 -and $p.SupplyDebt -eq 108 -and [FordEconomySim]::SupplyEfficiency($p) -lt 1) 'worker reserve is not free supply'
Step-Economy 920
Assert-Economy ($game.State.Units.Where({$_.Side -eq 0}).Count -eq 58 -and $p.SupplyDebt -le 240) 'bounded debt and desertion'
Send-Economy @{Type='Train';Kind='builder';BuildingId=$game.State.Buildings[0].Id}
Step-Economy 110
Assert-Economy ($game.State.Units.Where({$_.Side -eq 0 -and $_.Kind -eq 'builder'}).Count -eq 1) 'recover the economy during shortage'

# The guild quote is averaged. One whole dividend covers the lag until the first payment.
foreach ($reserve in 0,[FordEconomySim]::GuildDividendFood) {
    $game = New-EconomyMatch 'Trade'
    $state = $game.State
    Set-EconomyGuards 110
    foreach ($spot in $game.Plots(0,$true)) {
        $state.Buildings.Add([SimBuilding]@{Id='mine'+$state.Buildings.Count;Side=0;Kind='mine';Ready=$true;Hp=300;MaxHp=300;Pos=$spot})
    }
    $state.Points[0].Owner = 0
    $p = $state.Players[0]
    $p.Food = $reserve
    Send-Economy @{Type='Charter';Kind='guild'}
    Step-Economy 299
    Assert-Economy ([FordEconomySim]::PassiveFoodPerMinute($state,0) -eq 220 -and $p.SupplyDebt -eq 20-$reserve) 'guild cash flow before payout'
    Step-Economy
    Assert-Economy ($p.SupplyDebt -eq 0 -and $p.Food -eq $reserve -and ($p.SupplyPenalty -gt 0) -eq ($reserve -eq 0)) 'guild cash flow on payout'
}

# Initial gathering sites and guards are distinct on all maps.
foreach ($map in [Enum]::GetValues([MapKind])) {
    foreach ($seed in 10,11,2718) {
        $game = [FordGameHost]::new()
        $game.CreateMatch([MatchConfig]@{Mode='Lords';Map=$map;Seed=$seed;AiMask=0})
        $locations = $game.State.Resources | ForEach-Object { $_.Pos.ToString() } | Sort-Object -Unique
        Assert-Economy ($locations.Count -eq 12) "separate gathering nodes $map/$seed"
        foreach ($i in 0,1,2) {
            Assert-Economy ($game.State.Points[$i].Pos.Equals($game.State.Camps[$i+4].Pos)) "objective guard $map/$seed"
        }
    }
}
# Check large starts and the attacker's supplies against the actual engine and farm roster.
foreach ($era in 'Kingdom','Industry') {
    foreach ($n in 2,6,12,36,60) {
        foreach ($map in [Enum]::GetValues([MapKind])) {
            foreach ($mode in 'Base','Siege') {
                $game = [FordGameHost]::new()
                $game.CreateMatch([MatchConfig]@{Mode=$mode;Map=$map;Era=$era;InitialArmy=$n;AiMask=0;Defender=([int]$map%2)})
                foreach ($side in 0,1) {
                    $attack = $mode -eq 'Siege' -and $game.State.Config.Defender -ne $side
                    $income = [FordEconomySim]::PassiveFoodPerMinute($game.State,$side)
                    $pay = [FordEconomySim]::TotalUpkeepPerMinute($game.State,$side)
                    Assert-Economy ($income -eq [FordEconomySim]::OpeningIncome($era,$n,$attack) -and
                        $pay -eq [FordEconomySim]::OpeningUpkeep($era,$n,$attack) -and $income -ge $pay -and
                        $game.State.Players[$side].Food -eq [FordEconomySim]::OpeningFood($era,$n,$attack)) "opening forecast $mode/$era/$n/$map"
                }
            }
        }
    }
}
$game = [FordGameHost]::new()
$game.CreateMatch([MatchConfig]@{Mode='Siege';Era='Industry';InitialArmy=12;AiMask=0;Defender=0})
Assert-Economy ([FordEconomySim]::SiegeSupplyPerMinute($game.GuestView(),1) -eq 16) 'guest sees supplied engines'
$before = $game.State.Players[1].Food
Step-Economy 600
Assert-Economy ($game.State.Players[1].Food -eq $before+2) 'siege supply reaches actual stock'
$snapshot = $game.State | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
$game.Restore([SimState]$snapshot)
$game.State.Units.Where({$_.SiegeProvisioned -and $_.Kind -eq 'ram'})[0].Hp = 0
$null = $game.SpawnUnit(1,'ram',$game.Home(1))
Assert-Economy ([FordEconomySim]::SiegeSupplyPerMinute($game.State,1) -eq 9 -and
    [FordEconomySim]::PassiveFoodPerMinute($game.GuestView(),1) -eq 69) 'replacement ram has no opening grant'

$game = New-EconomyMatch
$game.State.Units[0].Pos = [Vec2]::new(53,25)
Assert-Economy ([FordEconomySim]::TotalUpkeepPerMinute($game.State,0) -eq 3) 'long-distance upkeep'
$game.State.Buildings.Add([SimBuilding]@{Id='dep';Side=0;Kind='granary';Ready=$true;Hp=420;MaxHp=420;Pos=[Vec2]::new(41,25)})
Assert-Economy ([FordEconomySim]::TotalUpkeepPerMinute($game.State,0) -eq 2) 'supply depot'

# Queue a second project while two farmers are walking to the first.
$game = New-EconomyMatch 'Lords'
$p = $game.State.Players[0]
$p.Food = 1000
$p.Metal = 500
$crew = @($game.State.Units[0].Id, $game.State.Units[1].Id)
Send-Economy @{Type='Build';Kind='camp';UnitIds=$crew;Append=$true}
$first = $game.State.Buildings[-1]
Send-Economy @{Type='Build';Kind='farm';UnitIds=$crew;Append=$true}
$next = $game.State.Buildings[-1]
Assert-Economy ($next.WaitingWorkers.Count -eq 2 -and $next.Paused -and $game.State.Units.Where({$_.BuildSite -eq $first.Id}).Count -eq 2) 'worker queue'
$paired = $false
for ($i = 0; $i -lt 250 -and !$first.Ready; $i++) {
    $before = $first.LeftSeconds
    Step-Economy
    if ($before - $first.LeftSeconds -gt .14) { $paired = $true }
}
Assert-Economy ($paired -and $first.Ready -and $next.WaitingWorkers.Count -eq 0 -and $next.WorkerId -gt 0) 'team construction and handoff'
Step-Economy 300
Assert-Economy ($next.Ready -and $game.State.Units.Where({$_.Side -eq 0 -and $_.Work -eq 'gather'}).Count -eq 4) 'whole crew resumes'

$game = New-EconomyMatch
$p = $game.State.Players[0]
$p.Food = 5000
$p.Metal = 3000
$p.Level = 3
Assert-Economy ([FordEconomySim]::BuildableKinds.Count -eq 25) 'building catalogue size'
foreach ($kind in [FordEconomySim]::BuildableKinds) {
    Assert-Economy ([FordEconomySim]::Cost[$kind].MaxHp -gt 0 -and [FordEconomySim]::SitePurpose($kind)) "missing building $kind"
}
Send-Economy @{Type='Build';Kind='improve'} $false
Send-Economy @{Type='Build';Kind='archery'}
$range = $game.State.Buildings[-1]
Send-Economy @{Type='Build';Kind='stable'}
$stable = $game.State.Buildings[-1]
Step-Economy 250
Assert-Economy ($game.PreviewTrain(0,$stable.Id,'lightHorse') -eq '' -and
    $game.PreviewTrain(0,$stable.Id,'guard') -ne '' -and
    $game.TrainingSeconds($range,[FordEconomySim]::Catalog['bow']) -lt 20) 'specialist recruitment'
Send-Economy @{Type='Train';Kind='bow';Count=3;BuildingId=$range.Id}
Send-Economy @{Type='Train';Kind='crossbow';BuildingId=$range.Id}
$active = $range.Queue[0].Id
$order = $range.Queue[-1].Id
Send-Economy @{Type='Prioritize';BuildingId=$range.Id;OrderId=$order;Slot=0}
Assert-Economy ($range.Queue[0].Id -eq $active -and $range.Queue[1].Id -eq $order) 'prioritize without replacing the active order'
$oldHp = $range.MaxHp
$before = $p.Metal
Send-Economy @{Type='Improve';BuildingId=$range.Id}
Send-Economy @{Type='Improve';BuildingId=$range.Id}
Send-Economy @{Type='Improve';BuildingId=$range.Id} $false
Assert-Economy ($range.Level -eq 3 -and $range.MaxHp -eq $oldHp*1.5 -and $p.Metal -eq $before-18) 'paid building improvements'
Assert-Economy ($null -eq [FordEconomySim]::ImprovementCost('base') -and
    $null -eq [FordEconomySim]::ImprovementCost('trap')) 'no improvement price for excluded buildings'
Send-Economy @{Type='Improve';BuildingId=$game.State.Buildings[0].Id} $false

$game = New-EconomyMatch
$p = $game.State.Players[0]
Send-Economy @{Type='Build';Kind='farm'}
Step-Economy 199
$farm = $game.State.Buildings[-1]
Assert-Economy ($farm.Ready -and [FordEconomySim]::PassiveFoodPerMinute($game.State,0) -eq 88) 'level one farm'
foreach ($level in 2,3) {
    $p.Food = 66
    $p.Metal = 2
    Send-Economy @{Type='Improve';BuildingId=$farm.Id} $false
    $p.Metal = 3
    Send-Economy @{Type='Improve';BuildingId=$farm.Id}
    Assert-Economy ($p.Food -eq 0 -and $p.Metal -eq 0 -and $farm.Hp -eq 260+65*($level-1) -and
        [FordEconomySim]::PassiveFoodPerMinute($game.State,0) -eq 88+18*($level-1)) "paid farm upgrade $level"
}

# A completed farm can resolve a small AI deficit before a new site would be ready.
$game = New-EconomyMatch 'Base' 'Kingdom' 1
Set-EconomyGuards 70
$game.State.Players[0].Food = 70
$game.State.Buildings.Add([SimBuilding]@{Id='mine';Side=0;Kind='mine';Ready=$true;Hp=300;MaxHp=300;Pos=$game.Plots(0,$true)[0]})
$game.State.Buildings.Add([SimBuilding]@{Id='farm';Side=0;Kind='farm';Ready=$true;Hp=260;MaxHp=260;Pos=$game.Plots(0,$false)[1]})
Step-Economy 11
Assert-Economy ($game.State.Buildings[-1].Level -eq 2 -and [FordEconomySim]::PassiveFoodPerMinute($game.State,0) -eq 146) 'AI upgrades farm at a 12/min deficit'

# Check actual repair debits independently of passive income and deployed upkeep.
foreach ($case in @(
    @{Kind='wall';Helper='builder';Ticks=1800;Cost=26},
    @{Kind='wall';Helper='mason';Ticks=2250;Cost=26},
    @{Kind='tower';Helper='builder';Ticks=1400;Cost=40},
    @{Kind='farm';Helper='builder';Ticks=520;Cost=44},
    @{Kind='base';Helper='builder';Ticks=10;Cost=1}
)) {
    $era = if ($case.Helper -eq 'mason') { 'Industry' } else { 'Kingdom' }
    $game = New-EconomyMatch 'Base' $era
    $state = $game.State
    $p = $state.Players[0]
    $card = [FordEconomySim]::Cost[$case.Kind]
    $b = $state.Buildings[0]
    if ($case.Kind -ne 'base') {
        $b = [SimBuilding]@{Id='repair';Side=0;Kind=$case.Kind;Ready=$true;MaxHp=$card.MaxHp;Pos=$game.Plots(0,$false)[1]}
        $state.Buildings.Add($b)
    }
    $b.Hp = if ($case.Kind -eq 'base') { $b.MaxHp-5 } else { 1 }
    $null = $game.SpawnUnit(0,$case.Helper,[Vec2]::new($b.Pos.X+2,$b.Pos.Y))
    $income = [FordEconomySim]::PassiveFoodPerMinute($state,0)
    $upkeep = [FordEconomySim]::TotalUpkeepPerMinute($state,0)
    $start = $p.Food
    Step-Economy $case.Ticks
    $paid = $start + [Math]::Floor($income*$case.Ticks/600) - [Math]::Floor($upkeep*$case.Ticks/600) - $p.Food
    Assert-Economy ($b.Hp -eq $b.MaxHp -and $paid -eq $case.Cost) "repair $($case.Kind) $($case.Helper)"
}

# A prepaid fraction survives completion, another hit and save/load.
$game = New-EconomyMatch
$wall = [SimBuilding]@{Id='damaged';Side=0;Kind='wall';Ready=$true;MaxHp=900;Hp=900;Pos=$game.Plots(0,$false)[1]}
$game.State.Buildings.Add($wall)
$null = $game.SpawnUnit(0,'builder',[Vec2]::new($wall.Pos.X+2,$wall.Pos.Y))
for ($hit=1; $hit -le 35; $hit++) {
    $wall.Hp--
    Step-Economy 10
    $expected = 260+$hit-[Math]::Floor(4*$hit/60)-[Math]::Ceiling($hit*26/900)
    Assert-Economy ($wall.Hp -eq 900 -and $game.State.Players[0].Food -eq $expected) "one HP repair $hit"
    if ($hit -eq 1) {
        $snapshot = $game.State | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
        $game.Restore([SimState]$snapshot)
        $wall = $game.State.Buildings[-1]
    }
}
Assert-Economy (([FordEconomySim]::ImprovementCost('wall')).FoodCost -eq 39 -and
    ([FordEconomySim]::ImprovementCost('wall')).MetalCost -eq 6) 'wall upgrade quote'

# A shipyard needs both a dry foundation and visible water on the same bank.
$game = New-EconomyMatch
$p = $game.State.Players[0]
$p.Food = 2500
$p.Metal = 800
$p.Level = 2
$lookout = $game.SpawnUnit(0,'scout',[Vec2]::new(21,21))
$game.RefreshVision()
$bank = [Vec2]::new(23,23)
$inland = [Vec2]::new(21,22)
Assert-Economy ($game.PreviewBuild(0,'shipyard',$inland) -like '*下水*') 'inland shipyard'
Send-Economy @{Type='Build';Kind='shipyard';Points=@($inland)} $false
Send-Economy @{Type='Build';Kind='shipyard';Points=@($bank)}
$yard = $game.State.Buildings[-1]
Step-Economy 259
Assert-Economy ($yard.Ready -and $yard.Kind -eq 'shipyard' -and $game.PreviewTrain(0,$yard.Id,'gunboat') -eq '' -and
    $game.PreviewTrain(0,$yard.Id,'guard') -ne '' -and $game.PreviewTrain(0,$game.State.Buildings[1].Id,'gunboat') -ne '') 'shipyard recruitment'
Send-Economy @{Type='Rally';BuildingId=$yard.Id;Points=@($game.Home(0))} $false
Send-Economy @{Type='Rally';BuildingId=$yard.Id;Points=@([Vec2]::new(57,25))} $false
$before = [FordEconomySim]::TotalUpkeepPerMinute($game.State,0)
Send-Economy @{Type='Train';Kind='gunboat';BuildingId=$yard.Id;Count=2}
Step-Economy 319
$boat = $game.State.Units[-1]
Assert-Economy ($boat.Kind -eq 'gunboat' -and $boat.Role -eq 'Boat' -and $boat.Reach -eq 7.5 -and
    $game.Map.CanSail($boat.Pos,$game.State.Tick) -and [Vec2]::Distance($yard.Pos,$boat.Pos) -le 4 -and
    [FordEconomySim]::TotalUpkeepPerMinute($game.State,0) -eq ($before+7)) 'first launch and upkeep'
Send-Economy @{Type='Rally';BuildingId=$yard.Id;Points=@([Vec2]::new(27,25))}
$snapshot = $game.State | ConvertTo-Json -Depth 50 -Compress | ConvertFrom-Json -AsHashtable
$game.Restore([SimState]$snapshot)
$yard = $game.State.Buildings[-1]
Assert-Economy ($game.State.Units[-1].Role -eq 'Boat' -and $yard.HasRally -and $yard.Queue[0].Kind -eq 'gunboat') 'fleet save and restore'
Step-Economy 318
# Fill all launch slots for one tick. A finished order must wait without being lost.
$blockers = foreach ($dx in -4..4) {
    foreach ($dy in -4..4) {
        $tile = [Vec2]::new($bank.X+$dx,$bank.Y+$dy)
        if ($game.Map.CanSail($tile,$game.State.Tick)) { $game.SpawnUnit(0,'gunboat',$tile) }
    }
}
Step-Economy
Assert-Economy ($yard.Queue.Count -eq 1 -and $yard.Queue[0].Blocked) 'launch waits for a berth'
foreach ($blocker in $blockers) { $null = $game.State.Units.Remove($blocker) }
Step-Economy
$second = $game.State.Units[-1]
Assert-Economy ($yard.Queue.Count -eq 0 -and $second.Kind -eq 'gunboat' -and $second.Id -ne $boat.Id -and
    $game.Map.CanSail($second.Pos,$game.State.Tick) -and [Vec2]::Distance($boat.Pos,$second.Pos) -gt 1) 'second launch clear of first ship'

$game = [FordGameHost]::new()
$game.CreateMatch([MatchConfig]@{Map='Ridge';Mode='Base';AiMask=0})
$rejected = $false
try { $null = $game.SpawnUnit(0,'gunboat',$game.Home(0)) } catch [System.InvalidOperationException] { $rejected = $true }
Assert-Economy ($rejected -and !$game.Map.HasWater) 'no warships on dry maps'

# An economy with a secure rear and visible banks may invest in river control.
$game.CreateMatch([MatchConfig]@{Mode='Base';InitialArmy=12;Personality=5;AiMask=1})
$game.State.Players[0].Food = 5000
$game.State.Players[0].Metal = 1000
$null = $game.SpawnUnit(0,'scout',[Vec2]::new(21,21))
$game.RefreshVision()
Step-Economy 1000
Assert-Economy ($game.State.Buildings.Where({$_.Side -eq 0 -and $_.Kind -eq 'shipyard' -and $_.Ready}).Count -gt 0 -and
    $game.State.Units.Where({$_.Side -eq 0 -and $_.Role -eq 'Boat'}).Count -gt 0) 'AI builds a fleet on a discovered river'

# Full, unmodified 12 vs 12 opening. The eastern AI has the convoy doctrine
# from its seed alone. Observe its own orders and the boat's real movement.
$game.CreateMatch([MatchConfig]@{Mode='Trade';Map='Islands';Seed=124;InitialArmy=12;Difficulty=1;AiMask=3})
$lit = $false
$sailed = $false
$origin = $null
while ($game.State.Winner -eq -2 -and $game.State.Tick -lt 3000 -and !$sailed) {
    $game.Step()
    foreach ($entry in $game.State.PendingOrders) {
        if ($entry.Side -ne 1 -or $entry.Command.Kind -ne 'shipyard') { continue }
        $site = $entry.Command.Points[0]
        Assert-Economy ($game.IsVisible(1,$site) -and $game.PreviewBuild(1,'shipyard',$site) -eq '') 'AI requires a surveyed launch site'
        $lit = $true
    }
    foreach ($unit in $game.State.Units) {
        if ($unit.Side -ne 1 -or $unit.Role -ne 'Boat') { continue }
        if ($null -eq $origin) { $origin = $unit.Pos }
        Assert-Economy ($game.Map.CanSail($unit.Pos,$game.State.Tick)) 'AI naval patrol left the river'
        $sailed = $unit.Order -eq 'Advance' -and [Vec2]::Distance($origin,$unit.Pos) -gt 1
    }
}
Assert-Economy ($lit -and $sailed -and $game.State.Players[1].SupplyDebt -eq 0) 'standard convoy AI deploys a funded river patrol'
foreach ($map in 'Ridge','Islands') {
    $game.CreateMatch([MatchConfig]@{Mode='Trade';Map=$map;Seed=124;InitialArmy=12;AiMask=3})
    if ($map -eq 'Islands') { $game.State.Players[1].Metal = 30 }
    Step-Economy 21
    Assert-Economy ($game.State.Buildings.Where({$_.Side -eq 1 -and $_.Kind -eq 'mine'}).Count -eq 1) "preserve opening mine on a dry map or low budget ($map)"
}
Write-Output 'PASS economy: 56 cards, 25 buildings, proportional repairs and upgrades, debt and recovery, scaled desertion, supply range, large and siege starts, crew handoff, batch queues, replay, research, trade, dispatch, adaptive AI, shipyards, launch and rally'
