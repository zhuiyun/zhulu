# Exercise the actual host and simulation with deterministic, isolated fixtures.
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName
function New-TacticalMatch([int]$side=0) {
    $script:orderSide=$side
    $initial=if ($side) { 12 } else { 0 }
    $script:game = [FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{ Mode='Base'; Map='River'; AiMask=0; InitialArmy=$initial; Seed=2718 })
    $script:s = $game.State
    $s.Units.Clear()
}
function Point($x,$y) { [Vec2]::new($x,$y) }
function Fighter($kind,$x,$y) { $game.SpawnUnit($orderSide,$kind,(Point $x $y)) }
function Ticks($n) { for($i=0; $i -lt $n; $i++) { $game.Step() } }
function Require($condition,$why) { if(!$condition) { throw "兵团指挥失败 · $why" } }
function Submit-Tactic($cmd) {
    if ($orderSide) { $game.SubmitGuest([SimCommand]$cmd) } else { $game.Submit(0,[SimCommand]$cmd) }
}
function Send-Tactic($cmd) {
    $err=Submit-Tactic $cmd
    if($err){ throw "指令 $($cmd.Kind) 未接收 · $err" }
    Ticks 1
}

New-TacticalMatch
$shield=Fighter guard 6 3
$bow=Fighter bow 4 3
$shield.Facing=1.37
$bow.Facing=-.6
$shift=[SimCommand]@{ Type='Tactics'; Kind='shift'; UnitIds=@($bow.Id,$shield.Id); Points=@((Point 5 7)) }
[Vec2[]]$slots=@()
Require (!$game.PreviewTactic(0,$shift,[ref]$slots) -and $slots.Length -eq 2) '平移预览'
Require ($shield.Order -eq 'Stop' -and $s.PendingOrders.Count -eq 0) '预览没有下令'
Send-Tactic $shift
Ticks 90
Require ($shield.Pos.Equals((Point 6 7)) -and $bow.Pos.Equals((Point 4 7))) '平移后人员与站位'
Require ($shield.Facing -eq 1.37 -and $bow.Facing -eq -.6) '到位后朝向不变'
$shift.Points=@((Point 0 7))
Require ($game.Submit(0,$shift).Length -gt 0 -and $s.PendingOrders.Count -eq 0) '边缘位置不可站立'
$shift.UnitIds=@($shield.Id, $shield.Id)
Require ($game.Submit(0,$shift).Length -gt 0) '拒绝重复编号'
Write-Host 'PASS 横移 · 预览不下令、保持阵型和朝向、无效站位'

New-TacticalMatch
$ram=Fighter ram 6 3
$a=Fighter guard 8 3
$b=Fighter guard 11 3
$c=Fighter guard 8 7
$order=$game.PreviewPassage(0,$ram.Id,(Point 16 3))
Require ($order.UnitIds.Length -eq 3) '避免把两翼卷入'
$b.Order='Guard'
Require ($game.Submit(0,$order).Length -gt 0 -and $a.Order -eq 'Stop') '不得调走锁定守兵'
$b.Order='Stop'
Send-Tactic $order
Require ($ram.Pos.X -eq 6 -and $a.Order -eq 'Move') '先让行后发车'
Ticks 10
$passage=$ram.TacticalTicket
Send-Tactic @{ Type='Stop'; UnitIds=@($b.Id) }
Send-Tactic @{ Type='Undo' }
Require ($passage -gt 0 -and $b.TacticalTicket -eq $passage -and $s.TacticalWaits.Count -eq 1) '开道未结束时撤销可归队'
Ticks 18
Require ($ram.Pos.X -gt 6 -and $c.Pos.Equals((Point 8 7))) '通道开放再通过'
Send-Tactic @{ Type='Move'; UnitIds=@($b.Id); Points=@((Point 10 9)) }
Ticks 180
Require ($ram.Pos.Equals((Point 16 3)) -and $a.Pos.Equals((Point 8 3))) "冲车到位，帮手归位 $($ram.Pos) $($a.Pos)"
Require ($b.Pos.Equals((Point 10 9)) -and $s.TacticalWaits.Count -eq 0) '手动改令不拉回'
Write-Host 'PASS 开道 · 避免调走守兵、先让后行、回位、手动优先'

