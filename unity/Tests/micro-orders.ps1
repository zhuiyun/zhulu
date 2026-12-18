# pwsh -NoProfile -File unity/Tests/micro-orders.ps1
using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference = 'Stop'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    $root = Join-Path $PSScriptRoot '../Assets/Scripts/Simulation'
    Add-Type -Path (Get-ChildItem $root -Recurse -Filter '*.cs').FullName -CompilerOptions '/langversion:9'
}

function Assert-Micro([bool]$ok, [string]$why) {
    if (!$ok) { throw "Command deck regression: $why" }
}
function Reset-Micro {
    $script:g = [FordGameHost]::new()
    $g.CreateMatch([MatchConfig]@{ Mode='Base'; AiMask=0; InitialArmy=2; Seed=2718 })
    $g.State.Units.Clear()
}
function New-Troop([int]$side, [string]$kind, [double]$x, [double]$y=3) {
    $g.SpawnUnit($side,$kind,[Vec2]::new($x,$y))
}
function Send-Order([hashtable]$data) {
    $reason = $g.Submit(0, [SimCommand]$data)
    Assert-Micro ($reason -eq '') "rejected $($data.Type) $reason"
}
function Step-Micro([int]$n) { for ($i=0; $i -lt $n; $i++) { $g.Step() } }

# Only in-range bows may shoot. Clicking repeatedly never refreshes cooldown.
Reset-Micro
$near = New-Troop 0 bow 8
$far = New-Troop 0 bow 3
$shield = New-Troop 0 guard 5
$target = New-Troop 1 guard 13
$g.RefreshVision()
$ids = [int[]]@($near.Id,$far.Id)
$pin = @{Type='PinFire'; UnitIds=$ids; TargetId=$target.Id}
Assert-Micro ($g.PreviewPinFire(0,$ids,$target.Id,$null) -eq 1) 'wrong pinned shooters'
Send-Order $pin
$g.Step()
Assert-Micro ($near.FiredAt -eq 1 -and !$far.FiredAt -and $target.Hp -lt $target.MaxHp) 'pin fire'
$cooldown = $near.NextAttackTick
$hp = $target.Hp
Send-Order $pin
Step-Micro 3
Assert-Micro ($near.NextAttackTick -eq $cooldown -and $target.Hp -eq $hp) 'cooldown reset'
Assert-Micro ($far.Pos.X -eq 3 -and !$far.Pursuing -and $shield.Order -eq 'Stop') 'moved a bystander'
$target.Pos = [Vec2]::new(16,3)
$g.RefreshVision()
Step-Micro 14
Assert-Micro ($target.Hp -eq $hp -and $near.Pos.X -eq 8 -and !$near.Pursuing) 'chased beyond range'
$target.Pos = [Vec2]::new(60,3)
$g.RefreshVision()
$g.Step()
Assert-Micro ($near.Order -eq 'Guard' -and $near.TargetId -lt 0 -and !$near.Pursuing) 'tracked lost target'
Assert-Micro ($g.Submit(0,[SimCommand]$pin) -ne '') 'accepted hidden target'
Send-Order @{Type='Move'; UnitIds=$ids; Points=@([Vec2]::new(8,8))}
$g.Step()
Assert-Micro ($near.Order -eq 'Move' -and $near.TargetId -lt 0) 'could not retask archer'

# Structure reach includes the footprint. The order never walks to the building.
Reset-Micro
$a = New-Troop 0 bow 4
$b = [SimBuilding]@{Id='pin';Side=1;Kind='wall';Pos=[Vec2]::new(12,3);Hp=300;MaxHp=300;Ready=$true;Level=1}
$g.State.Buildings.Add($b)
$g.RefreshVision()
Assert-Micro ($g.PreviewPinFire(0,[int[]]@($a.Id),-1,$b.Id) -eq 1) 'building reach'
Send-Order @{Type='PinFire'; UnitIds=@($a.Id); BuildingId=$b.Id}
$g.Step()
Assert-Micro ($b.Hp -lt 300 -and $a.Pos.X -eq 4 -and !$a.Pursuing) 'could not fire at building'

# Ready archers fire once. Reloading, threatened or isolated archers retreat immediately.
foreach ($case in 'ready','reloading','threat','isolated','lost') {
    Reset-Micro
    $a = New-Troop 0 bow 10
    if ($case -ne 'isolated') { $t = New-Troop 1 guard 15 }
    if ($case -eq 'threat') { $danger = New-Troop 1 cavalry 11.5 }
    if ($case -eq 'reloading') { $a.NextAttackTick = 4 }
    $g.RefreshVision()
    $cmd = @{Type='VolleyRetreat';UnitIds=@($a.Id);Points=@([Vec2]::new(2,3))}
    $preview = $g.PreviewVolley(0,[int[]]@($a.Id))
    Assert-Micro ($preview -eq [int]($case -in 'ready','lost')) "$case volley preview"
    Send-Order $cmd
    if ($case -eq 'lost') { $t.Pos = [Vec2]::new(65,3); $g.RefreshVision() }
    $g.Step()
    Assert-Micro ($a.FiredAt -eq [int]($case -eq 'ready') -and $a.Pos.X -lt 10 -and
        $a.Order -eq 'Move' -and !$a.Pursuing) "$case first retreat tick"
    if ($case -eq 'ready') {
        Send-Order $cmd
        $g.Step()
        Assert-Micro ($a.FiredAt -eq 1 -and $a.NextAttackTick -eq 14) 'volley spam'
    }
    Step-Micro 14
    Assert-Micro ($a.FiredAt -eq [int]($case -eq 'ready') -and !$a.Pursuing) "$case fired while retreating"
}

