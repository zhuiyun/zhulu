# Standalone simulation tests, including the five binary layouts shipped in Resources.
using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference = 'Stop'
$assets = Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem (Join-Path $assets 'Scripts/Simulation') -Recurse -Filter '*.cs').FullName
$options = [JsonSerializerOptions]::new()
$options.IncludeFields = $true
$options.IgnoreReadOnlyProperties = $true
function Save-World([RealmState]$r) { [JsonSerializer]::Serialize($r,[RealmState],$options) }
function Read-World([string]$json) { [JsonSerializer]::Deserialize($json,[RealmState],$options) }
function Assert-World($ok,[string]$why) { if (!$ok) { throw $why } }
function Read-Map([int]$id) {
    return ,([IO.File]::ReadAllBytes((Join-Path $assets "Resources/ZhuluWorld/Map$id.bytes")))
}

$spots=0
foreach ($i in 0..4) {
    $bytes=Read-Map $i
    $seen=@{}
    foreach ($seed in 0..11) {
        $id="map $i row $seed"
        $r=[RealmState]::CreateWorld($seed,$i,($seed%4),0,1,$bytes)
        Assert-World ($r.ValidWorld() -and $r.LayoutIndex -eq $seed -and $r.Powers.Count -eq [RealmState]::Starts[$i]) "$id invalid layout"
        if ($i -eq [RealmState]::CampaignWorld) {
            Assert-World ($r.Cells.Where({ !$_.Known -or !$_.Visible -or $_.Owner -ne $_.LastOwner -or
                $_.Garrison -ne $_.LastGarrison -or $_.Site -ne $_.LastSite }).Count -eq 0) "$id incomplete open map"
            # Restore an earlier exploration snapshot before the first repaint, even while paused.
            if ($seed -eq 0) {
                $snapshot=Read-World (Save-World $r)
                $remote=$snapshot.Cells[0]
                $remote.Known=$remote.Visible=$false
                $remote.LastGarrison=-1
                $snapshot.Pause($true)
                $snapshot.EnableDirectControl()
                Assert-World ($remote.Known -and $remote.Visible -and $remote.LastGarrison -eq $remote.Garrison) "$id fog on restore"
                $remoteSeen=$remote.Seen
                $snapshot.Time++
                $snapshot.EnableDirectControl()
                Assert-World ($remote.Seen -eq $remoteSeen) "$id open snapshot time changed on restore"
            }
        }
        if ($seed -eq 0) {
            foreach ($spot in $r.Cells.Where({$_.Site -eq [WorldSite]::Clearing})) {
                $spots++
                Assert-World ($r.IsBuildable($spot.Id,$spot.X,$spot.Y)) "$id no valid center on $($spot.Id)"
                foreach ($j in 0,2,4) {
                    Assert-World (!$r.IsBuildable($spot.Id,$spot.ResourceXY[$j],$spot.ResourceXY[$j+1])) "$id resource occupied by city"
                }
            }
        }
        $c=$r.Cells[$r.Local.Capital]
        Assert-World (!$seen.ContainsKey($c.Id)) "$id player slot duplicated"
        $seen[$c.Id]=$true
        foreach ($f in $r.Powers) {
            $seat=$r.Cells[$f.Capital]
            Assert-World (!$seat.Capital -and !$f.Founded -and $seat.Garrison -eq 0 -and
                $f.Workers -eq 4 -and $f.Scouts -eq 1 -and ($f.Food -eq 1200 -and $f.Wood -eq 900 -and $f.Metal -eq 400) -and
                $seat.Links.Length -ge 2) "$id uneven starts"
        }
        foreach($f in $r.Powers) { $f.Food=0; $f.Wood=0; $f.Metal=0; $f.Coins=0; $f.Horses=0 }
        Assert-World ($r.Found($c.X,$c.Y) -ne '' -and $r.Build($c.Id,'raise') -ne '' -and
            $r.Gather(-1) -ne '' -and $r.Gather(3) -ne '') "$id missing opening checks"
        $r.Pause($true)
        Assert-World ($r.Gather(1) -ne '' -and $r.Local.Wood -eq 0) "$id paused gathering"
        $r.Pause($false)
        foreach ($k in 0,1,2,0,1,2) { Assert-World ($r.Gather($k) -eq '') "$id failed to gather" }
        Assert-World ($r.Found(-1,999) -ne '' -and $r.Found($c.ResourceXY[0],$c.ResourceXY[1]) -ne '' -and
            $r.Local.Food -eq [RealmState]::FoundFood) "$id illegal site consumed stock"
        # Found off-center to detect a UI or simulation fallback to a fixed seat.
        $x=$c.X; $y=$c.Y
        while ($x -lt $c.X+$r.FoundRadius -and !$r.IsBuildable($c.Id,($x+1),$y)) { $x++ }
        $x++
        Assert-World ($r.CanFound($x,$y) -eq '' -and $r.Found($x,$y) -eq '' -and
            $r.Local.HomeX -eq $x -and $r.Local.HomeY -eq $y -and $r.Found($c.X,$c.Y) -ne '') "$id custom siting"
        $r.Advance(105)
        foreach ($f in $r.Powers) {
            Assert-World ($f.Founded -and ($f.Food+$f.Metal+$f.Wood) -eq 0 -and
                $r.Cells[$f.Capital].Garrison -eq 6 -and $r.IsBuildable($f.Capital,$f.HomeX,$f.HomeY)) "$id AI settlement"
        }
        foreach ($k in 0..2) {
            Assert-World ($r.GatherLeft($k) -eq ([RealmState]::GatherLimit-2)) "$id founding reset gathering"
            foreach ($j in 1..([RealmState]::GatherLimit-2)) { Assert-World ($r.Gather($k) -eq '') "$id gathering after founding" }
            Assert-World ($r.Gather($k) -ne '' -and $r.GatherLeft($k) -eq 0) "$id infinite gathering"
        }
        # Use the actual battle host. Withdrawing must restore both armies.
        $target=($c.Links | ForEach-Object { $r.Cells[$_] } | Where-Object Site -ne 'Clearing')[0]
        $defense=$target.Garrison
        $config=$null
        Assert-World ($r.TakeOver($c.Id,$target.Id,4,[ref]$config) -eq '' -and $config.Front -and
            $config.Map -eq $target.Terrain -and $r.ValidWorld()) "$id cannot take command"
        $army=[FordGameHost]::new()
        $army.CreateMatch($config)
        $r.ResolveFront($army.State,$true)
        Assert-World (!$r.InBattle -and $c.Garrison -eq 6 -and $target.Garrison -eq $defense -and
            !$target.Looted -and $r.ValidWorld()) "$id withdrawal lost troops"
        if ($seed -ne 0) { continue }
        if ($i -eq 2) {
            $saved=Read-World (Save-World $r)
            $remaining=[RealmState]::Week
            $r.Advance($remaining)
            while ($remaining -gt 0) {
                $slice=[Math]::Min($remaining,2039)
                $saved.Advance($slice)
                $remaining-=$slice
            }
            Assert-World ((Save-World $r) -ceq (Save-World $saved)) 'World diverged after a save and segmented time progression'
        } else { $r.Advance(86400) }
        Assert-World ($r.ValidWorld() -and $r.Powers.Count -gt [RealmState]::Starts[$i] -and
            $r.Powers.Count -le $r.PowerLimit -and $r.Cells.Where({$_.Garrison -lt 0}).Count -eq 0) "$id invalid growth"
    }
}
Assert-World ($spots -eq 503) 'Missing clearing data'