New-TacticalMatch
$row=$game.Map.BridgeRows[0]
$front=@(Fighter guard 16 ($row-1); Fighter guard 16 ($row+1); Fighter bow 14 ($row-1); Fighter bow 14 ($row+1))
$line=[SimCommand]@{ Type='Move'; Kind='deploy-line'; UnitIds=$front.Id; Points=@((Point 38 $row))
    HasFacing=$true; FormationLine=@((Point 38 ($row-1.3)), (Point 38 ($row+1.3))) }
Send-Tactic $line
foreach($u in $front) { Require ($u.CrossingOrder -and $u.Waypoints.Count -eq 3) '进桥、出桥、展开三个目标' }
Ticks 340
foreach($u in $front) { Require ($u.Pos.X -gt 33 -and !$u.CrossingOrder) "没有顺利过桥 $($u.Pos)" }
Require ($front[0].Pos.X -gt $front[2].Pos.X) '盾前弓后'
Write-Host 'PASS 过桥 · 走向桥头、收窄、对岸展开'

foreach ($side in 0,1) {
    New-TacticalMatch $side
    $units=@(Fighter guard 5 3; Fighter guard 5 8; Fighter bow 5 12)
    for($j=0;$j -lt 3;$j++){Send-Tactic @{Type='Group';Slot=$j;UnitIds=@($units[$j].Id)}}
    $stages=@((Point 6 3),(Point 16 3),(Point 6 8),(Point 16 8),(Point 19 12),(Point 20 12))
    Send-Tactic @{Type='Tactics';Kind='sync';Slot=7;UnitIds=$units.Id;Points=$stages}
    $ticket=$units[0].TacticalTicket
    Require ($ticket -gt 0) '联攻指定批次'
    Ticks 20
    $attack=[SimCommand]@{Type='Tactics';Kind='strike';Slot=7;UnitIds=$units.Id;Points=@();OrderId=$ticket}
    Require ((Submit-Tactic $attack).Length -gt 0) '未到齐不自动出击'
    $attack.Slot=3
    $attack.UnitIds=$units[0,1].Id
    Send-Tactic $attack
    Require ($units[0].Order -eq 'Advance' -and $units[1].Order -eq 'Advance' -and $units[2].Order -eq 'Move') '仅两路先行'
    Send-Tactic @{Type='Undo'}
    if ($side) {
        $view=$game.GuestView()
        Require ([FordGameHost]::ValidGuestView($view,$s.Config,0) -and !$view.PreviousOrders.Count) '访客可见己方联攻但不接收撤销快照'
    }
    for($j=0;$j -lt 3;$j++){
        $unit=$units[$j]
        Require ($unit.TacticalTicket -eq $ticket -and $unit.RallyWing -eq $j+1 -and
            $unit.RallyTarget.Equals($stages[2*$j+1])) '撤销出击保留原批次、分路和进攻目标'
    }
    Require ($units[0].Order -eq 'Guard' -and $units[1].Order -eq 'Guard' -and $units[2].Order -eq 'Move') '撤销不干扰未出发的第三路'
    Send-Tactic $attack
    Require ($units[0].Order -eq 'Advance' -and $units[1].Order -eq 'Advance') '撤销后仍可按原计划出击'
    Send-Tactic @{Type='Tactics';Kind='adjust';Slot=4;UnitIds=@($units[2].Id);Points=@((Point 9 13));OrderId=$ticket}
    Ticks 80
    Require ($units[2].Order -eq 'Guard' -and $units[2].Pos.Equals((Point 9 13))) '改道后守住等待点'
    Require ((Submit-Tactic $attack).Length -gt 0) '不重复出击'
    Write-Host "PASS 三路联攻 阵营 $side · 未到不打、两路先攻、撤销再出击、另一队可改路"
}

