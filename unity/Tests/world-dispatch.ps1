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
$c=$r.Cells[$r.Local.Capital]
Check ($r.Found($c.X,$c.Y) -eq '') 'found'
$r.Local.Coins=5000
$r.Local.Food=5000
$ids=[Collections.Generic.List[int]]::new()
foreach($x in -14,14){
    Check ($r.PlaceWorldBuilding('camp',$c.X+$x,$c.Y) -eq '') 'camp'
    $ids.Add($r.Buildings[-1].Id)
}
$r.Advance(40)
$before=$r.Local.Food
Check ($r.TrainTogether($ids,$ids[0],0,5) -eq '') 'split'
$line=@($r.Orders|Where-Object Side -eq 0)
Check ($line.Count -eq 2 -and $line[0].Count -eq 3 -and $line[1].Count -eq 2) 'balance'
Check ($before-$r.Local.Food -eq 5*[RealmState]::Grain[0]) 'paid once'
Check ($r.TrainTogether($ids,$ids[0],0,99) -ne '' -and $r.Reserved(0) -eq 5) 'atomic'
foreach($b in $r.Buildings|Where-Object Kind -eq camp){
    $b.RallyGroup=2
    $b.RallyEnabled=$true
    $b.RallyX=$b.X
    $b.RallyY=$b.Y+8
}
$deadline=$line[0].End
Check ($r.Enlist(0,$ids[0],1,1) -eq '') 'second'
Check ($r.Enlist(0,$ids[0],2,1) -eq '') 'third'
Check ($r.Prioritize($r.Orders[-1]) -and $line[0].End -eq $deadline) 'priority'
Check ($r.Orders[1].Unit -eq 2) 'insert'
$r.Advance([RealmState]::Seconds[0])
$army=@($r.Pawns|Where-Object Troop -eq guard)
Check ($army.Count -eq 2 -and ($army|Where-Object CommandGroup -ne 2).Count -eq 0) 'assignment'
Check ($army[0].Order -eq 'Move' -and $army[0].Route.Length -ge 4) 'rally route'
Check ($r.ValidWorld()) 'invalid rally state'
Check ($r.EmployIdle(75) -eq 0 -and $r.FoodShare -eq 75) 'preserve assignments'
'PASS joint training, priority, deployment and idle allocation'
$one=[int[]]@($army[0].Id)
$x=[float]$army[0].ToX
$y=[float]$army[0].ToY
$marks=[float[][]]::new(1)
$marks[0]=[float[]]@($x,$y,($x+2),($y+2))
Check ($r.MarchWaypoints($one,$marks) -eq '' -and $army[0].Route.Length -ge 6) 'two waypoint march'
$army[0].Patrol=$true
$end=$army[0].Arrives
$r.Advance([int]($end-$r.Time))
Check ($army[0].Patrol -and $army[0].Arrives -gt $end) "reverse patrol"
# Restore a live patrol while a second facility is still turning out troops.
$opt=[JsonSerializerOptions]::new()
$opt.IncludeFields=$true
$opt.IgnoreReadOnlyProperties=$true
function DispatchCopy($state) {
    $json=[JsonSerializer]::Serialize($state,[RealmState],$opt)
    return [JsonSerializer]::Deserialize($json,[RealmState],$opt)
}
$copy=DispatchCopy $r
$patrol=$copy.Pawn($one[0])
Check ($copy.ValidWorld() -and $patrol.Patrol -and $patrol.Arrives -eq $army[0].Arrives) 'patrol reload'
Check ($copy.FoodShare -eq 75 -and $copy.Reserved(0) -eq $r.Reserved(0)) 'work or queue lost'
Check (@($copy.Buildings | Where-Object { $_.RallyEnabled -and $_.RallyGroup -eq 2 }).Count -eq 2) 'lost rally'
$at=$patrol.Arrives
$copy.Advance([int]($at-$copy.Time))
Check ($patrol.Patrol -and $patrol.Arrives -gt $at) 'patrol stopped on reload'
$old=$army[0].Route
$marks[0][0]=[float]::NaN
Check ($r.MarchWaypoints($one,$marks) -ne '' -and [object]::ReferenceEquals($old,$army[0].Route)) 'invalid route replaced order'
$r.WatchWorld=$true
Check ($r.MarchWaypoints($one,$marks) -ne '') 'spectator command'
'PASS route continuation and atomic rejection'
$r.WatchWorld=$false
$r.Advance(150)
$r.ToggleMuster(2)
Check ($r.Replenishing(2)) 'no template'
$lost=($r.Pawns | Where-Object CommandGroup -eq 2)[0]
[void]$r.Pawns.Remove($lost)
$r.Advance(5)
Check (@($r.Orders|Where-Object Reinforce -eq 2).Count -eq 1) 'duplicate or missing refill'
$copy=DispatchCopy $r
Check ($copy.Replenishing(2) -and $copy.Reserved(0) -eq 1) 'muster lost during load'
$copy.Advance(30)
Check ($copy.Reserved(0) -eq 0 -and @($copy.Pawns | Where-Object CommandGroup -eq 2).Count -eq 7) 'duplicate replacement after load'
$r.Advance(30)
Check (@($r.Orders|Where-Object Reinforce -eq 2).Count -eq 0) 'refill loop'
$r.ToggleMuster(2)
$camp=($r.Buildings|Where-Object Kind -eq camp)[0]
$camp.RepeatUnitPlusOne=1
$r.TrainingReserve=99999
$r.Advance(5)
Check ($r.Reserved(0) -eq 0) 'reserve ignored'
$r.TrainingReserve=100
$r.Advance(5)
Check ($r.Reserved(0) -eq 1) 'auto train did not resume'
'PASS replacement count, repeat and reserves'
# Preserve partially completed production across multiple camps and a save.
$copy=DispatchCopy $r
foreach($site in $copy.Buildings){$site.RepeatUnitPlusOne=0}
Check ($copy.UpgradeTown(0) -eq "") "room for batch"
$active=$copy.Orders.Find([Predicate[Production]]{param($o) $o.Side -eq 0})
$other=$ids[1]
Check ($copy.Enlist(0,$active.Facility,1,2) -eq '') 'pending batch A'
$pending=$copy.Orders[-1]
Check ($copy.Enlist(0,$active.Facility,2,1) -eq '') 'remaining queue'
$last=$copy.Orders[-1]
Check ($copy.Enlist(0,$other,0,3) -eq '') 'pending batch B'
$second=$copy.Orders[-1]
$copy.Advance(2)
$deadline=$active.End
$batch=[Production[]]@($pending,$pending,$second)
$coins=$copy.Local.Coins
$grain=$copy.Local.Food
$copy.WatchWorld=$true
Check ($copy.CancelSelected($batch) -eq 0) 'spectator refund'
$copy.WatchWorld=$false
Check ($copy.CancelSelected($batch) -eq 5) 'wrong refund count'
Check ($copy.Local.Coins-$coins -eq 60 -and $copy.Local.Food-$grain -eq 140) 'wrong refund'
Check ($copy.CancelSelected($batch) -eq 0 -and $active.End -eq $deadline -and $last.End -eq $deadline+10) 'duplicate or retiming'
Check ($copy.Reserved(0) -eq 2) 'population release'
'PASS multi-site batch refund and retained progress'
