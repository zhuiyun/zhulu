# No income injection, free research, map edits or enemy pressure. Standard four-worker opening.
using namespace Zhulu.Simulation
$ErrorActionPreference = 'Stop'
Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
foreach ($era in 'Kingdom','Industry') {
    $times = @()
    foreach ($map in [Enum]::GetValues([MapKind])) {
        $hostGame = [FordGameHost]::new()
        $hostGame.CreateMatch([MatchConfig]@{Era=$era;Mode='Lords';Map=$map;Seed=2718;AiMask=0})
        $s = $hostGame.State
        $p = $s.Players[0]
        $last = ''
        while ($s.Tick -lt 12000) {
            $shop = $s.Buildings.Where({ $_.Side -eq 0 -and $_.Kind -eq 'workshop' },'First')[0]
            $horse = $s.Units.Where({ $_.Side -eq 0 -and $_.Kind -eq 'cavalry' }).Count
            if ($horse -ge 4 -and $p.Techs.Count -eq 3 -and $p.Level -eq 3) { break }
            $cmd = $null
            if ($p.Level -lt 3 -and $p.UpgradeSeconds -le 0) {
                $cmd = [SimCommand]@{Type='Upgrade';Kind='expand'}
            } elseif ($p.Level -ge 2 -and !$shop) {
                $cmd = [SimCommand]@{Type='Build';Kind='workshop'}
            } elseif ($p.ResearchSeconds -le 0 -and $p.Techs.Count -lt $p.Level) {
                $cmd = [SimCommand]@{Type='Research';Kind=@('craft','march','care')[$p.Techs.Count]}
            } elseif ($shop.Ready -and $p.Level -eq 3 -and $horse+$shop.Queue.Count -lt 4) {
                $cmd = [SimCommand]@{Type='Train';Kind='cavalry';BuildingId=$shop.Id}
            }
            if ($cmd) { $last = $hostGame.Submit(0,$cmd) }
            for ($i=0; $i -lt 10; $i++) { $hostGame.Step() }
            if ($s.Winner -ne -2) { throw "Unexpected early end $era $map" }
        }
        if ($s.Tick -ge 12000 -or $p.SupplyDebt -gt 0) {
            throw "$era $map deadline, level=$($p.Level) tech=$($p.Techs.Count) horse=$horse stock=$($p.Food)/$($p.Metal) debt=$($p.SupplyDebt) last=$last"
        }
        $times += $s.Tick/10
    }
    $seq = $times | Sort-Object
    Write-Host "PASS $era 12 maps, 4 farmers to level 3, all research, 4 cavalry, no arrears, $($seq[0])s to $($seq[-1])s"
}
