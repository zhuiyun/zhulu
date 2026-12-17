# Reproducible checks for the external field props and the embedded font.
$ErrorActionPreference='Stop'
$root=Resolve-Path (Join-Path $PSScriptRoot '../Assets')
$source=Get-Content (Join-Path $root 'Scripts/Editor/ZhuluArtSetupMenu.cs') -Raw
$kit=Join-Path $root 'Art/FieldKit'
$models=@(Get-ChildItem -LiteralPath $kit -Filter '*.gltf')
if($models.Count -ne 23) { throw "Expected 23 authored field models" }
foreach($file in $models){
    if(!$source.Contains('Assets/Art/FieldKit/'+$file.Name)) { throw "Catalog omits $($file.Name)" }
    $model=Get-Content $file.FullName -Raw | ConvertFrom-Json -AsHashtable -Depth 100
    if(!$model.meshes.Count -or !$model.scenes.Count){throw "Incomplete model $file"}
    foreach($b in $model.buffers){
        if((Get-Item -LiteralPath (Join-Path $kit $b.uri)).Length -ne $b.byteLength){throw "Model buffer size mismatch $file"}
    }
    foreach($image in $model.images){
        if(!(Test-Path -LiteralPath (Join-Path $kit $image.uri))) { throw "Missing atlas for $file" }
    }
}
$assets=@{
    'chinese-junk-ship'='D20E547C81EB573E0454ABEAF1D4BF1C589475C1EE329B17B7BC4745F978D604'
    'medieval-battering-ram'='47433D447170EE967EF3254036DFEE154F9F2CD886A117D491EE38B9B5C4BC6C'
}
foreach($name in $assets.Keys){
    if((Get-FileHash (Join-Path $kit "$name.glb")).Hash -ne $assets[$name]){throw "Unexpected asset $name"}
    $glb=[IO.File]::ReadAllBytes((Join-Path $kit "$name.glb"))
    if([Text.Encoding]::ASCII.GetString($glb,0,4) -ne 'glTF' -or [BitConverter]::ToUInt32($glb,8) -ne $glb.Length -or !$source.Contains("FieldKit/$name.glb")){
        throw "Incomplete GLB $name"
    }
}
foreach($license in 'LICENSE.txt','Archery-License.txt') {
    if((Get-Content (Join-Path $kit $license) -Raw) -notmatch 'CC0') {throw "Missing license $license"}
}
$font=Join-Path $root 'Resources/Fonts/LXGWWenKai-Regular.ttf'
if((Get-FileHash $font).Hash -ne '2D73EEA94AD808999D90C0000C239A84A33B09D4BC6AB6C5B8BBF1EDA8A7FC8B' -or
   !(Test-Path (Join-Path $root 'Resources/Fonts/OFL.txt'))) {throw 'Missing or unverified WenKai font'}
Write-Host "PASS $($models.Count) glTF field props, two GLB units, buffers, material atlases and embedded WenKai font"
