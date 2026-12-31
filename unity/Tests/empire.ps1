using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
function Check($ok,$why) {if(!$ok){throw $why}}
$map=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes")
$r=[RealmState]::CreateWorld(1,4,0,0,1,$map)
$r.EnableDirectControl()
$r.EnableEmpire()
Check (($r.Pawns | Where-Object Order -eq Gather).Count -eq 4) 'opening idle'
Check (($r.Local.Gathering | Where-Object Resource -eq 0).Count -eq 2) 'opening balance'
$pace=[RealmState].GetMethod('PawnSpeed',[Reflection.BindingFlags]'NonPublic,Instance')
$roles=@{guard=2.5;pike=2.6;bow=2.8;cavalry=4.5;breaker=1.4;medic=2.9;farmer=3;scout=5}
$speeds=foreach($troop in [RealmState]::Units){
  $actor=[WorldPawn]::new()
  $actor.Kind=if($troop -eq 'farmer'){'Farmer'}elseif($troop -eq 'scout'){'Scout'}else{'Army'}
  $actor.Troop=$troop
  $rate=$pace.Invoke($r,@($actor))
  if($roles.ContainsKey($troop)){
    $expected=$roles[$troop]*4.5*$r.WorldUnit*1.5*.75*.75
    Check ([math]::Abs($rate-$expected) -lt .0001) "role-dependent movement $troop"
  }
  $rate
}
Check (($speeds|Sort-Object -Unique).Count -eq [RealmState]::Units.Length) 'duplicate role pace'
$column=[RealmState].GetMethod('ColumnSpeed',[Reflection.BindingFlags]'NonPublic,Static')
$job=[RealmJob]::new(); $job.Units=[int[]]@(3,4,0); $job.Number=3
Check ([math]::Abs($column.Invoke($null,@($job))-.42) -lt .0001) 'column ignored slowest siege unit'
$job.Number=1
Check ([math]::Abs($column.Invoke($null,@($job))-1.35) -lt .0001) 'cavalry pace lost after casualties'
Check (([RealmState]::Sites | ForEach-Object {[RealmState]::WorldBuildModel($_)} | Sort-Object -Unique).Count -eq 12) 'duplicate building models'
Check ([RealmState]::WorldBuildModel('camp') -eq 'Barracks') 'wrong barracks'
$c=$r.Cells[$r.Local.Capital]
Check ($r.Found($c.X,$c.Y) -eq '') 'found'
Check ($r.Local.Wood -eq 0 -and $r.Local.Metal -eq 0 -and $r.Local.Coins -eq 860) 'legacy resources'
Check ($r.PlaceWorldBuilding('ore',$c.X+8,$c.Y) -ne '') 'mine'
Check ($r.Enlist(0,-1,4,1) -ne '') 'facility bypass'
Check ($r.Enlist(0,-1,6,99) -ne '') 'overpopulation'
$r.Local.Coins=5000
Check ($r.UpgradeTown(0) -eq '') 'level two'
Check ($r.WallLine($c.X+8,$c.Y,1,0,13) -ne '') 'wall cap'
Check ($r.WallLine($c.X+8,$c.Y,0,0,2) -ne '') 'wall direction'
Check ($r.WallLine($c.X+8,$c.Y,1,0,0) -ne '') 'zero wall'
foreach($kind in [RealmState]::Sites[1..11]){
  $ok=$false
  for($x=-14;$x -le 14 -and !$ok;$x++){for($y=-14;$y -le 14 -and !$ok;$y++){
    $ok=$r.PlaceWorldBuilding($kind,$c.X+$x,$c.Y+$y) -eq ''
  }}
  Check $ok "place $kind"
}
$r.Advance(35)
Check ($r.ValidWorld() -and $r.Buildings.Count -eq 11) 'invalid buildings'
Check ($r.UpgradeTown(0) -eq '') 'level three'
foreach($i in 0..6){
  $id=[RealmState]::Facility[$i]-1
  $f=$r.Local.Food
  $money=$r.Local.Coins
  Check ($r.Enlist(0,$id,$i,1) -eq '') "enlist $i"
  Check ($f-$r.Local.Food -eq [RealmState]::Grain[$i] -and $money-$r.Local.Coins -eq [RealmState]::Cash[$i]) "price $i"
}
$opts=[JsonSerializerOptions]::new(); $opts.IncludeFields=$true; $opts.IgnoreReadOnlyProperties=$true
$r=[JsonSerializer]::Deserialize([JsonSerializer]::Serialize($r,[RealmState],$opts),[RealmState],$opts)
Check ($r.ValidWorld() -and $r.Orders.Count -ge 7) 'pending save'
$r.Advance(100)
Check ($r.WorkerResource(4) -ge 0) 'new farmer idle'
Check ($r.AssignWorker(4,0) -eq '') 'fifth worker'
Check ($r.ValidWorld()) 'invalid worker save'
foreach($kind in [RealmState]::Units[0..5]) {Check (($r.Pawns|Where-Object Troop -eq $kind).Count -gt 0) "missing $kind"}
# The same facility queues serially. A different facility progresses concurrently.
$camp=($r.Buildings|Where-Object Kind -eq camp).Id
$shop=($r.Buildings|Where-Object Kind -eq workshop).Id
$r.Local.Coins=$r.Local.Food=4000
$guards=$r.Local.Drilled[0]
$breakers=$r.Local.Drilled[4]
# A separate snapshot keeps the existing normal-price queue scenario unchanged.
$debt=[JsonSerializer]::Deserialize([JsonSerializer]::Serialize($r,[RealmState],$opts),[RealmState],$opts)
$debt.Local.RationCarry=10000
$quote=$debt.TrainingCost(0)
Check ($quote.Food -gt 30 -and $quote.Coins -gt 10 -and $quote.Duration -gt 8) 'barracks ignored arrears'
$debt.Local.Food=$quote.Food*2
$debt.Local.Coins=$quote.Coins*2
Check ($debt.Affordable(0) -eq 2 -and $debt.Enlist(0,$camp,0,3) -ne '') 'arrears affordability'
Check ($debt.Enlist(0,$camp,0,2) -eq '' -and $debt.Local.Food -eq 0 -and $debt.Local.Coins -eq 0) 'arrears charge'
$debt.Local.RationCarry=0
$debt=[JsonSerializer]::Deserialize([JsonSerializer]::Serialize($debt,[RealmState],$opts),[RealmState],$opts)
$ticket=$debt.Orders | Where-Object { $_.Side -eq 0 -and $_.Facility -eq $camp } | Select-Object -First 1
Check ($ticket.Next -eq ($debt.Time+$quote.Duration) -and $debt.ValidWorld()) 'order changed after load'
$debt.Advance($quote.Duration)
Check ($ticket.Count -eq 1) 'per-unit training deadline'
$beforeFood=$debt.Local.Food
$beforeCoins=$debt.Local.Coins
$debt.CancelProduction($ticket)
Check ($debt.Local.Food -eq ($beforeFood+$quote.Food) -and $debt.Local.Coins -eq ($beforeCoins+$quote.Coins)) 'refund must use original cost'
$legacy=[Production]::new()
$legacy.Unit=0
$legacy.End=16
$legacy.Count=2
Check ($legacy.Next -eq 8 -and $legacy.FoodPerUnit -eq 30 -and $legacy.CoinsPerUnit -eq 10) 'legacy production defaults'
Check ($r.Enlist(0,$camp,0,6) -eq '') 'six shields'
Check ($r.Enlist(0,$camp,1,2) -eq '') 'two spears'
Check ($r.Enlist(0,$shop,4,1) -eq '') 'workshop parallel'
$r.Advance(7)
Check ($r.Local.Drilled[0] -eq $guards) 'early release'
$r.Advance(1)
Check ($r.Local.Drilled[0] -eq $guards+1 -and $r.Reserved(0) -eq 11) 'first at 8s'
$r.Advance(8)
Check ($r.Local.Drilled[0] -eq $guards+2) 'second at 16s'
$r=[JsonSerializer]::Deserialize([JsonSerializer]::Serialize($r,[RealmState],$opts),[RealmState],$opts)
$r.Advance(19)
Check ($r.Local.Drilled[0] -eq $guards+4 -and $r.Local.Drilled[4] -eq $breakers+1) 'parallel after load'
$order=$r.Orders|Where-Object { $_.Side -eq 0 -and $_.Unit -eq 0 }
$food=$r.Local.Food
$cash=$r.Local.Coins
$r.CancelProduction($order)
Check ($r.Local.Food -eq $food+60 -and $r.Local.Coins -eq $cash+20 -and $r.Reserved(0) -eq 2) 'refund only two'
$spears=$r.Local.Drilled[1]
$r.Advance(8)
Check ($r.Local.Drilled[1] -eq $spears+1) 'next queue begins immediately'
$r.Advance(8)
Check ($r.Local.Drilled[1] -eq $spears+2 -and $r.Reserved(0) -eq 0) 'queue done'
$ai=[RealmState]::CreateWorld(9,4,0,0,1,$map)
$ai.AllAI=$ai.WatchWorld=$true
$ai.EnableEmpire();$ai.Advance(1800)
Check ($ai.ValidWorld() -and $ai.Local.Founded -and $ai.Local.Infrastructure[4] -gt 0 -and ($ai.Local.Drilled|Measure-Object -Sum).Sum -gt 0) 'AI'
$ai.Advance(21600)
Check ($ai.ValidWorld() -and $ai.Time -eq 23400) 'late AI faction initialization'
'PASS 12 buildings, 7 military units, 2 resources, farmer, queue persistence, AI'
# Exercise real campaign navigation and manual priorities.
$plots=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/CampaignPlots.bytes")
$open=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/OpenPlots.bytes")
$land=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Clearance.bytes")
foreach($seed in @(2718)+(0..11)){
  $r=[RealmState]::CreateWorld($seed,4,0,0,1,$map)
  $r.InstallCampaignPlots($plots)
  $r.AttachOpenPlots($open)
  $r.AttachClearance($land)
  $r.EnableDirectControl()
  $r.EnableEmpire()
  Check (($r.Pawns|Where-Object Order -eq Gather).Count -eq 4) "idle worker seed $seed"
  Check (($r.Local.Gathering|Where-Object Resource -eq 0).Count -eq 2) "imbalance seed $seed"
  foreach($p in ($r.Pawns|Where-Object Order -eq Gather)){
    Check ($r.Local.Gathering[$p.Worker].Due -eq $p.Arrives+12 -and $p.Arrives -gt 0) 'no journey'
  }
  if($seed -eq 2718){Write-Host "opening jobs $($r.Local.Gathering.Resource)"}
  Check ($r.StopPawn(3) -eq '') 'manual stop'
  Check ($r.AssignWorker(1,2) -eq '') 'manual trade'
  Check ($r.AssignWorker(0,0) -eq '') 'manual field'
  $r.Cells[$r.Local.Capital].OpeningHarvest=[int[]]@(59,0,0)
  $r.Advance(60)
  Check ($r.WorkerResource(3) -eq -1 -and $r.WorkerResource(1) -eq 2) 'manual job overridden'
  Check ($r.GatherLeft(0) -eq 0 -and $r.WorkerResource(0) -gt 0 -and $r.WorkerResource(2) -gt 0) 'depleted field'
  $copy=[JsonSerializer]::Deserialize([JsonSerializer]::Serialize($r,[RealmState],$opts),[RealmState],$opts)
  $copy.EnableDirectControl()
  $copy.EnableEmpire()
  Check ($copy.WorkerResource(3) -eq -1 -and $copy.Local.Gathering[1].Due -eq $r.Local.Gathering[1].Due) 'load restarted work'
}
Write-Host 'PASS automatic gathering, travel, manual assignment, stop, depletion and reload'
# Compare horizontal/depth bounds of the actual packed meshes with placement radii.
foreach($kind in [RealmState]::Sites[1..11]){
  $model=[RealmState]::WorldBuildModel($kind)
  $file=[IO.File]::OpenRead("$assets/Resources/ZhuluWorld/Stream/Model_$model.bytes")
  $reader=[IO.BinaryReader]::new([IO.Compression.GZipStream]::new($file,[IO.Compression.CompressionMode]::Decompress))
  try {
    Check ([Text.Encoding]::ASCII.GetString($reader.ReadBytes(4)) -eq 'ZWM2') "format $kind"
    $unit=$reader.ReadUInt16()
    [void]$reader.ReadBytes($reader.ReadByte())
    $n=$reader.ReadUInt16()
    [void]$reader.ReadUInt16()
    $max=0
    for($i=0;$i -lt $n;$i++){
      $x=[math]::Abs([int]$reader.ReadInt16())
      [void]$reader.ReadInt16()
      $z=[math]::Abs([int]$reader.ReadInt16())
      $max=[math]::Max($max,[math]::Max($x,$z))
    }
    $extent=$max*[RealmState]::SiteScale($kind)/$unit
    Check ($extent -ge 1.99 -and $extent -le [RealmState]::BuildingRadius($kind)+.001) "extent $kind $extent"
  }finally{$reader.Dispose()}
}
Check ([math]::Abs(6*[RealmState]::SiteScale('wall')-[RealmState]::WallStep) -lt .001) 'wall gap'
Check ([Math]::Abs([RealmState]::KeepScale - 0.56) -lt 0.00001) 'capital size'
'PASS 11 site mesh bounds, wall spacing and capital scale'
