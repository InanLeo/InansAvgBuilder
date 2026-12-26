#if UNITY_EDITOR
// Copy to Assets/ChapterOperationChecks.cs in a disposable project. Needs access to the runtime assembly's internals.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using DIALOGUE;
using Ending = CoroutineWrapper.Ending;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

using UnityEngine.Localization.Settings;

using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;
using Result = DIALOGUE.StoryRunner.Input;

[InitializeOnLoad]
public static class ChapterOperationChecks
{
    private const string Timer = "Goldfish.ChapterOperationChecks.Deadline";
    private static int checks, frame, errors;
    private static void ObserveLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            errors++;
    }
    private static IEnumerator steps;
    private static string stage;
    private static DialogueSystem Game => DialogueSystem.instance;
    private static ConversationManager Manager => Game.conversationManager;
    private static TextArchitect Text => Manager.architect;
    private static StoryRunner Trial => VNManager.Session.Trial;
    static ChapterOperationChecks() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.persistentDataPath.EndsWith("/P0Isolation/" + Application.productName) ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/" ||
            FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use an isolated batch copy with a disposable product identity.");

        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 90);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0) return;
        int result = 0;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(stage);
            if (!EditorApplication.isPlaying || Time.frameCount < 10 || frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (stage != "failed handler" && Trial?.Diagnostic != null) throw new InvalidDataException(Trial.Diagnostic);
            steps ??= Run();
            if (steps.MoveNext()) return;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            result = 2;
        }
        Application.logMessageReceived -= ObserveLog;
        SessionState.EraseFloat(Timer);
        Debug.Log($"P5c operations exit={result} checks={checks} errors={errors} stage={stage}");
        EditorApplication.Exit(result);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(stage + " " + label);
        checks++;
    }

    private static Conversation Chapter(string key, params string[] raw)
    {
        var rows = raw.ToList();
        var source = new Conversation(rows);
        source.SetOrigin(new DialogueOrigin(key, "zh-Hans", "1", rows));
        return source;
    }

    private static DialogueLine[] Lines(Conversation item) => item.GetLines().Select(DialogueParser.Parse).ToArray();

    private static void Simulate()
    {
        stage = "operations";
        var story = StoryRunner.ForChapters();
        var a = Chapter("A", "probe(a),[wait]probe(b),probe(c)", "narrator \"next\"");
        var b = Chapter("B", "probe(x)", "narrator \"B\"");
        var c = Chapter("C", "[wait]probe(y)", "narrator \"C\"");
        Check(story.ActivateChapter(a, Lines(a)) && !story.ActivateChapter(a, Lines(a)), "one entry");
        var owner = story.Current;
        var parallel = Guid.NewGuid();
        var wait = Guid.NewGuid();
        var tail = Guid.NewGuid();
        Check(!story.FinishCommands(owner) && !story.Complete(owner), "cannot skip launch");
        Check(story.StartOperation(owner, parallel, false) && story.StartOperation(owner, wait, true) &&
            !story.StartOperation(owner, tail, false), "parallel launch and barrier");
        Check(!story.EndOperation(owner, Guid.NewGuid(), Ending.Completed) && story.EndOperation(owner, parallel, Ending.Completed) &&
            !story.EndOperation(owner, parallel, Ending.FastForward) && story.WaitingOperation == wait &&
            !story.FinishCommands(owner), "only the correct ID may release");
        Check(story.EndOperation(owner, wait, Ending.FastForward) && !story.EndOperation(owner, wait, Ending.Completed) &&
            !story.FinishCommands(owner) && story.StartOperation(owner, tail, false) &&
            story.FinishCommands(owner) && !story.FinishCommands(owner), "resume remaining calls once");
        var queued = Guid.NewGuid();
        Check(story.RequestLoad(queued, b, true) && !story.RequestLoad(queued, b, true) &&
            story.Chapters.SequenceEqual(new[] { a, b }) && b.GetProgress() == 0, "queued tail preserved");
        Check(story.Complete(story.Current) && story.Confirm(story.Current, 1) == Result.Advance &&
            story.Current.Reason == Wait.Transition && story.Incoming == b &&
            !story.EndOperation(owner, tail, Ending.Completed), "exhausted queue owner");
        Check(!story.ActivateChapter(c, Lines(c)) && story.ActivateChapter(b, Lines(b)) &&
            story.ChapterExits == 1 && story.Chapters.Single() == b, "one queue exit");
        var old = story.Current;
        var pending = Guid.NewGuid();
        var replace = Guid.NewGuid();
        Check(story.StartOperation(old, pending, false) && story.RequestLoad(Guid.NewGuid(), a, true) &&
            story.RequestLoad(replace, c, false) && !story.RequestLoad(replace, c, false) &&
            story.ActivateChapter(c, Lines(c)) && story.Chapters.Single() == c, "replacement drops the queue");
        var fresh = Guid.NewGuid();
        Check(story.StartOperation(story.Current, fresh, true) &&
            !story.EndOperation(old, pending, Ending.Completed) && !story.RequestLoad(replace, a, false) &&
            !story.RequestLoad(pending, a, false) && !story.FinishCommands(old) &&
            story.WaitingOperation == fresh && story.ChapterExits == 2, "stale messages cannot cross a chapter");
        Check(!story.EndOperation(old, fresh, Ending.Failed, "late") &&
            !story.EndOperation(old, fresh, Ending.Cancelled) && story.WaitingOperation == fresh,
            "right operation ID but wrong step");
        var failureOwner = story.Current;
        Check(story.EndOperation(story.Current, fresh, Ending.Failed, "missing") &&
            story.Diagnostic == "C:1: missing" && story.Current.Reason == Wait.Unsupported &&
            c.GetProgress() == 0 && !story.EndOperation(failureOwner, fresh, Ending.Completed) && !story.EndOperation(failureOwner, fresh, Ending.Cancelled), "failed wait holds source");
        var terminal = story.Current;
        story.Reject("A", 1, "stale");
        Check(story.Current == terminal && story.Diagnostic == "C:1: missing", "terminal diagnostic preserved");
        var live = StoryRunner.ForChapters();
        live.ActivateChapter(a, Lines(a));
        var current = live.Current;
        live.Reject("B", 1, "foreign");
        Check(live.Current == current && live.Diagnostic == null, "foreign failure rejected");
        live.Cancel();
        live.Reject("A", 1, "late");
        Check(live.Current.Reason == Wait.Cancelled && live.Diagnostic == null, "cancelled failure rejected");
        var other = StoryRunner.ForChapters();
        var identical = Chapter("A", "probe(a),[wait]probe(b),probe(c)", "narrator \"next\"");
        other.ActivateChapter(identical, Lines(identical));
        var sameSite = other.Current;
        Check(!other.Cancel(current) && !other.Reject(current, "cross session") && !other.Cancel(null) &&
            !other.Reject(null, "empty") && other.Current == sameSite, "identical coordinates, different sessions");
        Check(!live.Reject(current, "late failure") && !live.Cancel(current) && live.Diagnostic == null,
            "no callback after cancellation");
        Check(other.Cancel(sameSite) && !other.Cancel(sameSite) && !other.Reject(sameSite, "late") &&
            other.Current.Reason == Wait.Cancelled, "cancel once");
        var plain = new StoryRunner();
        plain.Begin(Lines(identical), identical.Origin);
        var previous = plain.Current;
        Check(plain.Complete(previous) && !plain.Cancel(previous) && !plain.Reject(previous, "late"),
            "earlier wait in same session cannot fail or cancel new speech");
        var reveal = plain.Current;
        Check(plain.Reject(reveal, "current") && !plain.Cancel(reveal) && !plain.Reject(reveal, "duplicate") &&
            plain.Diagnostic == "A:2: current", "owned failure once");
        Debug.Log($"P5c simulation checks={checks}");
    }

    private static Guid first, second;
    private static bool releaseFirst;
    private static int firstEffects, secondEffects, after, unrelatedEffects;

    private static IEnumerator Probe(string id)
    {
        var manager = COMMANDS.CommandManager.instance;
        if (id == "throw") throw new InvalidDataException("expected handler failure");
        if (id == "after") { after++; yield break; }
        if (id == "unrelated")
        {
            manager.AddTerminationActionToCurrentProcess(() => unrelatedEffects++);
            while (true) yield return null;
        }
        if (id == "first")
        {
            first = manager.ExecutingId;
            yield return null;
            manager.AddTerminationActionToCurrentProcess(() => firstEffects++);
            while (!releaseFirst) yield return null;
            yield break;
        }
        second = manager.ExecutingId;
        manager.AddTerminationActionToCurrentProcess(() => secondEffects++);
        while (true) yield return null;
    }

    private static bool Waiting => Game.prormpt.isShowing && !Text.isBuilding;

    private static IEnumerator Run()
    {
        while (MainMenu.instance == null || !LocalizationSettings.InitializationOperation.IsDone) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == "zh-Hans");
        Simulate();
        stage = "opening";
        Application.logMessageReceived += ObserveLog;
        MainMenu.instance.ClickStartNewGame();
        while (Game == null || !Waiting) yield return null;
        Check(Trial?.ChapterTrial == true && !Manager.isRunning && Manager.CurrentSegment?.Line == 3, "explicit chapter trial only");
        var commands = COMMANDS.CommandManager.instance;
        commands.CreateSubDataBase("p5ops").AddCommand("probe", new Func<string, IEnumerator>(Probe));

        stage = "parallel and fast-forward";
        Game.Say(new System.Collections.Generic.List<string> {
            "p5ops.probe(first),[wait]p5ops.probe(second),p5ops.probe(after)", "narrator \"released\"" });
        while (second == Guid.Empty) yield return null;
        yield return null;
        Check(first != Guid.Empty && first != second && Trial.WaitingOperation == second && after == 0,
            "two operations overlap before wait");
        releaseFirst = true;
        while (firstEffects == 0) yield return null;
        Check(firstEffects == 1 && secondEffects == 0 && after == 0 && Trial.WaitingOperation == second &&
            !commands.EndOperation(first, true), "late registration bound to first operation");
        var later = commands.Execute("p5ops.probe", "unrelated");
        Game.OnSystemPrompt_next();
        Game.OnSystemPrompt_next();
        while (!Waiting) yield return null;
        Check(firstEffects == 1 && secondEffects == 1 && after == 1 && !commands.EndOperation(second, true) &&
            Trial.WaitingOperation == Guid.Empty && Text.currentText == "released" && Manager.conversationProgress == 1,
            "fast-forward settles only the exact wait and never skips new speech");

        Check(!later.isDone && unrelatedEffects == 0 && commands.EndOperation(later.OperationId, false) &&
            later.Result == Ending.Cancelled && unrelatedEffects == 0, "newer unrelated command was never skipped");

        stage = "failed handler";
        Game.Say(new System.Collections.Generic.List<string> { "[wait]p5ops.probe(throw)", "p5ops.probe(after)" });
        while (Trial.Diagnostic == null) yield return null;
        Check(Trial.Diagnostic == "Say:1: expected handler failure" && after == 1 && Manager.conversationProgress == 0 &&
            Trial.Current.Reason == Wait.Unsupported && !Waiting, "exception held at origin");
        Check(errors == 0, "no unexpected runtime errors");
        stage = "complete";
    }
}
#endif