New-TacticalMatch
$boat=Fighter gunboat 27 6
$army=Fighter guard 8 3
$wet=$game.Map.SnapToLand((Point 27 11),'Boat',0)
Send-Tactic @{Type='Tactics';Kind='water';Slot=0;UnitIds=@($boat.Id,$army.Id);Points=@($wet,(Point 16 3))}
Send-Tactic @{Type='Stop';UnitIds=@($army.Id)}
Require (!$s.TacticalWaits.Count) '陆军改令中止协同'
Send-Tactic @{Type='Undo'}
Require (!$army.TacticalTicket -and $army.Order -eq 'Guard') '水陆依赖已结束，撤销只恢复原地待命'
Ticks 100
Require ($army.Pos.X -eq 8 -and !$army.TacticalTicket) '避免事后擅自进攻'

foreach($sink in $false,$true) {
    New-TacticalMatch
    $boat=Fighter gunboat 27 6
    $army=Fighter guard 8 3
    $water=[SimCommand]@{Type='Tactics';Kind='water';Slot=0;UnitIds=@($boat.Id,$army.Id)
                            Points=@((Point 57 11),(Point 16 3))}
    Require ($game.Submit(0,$water).Length -gt 0) '拒绝跨河道伪目标'
    $wet=$game.Map.SnapToLand((Point 27 11),'Boat',0)
    $water.Points[0]=$wet
    Send-Tactic $water
    Require ($army.Order -eq 'Guard' -and $army.Pos.X -eq 8) '水师到达前陆军原地等待'
    if($sink){$boat.Hp=0}
    $game.Restore($s)
    Ticks 240
    Require ($s.TacticalWaits.Count -eq 0) '清除已完成或已中止依赖'
    if($sink){ Require ($army.Pos.X -eq 8) '损失水师禁止擅自进攻' }
    else { Require ($army.Pos.X -eq 16 -and $boat.Pos.Equals($wet)) '水陆先后抵达' }
}
Write-Host 'PASS 水陆分令 · 不跨河、等待全队、损失后不误攻、恢复状态'

# The first row of deployed soldiers must not trap approaching rear ranks.
foreach($n in 40,60) {
    New-TacticalMatch
    $row=$game.Map.BridgeRows[1]
    $front=@(for ($j=0;$j -lt $n;$j++){
        $kind=if($j -lt $n*.6){'guard'}else{'bow'}
        Fighter $kind (19-1.42*[math]::floor($j/8)) ($row+($j%8-3.5)*1.35)
    })
    Send-Tactic @{ Type='Move'; Kind='deploy-line'; UnitIds=$front.Id; Points=@((Point 40 $row))
        HasFacing=$true; FormationLine=@((Point 40 ($row-6)), (Point 40 ($row+6))) }
    Ticks 700
    foreach($u in $front){
        Require ($u.Pos.X -gt 32 -and $u.Order -eq 'Stop' -and !$u.CrossingOrder) "$n 人过桥后未完成展开 $($u.Id)"
    }
    Write-Host "PASS $n 人混合兵团 · 无敌方干扰的桥梁通行和展开"
}

# A blocked exit stops the rear ranks outside the crossing. Removing the
# obstruction, rather than re-issuing a march, should resume the same order.
New-TacticalMatch
$row=$game.Map.BridgeRows[0]
$queue=@(Fighter guard 20 ($row-1); Fighter guard 20 $row; Fighter guard 20 ($row+1))
$barrier=Fighter guard 31 $row
Send-Tactic @{ Type='Move'; Kind='deploy-line'; UnitIds=$queue.Id; Points=@((Point 38 $row))
    FormationLine=@((Point 38 ($row-2)), (Point 38 ($row+2))) }
Ticks 85
Require (@($s.Events | Where-Object Code -eq 'blocked').Count -eq 1) '桥口堵塞提示需合并'
foreach ($u in $queue) { Require ($u.Pos.X -le 24) '桥口堵塞后队应当等待' }
Send-Tactic @{Type='Stop';UnitIds=$queue.Id}
Send-Tactic @{Type='Undo'}
Ticks 20
foreach ($u in $queue) { Require ($u.CrossingOrder -and $u.WaypointIndex -eq 1 -and $u.Pos.X -le 24) '撤销停止后仍应等待对岸清空' }
$barrier.Hp=0
Ticks 230
foreach ($u in $queue) { Require ($u.Pos.X -gt 33 -and $u.Order -eq 'Stop') '桥口腾空继续前进' }
Write-Host 'PASS 桥口堵塞 · 等待、提示合并、解除后恢复前进'
