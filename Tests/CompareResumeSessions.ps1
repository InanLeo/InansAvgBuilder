#requires -Version 7.4
# Verify real session observations from a writer that exited and a fresh isolated Editor.
param(
    [Parameter(Mandatory)][string]$Writer,
    [Parameter(Mandatory)][string]$Reader
)
$ErrorActionPreference = 'Stop'
function Read-SessionReport([string]$file,[bool]$cold) {
    $lines = Get-Content -LiteralPath $file
    $rows = @($lines | Where-Object { $_ -match '^P7 session slot=' })
    $end = @($lines | Where-Object { $_ -match '^P7 session cold=' })
    if ($end.Count -ne 1 -or $end[0] -cnotmatch "^P7 session cold=$cold pid=([1-9][0-9]*) checks=([1-9][0-9]*) token=([a-f0-9]{32})$") {
        throw "Missing process evidence $file"
    }
    $report = @{ rows=$rows; process=$Matches[1]; checks=$Matches[2]; token=$Matches[3] }
    if ($rows.Count -ne 5 -or !($lines -match '^P7 candidate exit=0 locale=zh-Hans checks=[1-9][0-9]* errors=0 stage=files-complete$')) {
        throw "Incomplete scene evidence $file"
    }
    foreach ($i in 1..5) {
        if ($rows[$i-1] -cnotmatch "^P7 session slot=$i revision=[A-F0-9]{64} row=[0-9]+ next=[0-9]* at=[0-9]+ part=[0-9]+ subsequent=[A-F0-9]{64} history=[A-F0-9]{64}$") {
            throw "Unexpected output $file slot $i"
        }
    }
    return $report
}
$write = Read-SessionReport $Writer $false
$read = Read-SessionReport $Reader $true
if ($write.process -eq $read.process -or $write.token -cne $read.token -or
    (Compare-Object $write.rows $read.rows -SyncWindow 0 -CaseSensitive)) {
    throw 'Process, token or route mismatch'
}
"P7 session PASS cases=5 writer=$($write.process) reader=$($read.process) checks=$($write.checks)+$($read.checks)"
