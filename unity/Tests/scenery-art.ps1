# CPU-only asset and map regression. No GPU, editor or device required.
using namespace Zhulu.Simulation
using namespace Zhulu.Presentation
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$folder=Join-Path $assets 'Art/HanScenery'
$files=@(Get-ChildItem -LiteralPath "$folder/Resources/HanScenery" -Filter '*.glb')
$source=Get-Content "$folder/Sources.json" -Raw | ConvertFrom-Json
if ($files.Count -ne 24 -or $source.Count -ne 24) { throw "Expected 24 scenery assets" }
$names=@{}
$hashes=[Collections.Generic.HashSet[string]]::new()
$triangles=0
foreach ($entry in $source) {
    $name=$entry.Model
    if ($entry.License -ne 'CC0-1.0' -or $entry.Page -cne "https://mint.gg/free-3d-models/$name" -or
        $entry.GLB -cnotmatch '^https://cdn\.mint\.gg/owned-artifacts/[0-9a-f]{64}$') {throw "Invalid source record $name"}
    $path=Join-Path $folder "Resources/HanScenery/$name.glb"
    if ((Get-FileHash -LiteralPath $path).Hash -ne $entry.SHA256 -or !$hashes.Add($entry.SHA256)) {
        throw "Unverified or duplicate GLB $name"
    }
    $bin=[IO.File]::ReadAllBytes($path)
    if ([BitConverter]::ToUInt32($bin,0) -ne 0x46546C67 -or [BitConverter]::ToUInt32($bin,4) -ne 2 -or
        [BitConverter]::ToUInt32($bin,8) -ne $bin.Length) {throw "Not a complete GLB $name"}
    $g=[Text.Encoding]::UTF8.GetString($bin,20,[BitConverter]::ToInt32($bin,12)) | ConvertFrom-Json -AsHashtable -Depth 100
    if (!$g.meshes.Count -or !$g.textures.Count -or !$g.materials.Count -or !$g.scenes.Count) {throw "Missing geometry or texture $name"}
    if ($g.buffers[0].uri -or $g.buffers[0].byteLength -gt $bin.Length) {throw "Incomplete buffer $name"}
    foreach ($v in $g.bufferViews) {
        if ($v.buffer -ne 0 -or $v.byteOffset+$v.byteLength -gt $g.buffers[0].byteLength) {throw "Invalid buffer view $name"}
    }
    foreach ($image in $g.images) {
        if ($image.uri -or $null -eq $image.bufferView -or $g.bufferViews[$image.bufferView].byteLength -lt 32) {throw "Unbundled image $name"}
    }
    $count=0
    foreach ($mesh in $g.meshes) {
        foreach ($primitive in $mesh.primitives) {
            if ($null -eq $primitive.attributes.POSITION -or $null -eq $primitive.attributes.TEXCOORD_0) {throw "Position or UV absent $name"}
            $count += $g.accessors[$primitive.indices].count/3
        }
    }
    if ($entry.Triangles -ne $count) {throw "Missing triangles $name"}
    $triangles += $count
    $names["HanScenery/$name"]=$false
}

$code=Get-Content "$assets/Scripts/Presentation/Visuals/HanScenery.cs" -Raw
if ($code -match 'new Mesh\b|CreatePrimitive|\.vertices\s*=|\.triangles\s*=') {throw 'Scenery must use authored models'}
$design=$code.Substring(0,$code.IndexOf('private readonly List<')).Replace('using UnityEngine;','').Replace(' : MonoBehaviour','')+' } }'
# Compile the actual table and resolver together with the production map.
$trees=@((Get-ChildItem "$assets/Scripts/Simulation" -Filter *.cs -Recurse) | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName))
})
$trees += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($design)
$refs=@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("VerifyScenery",[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,[Microsoft.CodeAnalysis.MetadataReference[]]$refs,$opts)
$memory=[IO.MemoryStream]::new()
$response=$comp.Emit($memory)
if (!$response.Success) { throw (($response.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
$null=[Reflection.Assembly]::Load($memory.ToArray())
$memory.Dispose()
$types=[Enum]::GetValues([MapKind])
$slots=0
foreach ($region in $types) {
    $plan=[HanScenery]::Layout($region)
    $keys=@($plan.Model | Sort-Object -Unique)
    if (!$keys.Count -or $keys.Count -gt 3) {throw "Unique resource budget $region"}
    foreach ($key in $keys) {
        if (!$names.ContainsKey($key) -or $names[$key]) {throw "Missing or shared regional model $key"}
        $names[$key]=$true
    }
    $map=[FordMapSim]::new()
    $placed=0
    $missed=0
    foreach($seed in 1..16) {
        $map.Configure($region,$seed,'Kingdom')
        foreach($tick in 0,[FordMapSim]::LowTideTick) {
            $occupied=[Collections.Generic.HashSet[int]]::new()
            foreach($art in $plan) {
                $site=[Vec2]::new(0,0)
                if($art.Size -le 0 -or $art.Depth -lt 0 -or $art.Depth -ge $art.Size) {throw "Invalid size $($art.Model)"}
                if(![HanScenery]::TryAnchor($map,[ref]$art,$tick,[ref]$site)) {
                    if($art.Border) {throw "Missing edge $($art.Model)"}
                    $missed++
                    continue
                }
                if(![FordMapSim]::IsValid($site)) {throw "Off-grid fog anchor $($art.Model)"}
                if(!$art.Border -and ($map.TerrainAt($site.X,$site.Y,$tick) -ne $art.Surface -or $art.Surface -notin 'Cliff','Forest','Water')) {
                    throw "Incompatible surface $($art.Model)"
                }
                if(!$art.Border -and $art.Surface -eq 'Water' -and $art.Size -gt [single]1.6) {throw "Oversize water detail $($art.Model)"}
                if($art.Model -eq 'HanScenery/wooden-sampan-boat' -and $map.TerrainAt($site.X,$site.Y,$tick) -ne 'Water') {throw 'Boat on land'}
                if (!$art.Border) {
                    if ($occupied.Contains([FordMapSim]::Index($site))) {throw "Overlap $region/$seed/$($art.Model)"}
                    foreach($dx in -1..1) { foreach($dy in -1..1) {
                        $x=$site.X+$dx
                        $y=$site.Y+$dy
                        $t=$map.TerrainAt($x,$y,$tick)
                        if($t -in 'Bridge','Road','Ford' -or ($art.Surface -eq 'Cliff' -and $t -ne 'Cliff')) {throw "Unsafe site $region/$seed/$($art.Model)"}
                        $null=$occupied.Add([int]($y*[FordMapSim]::Width+$x))
                    }}
                }
                $placed++
            }
        }
    }
    $slots += $plan.Length
    Write-Output "$region $($plan.Length) slots, $placed matched, $missed omitted where unsuitable"
}
if ($names.ContainsValue($false) -or $types.Count -ne 12) {throw 'Unassigned model or map'}
Write-Output "PASS scenery: 24 unique source GLBs, $triangles triangles across the set, 12 art layouts, $slots anchor slots, 16 seeds, both tides"
