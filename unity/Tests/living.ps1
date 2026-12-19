using namespace Zhulu.Simulation
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
function Check($ok,$why) {if(!$ok){throw $why}}
function Packet($name){return ,([IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/$name.bytes"))}
$map=Packet Map4
$plots=Packet CampaignPlots
$open=Packet OpenPlots
$land=Packet Clearance
foreach($seed in @(2718)+@(0..11)){
    $r=[RealmState]::CreateWorld($seed,4,0,0,1,$map)
    $r.InstallCampaignPlots($plots)
    $r.AttachOpenPlots($open)
    $r.AttachClearance($land)
    $r.AllAI=$r.WatchWorld=($seed -eq 11)
    $r.StartLivingWorld()
    Check ($r.ValidWorld() -and $r.Powers.TrueForAll({param($p) $p.Founded})) "invalid start $seed"
    Check ($r.CalendarSeconds -eq 25200 -and $r.Time -eq 0) 'clock'
    if(!$r.AllAI){
        Check ($r.Pawns.Where({$_.Order -eq [WorldPawnOrder]::Gather}).Count -eq 4) "idle $seed"
        Check ($r.Cells[$r.Local.Capital].Garrison -eq 6) 'guards'
    }
    $r.Advance(60)
    $town=$r.Powers[1].Town
    Check ($town.Count -gt 0 -and !$town[0].Ready) "construction $seed"
    $r.Advance(1440)
    Check ($r.ValidWorld() -and $town[0].Ready) "invalid late $seed"
    Write-Host "seed=$seed towns=$($r.Powers.Where({$_.Town.Count -gt 0}).Count) drills=$($r.Powers.Where({$_.Infrastructure[4] -gt 0}).Count)"
}
