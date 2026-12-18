# Run with pwsh -NoProfile -File unity/Tests/reinforcements.ps1
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Filter '*.cs' -Recurse).FullName -CompilerOptions '/langversion:9'
}

function Assert-Relief([bool]$pass, [string]$why) {
    if (!$pass) { throw "Reinforcement regression: $why" }
}
function Send-Relief([SimCommand]$cmd) {
    $result = $game.Submit(0,$cmd)
    Assert-Relief ($result -eq '') "Rejected $($cmd.Type) — $result"
}
function Get-Relief([int]$n) {
    $cmd = $null
    $errorText = $game.PreviewReplenish(0,0,'guard',$n,[ref]$cmd)
    Assert-Relief ($errorText -eq '') "Preview $n — $errorText"
    $cmd
}
function Get-Roster { $game.PreviewReinforcements(0,0)[0] }
function Deploy-Team([string]$kind,[int]$size,[int]$x) {
    for($k=0;$k -lt $size;$k++){
        $game.SpawnUnit(0,$kind,[Vec2]::new($x + [math]::Floor($k/8),4+($k%8)*2))
    }
}

foreach($all in $false,$true) {
    $game=[FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{Mode='Base'; AiMask=0; InitialArmy=12})
    $s=$game.State
    $s.Units.Clear()
    $p=$s.Players[0];$p.Food=3000;$p.Metal=1000
    $camp=$s.Buildings[1]
    $second=[SimBuilding]@{Side=0;Kind='camp';Id='other';Pos=[Vec2]::new(5,28);Hp=500;MaxHp=500;Ready=$true}
    $s.Buildings.Add($second)
    $a=@(Deploy-Team guard 24 14)
    $b=@(Deploy-Team bow 16 11)
    $c=@(Deploy-Team cavalry 10 6) + @(Deploy-Team guard 2 4)
    $null=$game.SpawnUnit(1,'guard',$game.Home(1))
    Send-Relief ([SimCommand]@{ Type='Group';Slot=0;UnitIds=$a.Id })
    Send-Relief ([SimCommand]@{ Type='Group';Slot=1;UnitIds=$b.Id })
    Send-Relief ([SimCommand]@{ Type='Group';Slot=2;UnitIds=$c.Id })
    $game.Step()
    $a[0..5] | ForEach-Object { $_.Hp=0 }
    Send-Relief ([SimCommand]@{ Type='Guard'; UnitIds=$a[6..7].Id; Detach=$true })
    $sent=if($all){$c}else{$c[0..5]}
    Send-Relief ([SimCommand]@{ Type='Guard'; UnitIds=$sent.Id; Detach=$true })
    $game.Step()
    $r=Get-Roster
    Assert-Relief ($r.Active -eq 18 -and $r.Establishment -eq 24 -and $r.Needed -eq 6) 'wounded members are not vacancies'
    $one=Get-Relief 1
    Send-Relief $one
    Assert-Relief ($game.Submit(0,$one) -ne '') 'same-tick duplicate'
    $one.SupplyBuildings[0]='changed after submit'
    $game.Step()
    Assert-Relief ((Get-Roster).Training -eq 1) 'immutable pending ticket'
    $fill=$game.PreviewTransfer(0,0,2)
    if ($all) {
        Assert-Relief ($null -eq $fill) 'all deployed'
        $n=5
    } else {
        Assert-Relief ($fill.UnitIds.Length -eq 2 -and ($fill.UnitIds | Where-Object {$_ -notin $c[10..11].Id}).Count -eq 0) 'two guards only'
        $c[10].Detached=$true
        Assert-Relief ($game.Submit(0,$fill) -ne '') 'detachment changed after preview'
        $c[10].Detached=$false
        $c[10].TacticalTicket=7
        Assert-Relief ($game.Submit(0,$fill) -ne '') 'never borrow staged troops'
        $c[10].TacticalTicket=0
        $c[10].Order='Patrol'
        Assert-Relief ($game.Submit(0,$fill) -ne '') 'keep assigned patrol'
        $c[10].Order='Stop'
        Send-Relief $fill
        $game.Step()
        Assert-Relief ($s.Groups[0].Ids.Length -eq 20 -and $s.Groups[2].Ids.Length -eq 10) 'transfer once between groups'
        Assert-Relief ($a[8].Order -eq 'Stop' -and $b[0].Order -eq 'Stop' -and $c[10].Order -eq 'Guard') 'only reserves move'
        Assert-Relief ($game.Submit(0,$fill) -ne '') 'refuse stale transfer'
        $n=3
    }
    $quote=Get-Relief $n
    Assert-Relief (($quote.SupplyBuildings|Sort-Object -Unique).Count -eq 2) 'split across two barracks'
    $second.Hp=0
    Assert-Relief ($game.Submit(0,$quote) -ne '') 'destroyed producer invalidates plan'
    $second.Hp=500
    $p.Food=$n*80-1
    Assert-Relief ($game.Submit(0,$quote) -ne '' -and (Get-Roster).Training -eq 1) 'check aggregate cost'
    # Isolate the purchase from this tick's normal upkeep and income.
    $p.Food=800;$p.FoodCarry=0;$p.SupplyCarry=0
    Send-Relief $quote
    $game.Step()
    Assert-Relief ($p.Food -eq 800-$n*80) '240 versus 400'
    $r=Get-Roster
    Assert-Relief ($r.Training -eq ($n+1) -and $r.Needed -eq 0) 'tagged queues cover exact vacancies'
    Assert-Relief ($game.Submit(0,$quote) -ne '') 'stale order after payment'
    $host2=[FordGameHost]::new()
    $host2.Restore($s)
    Assert-Relief ($host2.PreviewReinforcements(0,0)[0].Training -eq $n+1) 'restored orders remain bound'
    # Advance just the head of each queue to test waiting and rendezvous.
    foreach ($site in $camp,$second) { $site.Queue[0].WorkSeconds=.02 }
    $game.Step()
    $r=Get-Roster
    Assert-Relief ($r.Waiting -eq 2 -and $r.Needed -eq 0 -and $r.Training -eq $n-1) 'arrivals counted once'
    $meet=$game.PreviewTransfer(0,0,-1)
    Assert-Relief ($meet.UnitIds.Length -eq 2) 'ready to pick up'
    Send-Relief $meet
    $game.Step()
    $r=Get-Roster
    Assert-Relief ($r.Waiting -eq 0 -and $r.Active -eq 24-($n-1) -and $r.Needed -eq 0) 'rendezvous only on confirmation'
    $q=$camp.Queue[0]
    Send-Relief ([SimCommand]@{Type='Cancel'; BuildingId=$camp.Id;OrderId=$q.Id})
    $game.Step()
    Assert-Relief ((Get-Roster).Needed -eq 1) 'cancel releases one vacancy'
    $s.Config.Front=$true
    $blocked=$null
    Assert-Relief ($game.PreviewReplenish(0,0,'guard',1,[ref]$blocked) -ne '') 'no production in front'
    $s.Config.Front=$false
    $before = Get-Roster
    Send-Relief ([SimCommand]@{Type='Group'; Slot=0; UnitIds=$b[0..1].Id; Append=$true})
    $game.Step()
    Assert-Relief ((Get-Roster).Training -eq $before.Training -and (Get-Roster).Needed -eq $before.Needed -and
        $game.PreviewReinforcements(0,0)[1].Active -eq 2) 'append retains paid orders and vacancies'
    Send-Relief ([SimCommand]@{Type='Group'; Slot=0; UnitIds=$b[0..2].Id})
    $game.Step()
    Assert-Relief ($s.Groups.Where({$_.Slot -eq 1})[0].Ids.Length -eq 13 -and
        !(($camp.Queue+$second.Queue).Where({$_.ReliefGroup -ne 0}).Count)) 'recomposition releases old reservations and removes duplicates'
    Assert-Relief (!$a[6].Detached -and $a[6].Order -eq 'Guard') 'former members retain prior order'
    $b[0..2] | ForEach-Object { $_.Hp=0 }
    $game.Step()
    Assert-Relief ((Get-Roster).Active -eq 0 -and (Get-Roster).Needed -eq 3) 'wiped roster retained'
}
# Positions follow the remaining formation, not a retreating detached member.
$game.CreateMatch([MatchConfig]@{Mode='Base';AiMask=0;InitialArmy=12})
$s=$game.State
$s.Units.Clear()
$a=@(Deploy-Team guard 3 13)
$b=@(Deploy-Team guard 1 4)
$null=$game.SpawnUnit(1,'guard',$game.Home(1))
Send-Relief ([SimCommand]@{Type='Group';Slot=0;UnitIds=$a.Id})
Send-Relief ([SimCommand]@{Type='Group';Slot=2;UnitIds=$b.Id})
$game.Step()
$a[1].Hp=0
$game.Step()
$first=$game.PreviewTransfer(0,0,2)
Send-Relief ([SimCommand]@{Type='Tactics';Kind='shift';UnitIds=$a[0,2].Id;Points=@([Vec2]::new(16,6))})
$game.Step()
$next=$game.PreviewTransfer(0,0,2)
Assert-Relief ($first.Points[0].X -eq 13 -and $next.Points[0].X -eq 16) 'gap follows translated line'
Assert-Relief ($game.Submit(0,$first) -ne '') 'stale positions rejected'
$s.Config.Front=$true
Send-Relief $next
$game.Step()
Assert-Relief ((Get-Roster).Active -eq 3) 'front can transfer an existing reserve'

