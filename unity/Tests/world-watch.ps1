using namespace Zhulu.Simulation
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
function Check($ok,$why) { if(!$ok) { throw $why } }
$map=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes")
$plots=[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/CampaignPlots.bytes")
function StartRealm([uint32]$seed) {
    $r=[RealmState]::CreateWorld($seed,[RealmState]::CampaignWorld,0,0,1,$map)
    $r.InstallCampaignPlots($plots)
    return $r
}
foreach($seed in 0..11) {
    $r=StartRealm $seed
    $r.WatchWorld=$r.AllAI=$true
    Check ($r.Width -eq 2400 -and $r.WorldHeight -eq 1600 -and $r.Powers.Count -eq 72) 'wrong world'
    $r.Advance(180)
    Check ($r.Local.Founded -and $r.Powers.TrueForAll({param($f) $f.Founded})) "idle AI seat $seed"
    Check ($null -ne $r.Local.Gathering -and !$r.DirectControl) 'AI workers inactive'
    $r.Advance(720)
    $move=$r.Jobs.Find({param($j) $j.Kind -eq 'move'})
    Check ($null -ne $move -and $r.MarchProgress($move,($move.LegStart+$move.Due)/2.0) -eq 0.5) 'missing march'
    $r.Advance(300)
    Check ($r.Clashes.Count -gt 0 -and !$r.HasLegacyFront -and $r.Clashes.Count -le 64) 'no world skirmishes'
}
$r=StartRealm 1
$r.EnableDirectControl()
$r.WatchWorld=$true
$r.Advance(1200)
Check (!$r.Local.Founded -and $r.Pawns.Count -eq 5 -and $r.Clashes.Count -gt 0) 'viewing live game took over player'
$r.WatchWorld=$false
Check ($r.ValidWorld()) 'return from live spectator invalidated campaign'
Write-Output 'PASS 12 campaign layouts, 72 AI openings, gathering, march progress, skirmishes and live observation'
