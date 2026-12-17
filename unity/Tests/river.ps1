using namespace Zhulu.Simulation
# Follow up the initial 12 eastern wins with independent seeds and a shared doctrine.
$ErrorActionPreference='Stop'
Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$game = [FordGameHost]::new()
foreach ($era in 'Kingdom','Industry'){
    $wins = @(0,0,0)
    $pairs = @(0,0,0,0)
    foreach ($n in 0..20) {
        $cfg=[MatchConfig]@{ Mode='Points'; Map='River'; InitialArmy=12; AiMask=3; Seed=(4800+$n)
            Difficulty=1; Personality=(1+$n%7); Era=$era }
        $west=0
        $draw=0
        foreach ($swap in 0,1) {
            $cfg.Factions = @([RealmState]::Nations[$swap],[RealmState]::Nations[1-$swap])
            $game.CreateMatch($cfg)
            while ($game.State.Winner -eq -2 -and $game.State.Tick -lt 12000) { $game.Step() }
            $victor = $game.State.Winner
            if ($victor -eq -2) { throw "Timeout $era seed=$($cfg.Seed)" }
            $wins[$victor+1]++
            if ($victor -eq 0) {$west++}
            if ($victor -lt 0) {$draw++}
        }
        if ($draw -gt 0) {$pairs[3]++} else {$pairs[$west]++}
    }
    Write-Host "$era n=42 west=$($wins[1]) east=$($wins[2]) draw=$($wins[0]) both-west=$($pairs[2]) split=$($pairs[1]) both-east=$($pairs[0]) with-draw=$($pairs[3])"
}
