# Check real editor/runtime key selection with file-backed stand-ins. No model is
# created here. Geometry identity comes only from each source's position streams.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$code=Join-Path $root 'Assets/Scripts'
$dir=Join-Path $root 'Assets/Art/HanBuildings'
$scene=Get-Content "$code/Editor/ZhuluArtSetupMenu.cs" -Raw
$catalog=Get-Content "$code/Presentation/Visuals/ArtCatalog.cs" -Raw
$atlas=Get-Content "$code/Presentation/Visuals/WorldAtlasView.cs" -Raw
$pawns=Get-Content "$code/Presentation/Visuals/WorldPawnView.cs" -Raw
if($scene -notmatch 'catalog\.Buildings\s*=\s*HanBuildingAssets\.Load\(catalog\)' -or
   !$catalog.Contains('HanBuildings Buildings') -or
   !$atlas.Contains('RealmState.WorldBuildModel(kind)') -or
   !$atlas.Contains('_art.MeshFor(BuildingModel(_blueprint),BuildingScale(_blueprint))') -or
   !$pawns.Contains('Instance(BuildingModel(b.Kind)')) { throw 'Building selection is disconnected' }
$entries=Get-Content "$dir/Sources.json" -Raw | ConvertFrom-Json
$assets=Get-ChildItem "$dir/Resources/ZhuluStructures" -File -Filter *.glb
if($entries.Count -ne 20 -or $assets.Count -ne $entries.Count){throw 'Incomplete provenance manifest'}
$stub=@'
namespace UnityEngine {
    public class Renderer {}
    public class GameObject {
        public string Path;
        public T GetComponentInChildren<T>(bool include) where T:new() => new T();
    }
    public static class Resources {
        public static GameObject Load<T>(string key) => new GameObject { Path = "Assets/Art/HanBuildings/Resources/"+key+".glb" };
    }
}
namespace UnityEditor {
    public static class AssetDatabase {
        public static string GetAssetPath(UnityEngine.GameObject model) => model?.Path;
        public static UnityEngine.GameObject LoadAssetAtPath<T>(string path) => new UnityEngine.GameObject {Path=path};
    }
}
namespace Zhulu.Presentation {
    public class ArtCatalog {
        public UnityEngine.GameObject EastBase,EastCamp,EastMine,EastTower,EastWorkshop,Grain;
    }
}
namespace Zhulu.Simulation {
    public static class RealmRules {
        public static string[] BuildableKinds;
    }
}
public static class PositionCheck {
    // Hash just the POSITION components (not material IDs, texture bytes, interleaved UVs or normals).
    public static void Add(System.Security.Cryptography.IncrementalHash hash, byte[] buffer, int offset, int stride, int width, int count) {
        if(width<3 || stride<width || offset<0 || count<3 ||
            (long)offset+(count-1L)*stride+width>buffer.Length) throw new System.IO.InvalidDataException();
        if(stride==width) hash.AppendData(buffer,offset,count*width);
        else for(int i=0;i<count;i++) hash.AppendData(buffer,offset+i*stride,width);
    }
}
'@
$source=@($stub)
foreach($f in 'Presentation/Visuals/HanBuildings.cs','Editor/HanBuildingAssets.cs'){
    $src=Get-Content "$code/$f" -Raw
    $source+=$src -replace '(?m)^using [^;]+;',''
}
Add-Type -TypeDefinition (('using System; using UnityEngine; using UnityEditor; using Zhulu.Simulation; using Zhulu.Presentation; using System.Collections.Generic;')+"`n"+($source -join "`n")) -CompilerOptions '/langversion:9'
$cards=Get-Content "$code/Simulation/Realm/RealmRules.cs" -Raw
$names=[regex]::Match($cards,'(?s)string\[\]\s+BuildableKinds\s*=\s*\{([^}]+)').Groups[1].Value
$kinds=@([regex]::Matches($names,'"([a-zA-Z]+)"')|ForEach-Object {$_.Groups[1].Value})
if($kinds.Count -ne 25){throw 'Unexpected construction count'}
[Zhulu.Simulation.RealmRules]::BuildableKinds=$kinds
$art=[Zhulu.Presentation.ArtCatalog]::new()
foreach($field in 'EastBase','EastCamp','EastMine','EastTower','EastWorkshop','Grain'){
    $art.$field=[UnityEngine.GameObject]@{ Path=[regex]::Match($scene,'catalog\.'+$field+'\s*=\s*LoadModel\("([^"]+)"').Groups[1].Value }
}
$selection=[Zhulu.Editor.HanBuildingAssets]::Load($art)
$unique=[Collections.Generic.HashSet[string]]::new()
$used=[Collections.Generic.HashSet[string]]::new()
$faces=0
foreach($kind in @('base') + $kinds){
    $rel=$selection.Prefab($kind).Path
    $path=Join-Path $root $rel
    if($rel.StartsWith('Assets/Art/HanBuildings/')){
        $item=@($entries|Where-Object kind -eq $kind)
        if($item.Count -ne 1){throw "No unique provenance for $kind"}
        $item=$item[0]
        if($item.license -ne 'CC0-1.0' -or [string]::IsNullOrEmpty($item.author) -or $item.page -notmatch '^https://' -or
           $item.file -notmatch '^https://' -or (Get-FileHash -LiteralPath $path).Hash -ne $item.sha256 -or
           $rel -cne ('Assets/Art/HanBuildings/Resources/ZhuluStructures/'+$item.model+'.glb') -or
           !$used.Add($item.model)){throw "Invalid building source $kind"}
    } else { $item=$null }
    if($path.EndsWith('.glb')){
        $raw=[IO.File]::ReadAllBytes($path)
        if([BitConverter]::ToUInt32($raw,0) -ne 0x46546C67 -or [BitConverter]::ToInt32($raw,4) -ne 2 -or
           [BitConverter]::ToInt32($raw,8) -ne $raw.Length){throw "Bad GLB $path"}
        $n=[BitConverter]::ToInt32($raw,12)
        $data=[Text.Encoding]::UTF8.GetString($raw,20,$n)|ConvertFrom-Json -AsHashtable -Depth 100
        $start=28+$n
    } else {
        $data=Get-Content $path -Raw | ConvertFrom-Json -AsHashtable -Depth 100
        $raw=[IO.File]::ReadAllBytes((Join-Path (Split-Path $path -Parent) $data.buffers[0].uri))
        $start=0
    }
    if(!$data.meshes.Count -or !$data.scenes.Count -or !$data.materials.Count){throw "Incomplete building $kind"}
    foreach($extension in $data.extensionsRequired){if($extension -ne 'KHR_mesh_quantization'){throw "Unexpected $extension on $kind"}}
    $hash=[Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
    $count=0
    foreach($mesh in $data.meshes){
        foreach($primitive in $mesh.primitives){
            $attr=$primitive.attributes
            if($null -eq $attr.POSITION -or $null -eq $attr.NORMAL){throw "Missing vertex data in $kind"}
            $a=$data.accessors[$attr.POSITION]
            $v=$data.bufferViews[$a.bufferView]
            $width=switch($a.componentType){5126 {12} 5122 {6} 5123 {6} 5120 {3} 5121 {3} default {throw "Bad positions on $kind"}}
            $stride=if($v.byteStride){$v.byteStride}else{$width}
            [PositionCheck]::Add($hash,$raw,($start+$v.byteOffset+$a.byteOffset),$stride,$width,$a.count)
            if($null -eq $primitive.indices){$count+=$a.count/3}else{$count+=$data.accessors[$primitive.indices].count/3}
        }
    }
    $key=[Convert]::ToHexString($hash.GetHashAndReset())
    $hash.Dispose()
    if(!$unique.Add($key)){throw "Repeated position stream for $kind"}
    if($count -lt 1 -or ($item -and $count -ne $item.triangles)){throw "Unexpected triangle count for $kind"}
    $faces+=$count
}
if($unique.Count -ne 26 -or $used.Count -ne 20){throw "Missing building variants"}
$shade=Get-Content "$root/Assets/Shaders/ZhuluPainted.shader" -Raw
$paint=Get-Content "$code/Presentation/Visuals/HanStyle.cs" -Raw
if(!$shade.Contains('_SourceTint.rgb') -or !$paint.Contains('props.SetColor("_SourceTint",color)')){throw 'Flat material colors would be lost'}
Write-Host "PASS buildings: 26 distinct position streams, $faces triangles across one of each kind, 20 CC0 originals, editor and runtime mappings, flat and atlas materials"
