# Build an offline viewing copy. Share image files and frame coordinates with Unity.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
$assets = Join-Path $root 'unity/Assets/Resources/Han2D'
$dst = Join-Path $root 'output/zhulu-2d'
$art = Join-Path $dst 'art'
New-Item -ItemType Directory -Force -Path $art | Out-Null
$index = Get-Content (Join-Path $assets 'atlas.json') -Raw -Encoding UTF8
$roster = Get-Content (Join-Path $PSScriptRoot 'roster.json') -Raw -Encoding UTF8
$units = ($index | ConvertFrom-Json).units
$characters = $roster | ConvertFrom-Json
if (Compare-Object $units.id $characters.id -CaseSensitive) { throw 'Character and atlas ids differ' }
foreach ($sheet in ($units.frames.sheet | Sort-Object -Unique)) {
    if ($sheet -notmatch '^[a-z0-9]+$') { throw 'Invalid sheet id' }
    Copy-Item -LiteralPath (Join-Path $assets "$sheet.png") -Destination $art
}
foreach ($src in 'index.html','battle.js','field.js','style.css','README.md','prompts.md') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $src) -Destination $dst
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'field.png') -Destination $art
[IO.File]::WriteAllText((Join-Path $dst 'data.js'), "window.ROSTER=$roster;`nwindow.ATLAS=$index;`n", [Text.UTF8Encoding]::new($false))
"Built $dst/index.html ($($units.Count) characters, $($units.frames.Count) frames)"
