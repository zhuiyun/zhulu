# Each module compiles its own source set using PowerShell 7's Roslyn compiler.
$ErrorActionPreference = 'Stop'
$failures=@()
foreach ($test in 'orientation','fullscreen','mobile-power','art','fieldkit','chibi','building-art','unit-art','han-3d','environment-models','han-sprites','sound-prefs','comic-voices','world-sound','chibi-controls','recovery','realm-combat','world-combat-motion','realm','world-3d','world-opening-controls','world-hud','world-watch','living','world-neutrals','world-direct','empire','world-dispatch','world-strategy','world-clearance','world-start-spacing','world-capital','world-surface','world-terrain','world-scenery','world-stream','lan','spectator-lan') {
    Write-Host "Running $test"
    & pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot "$test.ps1")
    if ($LASTEXITCODE -ne 0) { $failures+=$test; Write-Warning "Test failed: $test" }
}
Write-Host "Running lan with the former economy"
& pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot "lan.ps1") -LegacyEconomy
if ($LASTEXITCODE -ne 0) { $failures+='lan (legacy economy)'; Write-Warning "Test failed: lan (legacy economy)" }
foreach ($test in 'fullscreen','world-hud') {
    Write-Host "Running $test for macOS"
    & pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot "$test.ps1") -Mac
    if ($LASTEXITCODE -ne 0) { $failures+="$test (macOS)"; Write-Warning "Mac test failed: $test" }
}
if ($failures.Count) { throw ("Failed modules: " + ($failures -join ', ')) }
