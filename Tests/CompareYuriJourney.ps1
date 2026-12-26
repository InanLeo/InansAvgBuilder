#requires -Version 7.4
# Compare observations in order. Do not sort events or discard repeated calls.
param([Parameter(Mandatory)][string]$Legacy,
      [Parameter(Mandatory)][string]$Runner,
      [Parameter(Mandatory)][ValidateSet('zh-Hans','en')][string]$Locale)
$ErrorActionPreference = 'Stop'
$commands = if ($Locale -ceq 'en') { 203 } else { 202 }

function Read-Journey([string]$File, [bool]$Trial) {
    $lines = @(Get-Content -LiteralPath $File -Encoding utf8)
    $exit = @($lines -cmatch '^P8 exit=')
    $rows = @($lines -cmatch '^P8 (cmd|text|wait|entered|stage|ledger) ')
    if ($exit.Count -ne 1 -or $exit[0] -cnotmatch "^P8 exit=0 locale=$Locale opt=$Trial checks=\d+ commands=$commands segments=281 prompts=174 errors=(\d+) warnings=(\d+) frame=\d+ stage=complete$") {
        throw "Missing complete $Locale opt=$Trial result in $File"
    }
    $errors = [int]$Matches[1]
    if ($Trial -and $errors) { throw "Runner had $errors runtime errors" }
    $counts = @{cmd=$commands; text=281; wait=174; entered=1; stage=6; ledger=1}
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
