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
    if($seed -eq 2718){
        $grid=[TerritoryMap]::new((Packet Territories),$r.Cells.Count)
        $grid.Observe($r,$false)
        foreach($c in $r.Cells){
            Check ($grid.ProvinceAt($c.X,$c.Y) -eq $c.Id -and $grid.Owner[$c.Id] -eq $c.Owner) "open map $($c.Id)"
        }
        $grid.Observe($r,$true)
        $remote=$r.Cells.Where({!$grid.Visible[$_.Id] -and $_.Owner -ge 0},'First')[0]
        Check ($null -ne $remote -and $grid.Owner[$remote.Id] -eq -2) 'fog remembered omniscient data'
        $neighbor=$r.Cells[$remote.Links[0]]
        $before=$neighbor.Owner
        $original=$remote.Owner
        $neighbor.Owner=$r.Player
        $grid.Observe($r,$true)
        Check ($grid.Owner[$remote.Id] -eq $original) 'scout did not reveal owner'
        $neighbor.Owner=$before
        $remote.Owner=-1
        $grid.Observe($r,$true)
        Check (!$grid.Visible[$remote.Id] -and $grid.Owner[$remote.Id] -eq $original) 'unseen conquest leaked'
        $neighbor.Owner=$r.Player
        $grid.Observe($r,$true)
        Check ($grid.Owner[$remote.Id] -eq -1) 'stale report after scouting'
        $remote.Owner=$original
        $neighbor.Owner=$before
        $grid.Observe($r,$false)
        Check ($grid.Owner[$remote.Id] -eq $original) 'full map did not recover'
    }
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
# Continue the same 72-seat campaign for two simulated hours in total.
$watch=[Diagnostics.Stopwatch]::StartNew()
$peak=0
$branches=0
$expanded=0
$level=0
foreach($round in 1..12) {
    $r.Advance(300)
    Check ($r.ValidWorld()) "invalid extended campaign at $($r.Time)"
    $peak=[Math]::Max($peak,[int]$r.Jobs.Count)
    $branches=[Math]::Max($branches,[int]$r.Cells.Where({$_.Borough -gt 0}).Count)
    $level=[Math]::Max($level,[int](($r.Powers|Measure-Object -Property Tier -Maximum).Maximum))
    $expanded=[Math]::Max($expanded,[int]$r.Cells.Where({$_.Owner -ge 0 -and !$_.Capital}).Count)
}
Check ($r.Time -eq 7200 -and $level -gt 3 -and $expanded -gt 0 -and $branches -gt 0) "expansion stalled tier=$level occupied=$expanded boroughs=$branches"
Write-Host "PASS AI 7200s peakLevel=$level occupied=$expanded boroughs=$branches peakJobs=$peak active=$($r.Powers.Where({$_.Active}).Count) largest=$((($r.Cells | Where-Object Owner -ge 0 | Group-Object Owner) | Measure-Object Count -Maximum).Maximum) secondHourMs=$($watch.ElapsedMilliseconds)"
# A direct player order must never enter a separate match. Save between exchanges.
$r=[RealmState]::CreateWorld(2718,4,0,0,1,$map)
$r.InstallCampaignPlots($plots)
$r.AttachOpenPlots($open);$r.AttachClearance($land);$r.AttachLandscape($plains)
$r.StartLivingWorld()
# The first map record is across the world. Keep that contested trip below,
# and isolate the exact 4v2 exchange on the nearest neutral site before AI dispatch.
$far=Restore $r
$site=$r.Cells.Where({$_.Owner -lt 0 -and !$_.Capital -and $_.Site -ne [WorldSite]::Clearing}) |
    Sort-Object { [Math]::Pow($_.X-$r.Local.HomeX,2)+[Math]::Pow($_.Y-$r.Local.HomeY,2) } | Select-Object -First 1
$site.Garrison=2
$count=$r.Population
$arrival=0
foreach($p in $r.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army})[0..3]){
    $p.CommandGroup=2
    Check ($r.MovePawn($p.Id,$site.X+4,$site.Y,$site.Id) -eq '') 'order failed'
    $arrival=[Math]::Max([long]$arrival,$p.Arrives)
}
Check ($arrival+3 -lt 120) 'contact fixture is outside opening window'
$r.Advance($arrival)
Check (!$r.HasLegacyFront -and $r.Population -eq $count -and $r.ValidWorld()) 'front or duplicate units on arrival'
$r.Advance(1)
Check ($site.Garrison -eq 1 -and $r.Population -eq $count-1 -and !$r.HasLegacyFront) 'first exchange'
$copy=Restore $r
$r.Advance(2);$copy.Advance(1);$copy.Advance(1)
Check ($site.Owner -eq $r.Player -and $site.Garrison -eq 2 -and $r.Population -eq $count-2) 'wrong occupation'
Check ($copy.ValidWorld() -and !$copy.HasLegacyFront -and (Snapshot $copy) -ceq (Snapshot $r)) 'combat restore diverged'
Check ($copy.Pawns.Exists({param($p) $p.Site -eq $site.Id -and $p.CommandGroup -eq 2})) 'lost group'
Write-Host 'PASS direct field capture and restore'
# The player's capital has the same prices, capacity and cap as AI seats.
$r.Local.Coins=20000
for($tier=1;$tier -lt 10;$tier++){
    $cash=$r.Local.Coins
    $limit=$r.Capacity($r.Player)
    Check ($r.UpgradeTown($r.Player) -eq '' -and $r.Local.Coins -eq ($cash-[RealmState]::UpgradePrice($tier)) -and $r.Capacity($r.Player) -gt $limit) "upgrade failed tier=$tier"
}
Check ($r.UpgradeTown($r.Player) -ne '' -and (Restore $r).Local.Tier -eq 10) 'tier cap or persistence'


