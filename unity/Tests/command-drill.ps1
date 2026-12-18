# Run with pwsh -NoProfile -File unity/Tests/command-drill.ps1
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
if (-not ('Zhulu.Simulation.FordGameHost' -as [type])) {
    Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Filter '*.cs' -Recurse).FullName -CompilerOptions '/langversion:9'
}

function Assert-Drill([bool]$pass, [string]$why) {
    if (!$pass) { throw "Command drill regression: $why" }
}

$drill = [FordGameHost]::new()
$drill.CreateCommandDrill()
$s = $drill.State
Assert-Drill ($s.Tick -eq 0 -and !$s.Config.Front -and $s.Config.AiMask -eq 2 -and
    $s.Config.Map -eq 'River' -and $s.Config.Era -eq 'Kingdom' -and $s.Config.Difficulty -eq 1) 'ordinary local river match'
Assert-Drill ($s.Groups.Count -eq 3 -and $s.Units.Where({$_.Side -eq 1}).Count -eq 60) 'three teams and intact AI army'
$west = $s.Units.Where({$_.Side -eq 0})
$sites = $s.Buildings.Where({$_.Side -eq 0 -and $_.Kind -eq 'camp' -and $_.Ready})
Assert-Drill ($sites.Count -eq 2 -and $west.Kind -contains 'ram' -and $west.Kind -contains 'gunboat' -and
    $west.Kind -contains 'builder') 'two producers, siege, boat and workers'
$occupied = @{}
foreach ($u in $s.Units) {
    Assert-Drill ($drill.Map.CanWalk($u.Pos.X, $u.Pos.Y, $u.Role, 0)) "illegal terrain for $($u.Id)"
    $cell = [FordMapSim]::Index($u.Pos)
    Assert-Drill (!$occupied.ContainsKey($cell)) "occupied spawn cell $cell"
    $occupied[$cell] = $true
    foreach ($b in $s.Buildings) {
        $gap = [FordEconomySim]::BuildRadius($b.Kind) + [FordGameHost]::BodyRadius($u.Role)
        Assert-Drill ([Vec2]::Distance($u.Pos, $b.Pos) -ge $gap) "spawn inside $($b.Id)"
    }
}
foreach ($slot in 0..2) {
    $g = $s.Groups[$slot]
    $members = $west.Where({$_.Id -in $g.Ids -and $_.Hp -gt 0})
    Assert-Drill ($g.Side -eq 0 -and $g.Slot -eq $slot -and $members.Count -eq $g.Ids.Length) "select slot $slot"
}
$shields = $west.Where({$_.Id -in $s.Groups[0].Ids})
$bows = $west.Where({$_.Id -in $s.Groups[1].Ids})
$reserves = $west.Where({$_.Id -in $s.Groups[2].Ids})
$row = $drill.PreviewReinforcements(0,0)[0]
Assert-Drill ($row.Kind -eq 'guard' -and $row.Establishment -eq 24 -and $row.Active -eq 18 -and
    $row.Training -eq 1 -and $row.Needed -eq 5 -and $shields.Where({$_.Hp -lt $_.MaxHp*.35}).Count -eq 2) 'wounded and vacancies'
Assert-Drill ($bows.Where({$_.Kind -eq 'bow'}).Count -eq 16 -and
    $drill.PreviewVolley(0,$s.Groups[1].Ids) -gt 0) 'immediate bridge firing opportunity'
Assert-Drill ($reserves.Where({$_.Kind -eq 'cavalry'}).Count -eq 10 -and
    $reserves.Where({$_.Kind -eq 'guard'}).Count -eq 2) 'mixed reserve'

$mine = $s.Buildings.Where({$_.Side -eq 0 -and $_.Kind -eq 'mine'})[-1]
$fill = $drill.PreviewTransfer(0,0,2)
Assert-Drill ($fill.UnitIds.Length -eq 2 -and $drill.Submit(0,$fill) -eq '') 'transfer only the spare shields'
$drill.Step()
Assert-Drill ($mine.Hp -lt $mine.MaxHp -and $s.Groups[2].Ids.Length -eq 10) 'live mine raid and reserve split'
$quote = $null
Assert-Drill ($drill.PreviewReplenish(0,0,'guard',3,[ref]$quote) -eq '' -and
    ($quote.SupplyBuildings | Sort-Object -Unique).Count -eq 2) 'split three hires across both camps'
Assert-Drill ($drill.Submit(0,$quote) -eq '') 'accept purchase'
$drill.Step()
Assert-Drill ($drill.PreviewReinforcements(0,0)[0].Training -eq 4 -and
    $sites[0].Queue.Count -eq 2 -and $sites[1].Queue.Count -eq 2) 'actual training queues'
while ($s.Tick -lt 400 -and $s.Winner -eq -2) { $drill.Step() }
$meet = $drill.PreviewTransfer(0,0,-1)
Assert-Drill ($s.Tick -eq 400 -and $meet.UnitIds.Length -eq 4 -and $drill.Submit(0,$meet) -eq '') 'receive real recruits after 40 seconds'
$drill.Step()
Assert-Drill ($drill.PreviewReinforcements(0,0)[0].Waiting -eq 0) 'receive committed'
$drill.CreateMatch([MatchConfig]@{ Map='River'; Seed=2720; InitialArmy=60 })
Assert-Drill ($drill.State.Groups.Count -eq 0 -and $drill.State.Units.Count -eq 120 -and
    $drill.State.Buildings.Where({$_.Side -eq 0 -and $_.Kind -eq 'camp'}).Count -eq 1) 'ordinary match unaffected'
'Command drill passed'
