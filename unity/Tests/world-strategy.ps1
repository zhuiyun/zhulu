using namespace Zhulu.Simulation
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
function Check($ok,$why) { if(!$ok) { throw $why } }

# A narrow river runs between grid centres. Only the bridge is open.
$bridge=[Func[single,single,bool]]{param($x,$y) [Math]::Abs($x-6) -gt .51 -or $y -ge 6}
$route=[WorldRouting]::Find(1,1,11,1,$bridge,2,12,10)
Check ($route.Length -gt 4) 'ignored river between samples'
for($i=2;$i -lt $route.Length;$i+=2) {
    foreach($n in 0..40) {
        $t=$n/40
        Check ($bridge.Invoke($route[$i-2]*(1-$t)+$route[$i]*$t,$route[$i-1]*(1-$t)+$route[$i+1]*$t)) 'crossed river outside bridge'
    }
}
$corner=[Func[single,single,bool]]{param($x,$y) ($x -lt 2) -eq ($y -lt 2)}
Check ($null -eq [WorldRouting]::Find(1,1,3,3,$corner,2,4,4)) 'diagonal corner cut'
Check ([WorldRouting]::Find(.2,.8,9.7,7.9,[Func[single,single,bool]]{$true},2,10,8).Length -eq 4) 'open field detour'

function Board {
    $r=[RealmState]::Create(5,6,0,[Era]::Kingdom,4,2)
    foreach($c in $r.Cells) {
        $c.Owner=0; $c.Capital=$false; $c.Garrison=1; $c.Visible=$true
        $c.Terrain=[MapKind]::Guandu
    }
    $r.Local.Capital=0; $r.Cells[0].Capital=$true; $r.Cells[0].Garrison=12
    foreach($n in 1..3) { $r.Powers[$n].Active=$false }
    return $r
}
$r=Board
$r.Cells[1].Terrain=[MapKind]::Qishan
$r.Cells[1].Crisis=2; $r.Cells[1].CrisisUntil=600
foreach($i in 3..5) { $r.Cells[$i].Road=$true }
Check ($r.March(0,2,3) -eq '' -and $r.Jobs[0].Next -eq 3) 'ignored faster road detour'
# Three paved legs of 74 seconds and the final 110-second leg.
Check ($r.Jobs[0].Due -eq 74) 'road pace'
$r.Advance(331)
Check ($r.Cells[2].Garrison -eq 1) 'road march arrived early'
$r.Advance(1)
Check ($r.Cells[2].Garrison -eq 4) 'route failed to arrive'

$r=Board
$r.AllAI=$true; $r.Cells[1].Owner=-1; $r.Cells[1].Garrison=2
$r.Advance(900)
$m=$r.Jobs.Find({param($j) $j.Kind -eq 'move'})
Check ($m.To -eq 1 -and $m.Number -gt 2 -and $r.Cells[0].Garrison -ge 2) 'attack strength or reserve'

$r=Board
$r.AllAI=$true
$j=[RealmJob]::new(); $j.Kind='move'; $j.Side=1; $j.To=$j.Next=1; $j.Due=1020; $j.Number=4
$r.Jobs.Add($j)
$r.Advance(900)
Check ($r.Jobs.Exists({param($o) $o.Kind -eq 'move' -and $o.Side -eq 0 -and $o.To -eq 1})) 'no relief march'
$r.Advance(150)
Check ($r.Cells[1].Owner -eq 0) 'failed to hold threatened border'

$map=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes")
$r=[RealmState]::CreateWorld(2,[RealmState]::CampaignWorld,0,0,1,$map)
$r.AllAI=$true; $r.Advance(180)
$c=$r.Cells[$r.Local.Capital]
$c.OpeningHarvest=[int[]]@(59,0,0)
$r.Advance(12)
Check ($r.Local.Gathering[0].Resource -in 1,2 -and $r.Local.Gathering[0].Due -gt $r.Time) 'worker idle after depletion'
'PASS bridge, corners, shortcuts, fastest march, reserves, relief and AI gathering'
