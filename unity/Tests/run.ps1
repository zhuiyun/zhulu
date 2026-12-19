# Each module compiles its own source set using PowerShell 7's Roslyn compiler.
$ErrorActionPreference = 'Stop'
foreach ($test in 'orientation','fullscreen','fullscreen-camera','mobile-power','art','fieldkit','chibi','building-art','scenery-art','ground-art','unit-art','han-models','han-3d','environment-models','han-sprites','audio','sound-prefs','world-sound','economy','fort-build','fort-paths','fort-preview','building-damage','missile-pool','ruin-history','recruit-preview','progression','chibi-controls','hud','command-drill','micro-orders','reinforcements','tactics','combat','match','scenarios','recovery','realm','world-3d','world-opening-controls','world-hud','world-watch','living','world-neutrals','world-direct','empire','world-dispatch','world-strategy','world-clearance','world-start-spacing','world-capital','world-surface','lan','spectator-view','spectator-lan','army-view') {
    Write-Host "Running $test"
    & pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot "$test.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Test failed: $test" }
}
