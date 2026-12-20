# pwsh -NoProfile -File unity/Tests/lan.ps1
# Real TCP on loopback only. No LAN discovery, Unity player or device required.
using namespace Zhulu.Presentation
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
$scripts = Join-Path $PSScriptRoot '../Assets/Scripts'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    $files = @(Get-ChildItem (Join-Path $scripts 'Simulation') -Recurse -Filter '*.cs' | ForEach-Object FullName)
    Add-Type -Path $files -CompilerOptions '/langversion:9'
}
if (-not ('Zhulu.Presentation.LanLink' -as [type])) {
    Add-Type -Path (Join-Path $scripts 'Presentation/Network/LanLink.cs') -CompilerOptions '/langversion:9'
}

function Assert-Lan([bool]$ok, [string]$reason) {
    if (-not $ok) { throw "LAN regression — $reason" }
}
function Wait-Lan([scriptblock]$condition, [string]$reason) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not (& $condition)) {
        if ($clock.ElapsedMilliseconds -ge 12000) {
            throw "$reason (timeout). Host $($server.Status) / guest $($guest.Status)"
        }
        Start-Sleep -Milliseconds 20
    }
}
function Receive-Frame([LanLink]$link, [switch]$Snapshot) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    [string]$payload = ''
    while ($clock.ElapsedMilliseconds -lt 8000) {
        if ($Snapshot) {
            $payload = $link.Latest()
            if ($payload) { return $payload }
        }
        elseif ($link.Read([ref]$payload)) { return $payload }
        Start-Sleep -Milliseconds 20
    }
    throw "Missing TCP frame ($($link.Status))"
}

# Use a typed field-only JSON round trip. Casting from a hashtable alone can
# hide missing public fields/array mappings in the new command payloads.
function Send-Deck([SimCommand]$cmd) {
    $body = [Text.Json.JsonSerializer]::Serialize($cmd, [SimCommand], $wireOptions)
    Assert-Lan ($guest.Send('C' + $body)) "send $($cmd.Type)"
    $packet = Receive-Frame $server
    Assert-Lan ($packet -ceq ('C' + $body)) "wire $($cmd.Type)"
    [Text.Json.JsonSerializer]::Deserialize($packet.Substring(1), [SimCommand], $wireOptions)
}

