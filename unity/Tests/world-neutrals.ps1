using namespace Zhulu.Simulation
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
Add-Type -Path (Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
function Check($condition,$why) { if(!$condition) { throw $why } }

$r=[RealmState]::CreateWorld(11,4,0,0,1,[IO.File]::ReadAllBytes("$assets/Resources/ZhuluWorld/Map4.bytes"))
$r.EnableDirectControl()
$rates=foreach($role in [Enum]::GetValues([NeutralRole])){
    if($role -ne [NeutralRole]::None){[WorldNeutrals]::WalkRate($role)}
}
Check (($rates|Sort-Object -Unique).Count -eq 12 -and [WorldNeutrals]::WalkRate([NeutralRole]::Guard) -eq .75) 'neutral movement rates'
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
