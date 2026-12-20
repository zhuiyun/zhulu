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

# A four-team reinforcement remains funded by the sender until arrival.
$d=[RealmState]::Create(716,36,0,0,7)
$from=$d.Cells[$d.Local.Capital]
$to=$d.Cells[$d.Powers[1].Capital]
Assert-Realm ($d.Sign(1,'aid') -ne '' -and $d.Sign(1,'defense') -ne '') 'aid without alliance'
foreach($side in 1,2) {
    foreach($pact in 'peace','transit','trade') {
        Assert-Realm ($d.Sign($side,$pact) -eq '') "failed pact $side/$pact"
    }
}
Assert-Realm (($d.Victories -band [RealmState]::LeagueVictory) -ne 0) 'trade league victory'
$weight=$d.Weight(0)
$troops=$to.Garrison
Assert-Realm ($d.Sign(1,'aid') -eq '' -and $d.Sign(1,'aid') -ne '') 'aid cooldown'
Assert-Realm ($d.Weight(0) -eq $weight -and $from.Garrison -eq 20) 'aid deducted before departure'
Assert-Realm ($d.Build($to.Id,'raise') -ne '') 'enemy capital building'
$d=Import-Realm (Export-Realm $d)
$d.Advance(240)
Assert-Realm ($d.Cells[$to.Id].Garrison -eq $troops+4 -and $d.Weight(0) -eq $weight-16) 'aid did not arrive after load'
Assert-Realm ($d.Sign(2,'request') -eq '' -and $d.Sign(2,'war') -eq '') 'declare war mid-flight'
$d.Advance(240)
Assert-Realm (-not $d.Allied(0,2) -and $d.Sign(2,'peace') -ne '' -and $d.Cells[$d.Powers[2].Capital].Garrison -eq 24) 'aid recalled during war'

# A neighbouring ally may intervene only with an active joint-defense pact.
$d=[RealmState]::Create(88,36,0,0,6)
$near=($d.Cells | Where-Object Name -eq '南田')[0]
$near.Owner=1
$near.Garrison=2
$from=$d.Cells[$d.Local.Capital]
foreach($pact in 'peace','transit','defense') {
    Assert-Realm ($d.Sign(1,$pact) -eq '') "joint defense $pact"
}
$d.Jobs.Add([RealmJob]@{Kind='move'; Side=2; To=$near.Id; Next=$near.Id; From=$d.Powers[2].Capital; Number=4; Due=1})
$d.Advance(1)
Assert-Realm ($near.Owner -eq 1 -and $near.Garrison -eq 1 -and $from.Garrison -eq 21) 'defense did not debit reserves'
$from.Crisis=1
$from.CrisisUntil=$d.Time+300
$d.Pause($true)
Assert-Realm ($d.Build($from.Id,'relief') -eq '' -and $d.Jobs.Count -eq 0) 'pause relief'
$d.Pause($false)
$d.Advance(30)
Assert-Realm ($from.CrisisUntil -eq 0 -and $from.Crisis -eq 0) 'relief failed'

$d=[RealmState]::Create(37,576,0,0,8)
Assert-Realm (($d.Cells.Terrain | Sort-Object -Unique).Count -eq 12) 'missing terrain families'
foreach($cell in ($d.Cells | Where-Object Owner -eq -1 | Select-Object -First 4)) {
    $cell.Owner=4
    $cell.Garrison=12
}
$d.Time=86399
$d.Advance(1)
Assert-Realm (-not $d.Powers[4].Minor -and $d.Cells.Where({$_.CrisisUntil -gt $d.Time}).Count -gt 0) 'no promotion or no daily event'
$firstWar=Import-Realm (Export-Realm $d)
$d.Advance(86400)
foreach($n in 866,13745,49241,22548) { $firstWar.Advance($n) }
Assert-Realm ((Export-Realm $d) -ceq (Export-Realm $firstWar)) 'daily changes depended on frame size'
$d=[RealmState]::Create(9,6,0,0,5)
$near=($d.Cells | Where-Object Name -eq '南田')[0]
$near.Owner=0
$d.Local.Food=3000
$d.Local.Metal=1200
$d.Local.Score=50
$d.Time=[RealmState]::Week-1
$d.Advance(2)
$wins=[RealmState]::ProsperityVictory -bor [RealmState]::CouncilVictory -bor [RealmState]::TerritoryVictory
Assert-Realm (($d.Victories -band $wins) -eq $wins -and $d.Time -gt [RealmState]::Week) 'victories interrupted ongoing realm'
# S2: 维持端分段化与欠粮分级软惩罚。只验结构契约，不断言 [PLACEHOLDER] 系数。
$q=[RealmState]::Create(999,144,0,0,12,1)
$capital=$q.Local.Capital
$q.Local.RationCarry=300
Assert-Realm ($q.Build($capital,'raise') -eq '') 'arrears still hard-blocks recruiting'
$job=$q.Jobs[$q.Jobs.Count-1]
Assert-Realm ($job.Kind -eq 'raise' -and $job.Due -gt $q.Time+45) 'no efficiency penalty on arrears'
Assert-Realm ($q.Local.Food -lt 260-30 -and $q.Local.RationCarry -eq 300) 'penalty consumed arrears or skipped cost'
$a=[RealmState]::Create(188,36,0,0,7,1)
$b=[RealmState]::Create(188,36,0,0,7,1)
$a.Advance(3600); $b.Advance(3600)
Assert-Realm ((Export-Realm $a) -ceq (Export-Realm $b)) 'S2 upkeep broke deterministic replay'
Write-Host "Realm diplomacy PASS: war, aid, joint defense, disaster relief, power growth, four nonterminal victories, 12 terrains; S2 arrears tier and replay"
# Use the exact price displayed at order time, including the delegated spending limits.
$t=[RealmState]::Create(999,144,0,0,12,1)
$t.Local.RationCarry=10000
$price=$t.BuildCostText($t.Player,'raise') -split ' / '
$grain=[int]$price[0]
$iron=[int]$price[1]
Assert-Realm ($grain -gt 30 -and $iron -gt 5) 'base quote during arrears'
$build=[RealmState].GetMethod('BuildFor',[Reflection.BindingFlags]'Instance,NonPublic')
$argsForBuild=@([int]$t.Player,[int]$t.Local.Capital,'raise',-1,$true)
$t.Local.Budget=$grain-1
$t.Local.Food=$grain+80
$metal=$t.Local.Metal
Assert-Realm ($build.Invoke($t,$argsForBuild) -ne '' -and $t.Local.Food -eq ($grain+80)) 'delegation exceeded budget'
$t.Local.Budget=$grain
$t.Local.Food--
Assert-Realm ($build.Invoke($t,$argsForBuild) -ne '' -and $t.Local.Budget -eq $grain) 'delegation consumed reserve'
$t.Local.Food++
Assert-Realm ($build.Invoke($t,$argsForBuild) -eq '' -and $t.Local.Food -eq 80 -and $t.Local.Budget -eq 0 -and $t.Local.Metal -eq ($metal-$iron)) 'delegation quote mismatch'