# The original cross-map attack can now meet a different owner and defenders.
# Use the actual contact strength and verify conservation and deterministic recovery.
$distant=$far.Cells[0]
$distant.Garrison=2
$eta=0L
foreach($p in $far.Pawns.Where({$_.Kind -eq [WorldPawnKind]::Army})[0..3]){
    $p.CommandGroup=2
    Check ($far.MovePawn($p.Id,$distant.X+4,$distant.Y,$distant.Id) -eq '') 'distant order'
    $eta=[Math]::Max($eta,$p.Arrives)
}
$far.Advance($eta)
$before=$far.Population
$defenders=$distant.Garrison
$attacks=$far.Jobs.Where({$_.Side -eq $far.Player -and $_.To -eq $distant.Id -and $_.Kind -eq 'move'})
Check ($attacks.Count -eq 1 -and $attacks[0].Number -eq 4 -and $far.ValidWorld()) 'lost distant army'
Write-Host "Cross-map contact: eta=$eta owner=$($distant.Owner) defenders=$defenders"
$again=Restore $far
$far.Advance(1)
Check (!$far.HasLegacyFront -and $far.Population -le $before -and $far.Population -ge ($before-4)) 'invalid cross-map losses'
$far.Advance(8)
1..9 | ForEach-Object { $again.Advance(1) }
Check ($far.ValidWorld() -and (Snapshot $far) -ceq (Snapshot $again)) 'cross-map recovery'

# A real alliance must have a traversable approach before any roster is deducted.
$r=[RealmState]::CreateWorld(2718,4,0,0,1,$map)
$r.InstallCampaignPlots($plots)
$r.AttachOpenPlots($open);$r.AttachClearance($land);$r.AttachLandscape($plains)
$r.StartLivingWorld()
$from=$r.Cells[$r.Local.Capital]
$other=32
$dest=$r.Cells[$r.Powers[$other].Capital]
$pact=[Treaty]@{A=$r.Player; B=$other; Peace=100000; Transit=100000}
$r.Pacts.Add($pact)
$block=[WorldBuilding]@{Kind="camp"; X=$r.Powers[$other].HomeX; Y=($r.Powers[$other].HomeY+9); Ready=$true}
$r.Powers[$other].Town.Add($block)
$before=Snapshot $r
Check ($r.Sign($other,"aid") -ne "" -and (Snapshot $r) -ceq $before) 'blocked relief consumed units or pact'
$null=$r.Powers[$other].Town.Remove($block)
$before=$from.Garrison
Check ($r.Sign($other,"aid") -eq "") 'aid failed on open road'
$aid=$r.Jobs.Find({param($job)$job.Kind -eq 'aid'})
Check ($from.Garrison -eq $before-4 -and $aid.Number -eq 4 -and $aid.Units.Length -eq 4 -and $aid.Track.Length -ge 4 -and
       $aid.At -eq $from.Id -and $aid.Next -eq $dest.Id -and $r.ValidWorld()) 'relief roster, leg or route'
Check ([double]::IsFinite($plains.TravelDistance($aid.Track))) 'reinforcement crossed blocked terrain'
$ax=$ay=0.0
$r.FieldPosition($aid,0,[ref]$ax,[ref]$ay)
Check ($ax -eq $r.Local.HomeX -and $ay -eq ($r.Local.HomeY+9)) 'aid start was not the capital'
$old=[RealmJob]@{Kind="aid";From=$from.Id;To=$dest.Id;Due=999;Number=4}
$r.FieldPosition($old,999,[ref]$ax,[ref]$ay)
Check ($ax -eq $r.Powers[$other].HomeX -and $ay -eq ($r.Powers[$other].HomeY+9)) 'legacy relief targeted province zero'
Write-Host "PASS alliance relief route $($aid.Track.Length/2) points, blocked entrance, legacy destination"
