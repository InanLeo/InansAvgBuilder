#requires -Version 7.4
# Read-only. Return a complete inputs.csv inventory only after verifying the Windows export.
param(
    [Parameter(Mandatory)][string]$Source,
    [switch]$DialogueOnly
)
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $Source).FullName
if (Test-Path -LiteralPath "$root/.git") { throw 'Use a disposable export.' }

# Raw Windows map version shared by the reviewed ad3dc1e and b5caf58 exports.
# The normalized ChapterCoverage digest alone cannot identify a runtime review.
$expectedMap = 'A0E0E9D59AA89264189188EEF4415672AD5B12744643810759B16E8F1AC95970'
$resources = Join-Path $root 'Assets/_Main/Resources'
$map = Join-Path $resources 'DialogueSegmentMap.txt'
$issues = [Collections.Generic.List[string]]::new()
$rows = [Collections.Generic.List[object]]::new()

function Add-P8Input([string]$File, [string]$Expected) {
    $path = [IO.Path]::GetRelativePath($root, $File)
    if (!(Test-Path -LiteralPath $File -PathType Leaf)) {
        $issues.Add("$path missing")
        return
    }
    $actual = (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash
    if ($Expected -and $actual -cne $Expected) {
        $issues.Add("$path expected $Expected actual $actual")
    }
    $rows.Add([pscustomobject]@{path=$path; hash=$actual})
}

Add-P8Input $map $expectedMap
# Report all mismatches even for an LF archive. Reject unsafe paths before any edition read.
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if (Test-Path -LiteralPath $map -PathType Leaf) {
    foreach ($line in [IO.File]::ReadLines($map)) {
        if (!$line.StartsWith('Dialogue Files/', [StringComparison]::Ordinal)) { continue }
        if ($line -cnotmatch '^Dialogue Files/([A-Za-z0-9_ ]+(?:/[A-Za-z0-9_ ]+)*)\|(en|zh-Hans)\|([0-9A-F]{64})$') {
            throw 'Invalid DialogueSegmentMap.txt edition row.'
        }
        $key = 'Dialogue Files/' + $Matches[1]
        if (!$seen.Add($key)) { throw "Duplicate edition $key" }
        Add-P8Input (Join-Path $resources "$key.txt") $Matches[3]
    }
}
if ($seen.Count -ne 9) { $issues.Add("DialogueSegmentMap.txt expected 9 editions, got $($seen.Count)") }
if ($issues.Count) { throw ("P8 input mismatch before build" + [Environment]::NewLine + ($issues -join [Environment]::NewLine)) }

if (!$DialogueOnly) {
    foreach ($path in 'Library','Assets/Appdata','Assets/gameData') {
        if (Test-Path -LiteralPath (Join-Path $root $path)) { throw "Expected fresh export, found $path" }
    }
    foreach ($file in Get-ChildItem -LiteralPath "$root/Assets" -Filter '*.cs' -File -Recurse) {
        Add-P8Input $file.FullName
    }
    foreach ($file in Get-ChildItem -LiteralPath "$root/Packages" -File) {
        Add-P8Input $file.FullName
    }
    if ($issues.Count) { throw ($issues -join [Environment]::NewLine) }
}
$rows
