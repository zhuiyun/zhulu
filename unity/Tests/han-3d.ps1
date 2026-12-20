# Read the actual compressed sources before the Unity editor imports them.
$ErrorActionPreference = 'Stop'
$unity = Split-Path $PSScriptRoot
$root = Join-Path $unity 'Assets/Resources/Han3D'
$roster = Get-Content (Join-Path $unity '../preview/han2d/roster.json') -Raw -Encoding utf8 | ConvertFrom-Json
$cards = Get-Content (Join-Path $unity 'Assets/Scripts/Simulation/Realm/RealmRules.cs') -Raw
$build = [regex]::Match($cards,'(?s)string\[\]\s+BuildableKinds\s*=\s*\{([^}]+)').Groups[1].Value
$buildings = @('base','base2','base3') + @([regex]::Matches($build,'"([A-Za-z0-9_]+)"') | ForEach-Object { $_.Groups[1].Value })
$crew = @($roster | Where-Object group -eq '操作手' | ForEach-Object id)
$all = @($roster.id) + $buildings
$files = @(Get-ChildItem $root -Filter '*.han3d')
if ($all.Count -ne 57 -or $crew.Count -ne 7 -or $files.Count -ne $all.Count -or
    (Compare-Object $all $files.BaseName -CaseSensitive)) { throw 'Han3D roster / buildings mismatch' }

$clips = 0
foreach ($file in $files) {
    $id = $file.BaseName
    $source = [IO.File]::OpenRead($file.FullName)
    $stream = [IO.Compression.GZipStream]::new($source, [IO.Compression.CompressionMode]::Decompress)
    $reader = [IO.BinaryReader]::new($stream)
    try {
        if ($reader.ReadUInt32() -ne 0x46546c67 -or $reader.ReadUInt32() -ne 2) { throw "$id invalid GLB" }
        $length = $reader.ReadUInt32()
        $size = $reader.ReadUInt32()
        if ($reader.ReadUInt32() -ne 0x4e4f534a) { throw "$id invalid GLB JSON" }
        $json = [Text.Encoding]::UTF8.GetString($reader.ReadBytes($size)) | ConvertFrom-Json -Depth 80 -AsHashtable
        $payload = $reader.ReadUInt32()
        if ($reader.ReadUInt32() -ne 0x004e4942 -or $length -ne $size + $payload + 28 -or
            $reader.ReadBytes($payload).Length -ne $payload -or $stream.ReadByte() -ne -1) { throw "$id bad GLB size" }
    } finally {
        $reader.Dispose()
        $stream.Dispose()
        $source.Dispose()
    }
    if ($json.skins.Count -ne 1 -or $json.meshes.Count -ne 1 -or !$json.meshes[0].primitives.Count -or
        ($id -cne $json.asset.extras.id -and $id -cne $json.asset.extras.unitId)) { throw "$id mesh / ID mismatch" }
    if ($id -cin $buildings) { $need = @('Build') }
    elseif ($id -cin $crew) { $need = @('Idle','Move','Action') }
    else { $need = @('Idle','Walk','Run','Attack','Hit','Death','Rest') }
    if ($id -cin $crew -and (!$json.asset.extras.operatorIncluded -or !($json.nodes.name -clike 'Crew_*'))) {
        throw "$id missing operator"
    }
    if ($id -ceq 'K_breaker' -and 'Shot' -cnotin $json.nodes.name) { throw "$id missing shot" }
    foreach ($name in $need) {
        if ($name -cnotin $json.animations.name) { throw "$id missing clip $name" }
    }
    $clips += $json.animations.Count
}
"PASS Han3D $($all.Count) models, $($buildings.Count) buildings, $($crew.Count) crewed vehicles, $clips clips"