# A distant camp, approached from an established neighbouring outpost, followed by a second capture and off-site respawn.
$r=[RealmState]::CreateWorld(0,2,0,0,1,(Read-Map 2))
foreach($f in $r.Powers) { $f.Food=0; $f.Wood=0; $f.Metal=0; $f.Coins=0; $f.Horses=0 }
$c=$r.Cells[$r.Local.Capital]
foreach ($k in 0..2) { foreach ($j in 1..6) { $null=$r.Gather($k) } }
Assert-World ($r.Found($c.X,$c.Y) -eq '') 'Reward setup failed'
$capital=$c
$site=($r.Cells | Where-Object Site -eq 'Bandits' | Sort-Object { [Math]::Pow($_.X-$capital.X,2)+[Math]::Pow($_.Y-$capital.Y,2) })[0]
$c=($site.Links | ForEach-Object { $r.Cells[$_] } | Where-Object { $_.Owner -eq -1 -and $_.Site -ne 'Clearing' } | Sort-Object { [Math]::Pow($_.X-$capital.X,2)+[Math]::Pow($_.Y-$capital.Y,2) })[0]
Assert-World ($null -ne $c) 'No approach to the distant camp'
$c.Owner=$r.Player; $c.Garrison=6
$r.Observe()
# A player victory and a simulated victory award the same stock, exactly once.
$manual=Read-World (Save-World $r)
Assert-World ($manual.TakeOver($c.Id,$site.Id,5,[ref]$config) -eq '') 'No control of the bandit front'
$army=[FordGameHost]::new()
$army.CreateMatch($config)
$army.State.Winner=0
$manual.ResolveFront($army.State,$false)
$manual.ResolveFront($army.State,$false)
Assert-World ($manual.Cells[$site.Id].Owner -eq 0 -and $manual.Cells[$site.Id].Looted -and
    $manual.Local.Food -eq 225 -and $manual.Local.Horses -eq 2 -and $manual.ValidWorld()) 'Manual loot mismatch'
