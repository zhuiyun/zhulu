# Each module compiles its own source set using PowerShell 7's Roslyn compiler.
$ErrorActionPreference = 'Stop'
foreach ($test in 'orientation','art','chibi','audio','economy','hud','match','realm','lan') {
    Write-Host "Running $test"
    & pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot "$test.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Test failed: $test" }
}
