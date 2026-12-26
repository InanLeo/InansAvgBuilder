#requires -Version 7.4
# Run in a fresh pwsh process. No Unity, game data, generated assemblies or modules.
param([switch]$ExpectLegacy, [string]$ChapterTrace)
$ErrorActionPreference = 'Stop'
if ($PSBoundParameters.ContainsKey('ChapterTrace')) {
    # Run the same checks as the live probe on a single ordered sequence.
    Add-Type -Path "$PSScriptRoot/Editor/ChapterCommandSequence.cs"
    $rows = @(Get-Content -LiteralPath $ChapterTrace -Encoding utf8 | Where-Object { $_.StartsWith('P5seq ') } |
        ForEach-Object { $_.Substring(6) })
    [ChapterSequenceContract]::Verify([string[]]$rows, $ExpectLegacy.IsPresent)
    "P5seq replay $($rows[0]) rows=$($rows.Count) expectLegacy=$($ExpectLegacy.IsPresent) matched"
    return
}
$scripts = Join-Path $PSScriptRoot '../Assets/_Main/Scripts'
$commands = Join-Path $scripts 'Core/Conmmands'
Add-Type -Path @(
    "$commands/CommandManager.cs"
    "$commands/CommandParameters.cs"
    "$commands/CommandProcess.cs"
    "$commands/CommandCatalog.cs"
    "$commands/CommandProjection.cs"
    "$scripts/Core/Dialogue/DialogueParser.cs"
    "$scripts/Core/Dialogue/Data Container/DialogueLine.cs"
    "$scripts/Core/Dialogue/Data Container/DL_SPEAKER_DATA.cs"
    "$scripts/Core/Dialogue/Data Container/DL_DIALOGUE_DATA.cs"
    "$scripts/Core/Dialogue/Data Container/DL_COMMAND_DATA.cs"
    "$commands/Database/CommandDatabase.cs"
    "$commands/Database/CMD_DatabaseExtension.cs"
    "$scripts/Extentions/CoroutineWrapper.cs"
    "$PSScriptRoot/CommandRetirementHost.cs"
    "$PSScriptRoot/CommandRetirement.cs"
)
[CommandRetirement]::Run($ExpectLegacy.IsPresent)
