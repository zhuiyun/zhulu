# pwsh -NoProfile -File unity/Tests/spectator-lan.ps1
# Real TCP sockets on loopback. Run separately from lan.ps1 (same player port).
using namespace Zhulu.Presentation
using namespace System.Net.Sockets
$ErrorActionPreference = 'Stop'
$network = Join-Path $PSScriptRoot '../Assets/Scripts/Presentation/Network'
if (-not ('Zhulu.Presentation.SpectatorLink' -as [type])) {
    Add-Type -Path @("$network/LanLink.cs", "$network/SpectatorLink.cs") -CompilerOptions '/langversion:9'
}

function Assert-Watch([bool]$ok, [string]$reason) {
    if (!$ok) { throw "Spectator regression — $reason" }
}
function Wait-Watch([scriptblock]$condition, [string]$reason) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (!(& $condition)) {
        if ($clock.ElapsedMilliseconds -gt 14000) {
            throw "$reason (timeout). Server $($server.Status) / seats $($server.Count) / $($viewers.Status)"
        }
        Start-Sleep -Milliseconds 20
    }
}
function Expect-Frame([SpectatorLink]$viewer, [string]$expected) {
    Wait-Watch { $viewer.Latest() -ceq $expected } "Missing frame $expected ($($viewer.Status))"
    Assert-Watch ($null -eq $viewer.Latest()) 'Latest must consume the snapshot'
}
function Send-Raw([NetworkStream]$stream, [string]$text) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($text)
    $length = [BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]$bytes.Length))
    $stream.Write($length, 0, 4)
    if ($bytes.Length) { $stream.Write($bytes, 0, $bytes.Length) }
}
function Read-Raw([NetworkStream]$stream) {
    $reader = [IO.BinaryReader]::new($stream, [Text.Encoding]::UTF8, $true)
    try {
        $length = [Net.IPAddress]::NetworkToHostOrder($reader.ReadInt32())
        Assert-Watch ($length -ge 0 -and $length -le 65536) 'invalid test packet'
        [Text.Encoding]::UTF8.GetString($reader.ReadBytes($length))
    } finally { $reader.Dispose() }
}
function New-RawViewer {
    $peer = [TcpClient]::new($loopback, [SpectatorLink]::Port)
    $peer.ReceiveTimeout = 4000
    $peer
}