function Test-Deck {
    $wireOptions = [Text.Json.JsonSerializerOptions]::new()
    $wireOptions.IncludeFields = $true
    $wireOptions.IgnoreReadOnlyProperties = $true
    $battle = [FordGameHost]::new()
    $battle.CreateMatch([MatchConfig]@{Mode='Points';InitialArmy=12;AiMask=0})
    $st = $battle.State
    $guards = @($st.Units.Where({$_.Side -eq 1 -and $_.Kind -eq 'guard'}))
    $archer = $st.Units.Where({$_.Side -eq 1 -and $_.Kind -eq 'bow'})[0]
    $enemy = $st.Units[0]
    $ids = @($guards[0].Id, $guards[1].Id)
    $st.Players[1].Food = 900
    Assert-Lan ([int][CommandType]::Demolish -eq 25) 'legacy command ordinals changed'
    Assert-Lan ($battle.SubmitGuest([SimCommand]@{Type='Group';Slot=0;UnitIds=$ids}) -eq '') 'first guest roster'
    $battle.Step()
    $detach = Send-Deck ([SimCommand]@{Type='Guard';UnitIds=@($ids[0]);Detach=$true})
    Assert-Lan ($detach.Detach -and !$detach.Rejoin -and $battle.SubmitGuest($detach) -eq '') 'guest detachment'
    $detach.Rejoin = $true
    Assert-Lan ($battle.SubmitGuest($detach) -ne '') 'conflicting detachment flags accepted'
    $guards[1].Hp = 0
    $battle.Step()
    $balance = $battle.PreviewReinforcements(1,0)[0]
    Assert-Lan ($guards[0].Detached -and $balance.Active -eq 1 -and $balance.Needed -eq 1) 'detached guest charged twice'
    [SimCommand]$recruit = $null
    Assert-Lan ($battle.PreviewReplenish(1,0,'guard',1,[ref]$recruit) -eq '') 'replacement preview'
    $order = Send-Deck $recruit
    Assert-Lan ($order.RosterRevision -eq $recruit.RosterRevision -and $order.SupplyBuildings.Count -eq 1) 'missing order details'
    $order.SupplyBuildings[0] = $st.Buildings[0].Id
    Assert-Lan ($battle.SubmitGuest($order) -ne '') 'guest selected a host producer'
    $order.SupplyBuildings = @($recruit.SupplyBuildings[0])
    Assert-Lan ($battle.SubmitGuest($order) -eq '' -and $battle.SubmitGuest($order) -ne '') 'duplicate reservation'
    $battle.Step()
    Assert-Lan ($battle.SubmitGuest($order) -ne '') 'stale replacement accepted after execution'
    $projection = $battle.GuestView()
    $server.Publish([Text.Json.JsonSerializer]::Serialize($projection, [SimState], $wireOptions))
    $view = [Text.Json.JsonSerializer]::Deserialize((Receive-Frame $guest -Snapshot), [SimState], $wireOptions)
    Assert-Lan ([FordGameHost]::ValidGuestView($view,$st.Config,$st.Tick)) 'fresh deck snapshot rejected'
    $client = [FordGameHost]::new()
    $client.Restore($view)
    $balance = $client.PreviewReinforcements(1,0)[0]
    Assert-Lan ($view.Units.Where({$_.Detached}).Count -eq 1 -and $balance.Training -eq 1 -and
        $balance.Needed -eq 0) 'guest lost pending replacements or detached unit'
    $view.Groups[0].Roster[0].Holder = $enemy.Id
    Assert-Lan (![FordGameHost]::ValidGuestView($view,$st.Config,0)) 'invalid roster holder accepted'
    $join = Send-Deck ([SimCommand]@{Type='Guard';UnitIds=@($ids[0]);Rejoin=$true})
    Assert-Lan ($battle.SubmitGuest($join) -eq '') 'guest rejoin'
    $battle.Step()
    Assert-Lan (!$guards[0].Detached) 'rejoined unit still detached'
    # An arrival waits for its owner's explicit handoff. Reuse the actual
    # guest view when planning both the handoff and a transfer from reserves.
    $producer = $st.Buildings.Where({$_.Id -eq $order.SupplyBuildings[0]})[0]
    $producer.Queue[0].WorkSeconds = .02
    $battle.Step()
    $client.Restore($battle.GuestView())
    $receive = Send-Deck ($client.PreviewTransfer(1,0,-1))
    Assert-Lan ($receive.Type -eq 'Receive' -and $battle.SubmitGuest($receive) -eq '') 'guest arrival handoff'
    Assert-Lan ($battle.SubmitGuest([SimCommand]@{Type='Group';Slot=2;UnitIds=@($guards[2].Id)}) -eq '') 'guest reserves'
    $battle.Step()
    $guards[0].Hp = 0
    $battle.Step()
    $client.Restore($battle.GuestView())
    $fill = Send-Deck ($client.PreviewTransfer(1,0,2))
    Assert-Lan ($fill.Type -eq 'Reinforce' -and $battle.SubmitGuest($fill) -eq '') 'guest reserve transfer'
    $battle.Step()
    Assert-Lan ($battle.PreviewReinforcements(1,0)[0].Active -eq 2 -and
        [FordGameHost]::ValidGuestView($battle.GuestView(),$st.Config,0)) 'restored roster after two transfers'
    $duplicate = [SimCommand]@{Type='Tactics';Kind='shift';UnitIds=@($archer.Id,$archer.Id);Points=@($archer.Pos)}
    Assert-Lan ($battle.SubmitGuest($duplicate) -ne '') 'duplicate tactical IDs accepted'
    $shift = Send-Deck ([SimCommand]@{Type='Tactics';Kind='shift';UnitIds=@($archer.Id);Points=@($archer.Pos)})
    Assert-Lan ($battle.SubmitGuest($shift) -eq '') 'guest formation command rejected'
    $battle.Step()
    $pin = Send-Deck ([SimCommand]@{Type='PinFire';UnitIds=@($archer.Id);TargetId=$enemy.Id})
    $reason = $battle.SubmitGuest($pin)
    $pin.TargetId = 1000000
    Assert-Lan ($reason -ne '' -and $battle.SubmitGuest($pin) -eq $reason) 'hidden and absent pin targets distinguishable'
    $volley = Send-Deck ([SimCommand]@{Type='VolleyRetreat';UnitIds=@($archer.Id);Points=@($battle.Home(1))})
    Assert-Lan ($battle.SubmitGuest($volley) -eq '') 'guest volley retreat'
    $battle.Step()
    $enemy.Pos = $archer.Pos
    $enemy.Detached = $enemy.CrossingOrder = $true
    $enemy.ReliefGroup = 1
    $enemy.TacticalTicket = $st.LastTacticalTicket[0] = 8
    $enemy.RallyWing = 2
    $enemy.RallyTarget = $battle.Home(0)
    $st.TacticalWaits.Add([TacticalWait]@{Side=0;Ticket=8})
    $battle.RefreshVision()
    $projection = $battle.GuestView()
    $public = $projection.Units.Where({$_.Id -eq $enemy.Id})[0]
    Assert-Lan ($null -ne $public -and !$public.Detached -and !$public.ReliefGroup -and !$public.CrossingOrder -and
        !$public.RallyWing -and !$public.TacticalTicket -and !$projection.LastTacticalTicket[0] -and
        !$projection.TacticalWaits.Count -and [FordGameHost]::ValidGuestView($projection,$st.Config,0)) 'opponent tactical state leaked'
    $public.Detached = $true
    Assert-Lan (![FordGameHost]::ValidGuestView($projection,$st.Config,0)) 'private opponent tag accepted'
    $watch = $battle.SpectatorView(-1)
    Assert-Lan ([FordGameHost]::ValidSpectatorView($watch,$st.Config,0,-1)) 'spectator projection leaked private orders'
    $watch.Units.Where({$_.Id -eq $archer.Id})[0].ReliefGroup = 1
    Assert-Lan (![FordGameHost]::ValidSpectatorView($watch,$st.Config,0,-1)) 'private spectator tag accepted'
}

