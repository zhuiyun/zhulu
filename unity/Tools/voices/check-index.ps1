$ErrorActionPreference='Stop'
Add-Type -Path "$PSScriptRoot/../../Assets/Scripts/Presentation/Soundscape/VoiceBook.cs"
$rows=Import-Csv -Delimiter "`t" "$PSScriptRoot/lines.tsv"
if ($rows.Count -ne [Zhulu.Presentation.VoiceBook]::ClipCount) { throw "Recording sheet size mismatch" }
foreach ($row in $rows) {
    if ($row.path -cnotmatch '([0-9]{2})/\w+_([0-9]{2})$') { throw "Invalid path $($row.path)" }
    $id=[int]$Matches[1]-1
    $variant=[int]$Matches[2]-1
    $path=[Zhulu.Presentation.VoiceBook]::PathFor($row.role,$id,$row.event,$variant)
    if ($path -cne ('ZhuluVoices/'+$row.path)) { throw "Index drift $($row.path) -> $path" }
}
if ($null -ne [Zhulu.Presentation.VoiceBook]::PathFor('Scholar',0,'attack',0)) { throw 'Invalid event resolved' }
if ($null -ne [Zhulu.Presentation.VoiceBook]::PathFor('unknown',0,'move',0)) { throw 'Unknown actor resolved' }
"PASS all $($rows.Count) voice path mappings"
