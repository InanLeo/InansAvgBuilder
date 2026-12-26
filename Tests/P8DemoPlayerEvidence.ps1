#requires -Version 7.4
# Read-only evidence check for the private full Windows journey (derived from 1ea2be2).
param([Parameter(Mandatory)][string]$Root, [switch]$IncludeJourneys)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$source = Join-Path $root 'Source'
$data = Join-Path $root 'Player/Route_Data'
$aa = Join-Path $data 'StreamingAssets/aa'
$pin = '0f5045ac2bb338462806b7b58704d0df04ce3aa3'
$result = Get-Content -Raw -LiteralPath "$root/build-result.json" | ConvertFrom-Json
if ($result.commit -cne $pin -or $null -eq $result.exitCode -or $result.exitCode -ne 0 -or
    $result.define -cne 'GOLDFISH_ROUTE_TRIAL' -or (Test-Path "$source/.git")) { throw 'Wrong build.' }
$record = Get-Content -LiteralPath "$root/build.log"
foreach ($pattern in '^Addressable content successfully built','^P8BUILD result=Succeeded errors=0 bytes=[1-9]',
                     '^Exiting batchmode successfully now') {
    if (!($record -match $pattern)) { throw "Missing build result $pattern" }
}
if ($record -match 'error CS[0-9]{4}|^SBP Error|^Addressable content build failure|^## Script Compilation Error') {
    throw 'Rejected partial build. Inspect both content and player compilation.'
}
$identity = Get-Content "$data/app.info"
if (($identity -join '|') -cnotlike 'P0Isolation|GoldfishP8Route*') { throw 'Wrong application.' }
$inputs = Import-Csv -LiteralPath "$root/inputs.csv"
$dialogue = @(& "$PSScriptRoot/P8SourceInputs.ps1" -Source $source -DialogueOnly)
if ($dialogue.Count -ne 10 -or @($inputs.path -match '\.cs$').Count -ne 237 -or
    ($inputs.path | Group-Object | Where-Object Count -ne 1)) { throw 'Unexpected input inventory.' }
foreach ($entry in $dialogue) {
    if ($entry.path -cnotin $inputs.path) { throw "Unrecorded edition $($entry.path)" }
}
foreach ($entry in $inputs) {
    if ($entry.path -notmatch '^(Assets|Packages)\\' -or $entry.path.Contains('..') -or
        (Get-FileHash (Join-Path $source $entry.path)).Hash -cne $entry.hash) { throw "Changed $($entry.path)" }
}
$rsp = @(Get-ChildItem "$source/Library/Bee/artifacts/*P.dag/Assembly-CSharp.rsp")
if ($rsp.Count -ne 1) { throw 'Expected one player response.' }
$lines = Get-Content -LiteralPath $rsp[0].FullName
if ($lines -notcontains '-define:UNITY_STANDALONE_WIN' -or $lines -notcontains '-define:GOLDFISH_ROUTE_TRIAL' -or
    $lines -match '^-define:UNITY_EDITOR|BuildRoutePlayer.cs' -or !($lines -match 'RoutePlayerProbe.cs') -or !($lines -match 'YuriJourney.cs') -or
    !($lines -match 'StoryRunner.Chapters.cs') -or !($lines -match 'ConversationManager.Yuri.cs')) {
    throw 'Unexpected player define, assembly or test setup.'
}
function Test-RouteAssembly([string]$File) {
    $stream = [IO.File]::OpenRead($File)
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach ($handle in $md.AssemblyReferences) {
            $name = $md.GetString($md.GetAssemblyReference($handle).Name)
            if ($name -match '^UnityEditor|\.Editor($|\.)') { throw "Editor dependency $name in $File" }
        }
        if ([IO.Path]::GetFileName($File) -ne 'Assembly-CSharp.dll') { return }
        $types = @(foreach ($handle in $md.TypeDefinitions) {
            $md.GetString($md.GetTypeDefinition($handle).Name)
        })
        foreach ($name in 'VNManager','VNGameSave','GameSession','ConversationManager','StoryRunner','RoutePlayerProbe','YuriJourney') {
            if ($name -cnotin $types) { throw "Missing $name" }
        }
        if ($types -match '^(BuildRoutePlayer|Resume[A-Z]|Stage(State|Speech|Actor|Presenter|Audio|Visual)|ReviewHistory|LegacyResumePreflight)') {
            throw 'Unexpected Editor-only script in player.'
        }
    }
    finally { $pe.Dispose(); $stream.Dispose() }
}
$compiled = "$source/Library/Bee/PlayerScriptAssemblies/Assembly-CSharp.dll"
$shipped = "$data/Managed/Assembly-CSharp.dll"
Test-RouteAssembly $compiled
$assemblies = @(Get-ChildItem "$data/Managed" -File -Filter '*.dll')
foreach ($dll in $assemblies) { Test-RouteAssembly $dll.FullName }
$settings = Get-Content "$aa/settings.json" -Raw | ConvertFrom-Json
$bundles = @(Get-ChildItem $aa -File -Recurse -Filter '*.bundle')
if ($settings.m_buildTarget -cne 'StandaloneWindows64' -or $bundles.Count -ne 9) { throw 'Invalid Windows content.' }
$files = @("$root/Player/Route.exe","$root/Player/UnityPlayer.dll",$shipped,"$data/level0","$data/level1",
           "$aa/settings.json","$aa/catalog.bin","$aa/catalog.hash") + $bundles.FullName
