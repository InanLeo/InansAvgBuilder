// Companion to ReadingColdPlayer. Run -boundary after a seed, with -hot for in-game.
// Add -panel or -sprite for a missing binding, -new for New Game after a cold rejection,
// or -legacy to exercise the original unversioned load in a separate process.
#if GOLDFISH_READ_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using CHARACTERS;
using DIALOGUE;
using VISUALNOVEL;
using History;

public sealed partial class ReadingColdPlayer
{
    static bool Hot => Flag("-hot");
    static bool InvalidBinding => Flag("-panel") || Flag("-sprite");
    static int RetrySlot => Slot - 2;
    static int LegacySlot => Slot - 7;
    GameSession originalSession;
    string spriteKey, targetText;
    int errors;
    bool bound, partial;

    void SeedRetry()
    {
        // The opening already placed Shot19 on Cinematic. The control must not need either
        // binding that will be removed from the destination.
        foreach (var layer in GraphicPanelManager.instance.GetPanel("Cinematic").layers)
            layer.Clear(immediate: true);
        Save(RetrySlot);
        var retry = VNGameSave.Read(Record(RetrySlot));
        Check(retry.activeState.graphics.All(p => p.panelName != "Cinematic") &&
            retry.activeState.characters.All(a => a.characterName != "HondaL"), "independent retry fixture");
        var legacy = new VNGameSave
        {
            slotNumber = LegacySlot, newGame = false, activeState = HistoryState.Capture(),
            historyLogs = Array.Empty<HistoryState>(), variables = Array.Empty<VN_VariableData>(),
            activeConversations = new[] { JsonUtility.ToJson(new VN_ConversationData {
                conversation = new System.Collections.Generic.List<string> { "narrator \"Legacy wait\"", "narrator \"Next\"" }
            }) }
        };
        Check(!File.Exists(legacy.filePath), "empty legacy slot");
        FileManager.Save(legacy.filePath, JsonUtility.ToJson(legacy), VNGameSave.ENCRYPT);
    }

    void Bind()
    {
        if (Flag("-panel"))
            GraphicPanelManager.instance.GetPanel("Cinematic").panelName = "QA-Moved-Cinematic";
        if (Flag("-sprite"))
            CharacterManager.instance.GetCharacterConfig("HondaL", true).sprites.Remove(spriteKey);
        bound = (!Flag("-panel") || GraphicPanelManager.instance.GetPanel("Cinematic") == null) &&
            (!Flag("-sprite") || !CharacterManager.instance.GetCharacterConfig("HondaL", true).sprites.ContainsKey(spriteKey));
    }

    void BeforeStart(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Game Scene") return;
        Bind();
        ObserveStage();
        Debug.Log($"D1 before Start bound={bound} partial={partial} sameSession={originalSession == VNManager.Session}");
    }

    void ObserveStage()
    {
        if (!Game || Hot) return;
        partial |= originalSession != VNManager.Session || VNGameSave.activeFile != null || Game.isRunningConversation ||
            Text == targetText || CharacterManager.instance.GetCharacter("HondaL") != null ||
            AudioManager.instance.TryGetChannel(0)?.activeTrack != null || MemoryController.instance.StageEnabled ||
            GraphicPanelManager.instance.allPanels.Any(p => p.layers.Any(l => l.currentGraphic?.graphicPath == Video));
    }

