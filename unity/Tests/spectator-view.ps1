# pwsh -NoProfile -File unity/Tests/spectator-view.ps1
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    $root = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
    Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName -CompilerOptions '/langversion:9'
}
function Assert-View([bool]$ok, [string]$why) {
    if (!$ok) { throw "Spectator view regression — $why" }
}
function Read-Frame([SimState]$frame) {
    # Unity's JsonUtility excludes [NonSerialized]. PowerShell includes the
    # field, so explicitly remove it before binding to the negotiated channel.
    $json = ConvertTo-Json $frame -Depth 30 -Compress
    $body = ConvertFrom-Json $json -AsHashtable
    $body.Remove('SpectatorMask')
    return [SimState]$body
}
$hostGame = [FordGameHost]::new()
$display = [FordGameHost]::new()
$cases = 0
foreach ($mode in [Enum]::GetValues([MatchMode])) {
    foreach ($map in [Enum]::GetValues([MapKind])) {
        foreach ($ai in 0,3) {
            $room = [MatchConfig]@{Map=$map; Mode=$mode; AiMask=$ai; Seed=73; Defender=0;
                Era=$(if ($ai) {'Industry'} else {'Kingdom'})}
            $hostGame.CreateMatch($room)
            Assert-View ([FordGameHost]::ValidSpectatorRoom($room)) "room $mode / $map / AI $ai"
            Assert-View ([FordGameHost]::ValidRoom($room) -eq ($ai -eq 0)) 'guest room policy changed'
            foreach ($side in -1,0,1) {
                $frame = $hostGame.SpectatorView($side)
                Assert-View ([FordGameHost]::ValidSpectatorView($frame,$room,0,$side)) "initial frame $mode/$map/$side"
                Assert-View (![FordGameHost]::ValidGuestView($frame,$room,0)) 'observer became player'
                $display.Restore($frame)
                Assert-View (!$display.SpectatorView(-1)) 'projected observer rebroadcast'
                foreach ($team in 0,1) {
                    $allowed = $side -eq -1 -or $team -eq $side
                    $base = $hostGame.Home($team)
                    Assert-View ($display.IsVisible($team,$base) -eq $allowed -and
                        $display.IsExplored($team,$base) -eq $allowed) 'side changed but old fog remained'
                    Assert-View (($frame.Players[$team].Food -gt 0) -eq $allowed) 'private resource projection'
                }
                $cases++
            }
        }
    }
}
# Keep the 400-unit exhibition out of player rooms. Verify both large
# wire frames and the restricted view during actual contact.
$grand = [FordGameHost]::GrandBattle()
Assert-View ([FordGameHost]::ValidSpectatorRoom($grand)) 'grand battle not accepted'
$grand.AiMask = 0
Assert-View (![FordGameHost]::ValidRoom($grand) -and ![FordGameHost]::ValidSpectatorRoom($grand)) 'large player lobby accepted'
$grand.AiMask = 3
$grand.InitialArmy = 201
Assert-View (![FordGameHost]::ValidSpectatorRoom($grand)) 'unsupported exhibition size'
$grand = [FordGameHost]::GrandBattle()
$hostGame.CreateMatch($grand)
foreach ($team in 0,1) {
    Assert-View ($hostGame.State.Units.Where({$_.Side -eq $team}).Count -eq 200) 'grand battle opening size'
}
foreach ($tick in 0,405) {
    while ($hostGame.State.Tick -lt $tick -and $hostGame.State.Winner -eq -2) { $hostGame.Step() }
    $s = $hostGame.State
    Assert-View ($s.Tick -eq $tick -and ($tick -eq 0 -or $s.Units.Where({$_.Engaged}).Count -ge 80)) 'grand battle contact'
    foreach ($side in -1,0,1) {
        $frame = Read-Frame ($hostGame.SpectatorView($side))
        Assert-View ([FordGameHost]::ValidSpectatorView($frame,$grand,0,$side)) "grand battle round trip $tick/$side"
        if ($side -eq -1) { Assert-View ($frame.Units.Count -eq $s.Units.Count) 'missing grand battle units' }
        $display.Restore($frame)
    }
}

