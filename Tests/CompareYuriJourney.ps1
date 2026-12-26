#requires -Version 7.4
# Compare observations in order. Do not sort events or discard repeated calls.
param([Parameter(Mandatory)][string]$Legacy,
      [Parameter(Mandatory)][string]$Runner,
      [Parameter(Mandatory)][ValidateSet('zh-Hans','en')][string]$Locale,
      [switch]$ThroughTsumugi)
$ErrorActionPreference = 'Stop'
$commands = if ($ThroughTsumugi) { 354 } elseif ($Locale -ceq 'en') { 203 } else { 202 }
$segments = if ($ThroughTsumugi) { 400 } else { 281 }
$prompts = if ($ThroughTsumugi) { 270 } else { 174 }

function Read-Journey([string]$File, [bool]$Trial) {
    $lines = @(Get-Content -LiteralPath $File -Encoding utf8)
    $exit = @($lines -cmatch '^P8 exit=')
    $rows = @($lines -cmatch '^P8 (cmd|text|wait|entered|stage|ledger|boundary) ')
    if ($exit.Count -ne 1 -or $exit[0] -cnotmatch "^P8 exit=0 locale=$Locale opt=$Trial checks=\d+ commands=$commands segments=$segments prompts=$prompts errors=(\d+) warnings=(\d+) frame=\d+ stage=complete$") {
        throw "Missing complete $Locale opt=$Trial result in $File"
    }
    $errors = [int]$Matches[1]
    if ($Trial -and $errors) { throw "Runner had $errors runtime errors" }
    $counts = @{cmd=$commands; text=$segments; wait=$prompts; entered=1; stage=6; ledger=1; boundary=0}
    if ($ThroughTsumugi) {
        $counts.entered = 2
        $counts.boundary = 4
        $expected = @('P8 boundary 3 Tsumugi Shot00','P8 boundary 5 Tsumugi Shot01',
            'P8 boundary 3 Honda Shot923 Yuuichiro=hidden Mom=hidden Mon=absent',
            'P8 boundary 5 Honda Shot923 Yuuichiro=hidden Mom=hidden Mon=absent')
        if ((($rows -cmatch '^P8 boundary ') -join '|') -cne ($expected -join '|')) {
            throw "Incorrect handoff in $File"
        }
        if ($Trial) {
            $diagnostics = @($lines -cmatch '^Dialogue Files/Tsumugi Dream DEMO(_eng)?:(331|333)')
            if ($diagnostics.Count -ne 2 -or $diagnostics[0] -cnotmatch ':331.*Honda Mon\.Hide' -or
                $diagnostics[1] -cnotmatch ':333.*Honda Yuuichiro') { throw 'Missing reviewed rejection' }
        }
        elseif ($errors -ne 2 -or @($lines -cmatch "^No sub database call'Honda Mon'").Count -ne 1 -or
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
