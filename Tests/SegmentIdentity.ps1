# Run in a fresh PowerShell 7.4+ process. Compile into memory only. No Editor or game data.
#requires -Version 7.4
param([switch]$YuriInventory, [switch]$ProposeYuri)
$ErrorActionPreference = 'Stop'
$core = Join-Path $PSScriptRoot '../Assets/_Main/Scripts/Core'
$files = @(
    "$PSScriptRoot/YuriCoverage.cs"
    "$PSScriptRoot/SegmentIdentity.cs"
    "$PSScriptRoot/SegmentMapContracts.cs"
    "$core/Dialogue/DialogueParser.cs"
    "$core/Dialogue/Data Container/DialogueLine.cs"
    "$core/Dialogue/Data Container/DL_DIALOGUE_DATA.cs"
    "$core/Dialogue/Data Container/DL_COMMAND_DATA.cs"
    "$core/Dialogue/Data Container/DL_SPEAKER_DATA.cs"
    "$core/Dialogue/Managers/Conversation.cs"
    "$core/Dialogue/Managers/DialogueOrigin.cs"
    "$core/Dialogue/Managers/DialogueSegmentMap.cs"
    "$core/VN System/Data Containers/VN_ConversationData.cs"
    "$core/VN System/Data Containers/VN_ConversationdataCompressed.cs"
)
Add-Type -Path $files
if ($YuriInventory -and $ProposeYuri) { throw 'Select a single output mode.' }
[YuriCoverage]::Run((Join-Path $PSScriptRoot '../Assets/_Main/Resources'), $YuriInventory, $ProposeYuri)
if ($YuriInventory -or $ProposeYuri) { return }
[SegmentIdentity]::Run((Join-Path $PSScriptRoot '../Assets/_Main/Resources/Dialogue Files'))
[SegmentMapContracts]::Run((Join-Path $PSScriptRoot '../Assets/_Main/Resources'))
