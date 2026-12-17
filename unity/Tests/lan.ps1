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

$loopback = '127.0.0.1'
$code = [string](Get-Random -Minimum 100000 -Maximum 1000000)
$server = $guest = $denied = $other = $null
try {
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
    $denied = [LanLink]::new($false, $loopback, '000000')
    Wait-Lan { $denied.Status -like '*房间码错误*' } 'wrong code must be rejected'
    Assert-Lan (-not $server.Online -and $server.Epoch -eq 0 -and -not $denied.Online) 'invalid handshake entered lobby'
    $denied.Dispose()
    $guest = [LanLink]::new($false, $loopback, $code)
    Wait-Lan { $server.Online -and $guest.Online } 'connect'
    Assert-Lan ($guest.Epoch -eq 1 -and $server.Epoch -eq 1) 'first connection counter'
    $game = [FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{ Mode='Lords'; Era='Kingdom'; AiMask=0 })
    $s = $game.State
    $room = 'M' + (ConvertTo-Json $s.Config -Compress)
    Assert-Lan ($server.Send($room)) 'host send room'
    Assert-Lan ((Receive-Frame $guest) -ceq $room) 'room UTF-8 round trip'
    Assert-Lan ($guest.Send('R') -and $server.Send('R')) 'send ready'
    Assert-Lan ((Receive-Frame $server) -eq 'R' -and (Receive-Frame $guest) -eq 'R') 'both ready'

    $worker = $s.Units | Where-Object Side -eq 1 | Select-Object -First 1
    $hidden = $s.Units[0]
    $move = [SimCommand]@{Type='Move';UnitIds=@($worker.Id);Points=@([Vec2]::new(72,24))}
    $command = 'C' + (ConvertTo-Json $move -Compress -Depth 8)
    Assert-Lan ($guest.Send($command)) 'guest command'
    $frame = Receive-Frame $server
    Assert-Lan ($frame -ceq $command) 'command frame'
    $received = [SimCommand](ConvertFrom-Json $frame.Substring(1) -AsHashtable)
    Assert-Lan ($game.Submit(1,$received) -eq '') 'host accepted guest command'
    $received.UnitIds = @($hidden.Id)
    Assert-Lan ($game.Submit(1,$received) -ne '') 'guest cannot command host workers'
    $game.Step()
    Assert-Lan ($worker.Work -eq '' -and $worker.Route.Count -gt 0) 'guest command executed'

    $s.Players[0].Food = 8765
    $s.Players[0].Techs.Add('craft')
    $s.Players[1].Food = 456
    $game.Emit(0,'private','仅房主',$game.Home(0))
    $game.Emit(1,'private','仅访客',$game.Home(1))
    $game.Emit(-1,'trade','公开商路',[Vec2]::new(42,25))
    $seen = $game.SpawnUnit(0,'guard',$worker.Pos)
    $seen.Route.Add([Vec2]::new(3,14))
    $seen.TargetId = $worker.Id
    $visibleCamp = [SimBuilding]@{Id='visible';Side=0;Kind='camp';Pos=$worker.Pos;Ready=$true;Hp=500;MaxHp=500}
    $visibleCamp.Queue.Add([SimProduction]@{Kind='bow';LeftSeconds=12;TotalSeconds=20})
    $visibleCamp.HasRally = $true
    $visibleCamp.Rally = [Vec2]::new(54,24)
    $s.Buildings.Add($visibleCamp)
    $game.RefreshVision()
    Assert-Lan ($game.IsVisible(1,$seen.Pos) -and -not $game.IsVisible(1,$hidden.Pos)) 'fog setup'
    $projection = $game.GuestView()
    $json = ConvertTo-Json $projection -Compress -Depth 24
    $server.Publish($json)
    $payload = Receive-Frame $guest -Snapshot
    Assert-Lan ($payload -ceq $json -and -not $guest.Latest()) 'snapshot delivered once'
    $view = ConvertFrom-Json $payload
    Assert-Lan ($view.Players[1].Food -eq 456 -and $view.Players[0].Food -eq 0 -and
        $view.Players[0].Techs.Count -eq 0) 'opponent economy'
    Assert-Lan ($view.Units.Id -notcontains $hidden.Id -and $view.Units.Id -contains $worker.Id) 'unit visibility'
    $publicUnit = $view.Units | Where-Object Id -eq $seen.Id | Select-Object -First 1
    Assert-Lan ($null -ne $publicUnit -and $publicUnit.Route.Count -eq 0 -and $publicUnit.TargetId -eq -1) 'visible opponent order privacy'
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
    Write-Output 'PASS LAN: loopback TCP room checks, bidirectional frames, guest fog and orders, disconnect and reconnect'
}
finally {
    foreach ($link in $other,$denied,$guest,$server) { if ($null -ne $link) { $link.Dispose() } }
}
