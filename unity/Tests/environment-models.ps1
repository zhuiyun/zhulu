# Exercise production GLB decoding, LOD baking and fracture/upgrade geometry on CPU.
$ErrorActionPreference='Stop'
$assets=(Resolve-Path "$PSScriptRoot/../Assets").Path
$files=@("$PSScriptRoot/environment-stubs.cs","$PSScriptRoot/environment-probe.cs", "$assets/Scripts/Presentation/Visuals/HanModelAsset.cs")
foreach($name in 'HanModelImporter','HanBuildingUpgrades','HanRuins','HanFractureBake','HanCrowdBake') {
    $files+="$assets/Scripts/Editor/$name.cs"
}
Add-Type -Path $files -CompilerOptions '/langversion:9','/nowarn:0649'
[EnvironmentProbe]::Run("$assets/Resources")
