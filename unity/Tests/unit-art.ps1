# Verify authored GLBs without a running Unity Editor or a connected device.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Art/HanUnits'
$sources = Get-Content "$root/Sources.json" -Raw | ConvertFrom-Json
$files = @(Get-ChildItem $root -Filter '*.glb')
if ($sources.Count -ne 33 -or $files.Count -ne 33) { throw 'Expected 29 unit GLBs and four siege wrecks' }
if ((Get-FileHash "$root/Textures/colormap.png").Hash -ne '66FD49BE148F32E88F6C8CACE67120250D1943A7856601158AD0FF24651DB0B0' -or
    (Get-Content "$root/Kenney-License.txt" -Raw) -notmatch 'Creative Commons Zero' -or
    (Get-Content "$root/SOURCES.md" -Raw) -notmatch 'creativecommons.org/licenses/by/4.0/') {
    throw 'Missing attribution or damaged siege texture'
}
$positions = [Collections.Generic.HashSet[string]]::new()
$profiles = @{
    0  = ''
    13 = 'Attack,Death,Hit,Idle,Run,Special,Walk'
    16 = 'attack,dead,idle,walk'
    17 = 'Idle,Run,Walk'
    32 = 'Gallop,Graze,Idle,Rear,Trot,Walk'
}
$rigged = $clips = $wrecks = 0
foreach ($item in $sources) {
    $name = $item.Model
    $path = Join-Path $root "$name.glb"
    $license = if ($item.Author -eq 'vinish.dev') { 'CC-BY-4.0' } else { 'CC0-1.0' }
    if (!$item.Title -or $item.License -cne $license -or $item.Page -notmatch '^https://' -or
        $item.Download -notmatch '^https://' -or (Get-FileHash $path).Hash -ne $item.SHA256) {
        throw "Missing source details or altered model $name"
    }
    $bytes = [IO.File]::ReadAllBytes($path)
    if ([BitConverter]::ToUInt32($bytes,0) -ne 0x46546c67 -or [BitConverter]::ToUInt32($bytes,4) -ne 2 -or
        [BitConverter]::ToUInt32($bytes,8) -ne $bytes.Length) { throw "Invalid GLB header $name" }
    $length = [BitConverter]::ToInt32($bytes,12)
    $model = [Text.Encoding]::UTF8.GetString($bytes,20,$length) | ConvertFrom-Json -AsHashtable -Depth 100
    $start = 28 + $length
    if (!$model.meshes.Count -or !$model.scenes.Count -or !$model.materials.Count -or
        $model.buffers.Count -ne 1 -or $start + $model.buffers[0].byteLength -gt $bytes.Length) { throw "Incomplete GLB $name" }
    foreach ($image in $model.images) {
        if ($image.uri -and $image.uri -cne 'Textures/colormap.png') { throw "Unresolved texture $name" }
    }

    # Hash just the position components, ignoring changes in color, name, rig and UVs.
    $digest = [Security.Cryptography.IncrementalHash]::CreateHash('SHA256')
    $triangles = $skinned = 0
    try {
        foreach ($mesh in $model.meshes) {
            foreach ($prim in $mesh.primitives) {
                $pos = $model.accessors[$prim.attributes.POSITION]
                $view = $model.bufferViews[$pos.bufferView]
                $stride = $view.byteStride ?? 12
                $offset = $start + $view.byteOffset + $pos.byteOffset
                if ($pos.type -ne 'VEC3' -or $pos.componentType -ne 5126 -or $pos.count -lt 3 -or
                    $pos.byteOffset + ($pos.count - 1) * $stride + 12 -gt $view.byteLength) { throw "Invalid positions $name" }
                if ($stride -eq 12) { $digest.AppendData($bytes,$offset,$pos.count * 12) }
                else {
                    for ($i = 0; $i -lt $pos.count; $i++) { $digest.AppendData($bytes,($offset + $stride * $i),12) }
                }
                if ($null -ne $prim.attributes.JOINTS_0 -and $null -ne $prim.attributes.WEIGHTS_0) { $skinned++ }
                $triangles += $model.accessors[($prim.indices ?? $prim.attributes.POSITION)].count / 3
            }
        }
        $hash = [Convert]::ToHexString($digest.GetHashAndReset())
        if (!$positions.Add($hash) -or $triangles -ne $item.Triangles) { throw "Duplicate or unexpected geometry $name" }
    } finally { $digest.Dispose() }

    $joints = $model.skins.joints.Count
    if ($joints -ne $item.Joints -or !$profiles.ContainsKey($joints) -or
        ($item.Clips -join ',') -cne ($model.animations.name -join ',') -or
        (($item.Clips | Sort-Object) -join ',') -cne $profiles[$joints]) { throw "Invalid skeleton or clip set $name" }
    if ($joints) {
        if (!$skinned) { throw "Missing skinning $name" }
        $rigged++
    }
    foreach ($clip in $model.animations) {
        if (!$clip.channels.Count) { throw "Empty animation $name $($clip.name)" }
        foreach ($channel in $clip.channels) {
            $sampler = $clip.samplers[$channel.sampler]
            $times = $model.accessors[$sampler.input]
            if (!$sampler -or $channel.target.node -ge $model.nodes.Count -or $times.count -lt 2 -or
                $times.max[0] -le 0 -or $model.accessors[$sampler.output].count -lt $times.count) {
                throw "Invalid animation channel $name $($clip.name)"
            }
        }
        $clips++
    }
    if ($name -like 'siege-*-demolished') { $wrecks++ }
    elseif ($name -like 'siege-*') {
        if ($model.nodes.name -notcontains 'wheel' -or $sources.Model -cnotcontains "$name-demolished") {
            throw "Missing wheel pivots or wreck for $name"
        }
    }
}
if ($clips -ne 103 -or $rigged -ne 19 -or $wrecks -ne 4) { throw 'Incomplete animation or siege library' }
Write-Host "HanUnits OK: $($positions.Count) distinct meshes, $rigged rigged models, $clips clips, $wrecks wrecks."
