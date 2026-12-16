# Sync existing GLB / texture assets from preview/assets into Unity's Assets/Art/Imported
# Unity imports .glb natively once com.unity.cloud.gltfast is resolved via manifest.json.
$ErrorActionPreference = 'Stop'

$sourceRoot = Resolve-Path (Join-Path $PSScriptRoot '..\preview\assets')
$targetRoot = Join-Path $PSScriptRoot 'Assets\Art\Imported'

$folders = @('east', 'recruits', 'units', 'buildings', 'buildings/Textures', 'nature', 'surfaces')
New-Item -ItemType Directory -Force -Path $targetRoot | Out-Null

$copied = 0
foreach ($folder in $folders) {
    $src = Join-Path $sourceRoot $folder
    if (-not (Test-Path $src)) { continue }
    $dst = Join-Path $targetRoot $folder
    New-Item -ItemType Directory -Force -Path $dst | Out-Null
    Get-ChildItem -Path $src -File | Where-Object {
        $_.Extension -in '.glb', '.png', '.jpg', '.obj', '.mtl'
    } | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dst $_.Name) -Force
        $copied++
    }
}

Write-Host "Synced $copied art files to $targetRoot"
& (Join-Path $PSScriptRoot 'sync-voice.ps1')