    void Watch(string message, string stack, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error) errors++;
    }

    IEnumerator Boundary()
    {
        while (!MainMenu.instance || !LocalizationSettings.InitializationOperation.IsDone || Time.frameCount < 20)
            yield return null;
        Check(Locale == LocalizationSettings.SelectedLocale.Identifier.Code, "boundary locale");
        var target = Flag("-legacy") ? LegacySlot : Slot;
        var record = Record(target);
        byte[] bytes = File.ReadAllBytes(record);
        var candidate = VNGameSave.Read(record);
        targetText = candidate.activeState.dialogue.currentDialogue;
        if (!Flag("-legacy"))
        {
            var actor = candidate.activeState.characters.Single(a => a.characterName == "HondaL");
            spriteKey = JsonUtility.FromJson<CharacterData.SpriteData>(actor.dataJSON).layers[2].spriteKey;
            Check(candidate.resumeVersion == 1 && candidate.visiblePart == 2 && !string.IsNullOrEmpty(spriteKey) &&
                candidate.activeState.graphics.Single(p => p.panelName == "Cinematic").layers.Any(l => l.isVideo && l.graphicPath == Video),
                "valid versioned sprite and nonempty panel");
        }
        if (Hot)
        {
            MainMenu.instance.ClickStartNewGame();
            while (!Ready || !VNGameSave.activeFile.StablePoint()) yield return null;
            Game.SendMessage("OnApplicationFocus", true);
            VariableStore.CreateVariable("Probe.code", "old");
            Bind();
        }
        else if (!Flag("-legacy")) SceneManager.sceneLoaded += BeforeStart;
        var live = Game ? Text : "";
        var oldFile = VNGameSave.activeFile;
        var oldQueue = Game ? Story.conversation : null;
        int cursor = Game ? Story.conversationProgress : -1;
        originalSession = VNManager.Session;
        var ledger = Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat");
        var credit = File.ReadAllBytes(ledger);
        Application.logMessageReceived += Watch;
        VNMenuManager.instance.OpenLoadPage();
        var menu = SaveAndLoadMenu.instance;
        menu.PopulateSaveSlotForPage((target - 1) / menu.slotsPerPage + 1);
        var slot = menu.saveSlots.Single(x => x.fileNumber == target);
        yield return new WaitForSecondsRealtime(.5f);
        Check(slot.loadButton.isActiveAndEnabled && slot.loadButton.IsInteractable() &&
            VNManager.Session == originalSession, "browse untouched");
        slot.loadButton.onClick.Invoke();
        if (!Hot && !Flag("-legacy"))
            Check(originalSession == VNManager.Session && VNGameSave.activeFile == null, "cold selection staged");
        if (!Hot && InvalidBinding)
        {
            step = "return to menu";
            while (!bound || !MainMenu.instance || !VNMenuManager.instance || !VNMenuManager.instance.IsOpen)
            {
                ObserveStage();
                yield return null;
            }
            menu = SaveAndLoadMenu.instance;
            slot = menu.saveSlots.Single(x => x.fileNumber == target);
            Check(!partial && originalSession == VNManager.Session && VNGameSave.activeFile == null &&
                !originalSession.Databases.ContainsKey("Probe"), "rejected before session, stage or effects");
        }
        if (InvalidBinding)
        {
            yield return new WaitForSecondsRealtime(.6f);
            Check(bound && !slot.loadButton.gameObject.activeSelf &&
                slot.date.text == LocalizationManager.Instance.GetLocalizedString("unreadableSave") &&
                slot.date.isActiveAndEnabled && errors == 0, "localized unreadable slot without exceptions");
            Debug.Log("D1 feedback " + slot.date.text);
            Check(bytes.SequenceEqual(File.ReadAllBytes(record)) && credit.SequenceEqual(File.ReadAllBytes(ledger)),
                "unchanged slot and ledger on rejection");
            if (Hot)
            {
                Check(VNManager.Session == originalSession && VNGameSave.activeFile == oldFile && Story.conversation == oldQueue &&
                    Story.conversationProgress == cursor && live == Text && Ready &&
                    VariableStore.TryGetValue("Probe.code", out var old) && old.Equals("old"), "hot session retained");
                menu.Close(true);
                yield return new WaitForSecondsRealtime(.6f);
                Next();
                yield return new WaitForSecondsRealtime(.6f);
                Check(Story.conversationProgress != cursor || Text != live, "next prompt accepted");
                yield break;
            }
            step = "retry";
            if (Flag("-new"))
            {
                menu.Close(true);
                yield return new WaitForSecondsRealtime(.6f);
                MainMenu.instance.ClickStartNewGame();
                while (!Ready) yield return null;
                Check(Story.CurrentSegment?.Line == 3 && errors == 0, "new game after rejection");
                yield break;
            }
            var retry = menu.saveSlots.Single(s => s.fileNumber == RetrySlot);
            Check(retry.loadButton.isActiveAndEnabled && retry.loadButton.IsInteractable(), "other slot available");
            retry.loadButton.onClick.Invoke();
            candidate = VNGameSave.Read(Record(RetrySlot));
        }
        step = "restore";
        while (!Ready || !VNGameSave.activeFile.StablePoint()) yield return null;
        Check(VNManager.Session != originalSession && VNManager.Session.PendingQueue == null &&
            VNGameSave.activeFile.slotNumber == candidate.slotNumber && errors == 0, "only requested slot activated");
        if (Flag("-legacy"))
        {
            Check(Text == "Legacy wait" && VNGameSave.activeFile.resumeVersion == 0, "legacy retype");
            yield break;
        }
        Check(bound && Text == candidate.activeState.dialogue.currentDialogue && Story.VisiblePart == 2 &&
            Story.CurrentSegment?.Line == (Locale == "en" ? 36 : 35), "exact second wait");
        if (!InvalidBinding)
            Check(VariableStore.TryGetValue("Probe.code", out var code) && code.Equals("007") &&
                Layer.currentGraphic.video.isPrepared && AudioManager.instance.TryGetChannel(0).activeTrack.isPlaying &&
                MemoryController.instance.StageEnabled, "matching stage restored");
        Check(bytes.SequenceEqual(File.ReadAllBytes(record)) && credit.SequenceEqual(File.ReadAllBytes(ledger)),
            "no credit or slot mutation");
        Game.SendMessage("OnApplicationFocus", true);
        yield return null;
        Next();
        while (!Ready || Story.VisiblePart != 3) yield return null;
        Check(Story.CurrentSegment?.Line == (Locale == "en" ? 36 : 35), "one prompt to third wait");
    }
}
#endif