$loopback = '127.0.0.1'
$code = [string](Get-Random -Minimum 100000 -Maximum 1000000)
$playerCode = '001122'
$hello = [SpectatorLink]::Protocol + ' ' + $code
$ok = [SpectatorLink]::Protocol + ' OK'
$lobby = '{"state":"等待双方准备"}'
$battle = '{"tick":125,"map":"官渡粮道"}'
$server = $hostPlayer = $guestPlayer = $bad = $denied = $raw = $extra = $null
$viewers = @()
try {
    Assert-Watch ([SpectatorLink]::Capacity -eq 4 -and [SpectatorLink]::Port -eq 39269) 'capacity or port changed'
    foreach ($address in 'example.invalid', '8.8.8.8', '::1') {
        try { $bad = [SpectatorLink]::new($false, $address, $code) }
        catch [ArgumentException] { continue }
        throw 'Invalid LAN address accepted'
    }
    foreach ($invalid in '123', '1234567', '-12345', 'abc123') {
        try { $bad = [SpectatorLink]::new($false, $loopback, $invalid) }
        catch [ArgumentException] { continue }
        throw 'Invalid spectator code accepted'
    }

    $hostPlayer = [LanLink]::new($true, $loopback, $playerCode)
    $guestPlayer = [LanLink]::new($false, $loopback, $playerCode)
    Wait-Watch { $hostPlayer.Online -and $guestPlayer.Online } 'connect the two players'
    $server = [SpectatorLink]::new($true, $loopback, $code)
    $server.Publish($lobby)
    Wait-Watch { $server.Online } 'listener started'
    $raw = New-RawViewer
    Send-Raw $raw.GetStream() "ZL000-WATCH1 $code"
    Assert-Watch ((Read-Raw $raw.GetStream()) -ceq 'VERSION') 'old version accepted'
    $raw.Dispose()
    $denied = [SpectatorLink]::new($false, $loopback, $playerCode)
    Wait-Watch { $denied.Status -like '*观战码错误*' } 'player code must not grant spectator access'
    Assert-Watch (!$denied.Online -and $server.Count -eq 0) 'rejected viewer occupied a seat'

    $viewers += [SpectatorLink]::new($false, $loopback, $code)
    Expect-Frame $viewers[0] $lobby
    $server.Publish($battle)
    Expect-Frame $viewers[0] $battle

    # An authenticated viewer cannot submit a command or ready signal.
    foreach ($injection in 'R', 'C{"type":"move"}') {
        $raw = New-RawViewer
        $stream = $raw.GetStream()
        Send-Raw $stream $hello
        Assert-Watch ((Read-Raw $stream) -ceq $ok) 'test viewer refused'
        Assert-Watch ((Read-Raw $stream) -ceq $battle) 'late join missed battle'
        Send-Raw $stream $injection
        Wait-Watch { $server.Count -eq 1 } 'illegal viewer input must close that socket'
        $raw.Dispose()
    }

    # Withhold the ACK on a live connection. The other viewer keeps receiving,
    # while the stalled peer skips straight to the latest snapshot on resume.
    $raw = New-RawViewer
    $stream = $raw.GetStream()
    Send-Raw $stream $hello
    Assert-Watch ((Read-Raw $stream) -ceq $ok) 'slow viewer refused'
    Assert-Watch ((Read-Raw $stream) -ceq $battle) 'slow viewer missed current snapshot'
    foreach ($tick in 126..130) {
        $server.Publish("战局 $tick")
        Expect-Frame $viewers[0] "战局 $tick"
    }
    Send-Raw $stream ''
    Assert-Watch ((Read-Raw $stream) -ceq '战局 130') 'stale frames queued behind a stalled peer'
    $raw.Dispose()
    Wait-Watch { $server.Count -eq 1 } 'free slow seat'

    foreach ($index in 1..3) {
        $viewers += [SpectatorLink]::new($false, $loopback, $code)
        Expect-Frame $viewers[$index] '战局 130'
    }
    Assert-Watch ($server.Count -eq 4) 'four seats must be independent of players'
    $extra = [SpectatorLink]::new($false, $loopback, $code)
    Wait-Watch { $extra.Status -like '*观战席已满*' } 'fifth viewer not refused'
    Assert-Watch (!$extra.Online -and $server.Count -eq 4) 'capacity overflow'

    $viewers[0].Suspend($true)
    Assert-Watch (!$viewers[0].Online) 'viewer still connected in background'
    $viewers[0].Suspend($false)
    Expect-Frame $viewers[0] '战局 130'
    $server.Publish('战局 140')
    foreach ($viewer in $viewers) { Expect-Frame $viewer '战局 140' }

    $server.Suspend($true)
    Assert-Watch (!$server.Online -and $server.Count -eq 0) 'listener active in background'
    Wait-Watch { !($viewers | Where-Object Online) } 'clients must disconnect when suspended'
    $server.Publish('战局 150')
    $server.Suspend($false)
    foreach ($viewer in $viewers) { Expect-Frame $viewer '战局 150' }
    $server.Publish('终局')
    foreach ($viewer in $viewers) { Expect-Frame $viewer '终局' }

    # No player connection should have restarted, paused or received any input.
    [string]$packet = ''
    Assert-Watch ($hostPlayer.Epoch -eq 1 -and $guestPlayer.Epoch -eq 1 -and
        $hostPlayer.Online -and $guestPlayer.Online -and !$hostPlayer.Read([ref]$packet)) 'player link disturbed'
    Assert-Watch ($guestPlayer.Send('R')) 'player input unavailable'
    Wait-Watch { $hostPlayer.Read([ref]$packet) } 'player input not delivered'
    Assert-Watch ($packet -ceq 'R') 'spectator input leaked into player traffic'
    $server.Dispose()
    $server.Dispose()
    Wait-Watch { $viewers[0].Status -like '*请重新加入*' } 'reconnect attempts did not stop'
    Assert-Watch (!$viewers[0].Online -and $server.Count -eq 0) 'stale online status'
    Write-Output 'PASS spectator LAN: 2 players + 4 viewers, isolated handshake, lobby, mid-match join, read-only input, backpressure, capacity, pause/resume, bounded reconnect.'
}
finally {
    foreach ($link in ($viewers + @($server, $hostPlayer, $guestPlayer, $bad, $denied, $raw, $extra))) {
        if ($null -ne $link) { $link.Dispose() }
    }
}