# Guest shift and fill can both pass the initial check before either executes.
# Also exercise a fresh host whose per-tick troop index has not been built yet.
foreach ($restore in $false,$true) {
    $game.CreateMatch([MatchConfig]@{Mode='Base';AiMask=0;InitialArmy=12})
    $s=$game.State
    $s.Units.Clear()
    $line=@(4,6,8 | ForEach-Object { $game.SpawnUnit(1,'guard',[Vec2]::new(13,$_)) })
    $reserve=$game.SpawnUnit(1,'guard',[Vec2]::new(4,6))
    $null=$game.SpawnUnit(0,'guard',[Vec2]::new(7,40))
    Assert-Relief ($game.SubmitGuest([SimCommand]@{Type='Group';Slot=0;UnitIds=$line.Id}) -eq '') 'guest line'
    Assert-Relief ($game.SubmitGuest([SimCommand]@{Type='Group';Slot=2;UnitIds=@($reserve.Id)}) -eq '') 'guest reserve'
    $game.Step()
    $line[1].Hp=0
    $game.Step()
    $old=$game.PreviewTransfer(1,0,2)
    Assert-Relief ($old.Points[0].Equals([Vec2]::new(13,6))) 'guest original gap'
    $shift=[SimCommand]@{Type='Tactics';Kind='shift';UnitIds=$line[0,2].Id;Points=@([Vec2]::new(16,6))}
    Assert-Relief ($game.SubmitGuest($shift) -eq '' -and $game.SubmitGuest($old) -eq '') 'guest same-tick orders queued'
    if ($restore) {
        $game=[FordGameHost]::new()
        $game.Restore($s)
    }
    $game.Step()
    Assert-Relief ($reserve.Order -eq 'Stop' -and $game.PreviewReinforcements(1,2)[0].Active -eq 1 -and
        $s.Events.Where({$_.Side -eq 1 -and $_.Code -eq 'rejected'}).Count -eq 1) 'stale fill must leave reserve in place'
    $fresh=$game.PreviewTransfer(1,0,2)
    Assert-Relief ($fresh.Points[0].Equals([Vec2]::new(16,6))) 'guest vacancy shifted exactly once'
    Assert-Relief ($game.SubmitGuest($fresh) -eq '') 'guest reconfirmed at new gap'
    for ($i=0;$i -lt 160;$i++) { $game.Step() }
    Assert-Relief ([Vec2]::Distance($reserve.Pos,[Vec2]::new(16,6)) -lt .5 -and
        [Vec2]::Distance($line[0].Pos,[Vec2]::new(16,4)) -lt .5 -and
        [Vec2]::Distance($line[2].Pos,[Vec2]::new(16,8)) -lt .5) 'guest line reunited at shifted positions'
}
Write-Host 'PASS reinforcements: detachment, 46 survivors, reserve transfers, 240/400, multi-camp planning, stale orders, arrivals, cancellation, regrouping and same-tick guest shift'
