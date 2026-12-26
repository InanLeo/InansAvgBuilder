#requires -Version 7.4
# Read-only report for the two disposable Windows builds described in P8WindowsEvidence.md.
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][string]$BaselineLog,
    [switch]$Diagnostic
)
$ErrorActionPreference = 'Stop'
$base = (Resolve-Path -LiteralPath $Root).Path
$source = Join-Path $base 'Source'
$player = Join-Path $base 'Player'
$result = Get-Content -LiteralPath "$base/build-result.json" -Raw | ConvertFrom-Json
$log = Join-Path $base 'build.log'
$name = if ($Diagnostic) { 'Trace' } else { 'GoldfishP8' }
$data = Join-Path $player ($name + '_Data')
$aa = Join-Path $data 'StreamingAssets/aa'
$pin = 'ad3dc1e5040bff602958cde76fc30d36612f1783'

function Assert-P8Evidence([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}
function Get-P8AssemblyFacts([string]$Path) {
    # Inspect metadata without loading any player assembly into the process.
    $stream = [IO.File]::OpenRead($Path)
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $types = @(foreach ($handle in $md.TypeDefinitions) {
            $md.GetString($md.GetTypeDefinition($handle).Name)
        })
        $refs = @(foreach ($handle in $md.AssemblyReferences) {
            $md.GetString($md.GetAssemblyReference($handle).Name)
        })
        [PSCustomObject]@{
            hash = (Get-FileHash -LiteralPath $Path).Hash
            typeCount = $types.Count
            editorReferences = @($refs -match '(^UnityEditor|\.Editor($|\.))')
            trialTypes = @($types -match '^(Stage(State|Speech|Actor|Presenter|Audio|Track|Visual|Layer|Panel)|Resume[A-Z]|StoryRunner|ReviewHistory|LegacyResumePreflight|.+Trial$)')
            smokeProbe = $types -contains 'P8ColdLocaleProbe'
            shipping = @($types | Where-Object { $_ -in 'VNManager','VNGameSave','HistoryManager','Character_Sprite',
                'ReadLedger','DialogueSegmentMap','LocalSelector','ConversationManager','AudioManager','GraphicPanelManager','MainMenu' })
        }
    }
    finally { $pe.Dispose(); $stream.Dispose() }
}
function Get-P8Warnings([string]$Path) {
    $lines = [IO.File]::ReadAllLines((Resolve-Path -LiteralPath $Path).Path)
    $selected = @($lines -match 'warning CS|^Shader warning|^Script attached|^.+Exception:|error CS|^BuildFailed|^SBP Error|^Addressable content build failure')
    [PSCustomObject]@{
        distinct = @($selected | Sort-Object -Unique)
        occurrences = $selected.Count
        missingFolders = @($lines -match '^A meta data file .*folder').Count
        videoTimestamps = @($lines -match 'Unexpected timestamp values').Count
        unresolvedCoverageFields = @($lines -match '^Field .*ReportGeneratorMerged.dll.*Failed to resolve').Count
        licensingAccess = @($lines -match '^\[Licensing.*Access token is unavailable').Count
        threadAbort = @($lines -match '^abort_threads: Failed aborting').Count
    }
}

