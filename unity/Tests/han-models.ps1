# Exercise the full catalogue, including pre-existing rigs and scenery, through the
# real editor Bind/Read and runtime Find. unit-art.ps1 covers the local pack itself.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$scripts=Join-Path $root 'Assets/Scripts'
$visuals=Join-Path $scripts 'Presentation/Visuals'
$setup=Get-Content "$scripts/Editor/ZhuluArtSetupMenu.cs" -Raw
$files=@((Get-ChildItem "$scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$files+=@("$visuals/HanRoster.cs","$scripts/Editor/HanTroopAssets.cs")
$driver=@'
using System;
using System.Security.Cryptography;
namespace UnityEngine {
    public sealed class Renderer {}
    public sealed class GameObject {
        public string Path;
        public T GetComponentInChildren<T>(bool include) where T:new() => new T();
    }
}
namespace UnityEditor {
    public static class AssetDatabase {
        public static UnityEngine.GameObject LoadAssetAtPath<T>(string path) => new UnityEngine.GameObject{Path=path};
    }
}
public static class TroopCheck {
    public static Zhulu.Presentation.HanRoster Read() => Zhulu.Editor.HanTroopAssets.Load();

    // Imported skins can have a 44, 52 or 68-byte stride. Do not count normals,
    // UVs, material changes or bone weights as a different position stream.
    public static void AddPositions(IncrementalHash digest,byte[] data,int offset,int count,int stride) {
        if(stride==12) digest.AppendData(data,offset,count*12);
        else for(int i=0;i<count;i++) digest.AppendData(data,offset+stride*i,12);
    }
}
'@
$trees=@($files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_))
})
$trees+=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($driver)
$refs=@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'ZhuluHanModels',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,
    [Microsoft.CodeAnalysis.MetadataReference[]]$refs,$opts)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compiler.Emit($stream)
    if(!$result.Success){
        $result.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object { $_.ToString() }
        throw 'Could not compile the editor and runtime unit mappings'
    }
    [void][Reflection.Assembly]::Load($stream.ToArray())
} finally { $stream.Dispose() }

function Read-HanGlb([string]$relative) {
    if($relative -cnotmatch '^Assets/Art/([a-zA-Z0-9_-]+/)*[a-zA-Z0-9_-]+\.glb$'){throw "Invalid asset path $relative"}
    $path=Join-Path $root $relative
    $bytes=[IO.File]::ReadAllBytes($path)
    if($bytes.Length -lt 28 -or [BitConverter]::ToUInt32($bytes,0) -ne 0x46546c67 -or
       [BitConverter]::ToUInt32($bytes,4) -ne 2 -or [BitConverter]::ToUInt32($bytes,8) -ne $bytes.Length -or
       [BitConverter]::ToUInt32($bytes,16) -ne 0x4e4f534a) {throw "Bad GLB header $relative"}
    $size=[BitConverter]::ToInt32($bytes,12)
    $start=28+$size
    $glb=[Text.Encoding]::UTF8.GetString($bytes,20,$size)|ConvertFrom-Json -AsHashtable -Depth 110
    if(!$glb.scenes.Count -or !$glb.meshes.Count -or $glb.buffers.Count -ne 1 -or
       [BitConverter]::ToUInt32($bytes,$start-4) -ne 0x004e4942 -or
       $start+$glb.buffers[0].byteLength -gt $bytes.Length){throw "Incomplete model $relative"}
    foreach($image in $glb.images){
        if($image.uri -and !$image.uri.StartsWith('data:') -and
           !(Test-Path -LiteralPath (Join-Path (Split-Path $path -Parent) $image.uri))){
            throw "Missing $($image.uri) for $relative"
        }
    }
    $hash=[Security.Cryptography.IncrementalHash]::CreateHash('SHA256')
    try {
        $parts=0
        foreach($mesh in $glb.meshes){
            foreach($primitive in $mesh.primitives){
                if($null -eq $primitive.attributes.POSITION){throw "No positions for $relative"}
                $a=$glb.accessors[$primitive.attributes.POSITION]
                $v=$glb.bufferViews[$a.bufferView]
                $stride=$v.byteStride ?? 12
                if($a.type -cne 'VEC3' -or $a.componentType -ne 5126 -or $a.count -lt 3 -or $a.sparse -or
                   $stride -lt 12 -or $a.byteOffset+($a.count-1)*$stride+12 -gt $v.byteLength -or
                   $v.byteOffset+$v.byteLength -gt $glb.buffers[0].byteLength){throw "Invalid POSITION data $relative"}
                [TroopCheck]::AddPositions($hash,$bytes,($start+$v.byteOffset+$a.byteOffset),$a.count,$stride)
                $parts++
            }
        }
        if(!$parts){throw "No drawable primitives for $relative"}
        $fingerprint=[Convert]::ToHexString($hash.GetHashAndReset())
    } finally { $hash.Dispose() }
    return @{Info=$glb; Hash=$fingerprint}
}

$roster=[TroopCheck]::Read()
$keys=[Zhulu.Simulation.FordEconomySim]::Catalog.Keys
$cardCount=28
$industryOverrides=14
$modelCount=$cardCount+$industryOverrides
if($keys.Count -ne $cardCount -or $roster.Common.Length -ne $cardCount -or $roster.Firearms.Length -ne $industryOverrides -or
   $setup -notmatch 'catalog\.Troops\s*=\s*HanTroopAssets\.Load\('){throw 'Unexpected unit catalogue or disconnected bindings'}
