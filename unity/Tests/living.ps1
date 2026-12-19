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
$plains=[Plains]::new((Packet LivingPlains))
foreach($seed in @(2718)+@(0..11)){
    $r=[RealmState]::CreateWorld($seed,4,0,0,1,$map)
    $r.InstallCampaignPlots($plots)
    $r.AttachOpenPlots($open)
    $r.AttachClearance($land)
    $r.AllAI=$r.WatchWorld=($seed -eq 11)
    $r.AttachLandscape($plains)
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
$options=[System.Text.Json.JsonSerializerOptions]::new()
$options.IncludeFields=$true
$options.IgnoreReadOnlyProperties=$true
function Snapshot($a){[System.Text.Json.JsonSerializer]::Serialize($a,[RealmState],$options)}
function Restore($a){
    $b=[System.Text.Json.JsonSerializer]::Deserialize((Snapshot $a),[RealmState],$options)
    $b.AttachOpenPlots($open);$b.AttachClearance($land);$b.AttachLandscape($plains)
    return $b
}
$r.Advance(309)
$copy=Restore $r
# The nonserialized, read-only spectator feed starts empty after restore. Compare all new reports.
$r.Clashes.Clear()
Check ($copy.ValidWorld()) 'invalid saved realm'
Check ($r.Jobs.Exists({param($j) $j.Kind -eq 'move' -and $j.Track.Length -ge 4})) 'field march missing'
Check ($copy.Jobs.Exists({param($j) $j.Kind -eq 'move' -and $j.Units.Length -ge $j.Number -and $j.Number -gt 0})) 'missing march roster'
$r.Advance(120)
1..120 | ForEach-Object { $copy.Advance(1) }
Check ((Snapshot $r) -ceq (Snapshot $copy)) 'simulation depended on update interval'
Check ($r.Clashes.Count -gt 0) 'no skirmish'
$r.Advance(1671)
Check (!$r.Jobs.Exists({param($j) $j.Kind -eq "deploy" -and $j.Track.Length -lt 4})) "stranded recruits"
Check (($r.Powers.Where({$_.Drilled[0]+$_.Drilled[1]+$_.Drilled[2] -gt 0})).Count -gt 40) 'idle training'
$copy.Paused=$true
$t=$copy.CalendarSeconds
$copy.Advance(150)
Check ($copy.CalendarSeconds -eq $t) 'paused calendar'
$fronts=0..200 | ForEach-Object { $r.WeatherAt(240*$_) } | Sort-Object -Unique
Check ($fronts.Count -eq 8) 'weather coverage'
Write-Host "PASS living world replay, military routes, $($r.Clashes.Count) engagements, weather"
# A direct player order must never enter a separate match. Save between exchanges.
$r=[RealmState]::CreateWorld(2718,4,0,0,1,$map)
$r.InstallCampaignPlots($plots)
$r.AttachOpenPlots($open);$r.AttachClearance($land);$r.AttachLandscape($plains)
$r.StartLivingWorld()
$site=$r.Cells.Where({$_.Owner -lt 0 -and !$_.Capital -and $_.Site -ne [WorldSite]::Clearing})[0]
$site.Garrison=2
$count=$r.Population
$arrival=0
foreach($p in $r.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army})[0..3]){
    $p.CommandGroup=2
    Check ($r.MovePawn($p.Id,$site.X+4,$site.Y,$site.Id) -eq '') 'order failed'
    $arrival=[Math]::Max([long]$arrival,$p.Arrives)
}
$r.Advance($arrival)
Check (!$r.InBattle -and $r.Population -eq $count -and $r.ValidWorld()) 'front or duplicate units on arrival'
$r.Advance(1)
Check ($site.Garrison -eq 1 -and $r.Population -eq $count-1 -and !$r.InBattle) 'first exchange'
$copy=Restore $r
$r.Advance(2);$copy.Advance(1);$copy.Advance(1)
Check ($site.Owner -eq $r.Player -and $site.Garrison -eq 2 -and $r.Population -eq $count-2) 'wrong occupation'
Check ($copy.ValidWorld() -and !$copy.InBattle -and (Snapshot $copy) -ceq (Snapshot $r)) 'combat restore diverged'
Check ($copy.Pawns.Exists({param($p) $p.Site -eq $site.Id -and $p.CommandGroup -eq 2})) 'lost group'
Write-Host 'PASS direct field capture and restore'
