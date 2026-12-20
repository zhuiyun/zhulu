using namespace Zhulu.Simulation
$ErrorActionPreference='Stop'
Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$r=[RealmState]::Create(718,36,0,[Era]::Kingdom,7,1)
$exchange=[RealmState].GetMethod('Exchange',[Reflection.BindingFlags]'Instance,NonPublic')
function Hits([int]$attacker,[int]$defender,[int]$formation=0,[MapKind]$terrain='Valley'){
    $cell=[Province]@{Owner=1;RosterOwner=1;Garrison=60;Terrain=$terrain;Roster=[Collections.Generic.List[int]]::new()}
    $cell.Roster.AddRange([int[]](@($defender)*60))
    $job=[RealmJob]@{Side=0;Number=60;Units=[int[]](@($attacker)*60);InitialForce=60;InitialDefense=60;Formation=$formation}
    [void]$exchange.Invoke($r,[object[]]@($job,$cell))
    if($cell.Roster.Count -ne $cell.Garrison){throw 'garrison roster mismatch'}
    return 60-$cell.Garrison
}
if((Hits 0 0) -ne 10){throw 'guard baseline'}
if((Hits 1 3) -le (Hits 0 3)){throw 'pike counter'}
if((Hits 2 1 3) -le (Hits 2 1)){throw 'formation'}
if((Hits 20 0 0 River) -le (Hits 20 0)){throw 'water terrain'}
foreach($i in 0..28) {
    if($i -eq 7){continue}
    if((Hits $i 0) -lt 1){throw "missing troop $i"}
}
