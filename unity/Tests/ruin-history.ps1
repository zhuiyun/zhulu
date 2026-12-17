# Authoritative destruction records, save restoration and guest visibility.
using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
Add-Type -Path (Get-ChildItem $src -Recurse -Filter '*.cs').FullName -CompilerOptions '/langversion:9'

function Assert-Ruin([bool]$ok, [string]$why) {
    if (!$ok) { throw "Ruin history regression: $why" }
}
function New-Battle([string]$era = 'Kingdom', [int]$army = 2) {
    $script:game = [FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{ Mode='Base'; Era=$era; InitialArmy=$army; AiMask=0; Seed=2718 })
    $script:s = $game.State
    $s.Units.Clear()
}
function Add-Target([string]$kind, [int]$x=13, [bool]$ready=$true) {
    $b = [SimBuilding]@{ Id="target-$kind-$x"; Kind=$kind; Side=0; Ready=$ready; Level=2; QuarterTurns=3
        Pos=[Vec2]::new($x,26); Hp=1; MaxHp=900 }
    $s.Buildings.Add($b)
    $b
}
function Strike([SimBuilding]$b) {
    $s.Units.Clear()
    $attacker = 1 - $b.Side
    foreach ($dy in -1,1) {
        $null = $game.SpawnUnit($attacker,'ram',[Vec2]::new($b.Pos.X-1.6, $b.Pos.Y+$dy))
    }
    $game.RefreshVision()
    $err = $game.Submit($attacker,[SimCommand]@{Type='Focus'; UnitIds=$s.Units.Id; BuildingId=$b.Id})
    Assert-Ruin ($err -eq '') "strike order failed: $err"
    $game.Step()
    Assert-Ruin ($b.Hp -le 0 -and !$s.Buildings.Contains($b)) 'target not destroyed'
}

# Two simultaneous lethal hits create just one ruin. Salvage remains independent.
New-Battle Industry
$b = Add-Target gate
Strike $b
Assert-Ruin ($s.Ruins.Count -eq 1 -and $s.Players[0].Wrecks.Count -eq 1) 'duplicate death or missing salvage'
$r = $s.Ruins[0]
Assert-Ruin ($r.Id -eq $b.Id -and $r.Kind -eq 'gate' -and $r.Side -eq 0 -and $r.Level -eq 2 -and
    $r.QuarterTurns -eq 3 -and $r.Tick -eq $s.Tick -and $r.Pos.Equals($b.Pos)) 'lost identity or pose'

# A guest may see the opponent's remains only with a current line of sight.
$v = $game.GuestView()
Assert-Ruin ($v.Ruins.Count -eq 1 -and [FordGameHost]::ValidGuestView($v,$s.Config,0)) 'visible wreck missing'
$json = [JsonSerializerOptions]@{IncludeFields=$true}
$wire = [JsonSerializer]::Serialize($v, [SimState], $json)
$client = [JsonSerializer]::Deserialize($wire, [SimState], $json)
Assert-Ruin ([FordGameHost]::ValidGuestView($client,$s.Config,0) -and $client.Ruins[0].Id -eq $r.Id) 'reconnection'
$client.Ruins[0].Tick++
Assert-Ruin (![FordGameHost]::ValidGuestView($client,$s.Config,0)) 'future destruction'
$client.Ruins[0].Tick--
$client.Ruins[0].Kind = 'bogus'
Assert-Ruin (![FordGameHost]::ValidGuestView($client,$s.Config,0)) 'unknown ruin asset'
$s.Units.Clear()
$game.RefreshVision()
Assert-Ruin ($game.IsExplored(1,$r.Pos) -and !$game.IsVisible(1,$r.Pos) -and $game.GuestView().Ruins.Count -eq 0) 'fog leak'

# Restore a snapshot with a recent ruin and one from before this field existed.
$save = [JsonSerializer]::Serialize($s, [SimState], $json)
$restored = [FordGameHost]::new()
$restored.Restore([JsonSerializer]::Deserialize($save, [SimState], $json))
for ($i=0; $i -lt 299; $i++) { $restored.Step() }
Assert-Ruin ($restored.State.Ruins.Count -eq 1 -and $restored.State.Ruins[0].Tick -eq $r.Tick) 'early eviction'
$restored.Step()
Assert-Ruin ($restored.State.Ruins.Count -eq 0 -and $restored.State.Players[0].Wrecks.Count -eq 1) 'expiry affected salvage'
$legacy = [JsonSerializer]::Deserialize(($save -replace '"Ruins":\[[^\]]*\],',''),[SimState],$json)
$legacy.Ruins = $null  # Unity may leave new list fields null in older saves.
$restored.Restore($legacy)
$restored.Step()
Assert-Ruin ($restored.State.Ruins.Count -eq 0) 'legacy save repair'