$loopback = '127.0.0.1'
$code = [string](Get-Random -Minimum 100000 -Maximum 1000000)
$server = $guest = $denied = $other = $null
try {
    Assert-Lan ([LanLink]::Protocol -eq 'ZL099') 'ruleset handshake'
    foreach ($mode in [Enum]::GetValues([MatchMode])) {
        foreach ($map in [Enum]::GetValues([MapKind])) {
            $check = [FordGameHost]::new()
            $check.CreateMatch([MatchConfig]@{Mode=$mode;Map=$map;Defender=0;AiMask=0})
            $preview = $check.GuestView()
            Assert-Lan ([FordGameHost]::ValidGuestView($preview,$check.State.Config,0)) "initial room $mode/$map"
        }
    }
    $invalidRoom = [MatchConfig]@{Mode='Quick';AiMask=0;LayoutVersion=2}
    Assert-Lan ([FordGameHost]::ValidRoom($invalidRoom)) 'valid quick room'
    $invalidRoom.LayoutVersion = 0
    Assert-Lan (![FordGameHost]::ValidRoom($invalidRoom)) 'old layout rejected'
    $invalidRoom.LayoutVersion = 2
    $invalidRoom.Map = [Enum]::ToObject([MapKind], [int]99)
    Assert-Lan (![FordGameHost]::ValidRoom($invalidRoom)) 'unknown map rejected'
    $invalidRoom.Map = 'Bay'
    $invalidRoom.Factions = @('长原')
    Assert-Lan (![FordGameHost]::ValidRoom($invalidRoom)) 'missing faction rejected'
    foreach ($invalid in '123','abcdef','1234567') {
        $bad = $null
        try { $bad = [LanLink]::new($false, $loopback, $invalid) }
        catch [ArgumentException] { continue }
        if ($bad) { $bad.Dispose() }
        throw "Invalid room code accepted"
    }
    $server = [LanLink]::new($true, $loopback, $code)
    Wait-Lan { $server.Status -like '等待*' -or $server.Status -like '网络不可用*' } 'start server'
    Assert-Lan ($server.Status -like '等待*') "port already in use or blocked — $($server.Status)"
    # The previous release cannot decode tactical orders or project the new roster.
    $old = [Net.Sockets.TcpClient]::new($loopback, [LanLink]::Port)
    try {
        $old.ReceiveTimeout = 4000
        $stream = $old.GetStream()
        $hello = [Text.Encoding]::UTF8.GetBytes("ZL085 $code " + [Guid]::NewGuid().ToString('N'))
        $size = [BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]$hello.Length))
        $stream.Write($size,0,$size.Length)
        $stream.Write($hello,0,$hello.Length)
        $reader = [IO.BinaryReader]::new($stream)
        $length = [Net.IPAddress]::NetworkToHostOrder($reader.ReadInt32())
        Assert-Lan ($length -eq 12 -and [Text.Encoding]::UTF8.GetString($reader.ReadBytes($length)) -eq '版本不同') 'legacy rules accepted'
        Assert-Lan (!$server.Online -and $server.Epoch -eq 0) 'old client entered the room'
    } finally { $old.Dispose() }
    $denied = [LanLink]::new($false, $loopback, '000000')
    Wait-Lan { $denied.Status -like '*房间码错误*' } 'wrong code must be rejected'
    Assert-Lan (-not $server.Online -and $server.Epoch -eq 0 -and -not $denied.Online) 'invalid handshake entered lobby'
    $denied.Dispose()
    $guest = [LanLink]::new($false, $loopback, $code)
    Wait-Lan { $server.Online -and $guest.Online } 'connect'
    Assert-Lan ($guest.Epoch -eq 1 -and $server.Epoch -eq 1) 'first connection counter'
    Assert-Lan (!$guest.Send('C' + ('兵' * 24000))) 'UTF-8 command limit'
    $game = [FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{ Mode='Lords'; Era='Kingdom'; AiMask=0 })
    $s = $game.State
    $room = 'M' + (ConvertTo-Json $s.Config -Compress)
    Assert-Lan ($server.Send($room)) 'host send room'
    Assert-Lan ((Receive-Frame $guest) -ceq $room) 'room UTF-8 round trip'
    Assert-Lan ($guest.Send('R') -and $server.Send('R')) 'send ready'
    Assert-Lan ((Receive-Frame $server) -eq 'R' -and (Receive-Frame $guest) -eq 'R') 'both ready'

    Test-Deck
    $worker = $s.Units | Where-Object Side -eq 1 | Select-Object -First 1
    $hidden = $s.Units[0]
    $move = [SimCommand]@{Type='Move';UnitIds=@($worker.Id);Points=@([Vec2]::new(72,24))}
    $command = 'C' + (ConvertTo-Json $move -Compress -Depth 8)
    Assert-Lan ($guest.Send($command)) 'guest command'
    $frame = Receive-Frame $server
    Assert-Lan ($frame -ceq $command) 'command frame'
    $received = [SimCommand](ConvertFrom-Json $frame.Substring(1) -AsHashtable)
    Assert-Lan ($game.SubmitGuest($received) -eq '') 'host accepted guest command'
    $received.UnitIds = @($hidden.Id)
    $hiddenReason = $game.SubmitGuest($received)
    $received.UnitIds = @(1000000)
    Assert-Lan ($hiddenReason -ne '' -and $game.SubmitGuest($received) -eq $hiddenReason) 'hidden and absent units indistinguishable'
    $received.UnitIds = @($worker.Id)
    $received.Type = 'Gather'
    $received.TargetId = $s.Resources[0].Id
    Assert-Lan ($game.SubmitGuest($received) -ne '') 'hidden resource inaccessible'
    $received.Type = 'Convoy'
    $received.TargetId = 431
    $s.Carts.Add([SimCart]@{Id=431;Owner=0;Pos=$hidden.Pos})
    Assert-Lan ($game.SubmitGuest($received) -ne '') 'hidden cart inaccessible'
    $s.Carts.Clear()
    $game.Step()
    Assert-Lan ($worker.Work -eq '' -and $worker.Route.Count -gt 0) 'guest command executed'

    $s.Players[0].Food = 8765
    $s.Players[0].Level = 3
    $s.Players[0].SupplyDebt = 170
    $s.Players[0].Techs.Add('craft')
    $s.Players[1].Food = 456
    $s.Players[1].SupplyDebt = 24
    $s.Players[1].SupplyPenalty = 205
    $s.Points[0].Owner = $s.Points[0].Active = 1
    $s.Points[1].FlagSide = 0
    $s.Points[1].FlagUntil = 200
    $game.Emit(0,'private','仅房主',$game.Home(0))
    $game.Emit(1,'private','仅访客',$game.Home(1))
    $game.Emit(-1,'trade','公开商路',[Vec2]::new(42,25))
    $seen = $game.SpawnUnit(0,'guard',$worker.Pos)
    $seen.Route.Add([Vec2]::new(3,14))
    $seen.TargetId = $worker.Id
    $seen.Engaged = $true
    $seen.NextAttackTick = 10
    $seen.MarchRole = 'Cart'
    $seen.HealingCredit = 2
    $seen.FiredAt = $s.Tick
    $seen.AttackPoint = $hidden.Pos
    $visibleCamp = [SimBuilding]@{Id='visible';Side=0;Kind='camp';Pos=$worker.Pos;Ready=$true;Hp=500;MaxHp=500}
    $visibleCamp.Queue.Add([SimProduction]@{Kind='bow';LeftSeconds=12;TotalSeconds=20})
    $visibleCamp.HasRally = $true
    $visibleCamp.Rally = [Vec2]::new(54,24)
    $s.Buildings.Add($visibleCamp)
    $shownGate = [SimBuilding]@{Id='gate0';Side=0;Kind='gate';Pos=$worker.Pos;Ready=$true;Hp=750;MaxHp=750;QuarterTurns=3;GateLocked=$true}
    $s.Buildings.Add($shownGate)
    $ownedGate = [SimBuilding]@{Id='gate1';Side=1;Kind='gate';Pos=$game.Home(1);Ready=$true;Hp=750;MaxHp=750;QuarterTurns=1}
    $s.Buildings.Add($ownedGate)
    Assert-Lan ($game.SubmitGuest([SimCommand]@{Type='SetGate';BuildingId='gate0'}) -ne '') 'visitor changed host gate'
    Assert-Lan ($game.SubmitGuest([SimCommand]@{Type='Demolish';BuildingId='visible'}) -ne '') 'visitor demolished host building'
    Assert-Lan ($game.SubmitGuest([SimCommand]@{Type='Build';Kind='house';QuarterTurns=4}) -ne '') 'invalid heading accepted'
    $game.RefreshVision()
    Assert-Lan ($game.IsVisible(1,$seen.Pos) -and -not $game.IsVisible(1,$hidden.Pos)) 'fog setup'
    $projection = $game.GuestView()
    $redacted = $projection.Units.Where({$_.Id -eq $seen.Id})[0]
    Assert-Lan ($redacted.FiredAt -eq 0 -and $redacted.AttackPoint.Equals([Vec2]::new(0,0))) 'hidden projectile destination'
    $seen.AttackPoint = $worker.Pos
    $projection = $game.GuestView()
    Assert-Lan ([FordGameHost]::ValidGuestView($projection,$s.Config,$s.Tick)) 'current packet accepted'
    Assert-Lan (![FordGameHost]::ValidGuestView($projection,$s.Config,$s.Tick+1)) 'old packet rejected'
    $publicGate = $projection.Buildings.Where({$_.Id -eq 'gate0'})[0]
    Assert-Lan ($publicGate.GateLocked -and $publicGate.QuarterTurns -eq 3) 'visible gate missing rotation or lock state'
    $publicGate.QuarterTurns = -1
    Assert-Lan (![FordGameHost]::ValidGuestView($projection,$s.Config,0)) 'incorrect building rotation in snapshot'
    $publicGate.QuarterTurns = 3
    $projection.Version = 9
    Assert-Lan (![FordGameHost]::ValidGuestView($projection,$s.Config,0)) 'wrong save format rejected'
    $projection.Version = 1
    $json = ConvertTo-Json $projection -Compress -Depth 24
    $server.Publish($json)
    $payload = Receive-Frame $guest -Snapshot
    Assert-Lan ($payload -ceq $json -and -not $guest.Latest()) 'snapshot delivered once'
    $view = ConvertFrom-Json $payload
    Assert-Lan ($view.Players[1].Food -eq 456 -and $view.Players[1].SupplyDebt -eq 24 -and
        $view.Players[1].SupplyPenalty -eq 205 -and $view.Players[0].Food -eq 0 -and
        $view.Players[0].SupplyDebt -eq 0 -and $view.Players[0].Level -eq 1 -and
        $view.Players[0].Techs.Count -eq 0) 'private supply and hidden base level'
    Assert-Lan ($view.Points[0].Active -eq 1 -and $view.Points[1].FlagSide -eq -1 -and
        $view.Points[1].FlagUntil -eq 0) 'own station availability and hidden enemy flag'
    Assert-Lan ($view.Units.Id -notcontains $hidden.Id -and $view.Units.Id -contains $worker.Id) 'unit visibility'
    $publicUnit = $view.Units | Where-Object Id -eq $seen.Id | Select-Object -First 1
    Assert-Lan ($null -ne $publicUnit -and $publicUnit.Route.Count -eq 0 -and $publicUnit.TargetId -eq -1) 'visible opponent order privacy'
    Assert-Lan ($publicUnit.NextAttackTick -eq 10 -and $publicUnit.Engaged -and
        $publicUnit.FiredAt -eq $s.Tick -and $publicUnit.AttackPoint.X -eq $worker.Pos.X -and
        $publicUnit.MarchRole -eq $publicUnit.Role -and $publicUnit.HealingCredit -eq 0) 'visible attack animation without formation or supply data'
    Assert-Lan ($view.Buildings.Id -notcontains $s.Buildings[0].Id -and $view.Buildings.Side -contains 1) 'hidden structures'
    $publicCamp = $view.Buildings | Where-Object Id -eq 'visible' | Select-Object -First 1
    Assert-Lan ($null -ne $publicCamp -and $publicCamp.Queue.Count -eq 0 -and -not $publicCamp.HasRally -and
        $visibleCamp.Queue.Count -eq 1) 'visible structure does not reveal orders'
    foreach ($node in $s.Resources) {
        Assert-Lan (($view.Resources.Id -contains $node.Id) -eq $game.IsVisible(1,$node.Pos)) 'resource discovery'
    }
    foreach ($camp in $s.Camps) {
        Assert-Lan (($view.Camps.Id -contains $camp.Id) -eq $game.IsVisible(1,$camp.Pos)) 'camp discovery'
    }
    Assert-Lan ($view.Events.Text -notcontains '仅房主' -and $view.Events.Text -contains '仅访客' -and
        $view.Events.Text -contains '公开商路') 'event filtering'
    Assert-Lan ($view.PendingOrders.Count -eq 0 -and $view.CommandLog.Count -eq 0 -and
        $view.AiMemory.Count -eq 0 -and $seen.Route.Count -eq 1) 'authoritative state preserved'
    Assert-Lan ($view.ExploredBits[0..([FordGameHost]::VisionWords-1)].Where({ $_ -ne 0 }).Count -eq 0) 'host fog mask'

    $lock = [SimCommand]@{Type='SetGate';BuildingId='gate1';GateLocked=$true}
    Assert-Lan ($guest.Send('C' + (ConvertTo-Json $lock -Compress -Depth 8))) 'send gate order'
    $lockFrame = Receive-Frame $server
    $lockCmd = [SimCommand](ConvertFrom-Json $lockFrame.Substring(1) -AsHashtable)
    Assert-Lan ($game.SubmitGuest($lockCmd) -eq '' -and !$ownedGate.GateLocked) 'lock should execute on next tick'
    # The new campaign runs on the real socket. Only the host applies incoming orders.
    $dir=Join-Path $scripts '../Resources/ZhuluWorld'
    function Blob($n){return ,([IO.File]::ReadAllBytes("$dir/$n.bytes"))}
    $atlas=[RealmState]::CreateWorld(2718,4,0,0,1,(Blob Map4))
    $atlas.InstallCampaignPlots((Blob CampaignPlots));$atlas.AttachOpenPlots((Blob OpenPlots))
    $atlas.AttachClearance((Blob Clearance));$atlas.AttachLandscape([Plains]::new((Blob LivingPlains)))
    $atlas.StartLivingWorld();$atlas.StartLink()
    $opts=[Text.Json.JsonSerializerOptions]::new()
    $opts.IncludeFields=$true;$opts.IgnoreReadOnlyProperties=$true
    function Sync-Campaign {
        $wire=[Text.Json.JsonSerializer]::Serialize($atlas,[RealmState],$opts)
        $server.Publish('Z99'+$wire)
        $payload=Receive-Frame $guest -Snapshot
        Assert-Lan ($payload.StartsWith('Z99')) 'wrong atlas packet'
        $copy=[Text.Json.JsonSerializer]::Deserialize($payload.Substring(3),[RealmState],$opts)
        $copy.CopyTerrain($atlas)
        Assert-Lan ($copy.ValidWorld() -and $copy.Time -eq $atlas.Time) 'host snapshot invalid'
        $copy.SwapSeat()
        Assert-Lan ($copy.ValidWorld() -and $copy.Player -eq 1 -and $copy.Local.Capital -ne $atlas.Local.Capital) 'invalid guest view'
        return $copy
    }
    function Issue-Campaign($cmd){
        $req=[RealmState+AtlasOrder]$cmd
        Assert-Lan ($guest.Send('O'+[Text.Json.JsonSerializer]::Serialize($req,[RealmState+AtlasOrder],$opts))) 'guest order send'
        $recv=Receive-Frame $server
        $err=$atlas.SubmitPeer([Text.Json.JsonSerializer]::Deserialize($recv.Substring(1),[RealmState+AtlasOrder],$opts))
        return $err
    }
    $remote=Sync-Campaign
    $guard=$remote.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army})[0]
    Assert-Lan ((Issue-Campaign @{Op='stop';Id=$atlas.Pawns[0].Id}) -ne '') 'guest moved host worker'
    Assert-Lan ((Issue-Campaign @{Op='gather';Id=0;A=0}) -eq '') 'guest harvest'
    Assert-Lan ((Issue-Campaign @{Op='train';Id=-1;A=7;B=1}) -eq '') 'guest training'
    Assert-Lan ((Issue-Campaign @{Op='reserve';A=300}) -eq '') 'reserve'
    Assert-Lan ((Issue-Campaign @{Op='group';Id=$guard.Id;A=2}) -eq '') 'guest group'
    Assert-Lan ((Issue-Campaign @{Op='muster';Id=2;A=1}) -eq '') 'guest muster'
    $check=Sync-Campaign
    Assert-Lan ($check.Replenishing(2) -and !$atlas.Replenishing(2) -and $check.TrainingReserve -eq 300 -and $atlas.TrainingReserve -eq 100) 'cross-seat training'
    Assert-Lan ((Issue-Campaign @{Op='muster';Id=2;A=0}) -eq '') 'guest stop muster'
    $farms=$remote.Local.Workers
    $done=$false
    for($dx=-24;$dx -le 24 -and !$done;$dx++){
        for($dy=-24;$dy -le 24 -and !$done;$dy++){
            $x=$remote.Local.HomeX+$dx;$y=$remote.Local.HomeY+$dy
            if($remote.CanBuildWorld('house',$x,$y) -ne ''){continue}
            Assert-Lan ((Issue-Campaign @{Op='build';Kind='house';A=$x;B=$y}) -eq '') 'guest construction'
            $done=$true
        }
    }
    Assert-Lan $done 'no guest plot'
    $atlas.Advance(90)
    $remote=Sync-Campaign
    Assert-Lan ($remote.Local.Workers -eq $farms+1 -and $remote.Buildings.Exists({param($b)$b.Kind -eq 'house' -and $b.Ready})) 'missing guest town'
    # Isolate replication from third-party attacks by selecting a nearby neutral.
    $dest=$remote.Cells.Where({$_.Owner -lt 0 -and !$_.Capital -and $_.Site -ne [WorldSite]::Clearing}) |
        Sort-Object { [Math]::Pow($_.X-$remote.Local.HomeX,2)+[Math]::Pow($_.Y-$remote.Local.HomeY,2) } | Select-Object -First 1
    $atlas.Cells[$dest.Id].Garrison=1
    foreach($army in $remote.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army})[0..2]){
        Assert-Lan ((Issue-Campaign @{Op='move';Id=$army.Id;A=$dest.Id;X=$dest.X;Y=$dest.Y}) -eq '') 'guest march'
    }
    $eta=($atlas.PeerPawns | Measure-Object -Property Arrives -Maximum).Maximum
    $atlas.Advance($eta-$atlas.Time+2)
    $remote=Sync-Campaign
    Assert-Lan (!$remote.InBattle -and $remote.Cells[$dest.Id].Owner -eq 1 -and $atlas.Player -eq 0) 'peer capture did not replicate'
    Write-Host 'PASS TCP shared world, guest orders, ownership isolation, training, construction, combat'
    $guest.Suspend($true)
    Wait-Lan { -not $server.Online -and -not $guest.Online } 'disconnect'
    Assert-Lan (-not $guest.Send('R') -and -not $server.Send('R')) 'no queued input while offline'
    $other = [LanLink]::new($false, $loopback, $code)
    Wait-Lan { $other.Status -like '*房间码错误*' } 'retain guest slot'
    Assert-Lan ($server.Epoch -eq 1 -and -not $other.Online) 'new client must not replace disconnected guest'
    $other.Dispose()
    $guest.Suspend($false)
    Wait-Lan { $server.Online -and $guest.Online -and $server.Epoch -eq 2 -and $guest.Epoch -eq 2 } 'resume same guest'
    $game.Step()
    $server.Publish((ConvertTo-Json $game.GuestView() -Compress -Depth 24))
    $resumed = ConvertFrom-Json (Receive-Frame $guest -Snapshot)
    Assert-Lan ($resumed.Tick -eq $game.State.Tick -and $resumed.Tick -gt $view.Tick) 'fresh state after reconnect'
    $restoredGate = $resumed.Buildings.Where({$_.Id -eq 'gate1'})[0]
    Assert-Lan ($ownedGate.GateLocked -and $restoredGate.GateLocked -and $restoredGate.QuarterTurns -eq 1) 'gate state after reconnect'
    Assert-Lan ($guest.Send('R') -and (Receive-Frame $server) -eq 'R') 'commands after reconnect'
    # Interrupt both ends while the network worker is polling or reading.
    # Closing the TcpClient wrapper on this thread used to kill the worker.
    foreach ($endpoint in $guest,$server,$guest) {
        $epoch = $guest.Epoch
        $server.Publish((ConvertTo-Json $game.GuestView() -Compress -Depth 24))
        $endpoint.Suspend($true)
        Wait-Lan { -not $server.Online -and -not $guest.Online } 'pause during transfer'
        $endpoint.Suspend($false)
        Wait-Lan { $server.Online -and $guest.Online -and $guest.Epoch -gt $epoch } 'resume during transfer'
        Assert-Lan ($guest.Send('R') -and (Receive-Frame $server) -eq 'R') 'fresh command after repeated pause'
    }
    Write-Output 'PASS LAN: 7 modes x 12 maps, version and snapshot checks, loopback TCP, command deck, order privacy, attack animation, guest supply, reconnect'
}
finally {
    foreach ($link in $other,$denied,$guest,$server) { if ($null -ne $link) { $link.Dispose() } }
}
