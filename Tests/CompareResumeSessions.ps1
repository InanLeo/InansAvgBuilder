#requires -Version 7.4
# Verify real session observations from a writer that exited and a fresh isolated Editor.
param(
    [Parameter(Mandatory)][string]$Writer,
    [Parameter(Mandatory)][string]$Reader,
    [Parameter(Mandatory)][string]$MemoryEvidence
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
    $swaps = @($lines | Where-Object { $_ -match '^P7 replacement slot=' } |
        ForEach-Object { $_ -creplace '^P7 replacement ', 'P7 session ' })
    if (($cold -and $swaps.Count) -or (!$cold -and
        ($swaps.Count -ne 5 -or (Compare-Object $rows $swaps -SyncWindow 0 -CaseSensitive)))) {
        throw "In-game replacement mismatch $file"
    }
    return $report
}
# Supply the actual memory evidence.json after the independent memory comparator passes.
# Compare measured fields directly. Never relabel a memory recovery as an in-game load.
$reference = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText((Resolve-Path $MemoryEvidence)))
if ($reference['format'].GetValue[string]() -cne 'P7-observations-1' -or
    $reference['kind'].GetValue[string]() -cne 'adapter') { throw 'Expected measured memory data' }
$names = @('yuri','choose-raelin','choose-stella','return-raelin','return-stella')
foreach ($route in 'control','load','restart') {
    $source = if ($route -eq 'restart') { $Reader } else { $Writer }
    $points = @(Get-Content -LiteralPath $source | Where-Object { $_.StartsWith("P7 file-point $route ") })
    if ($points.Count -ne 5) { throw "Missing $route observations" }
    foreach ($index in 0..4) {
        $prefix = "P7 file-point $route $($index+1) "
        if (!$points[$index].StartsWith($prefix)) { throw "Missing $prefix" }
        $point = [System.Text.Json.Nodes.JsonNode]::Parse($points[$index].Substring($prefix.Length))
        $expected = $reference['cases'][$names[$index]]['memory']
        foreach ($key in 'decoded','current','history','historyCount') {
            if ($null -eq $point[$key] -or
                ![System.Text.Json.Nodes.JsonNode]::DeepEquals($point[$key],$expected[$key])) {
                throw "Observation mismatch $route $($names[$index]) $key"
            }
        }
    }
}
$write = Read-SessionReport $Writer $false
$read = Read-SessionReport $Reader $true
if ($write.process -eq $read.process -or $write.token -cne $read.token -or
    (Compare-Object $write.rows $read.rows -SyncWindow 0 -CaseSensitive)) {
    throw 'Process, token or route mismatch'
}
"P7 session PASS cases=5 replacements=5 writer=$($write.process) reader=$($read.process) checks=$($write.checks)+$($read.checks)"