Assert-P8Evidence ($result.commit -eq $pin -and $result.exitCode -eq 0 -and $null -ne $result.exitCode) 'Wrong revision or failed Editor process.'
Assert-P8Evidence (!(Test-Path -LiteralPath "$source/.git")) 'Expected an isolated source export.'
$messages = @(Select-String -LiteralPath $log -Pattern '^Addressable content successfully built|^Build Finished, Result: Success|^Exiting batchmode successfully now')
Assert-P8Evidence ($messages.Count -eq 3) 'Missing or repeated build markers.'
$inputs = @(Import-Csv -LiteralPath "$base/inputs.csv")
$dialogue = @(& "$PSScriptRoot/P8SourceInputs.ps1" -Source $source -DialogueOnly)
foreach ($row in $dialogue) {
    $records = @($inputs | Where-Object { $_.path -ceq $row.path })
    Assert-P8Evidence ($records.Count -eq 1 -and $records[0].hash -ceq $row.hash) "Missing, duplicate or stale input $($row.path)"
}
$changed = @(foreach ($file in $inputs) {
    $path = Join-Path $source $file.path
    if ((Get-FileHash -LiteralPath $path).Hash -ne $file.hash) { $file.path }
})
$scripts = @($inputs | Where-Object { $_.path.EndsWith('.cs') })
Assert-P8Evidence (!($changed -match '\.cs$')) 'Source drift during import.'
Assert-P8Evidence ($scripts.Count -eq (228 + [int]$Diagnostic.IsPresent)) 'Unexpected script count.'
$identity = @(Get-Content -LiteralPath "$data/app.info")
$expected = if ($Diagnostic) { 'P8Trace*|GoldfishTrace*' } else { 'P8Win*|GoldfishP8Win*' }
Assert-P8Evidence (($identity -join '|') -clike $expected) 'Unexpected player identity.'
$editor = Get-P8AssemblyFacts "$source/Library/ScriptAssemblies/Assembly-CSharp.dll"
$assembly = Get-P8AssemblyFacts "$data/Managed/Assembly-CSharp.dll"
$playerCompile = Get-P8AssemblyFacts "$source/Library/Bee/PlayerScriptAssemblies/Assembly-CSharp.dll"
foreach ($type in 'StoryRunner','ResumeCandidate','ResumeMemory','ResumeReadback','ResumeScratchStore','StageState') {
    Assert-P8Evidence ($editor.trialTypes -contains $type) "Missing Editor type $type"
}
foreach ($a in $assembly, $playerCompile) {
    Assert-P8Evidence (!$a.editorReferences.Count -and !$a.trialTypes.Count) 'Editor dependency or trial type in player.'
    Assert-P8Evidence ($a.smokeProbe -eq [bool]$Diagnostic -and $a.shipping.Count -eq 11) 'Unexpected runtime type set.'
}
$managed = @(Get-ChildItem -LiteralPath "$data/Managed" -File -Filter '*.dll')
foreach ($dll in $managed) {
    $facts = Get-P8AssemblyFacts $dll.FullName
    Assert-P8Evidence (!$facts.editorReferences.Count) "Editor dependency in $($dll.Name)"
}
$rsp = @(Get-ChildItem -Path "$source/Library/Bee/artifacts/*P.dag/Assembly-CSharp.rsp" -File)
Assert-P8Evidence ($rsp.Count -eq 1) 'Expected one player compiler response.'
$arguments = Get-Content -LiteralPath $rsp[0].FullName
Assert-P8Evidence (($arguments -contains '-define:UNITY_STANDALONE_WIN') -and
    !($arguments -match '^-define:UNITY_EDITOR') -and
    @($arguments -match 'Assets/_Main/Scripts/Core/Stage/').Count -eq 11 -and
    ($arguments -match 'StoryRunner.Resume.cs')) 'Unexpected player compile context.'
$settings = Get-Content -LiteralPath "$aa/settings.json" -Raw | ConvertFrom-Json
Assert-P8Evidence ($settings.m_buildTarget -eq 'StandaloneWindows64' -and
    $settings.m_CatalogLocations.m_InternalId -match '/catalog.bin$') 'Invalid local catalog location.'
$bundles = @(Get-ChildItem -LiteralPath $aa -File -Recurse -Filter '*.bundle')
Assert-P8Evidence ($bundles.Count -eq 9) 'Expected nine local bundles.'
foreach ($locale in 'zh-hans','en') {
    foreach ($family in 'asset-tables','string-tables','assets') {
        $pattern = "localization-$family-*($locale)_assets_all.bundle"
        Assert-P8Evidence (@($bundles.Name -like $pattern).Count -eq 1) "Missing $family for $locale"
    }
}
$files = @("$player/$name.exe","$player/UnityPlayer.dll","$data/level0","$data/level1",
    "$aa/settings.json","$aa/catalog.bin","$aa/catalog.hash") + $bundles.FullName
$hashes = [ordered]@{}
foreach ($path in $files) {
    $file = Get-Item -LiteralPath $path
    Assert-P8Evidence ($file.Length -gt 0) "Empty artifact $path"
    $hashes[$file.Name] = (Get-FileHash -LiteralPath $file.FullName).Hash
}
$oldRoot = Split-Path -Path (Resolve-Path -LiteralPath $BaselineLog).Path
$oldContent = Join-Path $oldRoot 'Player/GoldfishA_Data/StreamingAssets/aa'
$allContent = @(Get-ChildItem -LiteralPath $aa -File -Recurse)
$changedContent = @(foreach ($item in $allContent) {
    $rel = [IO.Path]::GetRelativePath($aa, $item.FullName)
    $oldFile = Join-Path $oldContent $rel
    if (!(Test-Path -LiteralPath $oldFile) -or
        (Get-FileHash -LiteralPath $item.FullName).Hash -ne (Get-FileHash -LiteralPath $oldFile).Hash) { $rel }
})
$old = Get-P8Warnings $BaselineLog
$current = Get-P8Warnings $log
[ordered]@{
    build = $result
    identity = $identity
    markers = @($messages | ForEach-Object { "$($_.LineNumber) $($_.Line)" })
    sourceScriptCount = $scripts.Count
    reviewedDialogueInputs = $dialogue
    changedInputs = $changed
    managedDllCount = $managed.Count
    addressableFileCount = $allContent.Count
    changedAddressableFiles = $changedContent
    editorAssembly = $editor
    compiledAssembly = $playerCompile
    shippedAssembly = $assembly
    catalog = (Get-Content -LiteralPath "$aa/catalog.hash" -Raw).Trim()
    outputs = $hashes
    baselineLogHash = (Get-FileHash -LiteralPath $BaselineLog).Hash
    buildLogHash = (Get-FileHash -LiteralPath $log).Hash
    previous = $old
    current = $current
    newDiagnostics = @($current.distinct | Where-Object { $_ -notin $old.distinct })
} | ConvertTo-Json -Depth 6