$outputs = [ordered]@{}
foreach ($file in $files) {
    if ((Get-Item $file).Length -eq 0) { throw "Empty output $file" }
    $outputs[[IO.Path]::GetFileName($file)] = (Get-FileHash $file).Hash
}
$journeys = @()
if ($IncludeJourneys) {
    $journeys = @(Get-Content "$root/launches.json" -Raw | ConvertFrom-Json)
    if ($journeys.Count -ne 4 -or ($journeys.profile | Sort-Object -Unique).Count -ne 4) {
        throw 'Require four independent runs.'
    }
    foreach ($locale in 'zh-Hans','en') {
        $ledger = @{}
        $backup = @{}
        foreach ($owner in 'legacy','runner') {
            $key = "$locale-$owner"
            $file = "$root/$key.log"
            $run = @($journeys | Where-Object mode -ceq $key)
            if ($run.Count -ne 1 -or $run[0].exitCode -ne 0 -or $null -eq $run[0].exitCode -or
                $run[0].hash -cne (Get-FileHash $file).Hash) { throw "Failed process $key" }
            $profile = $run[0].profile
            $params = $run[0].args
            if ($profile -cnotmatch '^[a-f0-9]{32}$' -or $profile -cnotin $params -or
                ('-goldfishYuriRoute' -cin $params) -ne ($owner -eq 'runner') -or
                ('-p8English' -cin $params) -ne ($locale -eq 'en')) { throw "Wrong arguments $key" }
            foreach ($flag in '-p8FullDemo','-p8ReviewGaps','-p8Restart','-batchmode','-force-d3d11','-noaudio') {
                if ($flag -cnotin $params) { throw "Missing $flag" }
            }
            $dir = "$root/Player/Journey-$profile/Appdata"
            $log = Get-Content $file
            if (!($log -match '^ +Version: +Direct3D 11') -or $log -match 'NullGfxDevice') {
                throw "Expected actual Direct3D 11 for $key"
            }
            if (@($log -ceq "P8 player owner=$owner locale=$locale profile=Journey-$profile").Count -ne 1 -or
                @($log -cmatch "^P8 restart locale=(zh-Hans|en) owner=$owner row=3>7 history=0>1$").Count -ne 1 -or
                $log -match 'Failed to initialize localization|MissingReferenceException|NullReferenceException' -or
                (Get-ChildItem -LiteralPath "$dir/Save Files" -File)) { throw "Invalid ownership or restart $key" }
            $ledger[$owner] = (Get-FileHash "$dir/Profile/read-ledger.dat").Hash
            $backup[$owner] = (Get-FileHash "$dir/Profile/read-ledger.dat.bak").Hash
        }
        if ($ledger.runner -cne $ledger.legacy -or $backup.runner -cne $backup.legacy) { throw "Ledger mismatch $locale" }
        $verdict = & "$PSScriptRoot/CompareYuriJourney.ps1" -FullDemo -ReviewGaps -Locale $locale -Legacy "$root/$locale-legacy.log" -Runner "$root/$locale-runner.log" 6>$null
        if ($verdict -cnotmatch "^PASS $locale (2093|2092) ordered observations$") { throw "Comparator did not finish $locale" }
    }
}
[ordered]@{
    build = $result
    identity = $identity
    scripts = @($inputs.path -match '\.cs$').Count
    mapAndEditions = $dialogue
    assemblyCount = $assemblies.Count
    playerCompile = (Get-FileHash $compiled).Hash
    responseHash = (Get-FileHash $rsp[0].FullName).Hash
    buildLog = (Get-FileHash "$root/build.log").Hash
    catalog = (Get-Content "$aa/catalog.hash" -Raw).Trim()
    outputs = $outputs
    journeys = $journeys
} | ConvertTo-Json -Depth 5
