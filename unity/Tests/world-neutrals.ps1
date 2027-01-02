using namespace Zhulu.Simulation
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$probe=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WorldAndroidProbe.cs'))
$start=$probe.IndexOf('static Province NextNeutralShot(')
$end=$probe.IndexOf('WorldBuilding PlaceReviewSite(', $start)
$method=$probe.Substring($start,$end-$start).Replace('static Province ReviewBattleTarget(','public static Province ReviewBattleTarget(')
$review=Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()+'.cs')
try {
    [IO.File]::WriteAllText($review,"using Zhulu.Simulation; public static class NeutralFrame { public $method }")
    $sources=(Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
    Add-Type -Path ($sources+@($review))
} finally {
    if(Test-Path -LiteralPath $review){Remove-Item -LiteralPath $review}
}
function Check($condition,$why) { if(!$condition) { throw $why } }

# Reproduce a conquest while the ground and props stream in. The next
# frame must pick a new, visible village without writing to the campaign.
$sites=[System.Collections.Generic.List[Province]]::new()
$visited=[System.Collections.Generic.HashSet[int]]::new()
foreach($i in 0..4) {
    $s=[Province]::new()
    $s.Id=209+$i; $s.X=1341+$i; $s.Y=601; $s.Site=[WorldSite]::Village
    $s.Garrison=2+$i; $s.Visible=$true
    $sites.Add($s)
}
$sites[1].Owner=0
$sites[2].Visible=$false
$sites[3].Site=[WorldSite]::City
$first=[NeutralFrame]::NextNeutralShot($sites,'Village',$visited)
Check ($first.Id -eq 209 -and $first.Garrison -eq 2) 'initial village'
$first.Owner=65
$next=[NeutralFrame]::NextNeutralShot($sites,'Village',$visited)
Check ($next.Id -eq 213 -and $next.Garrison -eq 6 -and $next.Owner -lt 0 -and $first.Owner -eq 65) 'live ownership changed'
$first.Owner=-1
Check ($null -eq [NeutralFrame]::NextNeutralShot($sites,'Village',$visited)) 'bounded re-selection'
Check ($visited.Count -eq 2 -and $first.Garrison -eq 2) 'no mutation of garrisons'
"PASS neutral capture re-selection, eligibility and exhaustion"

$r=[RealmState]::CreateWorld(11,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
$r.EnableDirectControl()
$rates=foreach($role in [Enum]::GetValues([NeutralRole])){
    if($role -ne [NeutralRole]::None){[WorldNeutrals]::WalkRate($role)}
}
Check (($rates|Sort-Object -Unique).Count -eq 6 -and [WorldNeutrals]::WalkRate([NeutralRole]::Guard) -eq .75) 'neutral movement rates'
$seen=@{}
foreach($site in $r.Cells) {
    if($site.Owner -ge 0 -or $site.Site -eq 'Clearing') { continue }
    $seen[[WorldNeutrals]::Resident($site.Site)]=1
    for($slot=0;$slot -lt [Math]::Min(2,$site.Garrison);$slot++) {
        $seen[[WorldNeutrals]::Defender($site.Site,$slot)]=1
    }
}
foreach($role in [NeutralRole].GetEnumValues()) {
    if($role -eq 'None') { continue }
    Check ($seen.ContainsKey($role)) "Missing in campaign: $role"
    $file="$assets/Resources/Neutral/$role.bytes"
    $stream=[IO.File]::OpenRead($file)
    $reader=[IO.BinaryReader]::new([IO.Compression.GZipStream]::new($stream,[IO.Compression.CompressionMode]::Decompress))
    try {
        $v=$reader.ReadInt32(); $idx=$reader.ReadInt32(); $j=$reader.ReadInt32()
        Check ($v -gt 0 -and $v -lt 65536 -and $idx%3 -eq 0 -and $j -in 23,24) "mesh $role"
        $null=$reader.ReadBytes($v*76+$idx*2)
        foreach($map in 0,1) {
            $tex=$reader.ReadBytes($reader.ReadInt32())
            Check ($tex[0] -eq 255 -and $tex[1] -eq 216) "atlas $role"
        }
        foreach($clip in 0..5) {
            $frames=$reader.ReadInt32(); $seconds=$reader.ReadSingle(); $stride=$reader.ReadSingle()
            Check ($frames -eq [math]::Round(30*$seconds) -and $seconds -gt 0) "time $role/$clip"
            Check (($stride -gt 0) -eq ($clip -in 1,2)) "stride $role/$clip"
            $size=($frames+1)*(28+$j*28)
            Check ($reader.ReadBytes($size).Length -eq $size) "truncated $role/$clip"
        }
        Check ($reader.BaseStream.ReadByte() -eq -1) "trailing data $role"
    } finally { $reader.Dispose(); $stream.Dispose() }
}
"PASS 6 residents and defenders, 12 atlases, 36 tracks, 12 distance-driven cycles"

# Drive a real campaign before planning the contact. The target must
# already have two defenders and stay unclaimed when the four arrive.
function NeutralPacket($name) { return ,([IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/$name.bytes")) }
$live=[RealmState]::CreateWorld(2718,4,0,0,1,(NeutralPacket Map4))
$live.InstallCampaignPlots((NeutralPacket CampaignPlots))
$live.AttachOpenPlots((NeutralPacket OpenPlots))
$live.AttachClearance((NeutralPacket Clearance))
$live.AttachLandscape([Plains]::new((NeutralPacket LivingPlains)))
$live.StartLivingWorld()
$live.Advance(360)
$localTown=$live.Local
$plot=$null
$best=1e8
foreach($dx in -18..18) { foreach ($dy in -18..18) {
    $score=($dx-10)*($dx-10)+($dy-5)*($dy-5)
    if ($score -ge $best) { continue }
    $x=$localTown.HomeX+$dx
    $y=$localTown.HomeY+$dy
    if($live.CanBuildWorld('camp',$x,$y) -eq ''){ $best=$score; $plot=@($x,$y) }
} }
Check ($null -ne $plot -and $live.PlaceWorldBuilding('camp',$plot[0],$plot[1]) -eq '') 'no campaign camp'
$camp=$live.Buildings.Where({$_.Kind -eq 'camp'},'First')[0]
$live.Advance($camp.Due-$live.Time)
Check ($camp.Ready -and $live.Enlist(0,$camp.Id,0,2) -eq '' -and $live.Enlist(0,$camp.Id,2,1) -eq '') 'campaign bow training'
$live.Advance(640-$live.Time)
$before=@($live.Cells | ForEach-Object {"$($_.Owner)/$($_.Garrison)"})
$dest=[NeutralFrame]::ReviewBattleTarget($live)
Check ($dest -and $dest.Owner -lt 0 -and $dest.Garrison -eq 2 -and $dest.Visible) 'no living neutral garrison'
$after=@($live.Cells | ForEach-Object {"$($_.Owner)/$($_.Garrison)"})
Check (($after -join ',') -eq ($before -join ',')) 'review changed live ownership or strength'
$sent=0
$arrival=$live.Time
foreach ($needBow in @($true,$false)) {
    foreach ($p in $live.Pawns) {
        if ($p.Kind -ne 'Army' -or $live.PawnSoldiers($p) -ne 1 -or ($p.Troop -eq 'bow') -ne $needBow -or $p.Order -eq 'Attack'){ continue }
        if ($live.MovePawn($p.Id,$dest.X+4,$dest.Y,$dest.Id) -ne ''){ continue }
        $team=if($p.Troop -eq 'bow'){10}else{4}
        Check ($live.SaveWorldGroup($team,[int[]]@($p.Id),$true) -eq '') 'assign incoming group'
        if($needBow){ $p.Detached=$true }
        $arrival=[Math]::Max($arrival,$p.Arrives)
        $sent++
        if($sent -ge 4 -or $needBow){break}
    }
    if($needBow){ Check ($sent -eq 1) 'bow absent at muster' }
}
Check ($sent -eq 4) 'four troops at muster'
$live.Advance($arrival-$live.Time)
$fight=$live.Jobs.Where({$_.Kind -eq 'move' -and $_.To -eq $dest.Id -and $_.Side -eq $live.Player},'First')[0]
Check ($fight -and $fight.Number -eq 4 -and $fight.Due -eq $live.Time+1 -and $dest.Owner -lt 0 -and $dest.Garrison -eq 2) 'campaign approach'
$live.Advance(1)
Check ($fight.LastExchange -eq $live.Time -and $fight.ContactTime -gt 0) 'no live neutral combat'
for($round=0;$round -lt 5 -and $live.Jobs.Contains($fight);$round++){ $live.Advance(2) }
Check ($dest.Owner -eq $live.Player) 'no real world capture'
Check ($fight.Number -eq $dest.Garrison -and $fight.Number -gt 0 -and !$fight.Occupant($fight.Number)) 'incorrect surviving roster'
$placed=@()
Check ($live.Pawns.Where({$_.Troop -eq 'bow' -and $_.Site -eq $dest.Id -and $_.CommandGroup -eq 10}).Count -eq 1) 'surviving archer lost group 10'
for($i=0;$i -lt $fight.Number;$i++){
    $guard=$fight.Occupant($i)
    Check ($guard -and [object]::ReferenceEquals($guard,$live.Pawn($guard.Id)) -and
        $guard.Site -eq $dest.Id -and $guard.Troop -eq [RealmState]::MarchKind($fight,$i) -and
        $guard.CommandGroup -eq [Math]::Abs($fight.FieldGroups[$i]) -and $guard.Id -notin $placed) 'battle returned the wrong unit'
    Check (!$live.TerrainBlocked($guard.X,$guard.Y) -and !$live.ObstacleAt($guard.X,$guard.Y)) 'guard cannot reach post'
    $team=if($guard.Troop -eq 'bow'){10}else{4}
    Check ($guard.CommandGroup -eq $team) "surviving $($guard.Troop) expected group $team, got $($guard.CommandGroup)"
    Check ($guard.Detached -eq ($guard.Troop -eq 'bow')) 'lost temporary detachment during replacement'
    $placed+=$guard.Id
}
$live.RejoinWorldGroup(10)
Check (!$live.Pawns.Exists([Predicate[WorldPawn]]{param($p) $p.CommandGroup -eq 10 -and $p.Detached})) 'rejoin after capture'
"PASS campaign capture id=$($dest.Id) with original garrison and trained bow, rounds=$round survivors=$($placed.Count)"
