# Contract between imported art, the pose driver and the Han unit shader.
# Run with pwsh -NoProfile -File unity/Tests/chibi.ps1 after unity/sync-assets.
$ErrorActionPreference = 'Stop'
$assets = Resolve-Path (Join-Path $PSScriptRoot '../Assets')
$visuals = Join-Path $assets 'Scripts/Presentation/Visuals'
$setup = Get-Content (Join-Path $assets 'Scripts/Editor/ZhuluArtSetupMenu.cs') -Raw
$catalog = Get-Content (Join-Path $visuals 'ArtCatalog.cs') -Raw
if ($setup -notmatch 'catalog\.UnitInk\s*=.*"Zhulu/URP/UnitInk"') { throw 'Unit ink material is not bound' }
$mapping = $catalog.Substring($catalog.IndexOf('public GameObject GetBuildingPrefab'))
if ($mapping -match 'IndustrialSoldier|Industry(?:Camp|Base|Workshop|Chimney)|West\w+') {
    throw 'The alternate era must also use Han units and towns'
}
foreach ($prefab in 'EastGuard','Pikeman','Worker','Bowman','Trebuchet','Warhorse',
    'EastCamp','EastTower','EastBase','EastMine','EastDecorHouse','EastWorkshop') {
    if (!$mapping.Contains($prefab)) { throw "Missing Han prefab mapping for $prefab" }
}

$rigs = @{
    worker   = @{ joints='head'; face='mat_human_male_head_1'; dye='mat_human_male_light_armor_2'; clip='Gather' }
    bowman   = @{ joints='head'; face='mat_human_male_head_2'; dye='mat_human_male_medium_armor'; clip='Run_swordAttack' }
    pikeman  = @{ joints='head'; face='Skin'; dye='Armor'; clip='Run_swordAttack' }
    lamellar = @{ joints='Head','Hips','UpperArm_R','LowerArm_R','Hand_R','UpperLeg_L','LowerLeg_L','Foot_L'
                  face='Face_A'; dye='Lamellar_Red'; clip='Run' }
    warhorse = @{ joints='Head','Spine'; dye='Caparison'; clip='Trot' }
}
foreach ($key in $rigs.Keys) {
    $rig = $rigs[$key]
    $glb = [IO.File]::ReadAllBytes((Join-Path $assets "Art/Imported/recruits/$key.glb"))
    $gltf = [Text.Encoding]::UTF8.GetString($glb,20,[BitConverter]::ToInt32($glb,12)) |
        ConvertFrom-Json -AsHashtable -Depth 100
    $bones = $gltf.nodes[$gltf.skins[0].joints].name
    foreach ($joint in $rig.joints) {
        if ($bones -cnotcontains $joint) { throw "Missing $key attachment $joint" }
    }
    if ($gltf.animations.name -cnotcontains $rig.clip) { throw "Missing $key action $($rig.clip)" }
    if ($gltf.materials.name -cnotcontains $rig.dye) { throw "Missing $key banner dye slot" }
    if (!$rig.face) { continue }
    $face = $gltf.meshes.primitives | Where-Object { $gltf.materials[$_.material].name -ceq $rig.face }
    if (!$face -or $null -eq $face.attributes.TEXCOORD_0 -or $null -eq $face.attributes.WEIGHTS_0) {
        throw "$key needs a skinned face and UVs for $($rig.face)"
    }
    if ($key -ne 'pikeman' -and $null -eq $gltf.materials[$face.material].pbrMetallicRoughness.baseColorTexture) {
        throw "$key is missing its face atlas"
    }
}

# Sword and shield can be attached rigidly only while every vertex follows
# the designated grip. Read the actual imported weights, not just node names.
$bytes = [IO.File]::ReadAllBytes((Join-Path $assets 'Art/Imported/recruits/guard.glb'))
$length = [BitConverter]::ToInt32($bytes,12)
$guard = [Text.Encoding]::UTF8.GetString($bytes,20,$length) | ConvertFrom-Json -AsHashtable -Depth 100
foreach ($name in 'main_hand_sword_old','shield_old') {
    $node = $guard.nodes | Where-Object { $_.name -ceq $name }
    if (!$node -or $null -eq $node.mesh) { throw "Missing guard equipment $name" }
    $grip = if ($name -eq 'shield_old') { 'wep_pos_L' } else { 'wep_pos_R' }
    $joints = $guard.nodes[$guard.skins[$node.skin].joints].name
    $data = $guard.meshes[$node.mesh].primitives[0].attributes
    $bone = $guard.accessors[$data.JOINTS_0]
    $weight = $guard.accessors[$data.WEIGHTS_0]
    if ($bone.componentType -ne 5121 -or $weight.componentType -ne 5126 -or $weight.count -lt 1) {
        throw "Unexpected attachment accessor format in $name"
    }
    $boneStart = 28 + $length + $guard.bufferViews[$bone.bufferView].byteOffset + $bone.byteOffset
    $weightStart = 28 + $length + $guard.bufferViews[$weight.bufferView].byteOffset + $weight.byteOffset
    for ($i = 0; $i -lt $weight.count; $i++) {
        $id = $bytes[$boneStart + $i * 4]
        if ($joints[$id] -cne $grip -or [BitConverter]::ToSingle($bytes,$weightStart + $i * 16) -ne 1) {
            throw "$name vertex $i is not rigidly bound to $grip"
        }
    }
}
Write-Host 'PASS chibi: Han roster, ink binding, four skinned faces, mounted rig, sword and shield'
