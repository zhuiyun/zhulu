# Sync existing GLB / texture assets from preview/assets into Unity's Assets/Art/Imported
# Unity imports .glb natively once com.unity.cloud.gltfast is resolved via manifest.json.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'sync-scenery.ps1')

$sourceRoot = Resolve-Path (Join-Path $PSScriptRoot '../preview/assets')
$targetRoot = Join-Path $PSScriptRoot 'Assets/Art/Imported'

# Unity imports even unreferenced GLBs under Assets. Only sync the models
# linked by the scene generator (including its fallback paths).
$catalog = Get-Content (Join-Path $PSScriptRoot 'Assets/Scripts/Editor/ZhuluArtSetupMenu.cs') -Raw
$models = [regex]::Matches($catalog, '"Assets/Art/Imported/([^"]+\.glb)"') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
if (-not $models) { throw 'No GLB paths found in the Unity art catalog' }

# Old syncs included a prototype whose animation accessor has no buffer view.
# Only move an exact generated copy. Leave the original and custom files alone.
$legacy = Join-Path $targetRoot 'units/knight.glb'
if (Test-Path -LiteralPath $legacy -PathType Leaf) {
    $original = Join-Path $sourceRoot 'units/knight.glb'
    if ((Get-FileHash -LiteralPath $legacy).Hash -ne (Get-FileHash -LiteralPath $original).Hash) {
        throw "Custom GLB found at $legacy. Move it outside Assets before importing."
    }
    $unused = Join-Path $PSScriptRoot 'Temp/UnusedModels'
    New-Item -ItemType Directory -Force -Path $unused | Out-Null
    $backup = Join-Path $unused ("knight-" + [guid]::NewGuid().ToString('N') + '.glb')
    Move-Item -LiteralPath $legacy -Destination $backup
    Write-Host "Moved legacy import outside Assets to $backup"
}

$folders = @('east', 'recruits', 'units', 'buildings', 'buildings/Textures', 'nature', 'surfaces')
New-Item -ItemType Directory -Force -Path $targetRoot | Out-Null

$copied = 0
foreach ($folder in $folders) {
    $src = Join-Path $sourceRoot $folder
    if (-not (Test-Path $src)) { continue }
    $dst = Join-Path $targetRoot $folder
    New-Item -ItemType Directory -Force -Path $dst | Out-Null
    Get-ChildItem -Path $src -File | Where-Object {
        $_.Extension -in '.png', '.jpg', '.obj', '.mtl' -or
            ($_.Extension -eq '.glb' -and "$folder/$($_.Name)" -cin $models)
    } | ForEach-Object {
        if ($folder -eq 'east' -and $_.Extension -eq '.glb') {
            Export-ZhuluScenery $_.FullName (Join-Path $dst $_.Name)
        } else {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dst $_.Name) -Force
        }
        $copied++
    }
}

Write-Host "Synced $copied art files to $targetRoot"
& (Join-Path $PSScriptRoot 'sync-voice.ps1')
