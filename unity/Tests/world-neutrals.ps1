using namespace Zhulu.Simulation
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
function Check($condition,$why) { if(!$condition) { throw $why } }

$r=[RealmState]::CreateWorld(11,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
$r.EnableDirectControl()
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
"PASS 12 residents and defenders, 24 atlases, 72 tracks, 24 distance-driven cycles"
foreach($name in 'Mountain','Bandits','City','Pass','Market') {
    $site=[Province]@{Site=$name; Owner=-1}
    $token=[WorldNeutrals]::Token($true,$site)
    $site.Owner=0
    Check ([WorldNeutrals]::Token($true,$site) -eq 0) "captured site kept neutral units"
    $game=[FordGameHost]::new()
    $game.CreateMatch([MatchConfig]@{Front=$true;FrontAttack=8;FrontDefense=7;NeutralSite=$token;AiMask=3;Seed=248})
    $units=$game.State.Units
    Check ($units.Count -eq 15) "extra troops"
    $n=0
    foreach($u in $units) {
        if($u.Side -eq 0) { Check ($u.Neutral -eq 'None') "changed attacker"; continue }
        $role=[WorldNeutrals]::Defender($site.Site,$n++)
        Check ($u.Neutral -eq $role -and $u.Kind -eq [WorldNeutrals]::Card($role)) "wrong defender"
    }
    $moved=$false; $fired=$false; $closest=100
    for($tick=0;$tick -lt 550 -and $game.State.Winner -eq -2;$tick++) {
        $game.Step()
        for($i=0;$i -lt $units.Count;$i++) {
            $a=$units[$i]
            if($a.Side -ne 1) { continue }
            if($a.FiredAt -gt 0) { $fired=$true }
            if($a.Route.Count -gt 0) { $moved=$true }
            $ra=if($a.Neutral -in 'TigerChief','Commander'){.55}else{.48}
            foreach($b in $units) {
                if($a.Id -eq $b.Id) { continue }
                $rb=if($b.Side -eq 0){[FordGameHost]::BodyRadius($b.Role)}elseif($b.Neutral -in 'TigerChief','Commander'){.55}else{.48}
                $gap=[Vec2]::Distance($a.Pos,$b.Pos)-$ra-$rb
                if($gap -lt $closest) { $closest=$gap }
            }
        }
    }
    Check ($moved -and $fired) "no neutral combat $name"
    Check ($closest -ge -.00001) "body overlap on $name ($closest)"
    "PASS $name AI, $tick ticks, minimum clearance $closest"
}