Assert-World ($r.March($c.Id,$site.Id,5) -eq '') 'Clearing a local camp should be possible'
$r.Advance(200)
$due=$site.RespawnAt
Assert-World ($site.Owner -eq 0 -and $site.Looted -and $site.Site -eq 'Ruins' -and
    $r.Local.Food -eq 225 -and $r.Local.Horses -eq 2 -and $due -ge 1800 -and $due -le 3800) 'Capture reward or cooldown'
$site.Owner=-1
$site.Garrison=1
$c.Garrison=7
Assert-World ($r.March($c.Id,$site.Id,5) -eq '') 'Cannot retake ruins'
$r.Advance(200)
Assert-World ($site.Owner -eq 0 -and $site.RespawnAt -eq $due -and $r.Local.Plans -eq 0) 'Retaking reset loot or cooldown'
$r.Advance($due-$r.Time)
$new=$r.Cells.Where({$_.Site -eq 'Bandits' -and $_.ResourceXY.Length -eq 6})
Assert-World ($new.Count -gt 0 -and $site.RespawnAt -eq 0) 'Camp did not relocate'
foreach ($seat in $r.Powers) {
    foreach ($camp in $new) {
        Assert-World (!$r.Adjacent($seat.Capital,$camp.Id) -and $seat.Capital -ne $camp.Id) 'Spawn blocked a capital'
    }
}

# Stock substitutions and depletion after the mine changes hands.
$wood=$r.Local.Wood
Assert-World ($r.Build($c.Id,'road') -eq '' -and $r.Local.Wood -eq $wood-20) 'Road did not use wood'
$r.Advance(60)
$r.Local.Horses=1; $r.Local.Food=0; $r.Local.Coins=20
Assert-World ($r.Build($c.Id,'raise') -eq '' -and $r.Local.Horses -eq 0 -and $r.Local.Coins -eq 0) 'Recruit substitutes'
$r.Advance(45)
$r.Local.Plans=1; $r.Local.Metal=0; $r.Local.Food=80
Assert-World ($r.Build($c.Id,'mine') -eq '' -and $r.Local.Plans -eq 0 -and $r.Local.Metal -eq 0) 'Upgrade plan'
$r.Advance(90)
$site.Site=[WorldSite]::Mine; $site.Harvest=29; $site.Garrison=100; $site.Owner=0
$r.Advance(600)
Assert-World ($site.Harvest -eq [RealmState]::MineLimit) 'Mine did not run out'
Write-Host "World PASS: 5 maps, 60 starts, $spots clearings, construction, conservation, 7 days of replay, factions and raids"
