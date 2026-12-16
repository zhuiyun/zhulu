# CPU-only validation. Does not open a sound device.
using namespace Zhulu.Presentation
$ErrorActionPreference = 'Stop'
$unity = Split-Path $PSScriptRoot -Parent
if (Test-Path (Join-Path $unity '../preview/ford-voice.js')) {
    & (Join-Path $unity 'sync-voice.ps1')
}
if (-not ('Zhulu.Presentation.FordSoundBank' -as [type])) {
    Add-Type -Path (Join-Path $unity 'Assets/Scripts/Presentation/Audio/FordSoundBank.cs') -CompilerOptions '/langversion:9'
}
function Assert-Samples([string]$name, [float[]]$samples) {
    if ($samples.Length -lt 128) { throw "$name missing or truncated" }
    $high = [Linq.Enumerable]::Max($samples)
    $low = [Linq.Enumerable]::Min($samples)
    if (-not ($high -gt .001 -and $high -le 1 -and $low -lt -.001 -and $low -ge -1)) {
        throw "$name contains clipped, empty or non-finite samples"
    }
}
$vector = [FordSoundBank]::Voice([byte[]]@(0xf7,0x10,0x32,0x54,0x76))
$pcm = ($vector | ForEach-Object { [int]($_ * 32768) }) -join ','
if ($pcm -ne '11,-19,-15,-5,12,33,58,96,162,298') { throw "IMA nibble ordering or predictor mismatch" }
$clips = @(Get-ChildItem -Path (Join-Path $unity 'Assets/Art/Imported/Resources/ZhuluVoice') -Filter '*.bytes' -Recurse)
if ($clips.Count -ne 48) { throw "Expected both eras of voice clips" }
foreach ($clip in $clips) {
    $bytes = [IO.File]::ReadAllBytes($clip.FullName)
    $decoded = [FordSoundBank]::Voice($bytes)
    if ($decoded.Length -ne 2 * $bytes.Length) { throw "Incorrect decoded length for $clip" }
    Assert-Samples $clip.BaseName $decoded
}
$effects = 'wind water select order group reject blocked built trained upgraded flag lost alert fight warning dispatch tide capture cargo trade guild draw victory defeat construct ford bridge mud forest walk horse cart drum'.Split(' ')
foreach ($effect in $effects) { Assert-Samples $effect ([FordSoundBank]::Effect($effect)) }
foreach ($tone in 123,147,247,294,330,392,440) {
    Assert-Samples "kingdom $tone" ([FordSoundBank]::Note($tone, $false))
    Assert-Samples "industry $tone" ([FordSoundBank]::Note($tone, $true))
}
Write-Output "PASS audio: $($clips.Count) decoded clips, $($effects.Count) effects, 14 notes"
