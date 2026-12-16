# Run from a clean pwsh process. No device or Unity runtime required.
using namespace Zhulu.Simulation
using namespace Zhulu.Presentation
using namespace System.Text.Json
$ErrorActionPreference = 'Stop'
$scripts = Join-Path $PSScriptRoot '../Assets/Scripts'
Add-Type -Path @((Get-ChildItem "$scripts/Simulation" -Recurse -Filter '*.cs').FullName + (Resolve-Path "$scripts/Presentation/Storage/SlotStore.cs").Path)
function Assert-Realm($ok,[string]$why) { if (-not $ok) { throw $why } }
$options = [JsonSerializerOptions]::new()
$options.IncludeFields=$true
$options.IgnoreReadOnlyProperties=$true
function Export-Realm([RealmState]$realm) { [JsonSerializer]::Serialize($realm,[RealmState],$options) }
function Import-Realm([string]$json) { [JsonSerializer]::Deserialize($json,[RealmState],$options) }

foreach ($size in [RealmState]::Sizes) {
    foreach ($side in 0..3) {
        $r = [RealmState]::Create(188,$size,$side,0,($size-1),1)
        $capital=$r.Local.Capital
        $near=($r.Cells | Where-Object Name -eq '南田')[0]
        Assert-Realm ($r.Cells.Count -eq $size -and $r.Powers.Count -eq $size-1) "bad seats $size"
        Assert-Realm ($r.Adjacent($capital,$near.Id) -and $near.Visible -and $near.Owner -eq -1) "blocked start $capital"
        Assert-Realm ($r.Cells.Where({$_.Known}).Count -le 5) 'fog leaked'
    }
}
$test=[RealmState]::Create(3,36,0,0,7,1)
$test.Pause($true)
$before=$test.Local.Food
Assert-Realm ($test.Build($test.Local.Capital,'road') -eq '' -and $test.Build($test.Local.Capital,'mine') -eq '') 'pause queue'
$test.Advance(3600)
Assert-Realm ($test.Time -eq 0 -and $test.Local.Food -eq $before -and $test.Pending.Count -eq 2) 'pause spent resources'
$test=Import-Realm (Export-Realm $test)
$test.Pause($false)
Assert-Realm ($test.Pending.Count -eq 0 -and $test.Jobs.Count -eq 1 -and $test.Local.Food -eq ($before-60)) 'resume must revalidate'
$test.Advance(60)
Assert-Realm ($test.Cells[$test.Local.Capital].Road) 'queued road missing'
$r=[RealmState]::Create(718,36,0,1,7,1)
$capital=$r.Local.Capital
$near=($r.Cells | Where-Object Name -eq '南田')[0]
$garrison=$r.Cells[$capital].Garrison
Assert-Realm ($r.Build($capital,'raise') -eq '') 'raise failed'
Assert-Realm ($r.Build($capital,'mine') -ne '') 'double project'
$r.Advance(45)
Assert-Realm ($r.Cells[$capital].Garrison -eq $garrison+2) 'recruit completion'
Assert-Realm ($r.Sign(1,'peace') -eq '' -and $r.Sign(1,'transit') -eq '' -and $r.Allied(0,1)) 'alliance'
Assert-Realm ($r.Sign(1,'trade') -eq '') 'trade'
$config=$null
Assert-Realm ($r.TakeOver($capital,$near.Id,12,[ref]$config) -eq '') 'front not started'
Assert-Realm ($r.March($capital,$near.Id,2) -ne '') 'concurrent front march'
$game=[FordGameHost]::new()
$game.CreateMatch($config)
$game.State.Units.RemoveAt(0)
$r.UpdateFront($game.State)
Assert-Realm ($r.Attackers -eq 11 -and $r.AttackWeight -gt 0 -and $r.Cells[$near.Id].Garrison -eq 0) 'front accounting'
$backup=Import-Realm (Export-Realm $r)
$backup.ResolveFront($game.State,$true)
$backup.ResolveFront($game.State,$true)
Assert-Realm ($backup.Cells[$capital].Garrison -eq $garrison+1 -and -not $backup.InBattle) 'withdraw duplicated units'
$game.State.Winner=0
$r.ResolveFront($game.State,$false)
Assert-Realm ($r.Cells[$near.Id].Owner -eq 0 -and $r.Cells[$near.Id].Garrison -eq 11) 'territory not awarded'
$weight=$r.Weight(0)
Assert-Realm ($r.March($capital,$near.Id,4) -eq '' -and $r.Weight(0) -eq $weight) 'march supply'
Assert-Realm ($r.Delegate(2) -eq '') 'delegation'
$folder=Join-Path ([IO.Path]::GetTempPath()) ("zhulu-"+[guid]::NewGuid().ToString('N'))
$store=[SlotStore]::new($folder)
try {
    $data=Export-Realm $r
    $store.Write('worldM0','千川全境',$data)
    Assert-Realm ($store.Title('worldM0') -eq '千川全境') 'prefetch title'
    $store.Write('worldM0','第二次',$data)
    [IO.File]::WriteAllText((Join-Path $folder 'worldM0.zl'),'bad')
    Assert-Realm ($store.Read('worldM0') -ceq $data) 'corruption fallback'
    $b=Import-Realm ($store.Read('worldM0'))
    $duration=[RealmState]::Week+21601
    $r.Advance($duration)
    $remaining=$duration
    while($remaining -gt 0) {
        $slice=[Math]::Min(7763,$remaining)
        $b.Advance($slice)
        $remaining-=$slice
    }
    Assert-Realm ((Export-Realm $b) -ceq (Export-Realm $r)) 'frame-dependent schedule'
    Assert-Realm ($r.Time -gt [RealmState]::Week -and $r.History.Count -eq 1) '168 hour limit'
    Assert-Realm (-not $r.Allied(0,1) -and $r.Local.Policy -eq 0) 'treaty or delegation did not expire'
    Assert-Realm ($r.Cells.Where({$_.Garrison -lt 0}).Count -eq 0) 'negative garrison'
    Write-Host "Realm PASS 5 sizes, 4 origins, fronts, economy, diplomacy, saved replay, backup and $($r.Time)s continuity"
}
finally {
    foreach($file in 'worldM0.zl','worldM0.zl.bak','worldM0.zl.tmp') {
        $path=Join-Path $folder $file
        if([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
    }
    if([IO.Directory]::Exists($folder)) { [IO.Directory]::Delete($folder,$false) }
}
