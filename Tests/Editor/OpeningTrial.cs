#if UNITY_EDITOR
// Copy to Assets/OpeningTrial.cs in a disposable project. Needs access to the runtime assembly's internals.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using COMMANDS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;
using Result = DIALOGUE.StoryRunner.Input;

[InitializeOnLoad]
public static class OpeningTrial
{
    private const string Timer = "Goldfish.OpeningTrial.Deadline";
    private const string Yuri = "Dialogue Files/Yuri event DEMO";
    private static readonly bool English = Environment.GetCommandLineArgs().Contains("-trialEnglish");
    private static string Locale => English ? "en" : "zh-Hans";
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
    private static Keyboard keyboard;
    private static InputSettings previous;

    private static readonly bool Staged = Environment.GetCommandLineArgs().Contains("-runnerStage");
    private static readonly bool Media = Environment.GetCommandLineArgs().Contains("-runnerMedia");
    private static StoryRunner StartSample() => Staged
        ? VNManager.BeginStageTrial(Media ? StoryRunner.StageSample.FullOpening : StoryRunner.StageSample.Opening)
        : VNManager.BeginOpeningTrial();

    static OpeningTrial() => EditorApplication.update += Tick;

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
            if (stage != "unsupported" && Trial?.Diagnostic != null) throw new InvalidDataException(Trial.Diagnostic);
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
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (previous != null) InputSystem.settings = previous;
        Debug.Log($"P5a exit={result} locale={Locale} checks={checks} errors={errors} stage={stage}");
        EditorApplication.Exit(result);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(stage + " " + label);
        checks++;
    }

    private static void Simulate()
    {
        stage = "simulation";
        var source = FileManager.ReadConversation(Resources.Load<TextAsset>(Yuri));
        var catalog = CommandCatalog.Create();
        var runner = new StoryRunner();
        ConversationManager.PrepareOpening(runner, source, catalog);
        Check(runner.Diagnostic == null && runner.Current.Reason == Wait.Commands, "verified projection");
        int serial = 0;
        for (int index = 0; index < 8; index++)
        {
            var step = runner.Current;
            Check(step.Instruction == index && source.GetProgress() == 0, "independent source cursor " + index);
            if (index != 2 && index != 6 && index != 7)
            {
                Check(step.Reason == Wait.Commands && step.SegmentOffset == -1 &&
                    runner.Confirm(step, ++serial) == Result.Rejected, "no queued command input");
                Check(runner.Complete(step) && !runner.Complete(step), "one command completion");
                continue;
            }

            Check(step.Reason == Wait.Reveal && step.SegmentOffset == 0, "first reveal");
            Check(runner.Confirm(step, ++serial) == Result.Hurry &&
                runner.Confirm(step, serial) == Result.Rejected, "duplicate reveal");
            Check(runner.Confirm(step, ++serial) == Result.FinishText && runner.Current == step, "finish only");
            Check(runner.Complete(step) && !runner.Complete(step), "one reveal completion");
            Check(runner.Confirm(step, ++serial) == Result.Rejected, "queued reveal expired");
            if (index == 7)
            {
                var pause = runner.Current;
                Check(pause.Reason == Wait.Pause && pause.SegmentOffset == 0 &&
                    pause.NextInstruction == 7 && pause.NextSegmentOffset == 1, "visible and pending parts");
                Check(runner.Confirm(pause, ++serial) == Result.Rejected && runner.Complete(pause) &&
                    !runner.Complete(pause), "pause cannot be confirmed twice or skipped");
                Check(runner.Current.SegmentOffset == 1 && runner.Current.Reason == Wait.Reveal &&
                    runner.Line.dialoguesData.segments[1].appendText && runner.Complete(runner.Current), "append");
            }
            var prompt = runner.Current;
            Check(prompt.Reason == Wait.Confirm && prompt.NextInstruction == index + 1 &&
                !runner.Complete(prompt), "completion cannot advance");
            Check(runner.Confirm(prompt, ++serial) == Result.Advance &&
                runner.Confirm(prompt, ++serial) == Result.Rejected, "one fresh advance");
        }
        Check(runner.Current.Reason == Wait.Finished && runner.Current.NextInstruction == 8, "window end");

        var other = FileManager.ReadConversation(Resources.Load<TextAsset>("Dialogue Files/Tsumugi Dream DEMO"));
        var unsupported = new StoryRunner();
        ConversationManager.PrepareOpening(unsupported, other, catalog);
        Check(unsupported.Current.Reason == Wait.Unsupported &&
            unsupported.Diagnostic.StartsWith(other.Origin.ResourceKey + ":1:") &&
            !unsupported.Complete(unsupported.Current), "unsupported chapter and row");
        source.GetLines()[1] = "Load(unknown)";
        var changed = new StoryRunner();
        ConversationManager.PrepareOpening(changed, source, catalog);
        Check(changed.Current.Reason == Wait.Unsupported && changed.Diagnostic != null, "edited source refused");

        var parts = new StoryRunner();
        parts.Begin(new[] { DialogueParser.Parse("Narrator \"one{a}two{c}three{wc 0.2}four{s 1}five\"") });
        for (int i = 0; i < 5; i++)
        {
            var step = parts.Current;
            Check(step.Reason == Wait.Reveal && step.SegmentOffset == i &&
                parts.Line.dialoguesData.segments[i].appendText == (i == 1 || i == 4), "build mode " + i);
            parts.Complete(step);
            if (i == 2)
                Check(parts.Current.Reason == Wait.Pause && parts.Complete(parts.Current), "timed clear");
            else if (i != 3)
                Check(parts.Current.Reason == Wait.Confirm &&
                    parts.Confirm(parts.Current, ++serial) == Result.Advance, "manual boundary " + i);
        }
        Check(parts.Current.Reason == Wait.Finished, "synthetic end");
        Debug.Log($"P5a simulation {Locale} checks={checks}");
    }

    private static void Click()
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(GameObject.Find("ScreenClick"), data, ExecuteEvents.pointerClickHandler);
    }

    private static bool Waiting => Game != null && Game.prormpt.isShowing && !Text.isBuilding;

    private static string Observe(int row, int part, bool trial)
    {
        var asset = Resources.Load<TextAsset>(Yuri + (English ? "_eng" : ""));
        var parsed = DialogueParser.Parse(asset.text.Replace("\r\n", "\n").Split('\n')[row - 1]);
        var expected = string.Concat(parsed.dialoguesData.segments.Take(part).Select(x => x.dialogues));
        var name = Game.dialogueContainer.nameContainer.nameText.text;
        var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0).currentGraphic;
        // While fading, GraphicObject holds the target in the transition material.
        var texture = layer.renderer.texture ?? layer.renderer.material.GetTexture("_MainTex");
        var history = HistoryManager.instance.history;
        Check(Waiting && Text.currentText == expected && Text.tmpro.maxVisibleCharacters >=
            Text.tmpro.textInfo.characterCount && name == parsed.speakerData.displayName, "TMP and speaker");
        Check(texture != null && texture.name == (row == 3 ? "Shot19" : "Shot20"), "active texture");
        Check(history.Count == (row == 3 ? 0 : row == 7 ? 1 : 3), "history boundary");
        if (trial)
        {
            Check(!Manager.isRunning && Manager.GetConversationQueue().Length == 0 &&
                Manager.conversationProgress == -1, "no legacy writer");
            if (Staged)
            {
                var state = Trial.ConfirmedStage;
                if (Media)
                    Check(Trial.PendingMedia == null && state.Audio.Tracks.Count == 0 &&
                        state.Visuals.Panels.Single(p => p.Name == "Cinematic").Layers.Single().Asset ==
                        FilePaths.resources_backgroundImages + texture.name &&
                        GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0).oldGraphics.Count == 0,
                        "settled media and silence");
                Check(Trial.PendingStage == null && state.Actors.Count == 0 && state.Speech.Line == row &&
                    state.Speech.Part == part && state.Speech.Locale == Locale && state.Speech.Label == name &&
                    state.Speech.Prefix == Text.preText && state.Speech.Prefix + state.Speech.Text == expected,
                    "runner owns the settled opening");
            }
            Check(Trial.Origin.Locale == Locale && Trial.Origin.ResourceKey == Yuri + (English ? "_eng" : "") &&
                Trial.Origin.Version == DialogueSegmentMap.Version(asset), "pinned imported edition");
            Check(Trial.Current.Reason == Wait.Confirm && Trial.Current.Instruction == row - 1 &&
                Trial.Current.SegmentOffset == part - 1 && Trial.Current.NextInstruction == row, "runner cursor");
        }
        else
            Check(Trial == null && Manager.isRunning && Manager.CurrentSegment?.Line == row &&
                Manager.CurrentSegment?.Segment == part && Manager.conversationProgress == row - 1, "legacy cursor");

        var trace = $"{Locale} {row}.{part} {name} {Text.currentText} {texture.name} " +
            $"{Text.tmpro.font.name} {Text.tmpro.fontSize} {Text.speed} " +
            string.Join("|", history.Select(h => h.dialogue.currentSpeaker + "/" + h.dialogue.currentDialogue));
        Debug.Log($"P5a {(trial ? "trial" : "legacy")} {trace}");
        return trace;
    }

    // Exercise the real Say rejection before Start can submit the normal opening.
    private static void RejectChapter(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (scene.name != "Game Scene") return;
        var other = FileManager.ReadConversation(Resources.Load<TextAsset>("Dialogue Files/Tsumugi Dream DEMO"));
        Game.Say(other);
    }

    private static IEnumerator ExerciseRetirement()
    {
        stage = "unsupported";
        var unsupported = StartSample();
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += RejectChapter;
        try
        {
            MainMenu.instance.ContinueGame();
            while (Game == null || unsupported.Current == null) yield return null;
            yield return null;
            Check(unsupported.Current.Reason == Wait.Unsupported &&
                unsupported.Diagnostic.Contains("Tsumugi Dream DEMO") &&
                !Manager.isRunning && Manager.GetConversationQueue().Length == 0 &&
                !Text.isBuilding && !Game.prormpt.isShowing, "no implicit fallback after unsupported Say");
        }
        finally { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= RejectChapter; }

        VNMenuManager.instance.Home();
        while (MainMenu.instance == null || Game != null) yield return null;
        yield return null;
        stage = "interrupt";
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        interrupted = StartSample();
        MainMenu.instance.ContinueGame();
        while (Game == null || !Text.isBuilding) yield return null;
        interruptedStep = interrupted.Current;
        Check(interruptedStep.Reason == Wait.Reveal && interruptedStep.Instruction == 2, "interrupting Shot19");
        VNMenuManager.instance.Home();
        while (MainMenu.instance == null || Game != null) yield return null;
        yield return null;
        Check(interrupted.Current.Reason == Wait.Cancelled && Trial == null, "scene retires pending reveal");
    }

    private static StoryRunner interrupted;
    private static StoryRunner.Step interruptedStep;

    private static IEnumerator Run()
    {
        while (MainMenu.instance == null || !LocalizationSettings.InitializationOperation.IsDone) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        Application.logMessageReceived += ObserveLog;
        Simulate();
        var retirement = ExerciseRetirement();
        while (retirement.MoveNext()) yield return null;
        previous = InputSystem.settings;
        InputSystem.settings = UnityEngine.Object.Instantiate(previous);
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        keyboard = InputSystem.AddDevice<Keyboard>();
        var trace = new List<string>();
        StoryRunner retired = null;
        StoryRunner.Step stale = null;
        for (int pass = 0; pass < 2; pass++)
        {
            bool trial = pass == 0;
            stage = trial ? "trial start" : "fresh legacy";
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
            if (trial)
            {
                retired = StartSample();
                MainMenu.instance.ContinueGame();
            }
            else MainMenu.instance.ClickStartNewGame();

            while (Game == null || !Text.isBuilding || Text.tmpro.maxVisibleCharacters < 1) yield return null;
            Game.SendMessage("OnApplicationFocus", true);
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerInput>();
            UnityEngine.InputSystem.Users.InputUser.PerformPairingWithDevice(keyboard, player.user);
            player.actions.devices = new InputDevice[] { keyboard };
            int events = 0;
            var action = player.actions["Next"];
            action.performed += Count;
            void Count(InputAction.CallbackContext _) => events++;
            Check(action.enabled && Text.tmpro.maxVisibleCharacters < Text.tmpro.textInfo.characterCount, "live reveal");
            yield return null;
            if (trial)
            {
                stale = Trial.Current;
                if (Media)
                    Check(Trial.PendingMedia?.Owner == stale && Trial.ConfirmedStage == null &&
                        Trial.PendingMedia.Join == stale.Instruction, "non-waiting shot joins the first reveal");
                Check(stale.Instruction == 2 && stale.Reason == Wait.Reveal, "Say reached opening");
                Check(!interrupted.Complete(interruptedStep) && !Trial.Complete(interruptedStep) &&
                    Trial.Confirm(interruptedStep, frame) == Result.Rejected && Trial.Current == stale,
                    "same-coordinate callback belongs to a different session");
                double before = Time.realtimeSinceStartupAsDouble;
                Click();
                Click();
                Check(Text.hurryUp && Text.isBuilding && Trial.Current == stale, "two clicks accelerate only");
                yield return null;
                Click();
                Check(!Text.isBuilding && Trial.Current == stale, "force completion stays on the opening");
                while (!Waiting) yield return null;
                Game.OnSystemPrompt_next();
                Game.AutoPrompt(Manager.Presentation);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space), before);
                while (events == 0) yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Check(Waiting && Trial.Current.Instruction == 2 && !Trial.Complete(stale), "expired input and late completion");
                Check(Game.Say("Narrator", "replacement") == null && !Manager.isRunning, "no alternate writer");
            }
            else
            {
                if (Environment.GetCommandLineArgs().Contains("-fastLegacy")) Text.ForceComplete();
                while (!Waiting) yield return null;
                Check(!retired.Complete(stale) && retired.Confirm(stale, frame) == Result.Rejected, "retired callbacks");
            }

            stage = "Shot19";
            string first = Observe(3, 1, trial);
            if (trial) trace.Add(first);
            else Check(first == trace[0], "first trace");
            int prior = events;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
            while (events == prior) yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            stage = "Shot20";
            while (!Waiting || (trial ? Trial.Current.Instruction : Manager.conversationProgress) != 6) yield return null;
            string second = Observe(7, 1, trial);
            if (trial) trace.Add(second);
            else Check(second == trace[1], "second trace");
            Click();
            stage = "pause";
            while (trial ? Trial.Current.Reason != Wait.Pause : !Manager.isWaitingOnAutuTimer) yield return null;
            float start = Time.time;
            string prefix = Text.currentText;
            Check(!Game.prormpt.isShowing && (English ? prefix == "" : prefix.Length > 0), "visible prefix");
            if (trial) Click();
            while (trial ? Trial.Current.Reason == Wait.Pause : Manager.isWaitingOnAutuTimer) yield return null;
            float delay = Time.time - start;
            Check(Mathf.Abs(delay - 0.5f) < 0.1f, "scaled pause " + delay);
            Debug.Log($"P5a delay trial={trial} seconds={delay:F3}");
            stage = "append";
            while (!Waiting) yield return null;
            Check(Text.preText == prefix, "real Append");
            string third = Observe(8, 2, trial);
            if (trial)
            {
                trace.Add(third);
                Click();
                yield return null;
                Check(Trial.Current.Reason == Wait.Finished && Trial.Current.NextInstruction == 8 &&
                    !Game.prormpt.isShowing && !Manager.isRunning, "trial stops before row nine");
            }
            else Check(third == trace[2], "third trace");
            Check(errors == 0, "no errors during " + (trial ? "trial" : "legacy"));
            action.performed -= Count;
            VNMenuManager.instance.Home();
            while (MainMenu.instance == null || Game != null) yield return null;
            yield return null;
            Check(Trial == null && VNGameSave.activeFile == null, "session teardown");
        }
        stage = "complete";
    }
}
#endif