$byPath=@{}
$byPosition=@{}
$siege=@{}
foreach($era in [Enum]::GetValues([Zhulu.Simulation.Era])){
    $seen=@{}
    foreach($kind in $keys){
        $entry=$roster.Find($era,$kind)
        $path=$entry.Source.Path
        if(!$path -or $entry.Kind -cne $kind -or $entry.Height -le 0){throw "Missing $era/$kind binding"}
        if(!$byPath.ContainsKey($path)){
            $asset=Read-HanGlb $path
            $byPath[$path]=$asset.Hash
            if($byPosition.ContainsKey($asset.Hash)){throw "Same POSITION SHA256 $($asset.Hash) on $path and $($byPosition[$asset.Hash])"}
            $byPosition[$asset.Hash]=$path
            if($path -cmatch '/(siege-[a-z]+)\.glb$'){
                $machine=$Matches[1]
                if($entry.Skeleton -ne 'Engine' -or $entry.Wreck.Path -cne $path.Replace('.glb','-demolished.glb')){throw "Missing wreck binding $machine"}
                $pivots=@($asset.Info.nodes|Where-Object {$null -ne $_.mesh -and $_.mesh -lt $asset.Info.meshes.Count})
                $wheelCount=@($pivots|Where-Object name -ceq 'wheel').Count
                $tools=@{'siege-ballista'='arrow';'siege-catapult'='catapult';'siege-ram'='ram';'siege-tower'='siege-tower'}
                if($wheelCount -lt 2 -or $pivots.name -cnotcontains $tools[$machine]) {throw "Missing moving parts $machine"}
                $wreck=Read-HanGlb $entry.Wreck.Path
                if($wreck.Info.nodes.name -cnotcontains "$machine-demolished" -or $wreck.Hash -eq $asset.Hash){
                    throw "Invalid wreck for $machine"
                }
                $siege[$machine]=$wreck.Hash
            }
        }
        $sha=$byPath[$path]
        if($seen.ContainsKey($sha)){throw "$era uses the same model for $kind and $($seen[$sha])"}
        $seen[$sha]=$kind
    }
    if($seen.Count -ne $cardCount){throw "Incomplete $era deployment"}
    Write-Host "PASS $era $($seen.Count) cards with distinct POSITION hashes"
}
if($byPath.Count -ne $modelCount -or $byPosition.Count -ne $modelCount -or $siege.Count -ne 4 -or
   @(($siege.Values + $byPath.Values) | Sort-Object -Unique).Count -ne ($modelCount+4)){throw 'Duplicate or missing troop or wreck assets'}

$library='Assets/Art/FieldKit/MotionLibrary.glb'
if(!$setup.Contains($library)){throw 'Unbound motion library'}
$motion=(Read-HanGlb $library).Info
$clips=$motion.animations
if($clips.Count -ne 76 -or @($clips.name|Sort-Object -Unique).Count -ne 76){throw 'Expected 76 distinct named animations'}
foreach($clip in $clips){
    if(!$clip.name -or !$clip.channels.Count){throw 'Empty motion clip'}
    foreach($ch in $clip.channels){
        $s=$clip.samplers[$ch.sampler]
        $times=$motion.accessors[$s.input]
        $keysOut=$motion.accessors[$s.output]
        if($null -eq $s -or $null -eq $ch.target.node -or $ch.target.node -ge $motion.nodes.Count -or
           !$times.count -or $times.type -ne 'SCALAR' -or $keysOut.count -lt $times.count){
            throw "Unbound motion channel in $($clip.name)"
        }
    }
}

$tiles=@([regex]::Matches($setup,'"Assets/Art/HanGround/([^"]+)\.glb"') | ForEach-Object {$_.Groups[1].Value})
$expected='cliff-block-rock','ground-riveropen','ground-pathrocks','path-stone','platform-grass','platform-beach','platform-stone'
if(($tiles -join ',') -cne ($expected -join ',') -or !(Test-Path "$root/Assets/Art/HanGround/PeachAtlas.png")){
    throw 'Incorrect terrain inventory or tile order'
}
foreach($tile in $tiles){ $null=Read-HanGlb "Assets/Art/HanGround/$tile.glb" }
foreach($file in 'HanGround.cs','TerrainMeshBuilder.cs','EnvironmentPropPlacer.cs'){
    $src=Get-Content "$visuals/$file" -Raw
    # GLES needs one empty destination per batch. It may only combine the
    # imported GLB submeshes. ground-art.ps1 replays every source transform.
    if($file -eq 'HanGround.cs'){
        $batch='\bCombined\s*=\s*new\s+Mesh\s*\{\s*name\s*=\s*"[^"]+"\s*,\s*indexFormat\s*=\s*IndexFormat.UInt32\s*\};'
        if([regex]::Matches($src,$batch).Count -ne 1 -or
           $src -notmatch 'Combined\.CombineMeshes\(_items,\s*true,\s*true\)' -or
           $src -notmatch 'new CombineInstance\s*\{\s*mesh\s*=\s*Model,\s*subMeshIndex\s*=\s*sub,\s*transform\s*=\s*Poses\[i\]' -or
           $src -match '\.(vertices|triangles|normals|uv)\s*=|\.(SetVertices|SetIndices|SetTriangles|SetVertexBuffer\w*|SetIndexBuffer\w*)\s*\('){
            throw 'Ground batches may only reuse imported tile geometry'
        }
        $src=$src -replace $batch,''
    }
    # Arrays of mesh references do not create geometry.
    if($src -match '\bnew\s+(?:UnityEngine\.)?Mesh\s*[({]|\bCreatePrimitive\s*\('){
        throw "Generated geometry in $file"
    }
}
Write-Host "PASS $modelCount independent unit GLBs, 4 articulated engines and 4 wrecks, 76 motion clips, 7 imported land tiles"
