#requires -Version 7.4
# Compile the current codec with an already imported, trusted isolated Editor project.
# No Editor process, slot access, package resolution or application startup.
param(
    [Parameter(Mandatory)][string]$Project,
    [Parameter(Mandatory)][string]$UnityData
)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath $Project).Path
$data = (Resolve-Path -LiteralPath $UnityData).Path
$settings = [IO.File]::ReadAllText((Join-Path $projectRoot 'ProjectSettings/ProjectSettings.asset'))
if ((Test-Path -LiteralPath "$projectRoot/.git") -or
    !$settings.Contains('companyName: P0Isolation') -or !$settings.Contains('productName: GoldfishP6a')) {
    throw 'Expected an isolated P6 stage project.'
}
$root = (Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
$files = @(Get-ChildItem "$projectRoot/Library/Bee/artifacts/*/Assembly-CSharp.rsp" -File |
    Where-Object { Select-String -LiteralPath $_.FullName -SimpleMatch 'Core/Stage/ResumeCandidate.cs' -Quiet })
if ($files.Count -ne 1) { throw 'Import the isolated Editor project first. Expected one matching response file.' }
$refs = @(Get-Content -LiteralPath $files[0].FullName | Where-Object { $_ -notmatch '^-(out|refout|target):' })
if (!($refs -match '^-define:.*UNITY_EDITOR')) { throw 'Missing Editor defines.' }
$package = @($refs | Where-Object { $_ -match '^-r:".*/Runtime/Newtonsoft.Json.dll"$' })
if ($package.Count -ne 1) { throw 'Expected the existing Newtonsoft assembly reference.' }
foreach ($file in Get-ChildItem "$root/Assets/_Main/Scripts/Core/Stage/*.cs") {
    $copy = "$projectRoot/Assets/_Main/Scripts/Core/Stage/$($file.Name)"
    if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
        throw "Stale isolated source: $($file.Name)"
    }
}

$previous = $env:MONO_PATH
Push-Location -LiteralPath $projectRoot
try {
    $scratch = New-Item -ItemType Directory -Path "P7Codec-$([guid]::NewGuid().ToString('N'))"
    $exe = Join-Path $scratch.FullName 'Codec.exe'
    $rsp = Join-Path $scratch.FullName 'Codec.rsp'
    $refs += @('-target:exe','-main:ResumeMemoryContracts',('-out:"' + $exe + '"'),
        ('"' + $PSScriptRoot + '/ResumeMemoryContracts.cs"'))
    [IO.File]::WriteAllLines($rsp, [string[]]$refs)
    & "$data/NetCoreRuntime/dotnet.exe" "$data/DotNetSdkRoslyn/csc.dll" "@$rsp"
    if ($LASTEXITCODE) { throw 'Codec compilation failed.' }
    $library = (Get-Item -LiteralPath ($package[0].Substring(3).Trim('"'))).Directory.FullName
    $env:MONO_PATH = "$data/Managed/UnityEngine;$data/Managed;$library;$projectRoot/Library/ScriptAssemblies"
    & "$data/MonoBleedingEdge/bin/mono.exe" $exe
    if ($LASTEXITCODE) { throw 'Codec test failed.' }
}
finally {
    $env:MONO_PATH = $previous
    Pop-Location
}