foreach ($bad in 1,2,4,-1) {
    $room = [MatchConfig]@{AiMask=$bad;LayoutVersion=2}
    Assert-View (![FordGameHost]::ValidSpectatorRoom($room)) "unexpected AI mask $bad"
}
$room = [MatchConfig]@{AiMask=0;LayoutVersion=2;Front=$true}
Assert-View (![FordGameHost]::ValidSpectatorRoom($room)) 'front battle directly observed'
$room.Front = $false
Assert-View (![FordGameHost]::SameSpectatorRoom($room,[MatchConfig]@{AiMask=3; LayoutVersion=2})) 'AI swapped mid-match'
$room.Factions = @('长原','长原')
Assert-View (![FordGameHost]::ValidSpectatorRoom($room)) 'duplicate factions'
Assert-View (!$hostGame.SpectatorView(-2) -and !$hostGame.SpectatorView(2)) 'invalid perspective'

foreach ($side in 0,1) {
    $other = 1 - $side
    $room = [MatchConfig]@{Mode='Lords';AiMask=0;Seed=4111}
    $hostGame.CreateMatch($room)
    $s = $hostGame.State
    $s.Tick = 100
    $ownBase = $hostGame.Home($side)
    $fog = $hostGame.Home($other)
    $friendly = $s.Units.Where({$_.Side -eq $side})[0]
    $enemy = $s.Units.Where({$_.Side -eq $other})[0]
    $seen = $hostGame.SpawnUnit($other,'bow',$ownBase)
    $s.Players[$other].Techs.Add('care')
    $s.Players[$other].Food = 555
    $s.Players[$other].Metal = 214
    $s.Players[$other].Level = 3
    $s.Players[$side].SupplyDebt = 9
    $s.Players[$side].ResearchKind = 'care'
    $s.PendingOrders.Add([OrderedCommand]@{Side=$side;Command=[SimCommand]@{Type='Build';Kind='trap'}})
    $s.CommandLog.Add([OrderedCommand]@{Side=$other;Command=[SimCommand]@{Type='Train';Kind='bow'}})
    $s.Groups.Add([SimGroup]@{Side=$side;Slot=1;Ids=@($friendly.Id)})
    $s.PreviousOrders.Add([MarchSnapshot]@{Id=$seen.Id;Side=$other;LastSeen=$fog})
    $s.AiMemory.Add([SimContact]@{Id=$enemy.Id;Side=$side;Pos=$fog})
    $s.TrailUntil = @(1,2,3)
    $s.Points[1].Progress = 60
    $s.Points[1].Owner = $other
    $s.Points[1].Challenger = $side
    $s.Points[1].FlagSide = $other
    $s.Points[1].FlagUntil = 120
    $s.Carts.Add([SimCart]@{Pos=$fog;Id=3;Owner=$side;Lane=2})
    $s.Carts.Add([SimCart]@{Pos=$ownBase;Id=4;Owner=$other;Lane=2})
    foreach ($unit in $friendly,$seen) {
        $unit.Order = 'Focus'
        $unit.Route.Add($fog)
        $unit.Waypoints.Add($fog)
        $unit.TargetId = $enemy.Id
        $unit.EnemyId = $enemy.Id
        $unit.TargetBuildingId = 'secret'
        $unit.LastSeen = $fog
        $unit.AttackPoint = $fog
        $unit.FiredAt = 99
        $unit.Post = $fog
        $unit.ResourceId = 99
        $unit.BuildSite = 'secret'
    }
    $friendly.Work = 'build'
    $friendly.BuildSite = 'snare2'
    $gate = [SimBuilding]@{Id='gate';Kind='gate';Side=$other;Pos=$ownBase;Hp=420;MaxHp=600;
        Ready=$true;QuarterTurns=2;GateLocked=$true;HasRally=$true;Rally=$fog}
    $gate.WaitingWorkers.Add($enemy.Id)
    $gate.Queue.Add([SimProduction]@{Kind='bow';Site=2})
    $s.Buildings.Add($gate)
    $s.Buildings.Add([SimBuilding]@{Id='snare';Kind='trap';Side=$other;Pos=$ownBase;Hp=20;MaxHp=20;Ready=$true})
    $s.Buildings.Add([SimBuilding]@{Id='snare2';Kind='trap';Side=$side;Pos=$fog;Hp=20;MaxHp=20;Ready=$true})
    $s.Ruins.Add([SimRuin]@{Id='r1';Kind='camp';Pos=$fog;Side=$side;Level=1;Tick=92})
    $s.Ruins.Add([SimRuin]@{Id='r2';Kind='farm';Pos=$ownBase;Side=$other;Level=2;Tick=93})
    $hostGame.Emit($other,'trained','enemy private',$ownBase)
    $hostGame.Emit($side,'rejected','order',$ownBase)
    $hostGame.Emit($side,'built','陷阱建成',$ownBase)
    $hostGame.Emit($side,'built','private site',$fog)
    $hostGame.Emit(-1,'trade','hidden cart',$fog)
    $hostGame.Emit(-1,'trade','public cart',$ownBase)
    $hostGame.Emit($side,'trained','visible recruitment',$ownBase)
    $hostGame.RefreshVision()
    $before = ConvertTo-Json $s -Depth 30 -Compress
    $v = Read-Frame ($hostGame.SpectatorView($side))
    Assert-View ($v.SpectatorMask -eq 0) 'channel tag accidentally trusted'
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$other) -and
        ![FordGameHost]::ValidSpectatorView($v,$room,0,-1)) 'restricted frame accepted under wrong perspective'
    Assert-View ([FordGameHost]::ValidSpectatorView($v,$room,100,$side)) 'wire round-trip'
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,101,$side)) 'stale frame accepted'
    $display.Restore($v)
    Assert-View (!$display.IsVisible($other,$ownBase) -and !$display.IsExplored($other,$ownBase) -and
        !$display.IsVisible($side,$fog)) 'enemy or trap supplied hidden sight'
    Assert-View ($v.Units.Id -contains $seen.Id -and $v.Units.Id -notcontains $enemy.Id -and
        $v.Buildings.Kind -notcontains 'trap' -and $v.Ruins.Count -eq 1 -and $v.Ruins[0].Id -eq 'r2' -and
        $v.Carts.Count -eq 1 -and $v.Carts[0].Id -eq 4 -and $v.Carts[0].Lane -eq 0) 'fog leak'
    Assert-View ($v.Players[$side].SupplyDebt -eq 9 -and !$v.Players[$side].ResearchKind -and
        $v.Players[$other].Level -eq 1 -and !$v.Players[$other].Techs.Count -and
        !$v.Players[$other].Food -and !$v.Players[$other].Metal) 'private economy'
    Assert-View ($v.Points[1].Owner -eq $other -and !$v.Points[1].Progress -and
        $v.Points[1].FlagSide -eq -1 -and $v.Points[1].Challenger -eq -1) 'unseen objective detail'
    Assert-View (($v.Events.Text -join ',') -eq 'public cart,visible recruitment' -and
        !$display.SpectatorEventVisible($v.Events[0],-1) -and $display.SpectatorEventVisible($v.Events[0],$side)) 'event filter'
    Assert-View (!$v.Units.Where({$_.Id -eq $friendly.Id})[0].Work) 'trap construction disclosed'
    Assert-View (!$v.CommandLog.Count -and !$v.PendingOrders.Count -and !$v.PreviousOrders.Count -and
        !$v.AiMemory.Count -and !$v.Groups.Count -and !$v.TrailUntil) 'private orders'
    $publicGate = $v.Buildings.Where({$_.Id -eq 'gate'})[0]
    Assert-View (!$publicGate.Queue.Count -and !$publicGate.WaitingWorkers.Count -and !$publicGate.HasRally -and
        $publicGate.GateLocked -and $publicGate.QuarterTurns -eq 2 -and $publicGate.Hp -eq 420) 'public gate'
    foreach ($u in $v.Units) {
        Assert-View (!$u.FiredAt -and !$u.AttackPoint.X -and !$u.AttackPoint.Y -and $u.TargetId -eq -1 -and
            !$u.Route.Count -and !$u.Waypoints.Count -and !$u.TargetBuildingId -and !$u.ResourceId -and
            !$u.BuildSite -and $u.Order -eq 'Stop') 'attack or order leaked'
    }
    $full = $hostGame.SpectatorView(-1)
    Assert-View ([FordGameHost]::ValidSpectatorView($full,$room,100,-1) -and
        $full.Players[$other].Food -eq 555 -and $full.Players[$other].Metal -eq 214 -and
        $full.Units.Count -eq $s.Units.Count -and $full.Ruins.Count -eq 2 -and
        $full.Buildings.Kind -notcontains 'trap' -and $full.Events.Text -notcontains 'order' -and
        $full.Events.Text -notcontains '陷阱建成' -and !$full.Buildings.Where({$_.Id -eq 'gate'})[0].Queue.Count) 'full frame'
    $display.Restore($full)
    Assert-View ($display.IsVisible($other,$fog) -and $display.IsVisible($side,$ownBase)) 'full frame lost team fog'
    $full.Players[0].Metal = 0
    $full.Config.Factions[0] = 'changed'
    $full.Score[0]++
    $full.Events[0].Text = 'changed'
    $full.Buildings[0].Hp = 0
    $full.Units[0].Hp = 0
    $full.Resources[0].Left = 0
    $full.Ruins[0].Kind = 'changed'
    $full.Camps[0].Name = 'changed'
    $full.Carts[0].Owner = -1
    $full.Points[1].Progress = 0
    $full.ExploredBits[0] = -1
    Assert-View ((ConvertTo-Json $s -Depth 30 -Compress) -ceq $before) 'projection mutated authoritative match'

    $seen.AttackPoint = $friendly.Pos
    $v = $hostGame.SpectatorView($side)
    $shooter = $v.Units.Where({$_.Id -eq $seen.Id})[0]
    Assert-View ($shooter.FiredAt -eq 99 -and $shooter.AttackPoint.Equals($friendly.Pos)) 'visible attack lost'
    $shooter.Facing = [double]::NaN
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$side)) 'invalid facing accepted'
    $shooter.Facing = $seen.Facing
    $shooter.AttackPoint = $fog
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$side)) 'hidden projectile accepted'
    $shooter.AttackPoint = $friendly.Pos
    $v.Events[0].Pos = $fog
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$side)) 'hidden event accepted'
    $v.Events[0].Pos = $ownBase
    $v.Ruins[0].Pos = $fog
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$side)) 'hidden ruin accepted'
    $v.Ruins[0].Pos = $ownBase
    $v.Units[0].Route.Add($fog)
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$side)) 'route accepted'
    $v.Units[0].Route.Clear()
    $v.Config.Seed++
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$side)) 'changed map seed accepted'
    $v.Config.Seed--
    $v.Players[$other].Metal = 1
    Assert-View (![FordGameHost]::ValidSpectatorView($v,$room,0,$side)) 'hidden resource accepted'
}

