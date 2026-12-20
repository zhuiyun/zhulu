using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference='Stop'
Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$options=[JsonSerializerOptions]::new()
$options.IncludeFields=$true
$options.IgnoreReadOnlyProperties=$true
foreach ($winner in -2,-1,0,1) {
    $r=[RealmState]::Create(718,36,0,[Era]::Kingdom,7,1)
    $homeCell=$r.Cells[$r.Local.Capital]
    $near=($r.Cells|Where-Object Name -eq '南田')[0]
    $r.FrontTo=$near.Id
    $r.FrontFrom=$homeCell.Id
    $r.Defender=-1
    $near.Garrison=0
    $before=$homeCell.Garrison
    $data=[JsonSerializer]::Deserialize('{"Config":{"Front":true},"Units":[{"Id":1,"Side":0,"Hp":1},{"Id":2,"Side":0,"Hp":0},{"Id":3,"Side":1,"Hp":2}]}',[LegacyFront],$options)
    $data.Winner=$winner
    $r.MigrateFront($data)
    if($r.HasLegacyFront -or $near.Garrison -ne 1){throw 'unsettled front or resurrected troops'}
    if($winner -eq 0){
        if($near.Owner -ne 0 -or $homeCell.Garrison -ne $before){throw 'capture failed'}
    } elseif($near.Owner -ne -1 -or $homeCell.Garrison -ne ($before+1)){throw 'retreat failed'}
    $snapshot=[JsonSerializer]::Serialize($r,[RealmState],$options)
    $r=[JsonSerializer]::Deserialize($snapshot,[RealmState],$options)
    $r.MigrateFront($data)
    if($snapshot -cne [JsonSerializer]::Serialize($r,[RealmState],$options)){throw 'duplicate settlement'}
}
