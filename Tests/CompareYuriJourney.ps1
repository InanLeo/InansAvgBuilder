#requires -Version 7.4
# Compare observations in order. Do not sort events or discard repeated calls.
param([Parameter(Mandatory)][string]$Legacy,
      [Parameter(Mandatory)][string]$Runner,
      [Parameter(Mandatory)][ValidateSet('zh-Hans','en')][string]$Locale,
      [switch]$ThroughTsumugi,
      [switch]$FullDemo,
      [switch]$ReviewGaps)
$ErrorActionPreference = 'Stop'
$commands = if ($ThroughTsumugi) { 354 } elseif ($Locale -ceq 'en') { 203 } else { 202 }
$segments = if ($ThroughTsumugi) { 400 } else { 281 }
$prompts = if ($ThroughTsumugi) { 270 } else { 174 }

if ($ReviewGaps -and !$FullDemo) { throw 'Sparse review requires the full demo' }
$english = $Locale -ceq 'en'
if ($FullDemo) {
    $commands = if ($english) { 711 } else { 712 }
    $segments = if ($english) { 792 } else { 790 }
    $prompts = if ($english) { 561 } else { 560 }
}

function Read-Journey([string]$File, [bool]$Trial) {
    $lines = @(Get-Content -LiteralPath $File -Encoding utf8)
    $exit = @($lines -cmatch '^P8 exit=')
    $rows = @($lines -cmatch '^P8 (cmd|text|wait|entered|stage|ledger|boundary|audio|cue|video|end) ')
    if ($exit.Count -ne 1 -or $exit[0] -cnotmatch "^P8 exit=0 locale=$Locale opt=$Trial checks=\d+ commands=$commands segments=$segments prompts=$prompts errors=(\d+) warnings=(\d+) frame=\d+ stage=complete$") {
        throw "Missing complete $Locale opt=$Trial result in $File"
    }
    $errors = [int]$Matches[1]
    if ($Trial -and $errors) { throw "Runner had $errors runtime errors" }
    $counts = @{cmd=$commands; text=$segments; wait=$prompts; entered=1; stage=6; ledger=1; boundary=0}
    if ($ThroughTsumugi -or $FullDemo) {
        $counts.entered = 2
        $counts.boundary = 4
        $expected = @('P8 boundary 3 Tsumugi Shot00','P8 boundary 5 Tsumugi Shot01',
            'P8 boundary 3 Honda Shot923 Yuuichiro=hidden Mom=hidden Mon=absent',
            'P8 boundary 5 Honda Shot923 Yuuichiro=hidden Mom=hidden Mon=absent')
        $legacyErrors = 2
        if ($FullDemo) {
            $counts.entered = 3
            $counts.boundary = 7
            $counts.video = 3
            $counts.audio = 2
            $counts.end = 2
            $counts.cue = if ($english) { 4 } else { 7 }
            $expected += @('P8 boundary 12 Natasha Shot48','P8 boundary 13 Natasha Shot48','P8 boundary 15 Natasha Shot48')
            $legacyErrors = if ($english) { 5 } else { 4 }
            $video = if ($english) { '288 ShotVedio01 3840x2160 muted|294 Shot74|304 Shot77' }
                     else { '291 ShotVedio01 3840x2160 muted|297 ShotVedio01|307 Shot77' }
            $audio = if ($english) { '64.7 -' } else { '64.6 Pale_Woman_maou_bgm_piano17' }
            if ((($rows -cmatch '^P8 video ' -creplace '^P8 video ','') -join '|') -cne $video -or
                ($rows -cmatch '^P8 audio ' -creplace '^P8 audio ','') -join '|' -cne "$audio|73.2 Memory_of_Chiemi_maou_bgm_piano02" -or
                @($rows -ceq 'P8 cue 62 DemoNatashaVib3t').Count -ne 1 -or
                (($rows -cmatch '^P8 end ') -join '|') -cne 'P8 end confirmation|P8 end home') {
                throw "Unexpected audio, video or home in $File"
            }
            if ($ReviewGaps) {
                $trace = if ($english) { '13 Shot48 empty20 back return|next=15 retained=99' }
                         else { '163 Shot43 empty20 back return|next=164 retained=99' }
                if ((($lines -cmatch '^P8 review ' -creplace '^P8 review ','') -join '|') -cne $trace -or
                    @($lines -ceq 'P8 surface released=True').Count -ne 1) { throw "Review or release failed in $File" }
            }
            if ($Trial) {
                $expectedRows = if ($english) { '30|119|326' } else { '63|292' }
                $actual = $lines -cmatch '^Dialogue Files/Natasha Dream DEMO(_eng)?:[0-9]+' -creplace '^.*?:([0-9]+).*$', '$1'
                if (($actual -join '|') -cne $expectedRows) { throw 'Wrong Natasha rejection list' }
                if (@($lines -ceq 'P8 surface released=True').Count -ne 1) { throw 'Retained video target' }
            }
            elseif ($english) {
                if (@($lines -cmatch "^could not find the sound clip 'Demo.*_Vib2t").Count -ne 3) {
                    throw 'Expected three missing English clips'
                }
            }
            elseif (@($lines -cmatch "^command  'stop' does not exist").Count -ne 1 -or
                @($lines -cmatch '^ArgumentException: An item with the same key .*Key: -l').Count -ne 1) {
                throw 'Expected the original Chinese stop and duplicate layer failures'
            }
        }
        if ((($rows -cmatch '^P8 boundary ') -join '|') -cne ($expected -join '|')) {
            throw "Incorrect handoff in $File"
        }
        if ($Trial) {
            $diagnostics = @($lines -cmatch '^Dialogue Files/Tsumugi Dream DEMO(_eng)?:(331|333)')
            if ($diagnostics.Count -ne 2 -or $diagnostics[0] -cnotmatch ':331.*Honda Mon\.Hide' -or
                $diagnostics[1] -cnotmatch ':333.*Honda Yuuichiro') { throw 'Missing reviewed rejection' }
        }
        elseif ($errors -ne $legacyErrors -or @($lines -cmatch "^No sub database call'Honda Mon'").Count -ne 1 -or
                @($lines -cmatch "^command  'honda yuuichiro' does not exist").Count -ne 1) {
            throw "Unexpected legacy failure in $File"
        }
    }
    foreach ($key in $counts.Keys) {
        if (@($rows -cmatch "^P8 $key ").Count -ne $counts[$key]) { throw "Bad $key count in $File" }
    }
    if (!($rows -cmatch '^P8 stage 3 .*Cinematic:0/Shot19 ') -or
        !($rows -cmatch '^P8 stage .*memory=True .*Yuri/0\.00/.*Background:0/Background09.*Honda_and_Asako') -or
        !($rows -cmatch '^P8 stage .*memory=False .*Yuri/1\.00/.*Cinematic:0/Shot25 .*Asako_and_Yuri')) {
        throw "Unexpected opening, memory or final shot in $File"
    }
    Write-Host $exit[0]
    return $rows
}

$before = @(Read-Journey $Legacy $false)
$after = @(Read-Journey $Runner $true)
if ($before.Count -ne $after.Count) { throw 'Length mismatch' }
for ($i = 0; $i -lt $before.Count; $i++) {
    if ($before[$i] -cne $after[$i]) {
        throw "Difference at ordinal $($i+1) in $Locale. Legacy '$($before[$i])' vs runner '$($after[$i])'"
    }
}
"PASS $Locale $($before.Count) ordered observations"