# Rebuilding removes only the overlapping ruin, never on a preview or failed order.
$s.Players[0].Level = 2
$s.Players[0].Food = 0
$rebuild = [SimCommand]@{ Type='Build'; Kind='wall'; Points=@($r.Pos) }
Assert-Ruin ($game.Submit(0,$rebuild) -ne '' -and $s.Ruins.Count -eq 1) 'failed build cleared ruin'
$s.Players[0].Food = 1000
$s.Players[0].Metal = 100
$s.Ruins.Add([SimRuin]@{Id='neighbor';Kind='wall';Level=1;Side=0;Tick=$s.Tick;Pos=[Vec2]::new(15,26)})
Assert-Ruin ($game.Submit(0,$rebuild) -eq '' -and $s.Ruins.Count -eq 2) 'ruin blocked building or vanished before execution'
$game.Step()
Assert-Ruin ($s.Ruins.Count -eq 1 -and $s.Ruins[0].Id -eq 'neighbor' -and $s.Players[0].Wrecks.Count -eq 1) 'overlap removal'
Assert-Ruin ($game.Submit(0,[SimCommand]@{Type='Cancel';BuildingId=$s.Buildings[-1].Id}) -eq '') 'cancel order'
$game.Step()
Assert-Ruin ($s.Ruins.Count -eq 1) 'cancel created ruin'

New-Battle
$camp = $s.Buildings[1]
Assert-Ruin ($game.Submit(0,[SimCommand]@{Type='Demolish';BuildingId=$camp.Id}) -eq '') 'demolition order'
$game.Step()
Assert-Ruin (!$s.Buildings.Contains($camp) -and !$s.Ruins.Count) 'demolition counted as combat'
Strike (Add-Target tower 13 $false)
Assert-Ruin (!$s.Ruins.Count) 'unfinished tower'
$trap = Add-Target trap
$null = $game.SpawnUnit(1,'guard',$trap.Pos)
$game.Step()
Assert-Ruin (!$s.Buildings.Contains($trap) -and !$s.Ruins.Count) 'trap activation'

# A higher initial army can spawn a level-three hall with building.Level == 1.
New-Battle Kingdom 12
$hall = $s.Buildings[0]
$hall.Hp=1
Strike $hall
Assert-Ruin ($s.Winner -eq 1 -and $s.Ruins.Count -eq 1 -and $s.Ruins[0].Kind -eq 'base' -and
    $s.Ruins[0].Level -eq 3) 'last tick or incorrect hall geometry'

New-Battle
foreach ($i in 1..128) {
    $s.Ruins.Add([SimRuin]@{Id="old-$i";Kind='wall';Side=1;Level=1;Pos=[Vec2]::new(6,3)})
}
Assert-Ruin ($game.GuestView().Ruins.Count -eq 128 -and !$game.IsVisible(1,[Vec2]::new(6,3))) 'guest lost own history'
Strike (Add-Target wall)
Assert-Ruin ($s.Ruins.Count -eq 128 -and $s.Ruins[0].Id -eq 'old-2' -and $s.Ruins[-1].Kind -eq 'wall') 'capacity or order'

# Every upgraded building must keep its own identity, orientation and level.
$count = 0
foreach ($kind in [FordEconomySim]::BuildableKinds) {
    if ($kind -eq 'trap') { continue }
    foreach ($level in 1,2,3) {
        foreach ($side in 0,1) {
            New-Battle
            $b = Add-Target $kind
            $b.Level = $level; $b.Side = $side; $b.QuarterTurns = $count % 4
            Strike $b
            $v = $game.GuestView()
            Assert-Ruin ($v.Ruins.Count -eq 1 -and $v.Ruins[0].Kind -eq $kind -and $v.Ruins[0].Side -eq $side -and
                $v.Ruins[0].Level -eq $level -and $v.Ruins[0].QuarterTurns -eq $b.QuarterTurns -and
                [FordGameHost]::ValidGuestView($v,$s.Config,1)) "$kind level $level side $side"
            $count++
        }
    }
}
Write-Output "PASS ruins: $count combat fixtures, visibility, reconnect, restore, expiry, salvage, rebuild, traps, hall and cap"
