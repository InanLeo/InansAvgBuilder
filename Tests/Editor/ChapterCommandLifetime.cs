// Isolated batch copy only. Run -executeMethod ChapterCommandLifetime.Begin.
// Add -p5Sequence for the synthetic queue, replacement, duplicate and failure routes.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using COMMANDS;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;

[InitializeOnLoad]
public static partial class ChapterCommandLifetime
{
    private const string Timer = "Goldfish.ChapterCommandLifetime.Deadline";
    private static readonly string[] Args = Environment.GetCommandLineArgs();
    private static readonly bool Natural = Args.Contains("-p5Natural");
    private static readonly bool Legacy = Args.Contains("-p5ExpectLegacy");
    private static readonly bool English = Args.Contains("-p5English");
    private static string Locale => English ? "en" : "zh-Hans";
    private static string Key(string chapter) => "Dialogue Files/" + chapter + (English ? "_eng" : "");
    private static DialogueSystem game;
    private static ConversationManager Story => game.conversationManager;
    private static bool Waiting => game.prormpt.isShowing && !Story.architect.isBuilding;
    private static IEnumerator steps;
    private static string stage;
    private static int frame = -1;
    private static bool release;
    private static int started, effects, stale;
    private static CommandProcess watch;

    static ChapterCommandLifetime() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(root, ".git")) ||
            File.Exists(Path.Combine(root, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.productName.StartsWith("GoldfishP5QA", StringComparison.Ordinal) ||
            !Application.persistentDataPath.EndsWith("/P0Isolation/" + Application.productName) ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/" ||
            FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use a disposable P0Isolation/GoldfishP5QA* copy outside Git.");

        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 100);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        double deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0) return;
        int exit = 0;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(stage);
            if (!EditorApplication.isPlaying || Time.frameCount < 10 || frame == Time.frameCount) return;
            frame = Time.frameCount;
            steps ??= Run();
            if (steps.MoveNext()) return;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            exit = 2;
        }
        (steps as IDisposable)?.Dispose();
        SessionState.EraseFloat(Timer);
        Debug.Log($"P5c exit={exit} locale={Locale} natural={Natural} legacy={Legacy} stage={stage}");
        EditorApplication.Exit(exit);
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(stage + " " + message);
        Debug.Log("P5c PASS " + message);
    }

    private static IEnumerator Watch()
    {
        var owner = Story.conversation;
        var commands = CommandManager.instance;
        var active = (List<CommandProcess>)typeof(CommandManager)
            .GetField("activeProcess", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(commands);
        watch = active.Last();
        Check(watch.processName == "p5qa.watch", "watch is the current process");
        started++;
        commands.AddTerminationActionToCurrentProcess(() =>
        {
            effects++;
            if (Story.conversation != owner) stale++;
            Debug.Log($"P5c effect source={Story.conversation?.Origin?.ResourceKey} cursor={Story.conversationProgress} stale={stale}");
        });
        while (!release) yield return null;
    }

    private static void Observe(string chapter, int row)
    {
        var source = Story.CurrentSegment.Value;
        string key = Key(chapter);
        string raw = Resources.Load<TextAsset>(key).text.Replace("\r\n", "\n").Split('\n')[row - 1];
        Check(Waiting && Story.GetConversationQueue().Length == 1 && Story.conversationProgress == row - 1 &&
            Story.conversation.CurrentLine() == raw && Story.architect.currentText == DialogueParser.Parse(raw).dialoguesData.rawData &&
            source.Origin.ResourceKey == key && source.Origin.Locale == Locale && source.Line == row && source.Segment == 1,
            $"verified {key} row={row}");
    }

    static partial void PrepareSequence(ref IEnumerator route);

    private static IEnumerator Run()
    {
        stage = "opening";
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        MainMenu.instance.ClickStartNewGame();
        while ((game = DialogueSystem.instance) == null || !Waiting) yield return null;
        Observe("Yuri event DEMO", 3);
        if (Args.Contains("-p5Sequence"))
        {
            Check(!Natural, "sequence controls its own completion order");
            IEnumerator route = null;
            PrepareSequence(ref route);
            if (route == null) throw new InvalidOperationException("Missing ChapterCommandSequence.cs");
            try { while (route.MoveNext()) yield return null; }
            finally { (route as IDisposable)?.Dispose(); }
            yield break;
        }
        string exit = Story.conversation.GetLines().Last();
        Check(exit.StartsWith("Load(\"Tsumugi Dream DEMO\"", StringComparison.Ordinal), "authored Yuri exit");

        // Prove that a normal advance settles the same command exactly once in its own conversation.
        stage = "control";
        CommandManager.instance.CreateSubDataBase("p5qa").AddCommand("watch", new Func<IEnumerator>(Watch));
        game.prormpt.Hide();
        game.Say(new List<string> { "wait(0.1)", "p5qa.watch()", "narrator \"first\"", "narrator \"second\"" });
        while (!Waiting || Story.conversationProgress != 2) yield return null;
        Check(started == 1 && effects == 0 && !watch.runningProcess.isDone, "control pending");
        game.OnSystemPrompt_next();
        while (!Waiting || Story.conversationProgress != 3) yield return null;
        Check(watch.runningProcess.isDone && effects == 1 && stale == 0, "control settled in origin");

        stage = "replacement";
        game.prormpt.Hide();
        game.Say(new List<string> { "wait(0.1)", "p5qa.watch()", exit });
        while (!Waiting || Story.conversation?.Origin == null) yield return null;
        const string chapter = "Tsumugi Dream DEMO";
        Observe(chapter, 3);
        var incoming = Story.conversation;
        Check(started == 2, "one watch per route");
        bool pending = !watch.runningProcess.isDone;
        int staleAtEntry = stale;

        stage = "completion";
        if (Natural)
        {
            release = true;
            while (!watch.runningProcess.isDone) yield return null;
            yield return null;
            Observe(chapter, 3);
        }
        int staleBeforeAdvance = stale;
        game.OnSystemPrompt_next();
        while (!Waiting || Story.conversationProgress != 4) yield return null;
        Observe(chapter, 5);
        Check(Story.conversation == incoming && watch.runningProcess.isDone, "same chapter after one advance");
        Debug.Log($"P5c trace pending={pending} staleAtEntry={staleAtEntry} staleBeforeAdvance={staleBeforeAdvance} stale={stale} effects={effects}");
        if (Legacy)
            Check(pending && staleAtEntry == 0 && staleBeforeAdvance == (Natural ? 1 : 0) &&
                stale == 1 && effects == 2, "expected legacy exposure");
        else
            Check(stale == 0 && effects <= 2, "no outgoing effect in the replacement");
    }
}
