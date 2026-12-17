# Cross-platform checks for both the Unity Resources index and the offline roster.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot '../Assets/Resources/Han2D'
$actors = Get-Content (Join-Path $PSScriptRoot '../../preview/han2d/roster.json') -Encoding UTF8 -Raw | ConvertFrom-Json
$units = (Get-Content (Join-Path $dir 'atlas.json') -Encoding UTF8 -Raw | ConvertFrom-Json).units
$sheets = @{}
$seen = @{}
foreach ($actor in $actors) {
    if ($seen.ContainsKey($actor.id)) { throw "Duplicate roster entry $($actor.id)" }
    $seen[$actor.id] = $true
}
if ($units.Count -ne 57 -or $actors.Count -ne 57 -or (Compare-Object $units.id $actors.id -CaseSensitive)) {
    throw 'Roster/atlas mismatch'
}
$rects = @{}
foreach ($unit in $units) {
    $wanted = if ($unit.id -ceq 'K_cavalry') { 9 } else { 2 }
    if ($unit.frames.Count -lt $wanted -or $unit.frames.Count -notin 2,9) { throw "Invalid actions for $($unit.id)" }
    foreach ($f in $unit.frames) {
        $key = "$($f.sheet):$($f.x),$($f.y),$($f.w),$($f.h)"
        if ($rects.ContainsKey($key)) { throw "Repeated sprite rectangle $key" }
        $rects[$key] = $true
        if (!$sheets.ContainsKey($f.sheet)) {
            if ($f.sheet -cnotmatch '^[a-z0-9]+$') { throw "Invalid sheet id $key" }
            $header = [byte[]](Get-Content (Join-Path $dir "$($f.sheet).png") -AsByteStream -TotalCount 26)
            if ($header[0] -ne 137 -or $header[25] -ne 6) { throw "Expected RGBA PNG for $key" }
            $sheets[$f.sheet] = @{w=$header[18]*256+$header[19];h=$header[22]*256+$header[23]}
        }
        $sheet = $sheets[$f.sheet]
        if ($f.x -lt 0 -or $f.y -lt 0 -or $f.h -le 0 -or $f.w -le 0 -or
            $f.x+$f.w -gt $sheet.w -or $f.y+$f.h -gt $sheet.h -or
            $sheet.w -gt 2048 -or $sheet.h -gt 2048) { throw "Out of bounds $key" }
        if ($f.parts) {
            $top=$f.y
            foreach ($r in $f.parts) {
                if ($r.y -ne $top -or $r.x -lt $f.x -or $r.w -le 0 -or $r.h -le 0 -or
                    $r.x+$r.w -gt $f.x+$f.w) { throw "Invalid clipping band $key" }
                $top+=$r.h
            }
            if ($top -ne $f.y+$f.h) { throw "Incomplete clipping $key" }
        }
    }
}
"PASS $($units.Count) troops, $($rects.Count) unique frames, $($sheets.Count) transparent sprite sheets"
