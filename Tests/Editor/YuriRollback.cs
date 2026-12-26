#if UNITY_EDITOR
// Disposable Editor fixture for both launch modes, with the same private-root probes as YuriJourney.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using COMMANDS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

[InitializeOnLoad]
public static class YuriRollback
{
    private const string Timer = "Goldfish.YuriRollback.Deadline";
    private static DialogueSystem Game => DialogueSystem.instance;
    private static ConversationManager Story => Game.conversationManager;
    private static IEnumerator steps;
    private static int last = -1, checks, errors;
    private static string phase = "menu";

    static YuriRollback() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(root, ".git")) ||
            File.Exists(Path.Combine(root, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.productName.StartsWith("GoldfishP6a", StringComparison.Ordinal) ||
            FilePaths.root != YuriJourney.Profile + "gameData/" ||
            FilePaths.runtimePath != YuriJourney.Profile + "Appdata/" || Directory.Exists(YuriJourney.Profile))
            throw new InvalidOperationException("Use a new profile in the isolated route test.");
        Directory.CreateDirectory(FilePaths.root);
        Directory.CreateDirectory(FilePaths.gameSaves);
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 150);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidDataException(phase + " " + what);
        checks++;
    }

    private static void Log(string text, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
    }

    private static void Tick()
    {
        float limit = SessionState.GetFloat(Timer, 0);
        if (limit == 0) return;
        int result = 0;
        try
        {
            if (EditorApplication.timeSinceStartup > limit) throw new TimeoutException(phase);
            if (!EditorApplication.isPlaying || Time.frameCount < 10 || last == Time.frameCount) return;
            last = Time.frameCount;
            steps ??= Run();
            if (steps.MoveNext()) return;
        }
        catch (Exception ex) { Debug.LogException(ex); result = 2; }
        Application.logMessageReceived -= Log;
        SessionState.EraseFloat(Timer);
        if (EditorApplication.isPlaying) Time.timeScale = 1;
        Debug.Log($"P8 rollback exit={result} checks={checks} errors={errors} phase={phase}");
        EditorApplication.Exit(result);
    }

    private static VNGameSave Write(int slot, Conversation source, int progress)
    {
        var data = new VN_ConversationData { conversation = source.GetLines(), progress = progress };
        var file = new VNGameSave
        {
            slotNumber = slot, newGame = false, playerName = "Rollback", timestamp = "YuriRollback",
            activeState = HistoryState.Capture(), historyLogs = Array.Empty<HistoryState>(),
            variables = Array.Empty<VN_VariableData>(), activeConversations = new[] { JsonUtility.ToJson(data) }
        };
        Check(!File.Exists(file.filePath) && !File.Exists(file.screenshotPath), "fixture slot");
        FileManager.Save(file.filePath, JsonUtility.ToJson(file), VNGameSave.ENCRYPT);
        return file;
    }

    private static void Observe(bool route, int row, bool sourced)
    {
        var active = VNManager.Session;
        var origin = Story.conversation.Origin;
        Debug.Log($"P8 rollback {phase} row={Story.conversationProgress + 1} route={active.Route != null} " +
            $"trial={active.Trial != null} origin={origin?.ResourceKey ?? "none"} " +
            $"version={origin?.Version ?? "none"} owns={CommandManager.instance.OwnsOperations} slot={active.File.slotNumber}");
        Check((active.Route != null) == route && active.Trial == null &&
              CommandManager.instance.OwnsOperations == route && Story.conversationProgress == row - 1 &&
              Story.GetConversationQueue().Length == 1 && (origin != null) == sourced &&
              (sourced ? origin.ResourceKey == "Dialogue Files/Yuri event DEMO" && origin.Locale == "zh-Hans" :
                  active.File.slotNumber == 79 && !active.File.newGame && Story.CurrentSegment == null),
              "actual owner, source and progress");
    }

    private static IEnumerator Run()
    {
        while (MainMenu.instance == null || !LocalizationSettings.InitializationOperation.IsDone) yield return null;
        bool opt = Environment.GetCommandLineArgs().Contains("-goldfishYuriRoute");
        Check(VNManager.Session.File == null && VNManager.Session.Route == null &&
              VNManager.Session.Trial == null && LocalizationSettings.SelectedLocale.Identifier.Code == "zh-Hans",
              "cold default");
        Application.logMessageReceived += Log;
        MainMenu.instance.ClickStartNewGame();
        phase = "new";
        while (Game == null || !Story.CanAdvance || Story.architect.isBuilding) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        yield return null;
        Observe(opt, 3, true);
        var previous = VNManager.Session;
        var runner = previous.Route;
        var token = runner?.Current;
        var source = Story.conversation;
        var text = Story.architect.currentText;
        var valid = Write(79, source, 2);
        var invalid = Write(80, source, source.Count + 1);
        byte[] first = File.ReadAllBytes(valid.filePath), second = File.ReadAllBytes(invalid.filePath);
        phase = "reject";
        Check(VNGameSave.Load(invalid.filePath, true) == null && VNManager.Session == previous &&
            Story.conversation == source && runner?.Current == token && Story.architect.currentText == text &&
            Story.CanAdvance, "invalid slot changed live state");
        Observe(opt, 3, true);
        phase = "legacy";
        var loaded = VNGameSave.Load(valid.filePath, true);
        Check(loaded != null && loaded == VNGameSave.activeFile && previous != VNManager.Session &&
            (runner == null || runner.Current.Reason == StoryRunner.Wait.Cancelled &&
             !runner.Complete(token) && !runner.Reject(token, "retired") &&
             runner.Confirm(token, Time.frameCount) == StoryRunner.Input.Rejected), "replace and retire");
        while (!Story.CanAdvance || Story.architect.isBuilding || !Game.Inputs.CanRoute) yield return null;
        Check(Story.conversation != source && text == Story.architect.currentText &&
            loaded.playerName == "Rollback" && !Story.CanSkip, "unmapped greeting");
        Observe(false, 3, false);
        Game.OnUserPrompt_next();
        Game.OnUserPrompt_next();
        phase = "next";
        while (Story.conversationProgress == 2 || !Story.CanAdvance || Story.architect.isBuilding) yield return null;
        Observe(false, 7, false);
        Check(Story.architect.currentText == DialogueParser.Parse(source.GetLines()[6]).dialoguesData.segments.Single().dialogues &&
              File.ReadAllBytes(valid.filePath).SequenceEqual(first) &&
              File.ReadAllBytes(invalid.filePath).SequenceEqual(second), "next and slot bytes");
        Check(errors == 0, "runtime error");
        phase = "complete";
    }
}
#endif
