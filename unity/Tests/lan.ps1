# pwsh -NoProfile -File unity/Tests/lan.ps1
# Real TCP on loopback only. No LAN discovery, Unity player or device required.
using namespace Zhulu.Presentation
using namespace Zhulu.Simulation
param([switch]$LegacyEconomy)
$ErrorActionPreference = 'Stop'
$scripts = Join-Path $PSScriptRoot '../Assets/Scripts'
if (-not ('Zhulu.Simulation.RealmState' -as [type])) {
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
    Assert-Lan ([LanLink]::Protocol -eq 'ZL101') 'ruleset handshake'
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
    $dir=Join-Path $scripts '../Resources/ZhuluWorld'
    function Blob($n){return ,([IO.File]::ReadAllBytes("$dir/$n.bytes"))}
    $atlas=[RealmState]::CreateWorld(2718,4,0,0,1,(Blob Map4))
    $atlas.InstallCampaignPlots((Blob CampaignPlots));$atlas.AttachOpenPlots((Blob OpenPlots))
    $atlas.AttachClearance((Blob Clearance));$atlas.AttachLandscape([Plains]::new((Blob LivingPlains)))
    $atlas.StartLivingWorld()
    if(!$LegacyEconomy){$atlas.StartStewardship()}
    $atlas.StartLink()
    $opts=[Text.Json.JsonSerializerOptions]::new()
    $opts.IncludeFields=$true;$opts.IgnoreReadOnlyProperties=$true
    function Sync-Campaign {
        $wire=[Text.Json.JsonSerializer]::Serialize($atlas,[RealmState],$opts)
        $server.Publish('Z01'+$wire)
        $payload=Receive-Frame $guest -Snapshot
        Assert-Lan ($payload.StartsWith('Z01')) 'wrong atlas packet'
        $copy=[Text.Json.JsonSerializer]::Deserialize($payload.Substring(3),[RealmState],$opts)
        $copy.CopyTerrain($atlas)
        Assert-Lan ($copy.ValidWorld() -and $copy.Time -eq $atlas.Time) 'host snapshot invalid'
        $copy.SwapSeat()
        Assert-Lan ($copy.ValidWorld() -and $copy.Player -eq 1 -and $copy.Local.Capital -ne $atlas.Local.Capital) 'invalid guest view'
        if(!$LegacyEconomy){
            Assert-Lan ($copy.Stewardship -and $atlas.Stewardship) 'missing economy flag'
            foreach($seat in 0,1) {
                $a=$atlas.Treasury($seat)
                $b=$copy.Treasury($seat)
                foreach($metric in 'BalanceFood','BalanceCoin','Units','MilitaryFood','MilitaryCoin','FarmHands','TradeHands','Budget','Load','EscrowFood','EscrowCoin','CutSite','Waiting60','Stored60','Prosperity','ReserveFood','ReserveCoin') {
                    Assert-Lan ($a.$metric -eq $b.$metric) "treasury $metric for seat $seat"
                }
                foreach($metric in 'Food','Coins','RationCarry','BackPay','LastWages','LastRations','BorderMarket','ProtectReserve','LotsBought','LotsSold','FoodSeconds','CoinSeconds','RationSeconds','WageSeconds') {
                    Assert-Lan ($atlas.Powers[$seat].$metric -eq $copy.Powers[$seat].$metric) "stock $metric for seat $seat"
                }
            }
        }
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
    if(!$LegacyEconomy){
        Assert-Lan ((Issue-Campaign @{Op='exchange';A=1}) -eq '') 'guest enables market'
        Assert-Lan ((Issue-Campaign @{Op='keep-reserve';A=1}) -eq '') 'guest protects reserve'
        Assert-Lan ((Issue-Campaign @{Op='keep-reserve';A=2}) -ne '') 'invalid reserve flag accepted'
        Assert-Lan ((Issue-Campaign @{Op='road';Id=$atlas.Local.Capital}) -ne '') 'guest built a host road'
        Assert-Lan ((Issue-Campaign @{Op='relief';Id=$atlas.Local.Capital}) -ne '') 'guest used host relief'
        Assert-Lan ((Issue-Campaign @{Op='levy';Id=$atlas.Local.Capital;A=1}) -ne '') 'guest recruited at host capital'
        Assert-Lan ((Issue-Campaign @{Op='employ';A=25}) -ne '') 'obsolete ratio order accepted'
        Assert-Lan ((Issue-Campaign @{Op='resume-work';A=75}) -ne '') 'resume must not set a ratio'
        Assert-Lan ((Issue-Campaign @{Op='resume-work'}) -eq '') 'guest resume work'
        $remote=Sync-Campaign
        Assert-Lan ($remote.Local.ProtectReserve -and !$atlas.Local.ProtectReserve) 'reserve crossed seats'
        Assert-Lan ($remote.Local.BorderMarket -and !$atlas.Local.BorderMarket -and $remote.FarmShare -eq 50 -and $atlas.FoodShare -eq 50) 'market or farm share leak'
        Assert-Lan ((Issue-Campaign @{Op='withdraw';Id=$atlas.Local.Capital}) -ne '') 'cannot relinquish host capital'
        Assert-Lan ((Issue-Campaign @{Op='release';Id=$atlas.Local.Capital;A=1}) -ne '') 'cannot demobilize host army'
    }
    $guard=$remote.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army})[0]
    Assert-Lan ((Issue-Campaign @{Op='stop';Id=$atlas.Pawns[0].Id}) -ne '') 'guest moved host worker'
    Assert-Lan ((Issue-Campaign @{Op='gather';Id=0;A=0}) -eq '') 'guest harvest'
    if(!$LegacyEconomy){
        $beforeStop=Sync-Campaign
        Assert-Lan ((Issue-Campaign @{Op='gather';Id=0;A=-1}) -eq '') 'guest ends harvest'
        $stopped=Sync-Campaign
        Assert-Lan ($stopped.WorkerResource(0) -eq -1 -and $stopped.Treasury(1).Available -eq ($beforeStop.Treasury(1).Available+1)) 'civic work resumes'
        Assert-Lan ((Issue-Campaign @{Op='resume-work'}) -eq '') 'guest resumes work'
    }
    $client=Sync-Campaign
    $toHost=[Collections.Generic.List[RealmState+AtlasOrder]]::new()
    $client.Forward={param($command) $toHost.Add($command)}
    Assert-Lan ($client.Enlist($client.Player,-1,[RealmState]::FarmerUnit,1) -eq '') 'guest capital training request'
    $client.Forward=$null
    Assert-Lan ($toHost.Count -eq 1 -and $toHost[0].Op -eq 'train' -and $toHost[0].Id -eq -1 -and
        $toHost[0].A -eq [RealmState]::FarmerUnit -and $toHost[0].B -eq 1) 'wrong training command from guest'
    Assert-Lan ((Issue-Campaign $toHost[0]) -eq '') 'guest training'
    Assert-Lan ((Issue-Campaign @{Op='reserve';A=300}) -eq '') 'reserve'
    Assert-Lan ((Issue-Campaign @{Op='group';Id=$guard.Id;A=10}) -eq '') 'guest group 10'
    Assert-Lan ((Issue-Campaign @{Op='group';Id=$guard.Id;A=11}) -ne '') 'invalid group accepted'
    Assert-Lan ((Sync-Campaign).Pawn($guard.Id).CommandGroup -eq 10) 'group 10 did not survive replication'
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
    Assert-Lan ($atlas.Powers[$atlas.Peer].Workers -eq $remote.Local.Workers) 'guest worker count differs from host'
    Assert-Lan ($remote.Local.Workers -eq $farms+1 -and $remote.Buildings.Exists({param($b)$b.Kind -eq 'house' -and $b.Ready})) 'missing guest town'
    # Isolate replication from third-party attacks by selecting a nearby neutral.
    $dest=$remote.Cells.Where({$_.Owner -lt 0 -and !$_.Capital -and $_.Site -ne [WorldSite]::Clearing}) |
        Sort-Object { [Math]::Pow($_.X-$remote.Local.HomeX,2)+[Math]::Pow($_.Y-$remote.Local.HomeY,2) } | Select-Object -First 1
    # The UI must send one atomic command. A later target flag used to
    # remain on the guest after the server accepted only an ordinary march.
    $subject=$guard.Id
    $batch=[System.Collections.Generic.List[RealmState+AtlasOrder]]::new()
    $remote.Forward=[Action[RealmState+AtlasOrder]]{param($packet) $batch.Add($packet)}
    $empty=[FieldTarget]::new()
    Assert-Lan ($remote.MarchPawn($subject,$dest.X,$dest.Y,-1,$null,$true,$empty) -eq '') 'guest attack-move route'
    Assert-Lan ($batch.Count -eq 1 -and $batch[0].AttackMove) 'lost or split guest attack-move'
    Assert-Lan ((Issue-Campaign $batch[0]) -eq '') 'host attack-move'
    Assert-Lan ((Sync-Campaign).Pawn($subject).AttackMove) 'attack-move erased by snapshot'
    $from=$atlas.Local.Capital
    $column=[RealmJob]@{Side=0;From=$from;At=$from;Next=$dest.Id;To=$dest.Id;Kind='move';LegStart=$atlas.Time;
        Due=$atlas.Time+12;Number=2;Units=[int[]](0,0);Track=[single[]](($dest.X+6),$dest.Y,$dest.X,$dest.Y);Distance=6}
    $atlas.Jobs.Add($column)
    $remote=Sync-Campaign
    $remote.Forward=[Action[RealmState+AtlasOrder]]{param($packet) $batch.Add($packet)}
    $lock=[FieldTarget]::Column(0,$from,$dest.Id)
    Assert-Lan ($remote.MarchPawn($subject,$dest.X,$dest.Y,-1,$null,$false,$lock) -eq '') 'guest pursuit route'
    Assert-Lan ($batch.Count -eq 2 -and $batch[1].Objective.Matches($column)) 'guest pursuit lost column'
    Assert-Lan ((Issue-Campaign $batch[1]) -eq '') 'host pursuit'
    $synced=(Sync-Campaign).Pawn($subject)
    Assert-Lan (!$synced.AttackMove -and $synced.ChaseSide -eq 0 -and $synced.Objective.Matches($column)) 'guest lock lost on snapshot'
    $atlas.Jobs.Remove($column) | Out-Null
    Assert-Lan ((Issue-Campaign $batch[1]) -ne '') 'accepted a stale target'
    Assert-Lan ((Issue-Campaign @{Op='move';Id=$subject;A=-1;X=$dest.X;Y=$dest.Y;Objective=[FieldTarget]::Structure(1,0)}) -ne '') 'targeted own building'
    Assert-Lan ((Issue-Campaign @{Op='move';Id=$subject;A=$dest.Id;X=$dest.X;Y=$dest.Y;AttackMove=$true}) -ne '') 'accepted conflicting order'
    Assert-Lan ((Sync-Campaign).Pawn($subject).Objective.Matches($column)) 'rejected order replaced prior route'
    Write-Host 'PASS TCP atomic guest attack-move and pursuit, snapshot, stale, friendly and conflicting goals'
    $atlas.Cells[$dest.Id].Garrison=1
    foreach($army in $remote.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army})[0..2]){
        Assert-Lan ((Issue-Campaign @{Op='move';Id=$army.Id;A=$dest.Id;X=$dest.X;Y=$dest.Y}) -eq '') 'guest march'
    }
    $eta=($atlas.PeerPawns | Measure-Object -Property Arrives -Maximum).Maximum
    $atlas.Advance($eta-$atlas.Time+2)
    $remote=Sync-Campaign
    Assert-Lan (!$remote.HasLegacyFront -and $remote.Cells[$dest.Id].Owner -eq 1 -and $atlas.Player -eq 0) 'peer capture did not replicate'
    Write-Host 'PASS TCP shared world, guest orders, ownership isolation, training, construction, combat'
    if(!$LegacyEconomy){
        $atlas.Advance(60)
        $remote=Sync-Campaign
        Assert-Lan ($remote.Cells[$dest.Id].Recovery -eq $atlas.Cells[$dest.Id].Recovery -and $remote.Cells[$dest.Id].RecoverySeconds -eq $atlas.Cells[$dest.Id].RecoverySeconds -and $remote.Cells[$dest.Id].Registered -eq $atlas.Cells[$dest.Id].Registered) 'recovery mismatch'
        Write-Host 'PASS Stewardship TCP flag, treasury cents, reservations, enrollment, fixed work split and voluntary market'
        # Put a settled borough on a real link, then disconnect mid-order.
        $peerPower=$atlas.Powers[1]
        $borough=$atlas.Cells[$peerPower.Capital].Links | ForEach-Object { $atlas.Cells[$_] } |
            Where-Object { !$_.Capital -and ($_.Owner -eq -1 -or $_.Owner -eq 1) -and $_.Site -ne [WorldSite]::Clearing } |
            Select-Object -First 1
        Assert-Lan ($null -ne $borough) 'no borough fixture'
        $borough.Owner=1;$borough.Borough=1;$borough.Site=[WorldSite]::City
        $borough.Garrison=2;$borough.Roster=$null;$borough.RosterOwner=1
        $borough.Loyalty=80;$borough.Recovery=8;$borough.RecoverySeconds=0;$borough.Registered=$true
        $budget=$peerPower.Food
        $room=$atlas.Reserved(1)
        Assert-Lan ((Issue-Campaign @{Op='levy';Id=$borough.Id;A=1}) -eq '') 'guest borough order'
        Assert-Lan ((Issue-Campaign @{Op='levy';Id=$borough.Id;A=1}) -ne '') 'duplicate guest order'
        Assert-Lan ($peerPower.Food -eq $budget-25 -and $atlas.Reserved(1) -eq $room+1) 'borough debit or capacity'
    }
    $guest.Suspend($true)
    Wait-Lan { -not $server.Online -and -not $guest.Online } 'disconnect'
    Assert-Lan (-not $guest.Send('R') -and -not $server.Send('R')) 'no queued input while offline'
    $other = [LanLink]::new($false, $loopback, $code)
    Wait-Lan { $other.Status -like '*房间码错误*' } 'retain guest slot'
    Assert-Lan ($server.Epoch -eq 1 -and -not $other.Online) 'new client must not replace disconnected guest'
    $other.Dispose()
    $guest.Suspend($false)
    Wait-Lan { $server.Online -and $guest.Online -and $server.Epoch -eq 2 -and $guest.Epoch -eq 2 } 'resume same guest'
    $atlas.Advance(1)
    $restored=Sync-Campaign
    Assert-Lan ($restored.Time -eq $atlas.Time) 'fresh world after reconnect'
    if(!$LegacyEconomy){
        Assert-Lan ($restored.Stewardship -and $restored.Local.BorderMarket -and $restored.FarmShare -eq 50) 'economy after reconnect'
        Assert-Lan ($restored.Local.ProtectReserve -and $restored.Reserved(1) -eq $room+1 -and $restored.Cells[$borough.Id].Garrison -eq 2) 'reconnected guest queue'
        $atlas.Advance(7)
        $received=Sync-Campaign
        Assert-Lan ($received.Cells[$borough.Id].Garrison -eq 3 -and $received.Cells[$borough.Id].Roster[-1] -eq 1 -and $received.Reserved(1) -eq $room) 'late or duplicate levy delivery'
        Write-Host 'PASS guest borough order, payment, pending population and delivery over TCP reconnect'
        Write-Host 'PASS Stewardship seat and treasury after reconnect'
    }
    Assert-Lan ($guest.Send('R') -and (Receive-Frame $server) -eq 'R') 'commands after reconnect'
    # Interrupt both ends while the network worker is polling or reading.
    # Closing the TcpClient wrapper on this thread used to kill the worker.
    foreach ($endpoint in $guest,$server,$guest) {
        $epoch = $guest.Epoch
        $server.Publish('Z01'+[Text.Json.JsonSerializer]::Serialize($atlas,[RealmState],$opts))
        $endpoint.Suspend($true)
        Wait-Lan { -not $server.Online -and -not $guest.Online } 'pause during transfer'
        $endpoint.Suspend($false)
        Wait-Lan { $server.Online -and $guest.Online -and $guest.Epoch -gt $epoch } 'resume during transfer'
        Assert-Lan ($guest.Send('R') -and (Receive-Frame $server) -eq 'R') 'fresh command after repeated pause'
    }
    Write-Output 'PASS LAN: shared world, version and snapshot checks, loopback TCP, guest orders, reconnect'
}
finally {
    foreach ($link in $other,$denied,$guest,$server) { if ($null -ne $link) { $link.Dispose() } }
}