# A close enemy may not lure a flanker off the route. Check save/restore in transit.
foreach ($case in 'visible','lost','dead') {
    Reset-Micro
    $a = New-Troop 0 bow 6
    $t = New-Troop 1 guard 11
    $g.RefreshVision()
    $last = [Vec2]::new(10,7)
    Send-Order @{Type='Focus';UnitIds=@($a.Id);TargetId=$t.Id;Points=@([Vec2]::new(6,7),$last)}
    Step-Micro 3
    Assert-Micro (!$a.FiredAt -and $a.Pos.Y -gt 3 -and !$a.Pursuing) "$case skipped route"
    $settings = [JsonSerializerOptions]@{IncludeFields=$true}
    $save = [JsonSerializer]::Serialize($g.State,[SimState],$settings)
    $g = [FordGameHost]::new()
    $g.Restore([JsonSerializer]::Deserialize($save,[SimState],$settings))
    $a = $g.State.Units[0]
    $t = $g.State.Units[1]
    if ($case -eq 'lost') { $t.Pos = [Vec2]::new(60,3) }
    if ($case -eq 'dead') { $t.Hp = 0 }
    for ($i=0; $i -lt 80 -and $a.Waypoints.Count; $i++) {
        $g.Step()
        Assert-Micro (!$a.FiredAt -and !$a.Pursuing) "$case fired before last pin"
    }
    Assert-Micro ($a.Pos.Equals($last)) "$case did not finish route $($a.Pos)"
    $g.Step()
    if ($case -eq 'visible') {
        Assert-Micro ($a.FiredAt -and $a.EnemyId -eq $t.Id) 'no attack on arrival'
    } else {
        Assert-Micro ($a.Pos.Equals($last) -and $a.Order -eq 'Guard' -and !$a.Pursuing) "$case left last pin"
    }
}

# Host checks role, ownership, visibility and payload shape for remote orders.
Reset-Micro
$a = New-Troop 1 bow 6
$other = New-Troop 1 guard 4
$t = New-Troop 0 guard 11
$hidden = New-Troop 0 guard 31
$g.RefreshVision()
$pt = [Vec2]::new(3,3)
foreach ($bad in @(
    @{Type='VolleyRetreat';UnitIds=@($a.Id)},
    @{Type='VolleyRetreat';UnitIds=@($other.Id);Points=@($pt)},
    @{Type='VolleyRetreat';UnitIds=@($a.Id);Points=@($pt,$pt)},
    @{Type='PinFire';UnitIds=@($a.Id);TargetId=$hidden.Id},
    @{Type='PinFire';UnitIds=@($a.Id);TargetId=$other.Id},
    @{Type='PinFire';UnitIds=@($other.Id);TargetId=$t.Id},
    @{Type='PinFire';UnitIds=@($a.Id);TargetId=$t.Id;Points=@($pt)},
    @{Type='PinFire';UnitIds=@($a.Id);TargetId=$t.Id;Append=$true},
    @{Type='PinFire';UnitIds=@($t.Id);TargetId=$t.Id}
)) { Assert-Micro ($g.SubmitGuest([SimCommand]$bad) -ne '') "invalid remote $($bad.Type)" }
Assert-Micro ($g.SubmitGuest([SimCommand]@{Type='PinFire';UnitIds=@($a.Id);TargetId=$t.Id}) -eq '') 'guest could not pin'
$g.Step()
Assert-Micro ($a.FiredAt -eq 1) 'remote pin did not execute'
# A guest preview can age while the target stays visible to another allied unit.
Reset-Micro
$a = New-Troop 1 bow 6
$lookout = New-Troop 1 guard 18
$t = New-Troop 0 guard 12
$g.RefreshVision()
$move = [SimCommand]@{Type='Move';UnitIds=@($a.Id);Points=@([Vec2]::new(3,3))}
Assert-Micro ($g.SubmitGuest($move) -eq '') 'remote march'
$g.Step()
$pin = [SimCommand]@{Type='PinFire';UnitIds=@($a.Id);TargetId=$t.Id}
Assert-Micro ($g.SubmitGuest($pin) -eq '') 'remote pin preview'
$t.Pos = [Vec2]::new(15,3)
$g.RefreshVision()
Assert-Micro ($g.IsVisible(1,$t.Pos) -and $g.PreviewPinFire(1,$pin.UnitIds,$t.Id,$null) -eq 0) 'range fixture'
$g.Step()
Assert-Micro ($a.Order -eq 'Move' -and $a.Waypoints.Count -gt 0) 'stale remote pin interrupted march'
Assert-Micro ($g.SubmitGuest($pin) -ne '') 'allowed remote salvo without eligible shooter'
# A roster replacement does not undo the preceding march. Reverting a rejoin
# must not mark the original soldier absent from a roster they no longer own.
Reset-Micro
$a = New-Troop 1 guard 6
$b = New-Troop 1 guard 8
foreach ($cmd in @(
    @{Type='Group';Slot=0;UnitIds=@($a.Id)},
    @{Type='Guard';Detach=$true;UnitIds=@($a.Id)},
    @{Type='Guard';Rejoin=$true;UnitIds=@($a.Id)},
    @{Type='Group';Slot=0;UnitIds=@($b.Id)}
)) {
    Assert-Micro ($g.SubmitGuest([SimCommand]$cmd) -eq '') "undo fixture $($cmd.Type)"
    $g.Step()
    if ($cmd.Detach) { Assert-Micro $a.Detached 'missing original detachment' }
}
Assert-Micro ($g.SubmitGuest([SimCommand]@{Type='Undo'}) -eq '') 'undo guest rejoin'
Assert-Micro (!$a.Detached -and $g.State.Groups[0].Ids[0] -eq $b.Id) 'undo created orphan detachment'
'Micro orders passed: pin, volley, retreat, routed focus, save/load, host validation'
