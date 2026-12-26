#requires -Version 7.4
# Offline only. Supply an unused directory outside all projects. Keep the fixtures for review.
param([Parameter(Mandatory)][string]$Root,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$Pin = 'ad3dc1e5040bff602958cde76fc30d36612f1783')
$ErrorActionPreference = 'Stop'
$repo = (Get-Item -LiteralPath "$PSScriptRoot/..").FullName
if (![IO.Path]::IsPathFullyQualified($Root) -or (Test-Path -LiteralPath $Root) -or
    [IO.Path]::GetFullPath($Root).StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Provide a fresh absolute scratch directory outside the repository.'
}
if ((git -C $repo rev-parse --verify "$Pin^{commit}") -cne $Pin) { throw 'Wrong pin.' }
New-Item -ItemType Directory -Path $Root | Out-Null
$resources = 'Assets/_Main/Resources'
$map = "$resources/DialogueSegmentMap.txt"
$natasha = "$resources/Dialogue Files/Natasha Dream DEMO_eng.txt"
$paths = @($map, "$resources/Dialogue Files", 'Assets/Localization/LocalSelector.cs', 'Packages')

function Export-P8Fixture([string]$Name, [string]$Archive) {
    $dest = Join-Path $Root $Name
    New-Item -ItemType Directory -Path $dest | Out-Null
    [System.Formats.Tar.TarFile]::ExtractToDirectory($Archive, $dest, $false)
    return $dest
}

function Test-P8Refusal([string]$Name, [string]$Source, [int]$Count, [string]$Expected) {
    $csv = Join-Path $Root "$Name.csv"
    $failure = $null
    try {
        $rows = @(& "$PSScriptRoot/P8SourceInputs.ps1" -Source $Source)
        $rows | Export-Csv -NoClobber -LiteralPath $csv
    } catch { $failure = $_.Exception.Message }
    if (!$failure -or (Test-Path -LiteralPath $csv) -or !$failure.Contains($Expected) -or
        @($failure -split '\r?\n' -match '\.txt (expected|missing)').Count -ne $Count) {
        throw "Unexpected gate result at $Name. $failure"
    }
    $failure | Set-Content -LiteralPath "$Root/$Name.log"
    "PASS $Name refused $Count file(s), no inventory published"
}

foreach ($mode in 'true','false') {
    $tar = Join-Path $Root "$mode.tar"
    $eol = if ($mode -eq 'true') { 'crlf' } else { 'lf' }
    git -C $repo -c "core.autocrlf=$mode" -c "core.eol=$eol" archive --format=tar --output=$tar $Pin @paths
    if ($LASTEXITCODE) { throw "Export failed at $mode" }
}
$windows = Export-P8Fixture Windows "$Root/true.tar"
$lf = Export-P8Fixture LF "$Root/false.tar"
$inputs = @(& "$PSScriptRoot/P8SourceInputs.ps1" -Source $windows)
if (@($inputs | Where-Object path -like '*.txt').Count -ne 10 -or
    @($inputs | Where-Object path -like '*LocalSelector.cs').Count -ne 1 -or
    @($inputs | Where-Object path -like '*manifest.json').Count -ne 1) { throw 'Incomplete inventory.' }
$inputs | Export-Csv -NoClobber -LiteralPath "$Root/inputs.csv"
"PASS $Pin Windows map, 9 editions, script and package inventory"
Test-P8Refusal LF $lf 10 'DialogueSegmentMap.txt'
foreach ($file in $natasha, $map) {
    $name = if ($file -ceq $map) { 'MapOnly' } else { 'NatashaOnly' }
    $copy = Export-P8Fixture $name "$Root/true.tar"
    Copy-Item -LiteralPath "$lf/$file" -Destination "$copy/$file"
    Test-P8Refusal $name $copy 1 ([IO.Path]::GetFileName($file))
}
$missing = Export-P8Fixture Missing "$Root/true.tar"
Rename-Item -LiteralPath "$missing/$natasha" -NewName 'unavailable.fixture'
Test-P8Refusal Missing $missing 1 'Natasha Dream DEMO_eng.txt missing'
"PASS no Unity launch required"
