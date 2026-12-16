# Export only the IMA ADPCM payloads, never run or ship the browser source.
[CmdletBinding()]
param(
    [string] $InputFile = (Join-Path $PSScriptRoot '../preview/ford-voice.js'),
    [string] $Destination = (Join-Path $PSScriptRoot 'Assets/Art/Imported/Resources/ZhuluVoice')
)
$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath $InputFile -Encoding UTF8 -Raw
$match = [regex]::Match($source, '(?s)const\s+bank\s*=\s*(\{.+?\})\s*;\s*function\s+decode')
if (-not $match.Success -or $source -notmatch 'const\s+rate\s*=\s*22050\s*;') {
    throw 'Expected the 22050 Hz voice bank'
}
$bank = ConvertFrom-Json -InputObject $match.Groups[1].Value
$keys = @($bank.kingdom.PSObject.Properties.Name | Sort-Object)
$count = 0
foreach ($era in 'kingdom','industry') {
    $folder = Join-Path $Destination $era
    $null = New-Item -Path $folder -ItemType Directory -Force
    if ($keys.Count -lt 24 -or (Compare-Object $keys @($bank.$era.PSObject.Properties.Name | Sort-Object))) {
        throw "Incomplete voice bank $era"
    }
    foreach ($key in $keys) {
        $entry = $bank.$era.$key
        if ($key -cnotmatch '^[a-z]+$' -or $entry.Count -ne 2 -or -not $entry[0]) {
            throw "Invalid voice entry $era/$key"
        }
        $data = [Convert]::FromBase64String($entry[1])
        if ($data.Length -lt 32 -or $data.Length -gt 44100) { throw "Invalid clip length $era/$key" }
        $path = Join-Path $folder "$key.bytes"
        [IO.File]::WriteAllBytes($path, $data)
        $count++
    }
}
Write-Host "Exported $count offline voice clips to $Destination"
