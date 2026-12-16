# Validate imported GLBs and catalog references before starting the Unity editor.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$editor = Get-Content (Join-Path $root 'Assets/Scripts/Editor/ZhuluArtSetupMenu.cs') -Raw
$models = [regex]::Matches($editor, '"(Assets/Art/Imported/[^"]+\.glb)"') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
if (-not $models) { throw 'Art catalog contains no model paths' }
if (Test-Path -LiteralPath (Join-Path $root 'Assets/Art/Imported/units/knight.glb')) {
    throw 'Legacy unreferenced knight.glb breaks the Unity import. Re-run unity/sync-assets.'
}
$motion = @{
    plate = 'Idle','Walk','Run'
    lamellar = 'Idle','Walk','Run'
    guard = 'Run_swordAttack'
    warhorse = 'Idle','Trot','Rear'
    pikeman = 'Idle','Run'
    worker = 'Idle','Gather','Run'
    bowman = 'Idle','Run'
    industrial = 'Idle','Run','Idle_Gun_Shoot'
}
foreach ($relative in $models) {
    $path = Join-Path $root $relative
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing $path, run unity/sync-assets first" }
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($bytes.Length -lt 20 -or [BitConverter]::ToUInt32($bytes,0) -ne 0x46546C67 -or
        [BitConverter]::ToUInt32($bytes,4) -ne 2 -or [BitConverter]::ToUInt32($bytes,8) -ne $bytes.Length) {
        throw "Invalid GLB header $path"
    }
    $gltf = [Text.Encoding]::UTF8.GetString($bytes,20,[BitConverter]::ToInt32($bytes,12)) |
        ConvertFrom-Json -Depth 100 -AsHashtable
    if (-not $gltf.meshes) { throw "Missing mesh in $path" }
    foreach ($animation in $gltf.animations) {
        foreach ($sampler in $animation.samplers) {
            foreach ($index in $sampler.input, $sampler.output) {
                if ($null -eq $gltf.accessors[$index].bufferView) {
                    throw "Animation accessor $index in $path has no bufferView for glTFast 6.9"
                }
            }
        }
    }
    foreach ($image in $gltf.images) {
        if ($image.uri -and $image.uri -notlike 'data:*' -and
            -not (Test-Path -LiteralPath (Join-Path (Split-Path $path) $image.uri))) {
            throw "Missing texture $($image.uri) in $path"
        }
    }
    $key = [IO.Path]::GetFileNameWithoutExtension($path)
    if ($motion.ContainsKey($key)) {
        if (-not $gltf.skins) { throw "No skeleton in $path" }
        foreach ($name in $motion[$key]) {
            if (-not ($gltf.animations.name -match "(^|\|)$name$")) { throw "Missing $name animation in $path" }
        }
        $motion.Remove($key)
    }
}
if ($motion.Count -gt 0) { throw "Catalog missing rigged models: $($motion.Keys)" }
$source = (Get-Content (Join-Path $root 'Assets/Shaders/*.shader') -Raw) -join ' '
foreach ($item in [regex]::Matches($editor, '"(Zhulu/URP/[^"]+)"')) {
    if (-not $source.Contains('Shader ' + $item.Value)) { throw "Missing shader $($item.Value)" }
}
Write-Host "PASS art: $($models.Count) catalog GLBs, textures, animation clips and shader paths"