# Drive a real AI-vs-AI match, then compare an identical run without a viewer.
# Never step the display host. Its only clock comes from validated snapshots.
$control = [FordGameHost]::new()
$room = [MatchConfig]@{AiMask=3;Seed=3461;Mode='Lords';Difficulty=2;InitialArmy=12}
$hostGame.CreateMatch($room)
$control.CreateMatch([MatchConfig]@{AiMask=3;Seed=3461;Mode='Lords';Difficulty=2;InitialArmy=12})
$s = $hostGame.State
$frames = 0
$previous = 0
while ($s.Winner -eq -2 -and $s.Tick -lt 18000) {
    $hostGame.Step()
    $control.Step()
    if ($s.Tick % 100 -ne 0 -and $s.Winner -eq -2) { continue }
    foreach ($side in -1,0,1) {
        $frame = $hostGame.SpectatorView($side)
        if ($s.Winner -ne -2) { $frame = Read-Frame $frame }
        Assert-View ([FordGameHost]::ValidSpectatorView($frame,$room,$previous,$side)) "AI tick $($s.Tick) side $side"
        $display.Restore($frame)
        Assert-View ($display.State.Tick -eq $s.Tick -and $display.State.Winner -eq $s.Winner -and
            $display.State.ResultReason -eq $s.ResultReason) 'result synchronization'
        $frames++
    }
    $previous = $s.Tick
}
Assert-View ($s.Winner -ne -2 -and $s.ResultReason -and $frames -gt 3) 'AI match did not finish'
Assert-View ((ConvertTo-Json $s -Depth 30 -Compress) -ceq
    (ConvertTo-Json $control.State -Depth 30 -Compress)) 'spectating changed the AI outcome'
Write-Output "PASS spectator projection: $cases lobby frames, bidirectional fog, read-only wire round trip, $frames AI frames, tick $($s.Tick) — $($s.ResultReason)"
