#requires -Version 7.4
# Install or remove passive observation calls only in an exact disposable source copy.
# The optional Yuri traversal also redirects both data roots to a fresh, private test directory.
param([Parameter(Mandatory)][string]$Project, [switch]$Remove, [switch]$YuriRoute, [switch]$PlayerRoute, [switch]$ProfileOnly)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Project).Path
$source = (Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
$settings = [IO.File]::ReadAllText((Join-Path $root 'ProjectSettings/ProjectSettings.asset'))
if ($root -eq $source -or (Test-Path -LiteralPath "$root/.git") -or
    !$settings.Contains('companyName: P0Isolation')) { throw 'Expected a disposable project.' }
if ($PlayerRoute) {
    if (!$YuriRoute -or !$settings.Contains('productName: GoldfishP8Route') -or
        !(Test-Path -LiteralPath "$root/Assets/RoutePlayerProbe.cs") -or
        !(Test-Path -LiteralPath "$root/Assets/Editor/BuildRoutePlayer.cs")) { throw 'Expected private Windows route export.' }
}
elseif (!$settings.Contains('productName: GoldfishP6a') -or
    !(Test-Path -LiteralPath "$root/Assets/ResumeEvidenceTrial.cs")) { throw 'Expected the disposable P7 trial project.' }
if (Test-Path -LiteralPath "$root/Temp/UnityLockfile") {
    $lease = [IO.File]::Open("$root/Temp/UnityLockfile", 'Open', 'Read', 'None')
    $lease.Dispose()
}

# No behavioral substitution. Match complete statements, including their original indentation.
$sites = @(
    @('VN System/VNManager.Resume.cs','Session = request.Detached;', 'Trace("validated");', 'Trace("committed");'),
    @('VN System/VNManager.Resume.cs','DialogueSystem.instance.conversationManager.ResumeTrial(Session.Trial);', '', 'Trace("ready");'),
    @('VN System/VNManager.cs','Session = new GameSession { File = file, PendingQueue = queue };', '', 'Trace("other-session");'),
    @('LogicalLines/VariableStore.cs','setter((T)newValue);', 'Trace("setter");',''),
    @('LogicalLines/VariableStore.cs','setter((T)Convert.ChangeType(newValue, typeof(T)));', 'Trace("setter");',''),
    @('IO/FileManager.cs','if (!TryCreateDirectoryFromPath(filePath))','Trace("file");',''),
    @('IO/ReadLedger.cs','var next = new SortedSet<string>(units, StringComparer.Ordinal);','Trace("read");',''),
    @('UI/Gallery/GalleryConfig.cs','activeConfig.unlockedImages.Add(imageName);','Trace("gallery");',''),
    @('UI/MemoryController.cs','isOn = enabled;', 'MemoryChange(isOn, enabled);',''),
    @('UI/MemoryController.cs','if (!isOn)', 'Trace("toggle");',''),
    @('Stage/StagePresenter.cs','view.SetSprite(pose.Sprites[layer], layer);', 'SpriteChange(actor.Id, layer, pose.Sprites[layer]);',''),
    @('Dialogue/Managers/ConversationManager.OpeningTrial.cs','yield return new WaitForSeconds(next.signalDelay);','Pause(next.signalDelay);',''),
    @('Dialogue/Managers/StoryRunner.Stage.cs','ConfirmedStage = result;', '', 'Confirmed(result.Speech.Line);'),
    @('Stage/ResumeScratchStore.cs','using var lease = Lease(true);', 'Trace("scratch-write");','')
)
$probe = 'global::ResumeCandidateTrial.'
if ($YuriRoute) {
    if (!(Test-Path -LiteralPath "$root/Assets/YuriJourney.cs")) { throw 'Missing route probe' }
    $probe = 'global::YuriJourney.'
    $sites = @(
        @('Characters/CharacterHighlighter.cs','DehighlightAllExcept(speaker);','SpeakerDelay(1);',''),
        @('Characters/CharacterHighlighter.cs','if (Superseded()) yield break;','SpeakerDelay(-1);',''),
        @('Characters/CharacterHighlighter.cs','yield return new WaitForSeconds(waitTime);','SpeakerDelay(1);','SpeakerDelay(-1);'),
        @('Conmmands/CommandManager.cs','if (commandName.Contains(SUB_COMMAND_IDENTIFIER))','Command(commandName, args);',''),
        @('Dialogue/Managers/ConversationManager.Chapters.cs','if (!runner.FinishUnavailable(step))','Command(command.name, command.arguments);',''),
        @('Dialogue/Managers/ConversationManager.cs','yield return BuildDialogue(segment.dialogues, segment.appendText);','','Segment();'),
        @('Dialogue/Managers/ConversationManager.cs','while (!userPrompt)','Prompt();',''),
        @('IO/FilePaths.cs','public static readonly string root = $"{Application.dataPath}/gameData/";','','','public static readonly string root = global::YuriJourney.Profile + "gameData/";'),
        @('IO/FilePaths.cs','return "Assets/Appdata/";','','','return global::YuriJourney.Profile + "Appdata/";')
    )
    if ($PlayerRoute) {
        $sites += ,@('IO/FilePaths.cs','return Application.persistentDataPath + "/appdata/";','','','return global::YuriJourney.Profile + "Appdata/";')
        $sites += ,@('Audio/AudioManager.cs','effectSource.Play();','','ObserveCue(effectSource);')
    }
}
if ($ProfileOnly) {
    if (!$YuriRoute -or $PlayerRoute -or !(Test-Path -LiteralPath "$root/Assets/OpeningResumeTrial.cs")) {
        throw 'Expected the private Editor chapter checkpoint test.'
    }
    $sites = @($sites | Where-Object { $_[0] -eq 'IO/FilePaths.cs' })
    if ($sites.Count -ne 2) { throw 'Expected only two root redirects.' }
}
$updates = @{}
foreach ($site in $sites) {
    $relative = "Assets/_Main/Scripts/Core/$($site[0])"
    $path = Join-Path $root $relative
    if (!$updates.ContainsKey($path)) {
        for ($item = Get-Item -LiteralPath $path; $null -ne $item; $item = (Get-Item -LiteralPath (Split-Path -Parent $item.FullName))) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path $path" }
            if ($item.FullName -eq $root) { break }
        }
        $original = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $source $relative)))
        $updates[$path] = @{ original = $original; modified = $original }
    }
    $content = $updates[$path].modified
    $pattern = '(?m)^([ ]*)' + [regex]::Escape($site[1]) + '(\r?\n)'
    $hits = [regex]::Matches($content, $pattern)
    if ($hits.Count -ne 1) { throw "Probe site changed $relative $($site[1])" }
    $before = $hits[0].Groups[1].Value + $probe
    $newline = $hits[0].Groups[2].Value
    $line = $hits[0].Value
    if ($site.Count -gt 4) { $line = $hits[0].Groups[1].Value + $site[4] + $newline }
    if ($site[2]) { $line = $before + $site[2] + $newline + $line }
    if ($site[3]) { $line += $before + $site[3] + $newline }
    if ($PlayerRoute) {
        # Addressables compiles player scripts separately without BuildPlayerOptions.extraScriptingDefines.
        # In that pass the diagnostic harness is absent, so keep the exact production statement.
        $line = "#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && GOLDFISH_ROUTE_TRIAL)" + $newline +
            $line + "#else" + $newline + $hits[0].Value + "#endif" + $newline
    }
    $updates[$path].modified = $content.Replace($hits[0].Value, $line)
}
foreach ($file in $updates.Keys) {
    $existing = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($file))
    if ($existing -cne $updates[$file].original -and $existing -cne $updates[$file].modified) {
        throw "Unrecognized copy $file"
    }
}
foreach ($file in $updates.Keys) {
    $body = if ($Remove) { $updates[$file].original } else { $updates[$file].modified }
    [IO.File]::WriteAllBytes($file, [Text.Encoding]::Latin1.GetBytes($body))
}
"Probe sites=$($sites.Count) files=$($updates.Count) removed=$Remove"
