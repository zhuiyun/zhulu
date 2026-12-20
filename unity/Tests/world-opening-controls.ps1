using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$options=[JsonSerializerOptions]::new()
$options.IncludeFields=$true
$options.IgnoreReadOnlyProperties=$true
function Check($ok,$why) { if(!$ok) { throw $why } }
function Save($r) { [JsonSerializer]::Serialize($r,[RealmState],$options) }
function Load($s) { [JsonSerializer]::Deserialize($s,[RealmState],$options) }
function NewWorld($map=2,$seed=0) {
    $world=[RealmState]::CreateWorld($seed,$map,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map$map.bytes"))
    # Keep shortage/depletion fixtures independent of the new starting allowance.
    foreach($f in $world.Powers) { $f.Food=0; $f.Wood=0; $f.Metal=0; $f.Coins=0; $f.Horses=0 }
    return $world
}
foreach($name in '', ' ', '<b>名字</b>', "坏`n名字", '一二三四五六七八九') {
    Check ([RealmState]::NameProblem($name) -ne '') "accepted invalid name: $name"
}
Check ([RealmState]::CapitalTitle('逐鹿城') -eq '逐鹿城') 'doubled city suffix'
foreach($map in 0..4) { foreach($seed in 0..11) {
    $r=NewWorld $map $seed
    $generated=@($r.Powers | ForEach-Object { $_.Name })
    Check (@($generated -match '\d').Count -eq 0) "numeric faction name $map/$seed"
    Check (@($generated | Sort-Object -Unique).Count -eq $generated.Count) "duplicate faction name $map/$seed"
    $openingSeat=$r.Cells[$r.Local.Capital]
    $name="长原$seed"
    Check ($r.SetOpeningName($name) -eq '' -and $r.Local.CustomName) 'opening name rejected'
    Check ($r.Found($openingSeat.X,$openingSeat.Y) -ne '') 'unfunded founding spent resources'
    foreach($i in 0..3) { Check ($r.AssignWorker($i,($i%3)) -eq '') 'cannot select a worker task' }
    $r.Advance(5)
    $due=$r.Local.Gathering[0].Due
    Check ($r.AssignWorker(0,0) -eq '' -and $r.Local.Gathering[0].Due -eq $due) 'repeat tap restarts collection'
    $r.Pause($true); $r.Advance(100)
    Check ($r.Time -eq 5 -and $r.Local.Food -eq 0) 'paused collection ran'
    $r.Pause($false); $r.Advance(19)
    Check ($r.Local.Food -eq 160 -and $r.Local.Wood -eq 60 -and $r.Local.Metal -eq 30) 'opening resource timing'
    Check ($r.Found($openingSeat.X,$openingSeat.Y) -eq '' -and $openingSeat.Name -eq ($name+'城')) 'named main city cannot be founded'
    Check ($r.SetOpeningName('覆盖') -ne '') 'renamed a running game'
    $copy=Load (Save $r)
    $r.Advance(120)
    foreach($i in 1..120) { $copy.Advance(1) }
    Check ((Save $copy) -ceq (Save $r)) 'save/reload or segmented gathering changed outcomes'
    Check ($r.AssignWorker(2,-1) -eq '') 'cannot stop selected worker'
    $iron=$r.Local.Metal; $r.Advance(12)
    Check ($r.Local.Metal -eq $iron) 'stopped worker still collects'
    foreach($resource in 0..2) {
        while($r.GatherLeft($resource) -gt 0) { Check ($r.Gather($resource) -eq '') 'cannot exhaust larger resource pool' }
        Check ($r.Gather($resource) -ne '' -and $r.GatherLeft($resource) -eq 0) 'finite resource overflow'
    }
    $r.Advance(12)
    foreach($worker in 0..3) { Check ($r.WorkerResource($worker) -eq -1) 'exhausted task did not stop' }
    Check ($r.ValidWorld()) 'invalid world after automatic gathering'
} }

# Packed counters from pre-upgrade saves must migrate independently, even beyond 9 rounds.
$r=NewWorld
$openingSeat=$r.Cells[$r.Local.Capital]; $openingSeat.Harvest=426
Check ($r.GatherLeft(0) -eq 54 -and $r.GatherLeft(1) -eq 58 -and $r.GatherLeft(2) -eq 56) 'legacy usage reset'
foreach($i in 1..12) { Check ($r.Gather(0) -eq '') 'legacy gather failed' }
Check ($r.GatherLeft(0) -eq 42 -and $r.GatherLeft(1) -eq 58 -and $r.GatherLeft(2) -eq 56) 'resource counters carried into each other'
$copy=Load (Save $r)
Check ($copy.GatherLeft(0) -eq 42) 'migration did not survive save'
$copy.Local.Gathering=@([WorldWorker]::new())
Check (!$copy.ValidWorld()) 'malformed task save accepted'

# Unity JsonUtility writes uninitialized array fields as empty arrays. Loading
# that representation must retain legacy counters and allow the first worker order.
$r=NewWorld
foreach($cell in $r.Cells) { $cell.OpeningHarvest=[int[]]@() }
foreach($power in $r.Powers) { $power.Gathering=[WorldWorker[]]@() }
$r.Cells[$r.Local.Capital].Harvest=426
$r=Load (Save $r)
Check ($r.ValidWorld()) 'Unity empty optional arrays rejected'
Check ($r.GatherLeft(0) -eq 54 -and $r.GatherLeft(1) -eq 58 -and $r.GatherLeft(2) -eq 56) 'Unity empty array reset legacy usage'
Check ($r.AssignWorker(0,0) -eq '') 'Unity empty worker array cannot accept orders'
$r.Advance([RealmState]::WorkerSeconds)
Check ($r.Local.Food -eq 40 -and $r.GatherLeft(0) -eq 53 -and $r.ValidWorld()) 'Unity empty array failed to resume collection'
$copy=Load (Save $r)
Check ($copy.ValidWorld() -and $copy.WorkerResource(0) -eq 0 -and $copy.GatherLeft(0) -eq 53) 'active worker or migrated usage lost'
foreach($invalid in @(@(0),@(0,0),@(0,0,0,0),@(-1,0,0),@(61,0,0))) {
    $copy=Load (Save $r)
    $copy.Cells[$copy.Local.Capital].OpeningHarvest=[int[]]$invalid
    Check (!$copy.ValidWorld()) 'malformed opening usage accepted'
}

# Fund the first expansion and 20 real recruitment batches from this opening alone.
$r=NewWorld; $openingSeat=$r.Cells[$r.Local.Capital]
foreach($resource in 0..2) { foreach($i in 1..60) { $null=$r.Gather($resource) } }
Check ($r.Local.Food -eq 2400 -and $r.Local.Wood -eq 1800 -and $r.Local.Metal -eq 900) 'opening totals differ'
Check ($r.Found($openingSeat.X,$openingSeat.Y) -eq '') 'budget founding failed'
Check ($r.Build($openingSeat.Id,'road') -eq '') 'budget road failed'; $r.Advance(60)
Check ($r.Build($openingSeat.Id,'mine') -eq '') 'budget improvement failed'; $r.Advance(90)
foreach($i in 1..20) { Check ($r.Build($openingSeat.Id,'raise') -eq '') 'opening cannot afford 20 recruitment batches'; $r.Advance(45) }
Check ($openingSeat.Garrison -ge 46 -and $r.Local.Food -gt 0 -and $r.Local.Metal -gt 0) 'recruitment did not finish with reserves'
Write-Host 'Opening PASS: 60 starts, named cities, timed worker orders, pause/stop, save replay, legacy counters, depletion and 20 recruitment batches'

$legacy=NewWorld 4 1
$legacy.Powers[0].CustomName=$true
$legacy.Powers[0].Name='云·1'
$legacy.Powers[6].Name='白马城·7'
$legacy.Powers[7].Name='白马城·8'
$legacy.Cells[$legacy.Powers[6].Capital].Name='白马城·7城'
$legacy.Cells[$legacy.Powers[7].Capital].Name='白马城·8'
$legacy.RestorePowerNames()
Check ($legacy.Powers[0].Name -eq '云·1') 'changed custom name'
Check ($legacy.Powers[6].Name -notmatch '\d' -and $legacy.Powers[7].Name -notmatch '\d' -and $legacy.Powers[6].Name -ne $legacy.Powers[7].Name) 'legacy power names'
Check ($legacy.Cells[$legacy.Powers[6].Capital].Name -eq $legacy.Powers[6].Name -and $legacy.Cells[$legacy.Powers[7].Capital].Name -eq $legacy.Powers[7].Name) 'legacy capital names'
$stable=Save $legacy
$legacy.RestorePowerNames()
Check ((Save $legacy) -ceq $stable) 'unstable power names'
