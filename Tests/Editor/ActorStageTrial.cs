#if UNITY_EDITOR
// Copy to Assets/ActorStageTrial.cs in an isolated P0 project. No test files belong in live Assets.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CHARACTERS;
using COMMANDS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

[InitializeOnLoad]
public static partial class ActorStageTrial
{
    private const string Timer = "Goldfish.ActorStageTrial.Deadline";
    private const string Yuri = "Dialogue Files/Yuri event DEMO";
    private static readonly bool English = Environment.GetCommandLineArgs().Contains("-trialEnglish");
    private static readonly string Edition = English
        ? "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13"
        : "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B";
    // Independent uninterrupted zh-Hans trace from c76ed53b, Tests/Fixtures/StageRestore.zh-Hans.txt.
    private static readonly string[] ChineseText =
    {
        "DF5BB47CA9C6C99282A25EC6754AC58972F21D7EF7C37C4A08547C02EAC5F401",
        "76703CC1AF70756A4A88FA6357DFEA39D281A5A8EA29C2179FFA1E54766FF148",
        "708B5B60FA5CF7712C2F02B6CEA3C8FCD7B884C7F7DAA2722B70C41DEEC5806F"
    };
    private static readonly int[] Rows = English ? new[] { 215, 217, 367 } : new[] { 217, 219, 365 };
    private static string Locale => English ? "en" : "zh-Hans";
    private static DialogueSystem Game => DialogueSystem.instance;
    private static ConversationManager Story => Game.conversationManager;
    private static TextArchitect Text => Story.architect;
    private static CharacterManager Cast => CharacterManager.instance;
    private static int checks, frame, errors;
    private static string stage = "start";
    private static IEnumerator steps;
    private static Conversation source;

    static ActorStageTrial() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.productName.StartsWith("GoldfishP6a", StringComparison.Ordinal) ||
            !Application.persistentDataPath.EndsWith("/P0Isolation/" + Application.productName) ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/" ||
            FilePaths.root != Application.dataPath + "/gameData/" || Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any())
            throw new InvalidOperationException("Use an isolated P6a batch copy with empty slots.");

        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 120);
        EditorApplication.EnterPlaymode();
    }

    private static void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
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
        Application.logMessageReceived -= Observe;
        if (EditorApplication.isPlaying) Time.timeScale = 1;
        SessionState.EraseFloat(Timer);
        Debug.Log($"P6a exit={exit} locale={Locale} checks={checks} errors={errors} stage={stage}");
        EditorApplication.Exit(exit);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(stage + " " + label);
        checks++;
    }

    private static void Reject(Action action, string label)
    {
        try { action(); }
        catch (ArgumentException) { checks++; return; }
        catch (InvalidOperationException) { checks++; return; }
        throw new InvalidDataException("Accepted " + label);
    }

    private static string Hash(string value)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
    }

    // Explicit operation results for the QA checkpoints. Independent of the observed Unity objects.
    private static StageState Target(int index)
    {
        bool returned = index == 2;
        int row = Rows[index];
        var line = DialogueParser.Parse(source.GetLines()[row - 1]);
        var speaker = line.speakerData;
        var parts = line.dialoguesData.segments;
        var part = parts.Last();
        string prefix = part.appendText ? string.Concat(parts.Take(parts.Count - 1).Select(p => p.dialogues)) : "";
        var speech = new StageSpeech(source.SegmentSource(row - 1, parts.Count).Value,
            speaker.charName, speaker.charName, speaker.displayName, prefix, part.dialogues, part.speechSpeed);
        var actors = new[]
        {
            new StageActor("Yuri", "Yuri", "Yuri", returned, true, false, 0, new Vector2(.75f, -1),
                Vector3.one * 1.66f, "yuri_body_01", "empty", "yuri_face_08", "empty"),
            new StageActor("Asako", "Asako", "Asako", true, !returned, index != 0, 0,
                returned ? new Vector2(.32f, -1.2f) : new Vector2(.78f, -1.36f), Vector3.one * 1.82f,
                "asako_body", "empty", returned ? "asako_face_08" : "asako_face_05", "empty"),
            new StageActor("HondaL", "HondaL", "HondaL", !returned, false, index == 0, 0,
                new Vector2(-.05f, -.6f), Vector3.one * 1.68f, "Honda30_body",
                returned ? "empty" : "Honda30_head_00", new[] { "Honda30_face_03", "Honda30_face_02", "Honda30_face_00" }[index], "empty")
        };
        var result = new StageState(actors, speech);
        actors[0] = null;
        Check(result.Actors[0].Id == "Yuri" && speech.Locale == Locale && speech.Line == row &&
            speech.Part == (index == 0 ? 1 : 2), "independent pinned segment");
        return result;
    }

    private static IEnumerator Speak(int row)
    {
        source.SetProgress(row - 1);
        Game.Say(source);
        while (!Story.CanAdvance || Text.isBuilding || Story.CurrentSegment?.Line != row) yield return null;
        float until = Time.time + 3;
        while (Time.time < until) yield return null;
        Check(Story.CanAdvance && Story.conversationProgress == row - 1, "settled speech " + row);
    }

    // Exercise real handlers on the focused excerpt. Preserve cast identity through all three samples.
    private static IEnumerator Commands(params int[] rows)
    {
        foreach (int row in rows)
        {
            var line = DialogueParser.Parse(source.GetLines()[row - 1]);
            if (!line.hasComands) throw new InvalidDataException("Missing command at " + row);
            foreach (var command in line.commandData.commands)
            {
                var work = CommandManager.instance.Execute(command.name, command.arguments);
                if (work == null) throw new InvalidDataException("Missing handler " + command.name);
                while (!work.isDone) yield return null;
            }
        }
    }

    private static IEnumerator Control(int index)
    {
        if (index == 0)
        {
            var setup = Commands(55, 57, 59, 66, 73, 74, 81, 84, 85, English ? 155 : 156,
                English ? 156 : 157, English ? 157 : 158, English ? 179 : 180);
            while (setup.MoveNext()) yield return null;
            var yuri = Speak(English ? 190 : 191);
            while (yuri.MoveNext()) yield return null;
            var asako = Speak(English ? 193 : 194);
            while (asako.MoveNext()) yield return null;
            // The next NONE signal inherits the last modifier. Retain the authored WA reset before Honda.
            var narrator = Speak(English ? 197 : 199);
            while (narrator.MoveNext()) yield return null;
        }
        int[] commands = index == 0 ? new[] { 201, 202, 203, 204, 205, 206, 207, 208, 210, 214, 215 }
            .Select(n => English ? n - 2 : n).ToArray() :
            index == 1 ? new[] { English ? 216 : 218 } :
            English ? new[] { 219, 336, 347, 348, 349, 351, 352, 353, 354, 360, 361, 363, 364 } :
                      new[] { 221, 337, 345, 346, 347, 350, 351, 352, 353, 358, 359, 361, 362 };
        var changes = Commands(commands);
        while (changes.MoveNext()) yield return null;
        var dialogue = Speak(Rows[index]);
        while (dialogue.MoveNext()) yield return null;
    }

    private static string ObserveStage(StageState expected)
    {
        var speech = expected.Speech;
        var name = Game.dialogueContainer.nameContainer.nameText;
        Check(name.text == speech.Label && name.isActiveAndEnabled && Game.ischaracter && !Game.isnarrator,
            "visible speaker " + name.text);
        Check(Text.preText == speech.Prefix && Text.targetText == speech.Text &&
            Text.currentText == speech.Prefix + speech.Text && !Text.isBuilding &&
            Text.tmpro.maxVisibleCharacters >= Text.tmpro.textInfo.characterCount && Game.PresentsDialogue,
            "complete text with prefix");
        var style = Cast.GetCharacter(speech.ActorId).config;
        Check(name.font == style.nameFont && name.fontSize == style.nameFontSize && name.color == style.nameColor &&
            Text.tmpro.font == style.dialogueFont && Text.tmpro.fontSize == style.dialogueFontSize &&
            Text.textColor == style.dialogueColor && Text.baseSpeed == style.C_baseSpeed &&
            Text.CharacterMod == speech.Speed, $"speaker styles and speed {Text.CharacterMod}/{speech.Speed} base={Text.baseSpeed}/{style.C_baseSpeed} size={name.fontSize}/{Text.tmpro.fontSize}");
        Check(Cast.allCharacters.Length == expected.Actors.Count, "roster size");
        var trace = new List<string> { name.text, Hash(Text.currentText), Text.tmpro.font.name, Text.speed.ToString("R") };
        int previous = -1;
        foreach (var target in expected.Actors)
        {
            var actor = (Character_Sprite)Cast.GetCharacter(target.Id);
            int order = actor.root.GetSiblingIndex();
            Check(actor.name == target.Id && actor.config.name == target.Definition &&
                actor.displayName == target.DisplayName && actor.priority == target.Priority && order > previous,
                "identity and order " + target.Id);
            previous = order;
            Check(actor.isVisable == target.Visible && actor.root.GetComponent<CanvasGroup>().alpha == (target.Visible ? 1 : 0) &&
                actor.isFacingLeft == target.FacingLeft && actor.highlighted == target.Highlighted, "appearance " + target.Id);
            Check(actor.targetPosition == target.Position.Value && actor.root.localScale == target.Scale.Value,
                "pose " + target.Id);
            Check(actor.layers.Count == target.Sprites.Count && actor.layers.All(layer =>
                layer.renderer.sprite == actor.GetSprite(target.Sprites[layer.layer]) &&
                layer.renderer.transform.localScale.x == (target.FacingLeft ? 1 : -1) &&
                Mathf.Abs(layer.renderer.color.r - (target.Highlighted ? 1 : .65f)) < .001f &&
                !layer.isChangingColor && !layer.isTransitioningLayer),
                "settled sprite faces and tint " + target.Id + " " + string.Join(",", actor.layers.Select(layer =>
                    $"{layer.renderer.sprite?.name}/{layer.renderer.transform.localScale.x}/{layer.renderer.color.r}")));
            trace.Add($"{actor.name}/{order}/{actor.root.anchorMin:F4}/{actor.root.anchorMax:F4}/{actor.root.localScale:F4}/" +
                string.Join(",", actor.layers.Select(l => l.renderer.sprite.name)));
        }
        string result = string.Join("|", trace);
        Debug.Log($"P6a {stage} row={speech.Line}.{speech.Part} speaker={speech.ActorId} text={trace[1]} view={Hash(result)}");
        return result;
    }

    private static IEnumerator RunnerCases(string[] traces)
    {
        StoryRunner retired = null;
        StoryRunner.Step stale = null;
        StagePresenter.Operation late = null;
        for (int pass = 0; pass < 4; pass++)
        {
            stage = new[] { "cancel", "replace", "failure", "runner" }[pass];
            while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
            while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
            var runner = VNManager.BeginStageTrial(StoryRunner.StageSample.Actors);
            MainMenu.instance.ContinueGame();
            while (runner.PendingStage == null && runner.Diagnostic == null) yield return null;
            Check(runner.Diagnostic == null, runner.Diagnostic);
            Game.SendMessage("OnApplicationFocus", true);
            var step = runner.Current;
            var operation = runner.PendingStage;
            Check(step.Reason == StoryRunner.Wait.Reveal && step.Instruction == Rows[0] - 1 &&
                runner.ConfirmedStage == null && !runner.Complete(step) && !runner.TryConfirmStage(step, operation) &&
                runner.PresentStage(step, Game) == null && !runner.RestoreStage(step), "pending is not a publication");
            Check(VNManager.Session.Trial == runner && !Story.isRunning && Story.conversation == null &&
                Story.GetConversationQueue().Length == 0 && Story.CurrentSegment == null, "single writer");
            if (retired != null)
                Check(!retired.TryConfirmStage(stale, late) && !runner.TryConfirmStage(stale, operation) &&
                    !runner.TryConfirmStage(step, late) && !runner.AccelerateStage(step, late, frame) &&
                    !runner.Cancel(stale) && !runner.Reject(stale, "late") && runner.PendingStage == operation,
                    "stale step and foreign operation");
            if (pass == 0)
            {
                Check(operation.Fades.Count > 0 && Text.isBuilding, "owned fade and reveal");
                Story.StopConversation();
                Check(runner.Current.Reason == StoryRunner.Wait.Cancelled && !Text.isBuilding &&
                    operation.Fades.All(f => !DG.Tweening.TweenExtensions.IsActive(f)), "cancel pending only");
            }
            else if (pass == 1)
            {
                // A new owner may already have completed identical text when the old signal arrives.
                Text.Build(operation.Target.Speech.Text);
                Text.ForceComplete();
                Check(!runner.TryConfirmStage(step, operation) && runner.Current.Reason == StoryRunner.Wait.Unsupported &&
                    runner.Diagnostic.Contains(":" + Rows[0] + ":") && runner.ConfirmedStage == null, "replacement rejected");
                var other = Text.Build("independent pending text");
                Story.StopConversation();
                Check(Text.OwnsBuild(other), "stop preserves a foreign reveal");
                Text.Stop();
            }
            else if (pass == 2)
            {
                Check(runner.Reject(step, "试验中断") && runner.Diagnostic.Contains(":" + Rows[0] + ":") &&
                    !runner.Reject(step, "late") && !runner.Cancel(step) && !Text.isBuilding, "failed exactly once");
            }
            else
            {
                Time.timeScale = 3;
                StageState first = null;
                Character yuri = null;
                for (int i = 0; i < Rows.Length; i++)
                {
                    stage = "runner" + Rows[i];
                    var expected = Target(i);
                    while (runner.Current.Reason != StoryRunner.Wait.Confirm || !Game.prormpt.isShowing)
                    {
                        if (runner.Diagnostic != null) throw new InvalidDataException(runner.Diagnostic);
                        yield return null;
                    }
                    var prompt = runner.Current;
                    var result = runner.ConfirmedStage;
                    var speech = result.Speech;
                    int next = i == 1 ? (English ? 219 : 221) : Rows[i] + 1;
                    Check(prompt.Instruction == Rows[i] - 1 && prompt.SegmentOffset == expected.Speech.Part - 1 &&
                        prompt.NextInstruction == next - 1 && prompt.NextSegmentOffset == 0 &&
                        runner.PendingStage == null && speech.Version == Edition && speech.Locale == Locale &&
                        speech.Line == Rows[i] && speech.Part == expected.Speech.Part &&
                        speech.ActorId == expected.Speech.ActorId && speech.Label == expected.Speech.Label &&
                        speech.Prefix == expected.Speech.Prefix && speech.Text == expected.Speech.Text,
                        "visible and next source");
                    Check(!runner.TryConfirmStage(step, operation) && !runner.AccelerateStage(step, operation, frame) &&
                        !runner.RestoreStage(step) && !runner.Complete(prompt), "duplicate signal");
                    if (i == 0)
                    {
                        first = result;
                        yuri = Cast.GetCharacter("Yuri");
                    }
                    Check(yuri == Cast.GetCharacter("Yuri") && yuri.isVisable == (i == 2) &&
                        !first.Actors[0].Visible && first.Actors[2].Sprites[2] == "Honda30_face_03" &&
                        result.Actors[2].Sprites[2] == expected.Actors[2].Sprites[2], "retained actor and immutable state");
                    Check(ObserveStage(expected) == traces[i], "runner vs legacy");
                    int history = HistoryManager.instance.history.Count;
                    Check(runner.RestoreStage(prompt) && runner.RestoreStage(prompt) && runner.Current == prompt &&
                        runner.ConfirmedStage == result && HistoryManager.instance.history.Count == history &&
                        ObserveStage(expected) == traces[i], "restore without advance");
                    Game.OnUserPrompt_next();
                    Game.OnUserPrompt_next();
                    Check(runner.Current != prompt && !runner.RestoreStage(prompt), "consume prompt once");
                    if (i == 2) break;
                    while (runner.PendingStage == null && runner.Diagnostic == null) yield return null;
                    Check(runner.Diagnostic == null, runner.Diagnostic);
                    if (i == 1)
                    {
                        var active = runner.PendingStage;
                        var reveal = runner.Current;
                        Check(active.Fades.Count > 0 && !runner.TryConfirmStage(reveal, operation) &&
                            runner.AccelerateStage(reveal, active, frame) &&
                            !runner.AccelerateStage(reveal, active, frame) && runner.ConfirmedStage == result,
                            "finish request is not a commit");
                    }
                }
                Check(runner.Current.Reason == StoryRunner.Wait.Finished && runner.Current.NextInstruction == Rows[2] &&
                    !Story.isRunning && Story.conversation == null, "stop before next media");
                break;
            }
            Check(runner.PendingStage == null && runner.ConfirmedStage == null &&
                !runner.TryConfirmStage(step, operation) && !runner.AccelerateStage(step, operation, frame),
                "no late publication");
            retired = runner;
            stale = step;
            late = operation;
            VNMenuManager.instance.Home();
            while (MainMenu.instance == null || Game != null) yield return null;
            yield return null;
        }
        Check(!Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any() && errors == 0,
            "no save or runtime errors");
        stage = "complete";
    }

    // The P6a trial remains standalone. Extra media trials use the same menu and scene lifetimes.
    static partial void VisualBoundary(int pass, int index, StageState saved, ref IEnumerator work);
    static partial void AudioBoundary(int pass, int index, StageState saved, ref IEnumerator work);
    static partial void StartCueWatch();
    static partial void RecordMedia(int pass, int index, StageState applied, Character yuri, ref StageState saved);
    static partial void BeforeHome(int pass);
    static partial void AfterHome(int pass);
    static partial void EmitEvidence();
    private static StageVisuals confirmedVisuals;
    private static IEnumerator CheckVisuals(int pass, int index, StageState saved)
    {
        if (!Environment.GetCommandLineArgs().Contains("-stageVisuals")) yield break;
        IEnumerator work = null;
        VisualBoundary(pass, index, saved, ref work);
        if (work == null) throw new InvalidOperationException("Missing VisualStageTrial.");
        while (work.MoveNext()) yield return null;
        if (!Environment.GetCommandLineArgs().Contains("-stageAudio")) yield break;
        work = null;
        AudioBoundary(pass, index, saved, ref work);
        if (work == null) throw new InvalidOperationException("Missing AudioStageTrial.");
        while (work.MoveNext()) yield return null;
    }

    static partial void IntegratedRoute(string[] traces, ref IEnumerator work);

    private static IEnumerator Run()
    {
        while (MainMenu.instance == null || !LocalizationSettings.InitializationOperation.IsDone) yield return null;
        Application.logMessageReceived += Observe;
        var traces = new string[3];
        StageState saved = null;
        StagePresenter retired = null;
        StagePresenter.Operation late = null;
        for (int pass = 0; pass < 3; pass++)
        {
            if (pass == 1 && Environment.GetCommandLineArgs().Contains("-runnerMedia"))
            {
                IEnumerator work = null;
                IntegratedRoute(traces, ref work);
                if (work == null) throw new InvalidOperationException("Missing RunnerMediaTrial.");
                while (work.MoveNext()) yield return null;
                yield break;
            }
            if (pass == 1 && Environment.GetCommandLineArgs().Contains("-runnerStage"))
            {
                var cases = RunnerCases(traces);
                while (cases.MoveNext()) yield return null;
                yield break;
            }
            stage = "entry " + pass;
            // Home selects the default locale in Start. Let its asset table preload finish before switching.
            while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
            while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
            Check(LocalizationSettings.InitializationOperation.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded &&
                LocalizationSettings.SelectedLocale.Identifier.Code == Locale, "locale ready before New Game");
            MainMenu.instance.ClickStartNewGame();
            while (Game == null || !Story.CanAdvance || Story.conversationProgress != 2 || Text.isBuilding) yield return null;
            source = Story.conversation;
            Check(source.Origin.Locale == Locale && source.Origin.Version == Edition &&
                source.Origin.ResourceKey == Yuri + (English ? "_eng" : "") && CharacterHighlighter.Instance.isHighlightingEnabled, "menu to Yuri");
            Time.timeScale = 4;
            float ready = Time.time + 2;
            while (Time.time < ready) yield return null;
            Reject(() => new StagePresenter(Game, Cast), "concurrent legacy playback");
            StagePresenter presenter = null;
            if (pass != 0)
            {
                // Retire the opening and its queue in the fixture. No runtime handoff is installed.
                Game.Say(new List<string>());
                Story.StopConversation();
                Game.prormpt.Hide();
                Check(!Story.isRunning && Story.conversation == null && !Text.isBuilding, "opening released");
                presenter = new StagePresenter(Game, Cast);
            }
            var history = HistoryManager.instance.history.Count;
            var session = VNManager.Session;
            var manager = Cast;
            var system = Game;
            var initial = Text;
            Character yuri = null;
            for (int i = 0; i < 3; i++)
            {
                stage = new[] { "control", "continuous", "recreated" }[pass] + Rows[i];
                var target = Target(i);
                StageState applied = null;
                if (pass == 0)
                {
                    var control = Control(i);
                    while (control.MoveNext()) yield return null;
                    Check(Story.CurrentSegment?.Segment == target.Speech.Part &&
                        DialogueParser.Parse(Story.conversation.CurrentLine()).speakerData.charName == target.Speech.ActorId,
                        "live source boundary");
                }
                else
                {
                    if (pass == 2 && i == 0)
                    {
                        Check(!retired.TryConfirm(late, out _) && !retired.FastForward(late), "retired session");
                        Reject(() => retired.Restore(saved), "old scene restoration");
                        Check(saved.Speech.Version == source.Origin.Version && saved.Speech.ActorId == "HondaL" &&
                            saved.Speech.Label == "Honda" && !saved.Actors[0].Visible, "frozen hidden actor and alias");
                        var watcher = AudioManager.instance.transform.Find("SFX").gameObject.AddComponent<StageCueObserver>();
                        var positive = new GameObject("Probe child");
                        positive.transform.SetParent(watcher.transform);
                        Check(watcher.Additions == 1, "cue creation observer control");
                        UnityEngine.Object.Destroy(positive);
                        yield return null;
                        watcher.Additions = 0;
                        StartCueWatch();
                        applied = saved;
                        presenter.Restore(saved);
                        Check(!Text.isBuilding && !Game.prormpt.isShowing, "silent immediate restore");
                        var restoring = CheckVisuals(pass, i, saved);
                        while (restoring.MoveNext()) yield return null;
                        var before = Cast.GetCharacter("Yuri");
                        presenter.Restore(saved);
                        float settle = Time.time + 3;
                        while (Time.time < settle) yield return null;
                        Check(watcher.Additions == 0 && before == Cast.GetCharacter("Yuri"), "idempotent, no SFX children");
                        UnityEngine.Object.Destroy(watcher);
                    }
                    else
                    {
                        var op = presenter.Present(target, i == 0 ? "HondaL" : "Yuri");
                        Check(!presenter.TryConfirm(op, out _), "pending reveal cannot publish");
                        if (pass == 2 && i == 2)
                            Check(presenter.FastForward(op), "settle text and fade together");
                        StageState confirmed;
                        while (!presenter.TryConfirm(op, out confirmed)) yield return null;
                        Check(confirmed == target && !presenter.TryConfirm(op, out _) &&
                            !presenter.FastForward(op) && !presenter.Cancel(op), "consume once");
                        applied = confirmed;
                        if (pass == 1 && i == 0) saved = confirmed;
                    }
                    Check(Story.conversation == null && !Story.isRunning && Story.CurrentSegment == null &&
                        HistoryManager.instance.history.Count == history && session == VNManager.Session, "no progress writer");
                }
                if (pass != 2 || i != 0)
                {
                    var visuals = CheckVisuals(pass, i, saved);
                    while (visuals.MoveNext()) yield return null;
                    if (pass == 1 && i == 0 && confirmedVisuals != null) saved = saved.WithVisuals(confirmedVisuals);
                }
                if (i == 0) yuri = Cast.GetCharacter("Yuri");
                Check(yuri == Cast.GetCharacter("Yuri") && yuri.isVisable == (i == 2), "same hidden Yuri reappears");
                var observed = ObserveStage(target);
                RecordMedia(pass, i, applied, yuri, ref saved);
                if (pass != 0 && Environment.GetCommandLineArgs().Contains("-stageAudio"))
                    Check(Story.conversation == null && !Story.isRunning && Story.CurrentSegment == null &&
                        HistoryManager.instance.history.Count == history && session == VNManager.Session,
                        "stage confirmation leaves cursor, history and session alone");
                if (pass == 0)
                {
                    if (!English) Check(Hash(Text.currentText) == ChineseText[i], "independent QA text hash");
                    traces[i] = observed;
                }
                else Check(observed == traces[i], "matches live presentation");
            }
            var media = CheckVisuals(pass, 3, saved);
            while (media.MoveNext()) yield return null;
            if (pass == 1)
            {
                stage = "cancel";
                var op = presenter.Present(saved, "Yuri", "HondaL");
                Check(presenter.Cancel(op) && !presenter.Cancel(op) && !presenter.TryConfirm(op, out _), "cancel once");
                var replacement = presenter.Present(Target(2), "Yuri", "HondaL");
                Check(!presenter.Cancel(op) && !presenter.FastForward(op) && !presenter.TryConfirm(op, out _),
                    "stale callback during replacement");
                Check(presenter.FastForward(replacement) && presenter.TryConfirm(replacement, out _),
                    "replacement survives stale callback");
                float settle = Time.time + 1;
                while (Time.time < settle) yield return null;
                Check(ObserveStage(Target(2)) == traces[2], "cancelled fade and reveal stay retired");
                retired = presenter;
                late = presenter.Present(saved);
            }
            if (pass == 2)
            {
                stage = "validation";
                var invalid = new StageActor("Missing", "Yuri", "Guest", true, true, true, 1, null, null, "unknown");
                Reject(() => presenter.Restore(new StageState(saved.Actors.Append(invalid), saved.Speech)), "unknown sprite");
                Reject(() => new StageState(saved.Actors.Append(saved.Actors[0]), saved.Speech), "duplicate actor");
                Reject(() => new StageState(saved.Actors.Take(2), saved.Speech), "unbound speaker");
                Check(ObserveStage(Target(2)) == traces[2], "failed preflight left views intact");
                var keys = new[] { "yuri_body_01" };
                var extra = new StageActor("Guest", "Yuri", "Visitor", false, false, false, 3, null, null, keys);
                keys[0] = "changed";
                var guest = new StageState(saved.Actors.Append(extra), saved.Speech);
                presenter.Restore(guest);
                var actor = (Character_Sprite)Cast.GetCharacter("Guest");
                var prefab = Resources.Load<GameObject>(Cast.FormatCharacterPath(Cast.characterPrefabPathFormat, "Yuri"));
                var rect = prefab.GetComponent<RectTransform>();
                Check(actor.config.name == "Yuri" && actor.displayName == "Visitor" && !actor.isVisable &&
                    actor.priority == 3 && actor.root.localScale == rect.localScale && actor.root.anchorMin == rect.anchorMin &&
                    actor.layers[0].renderer.sprite == actor.GetSprite("yuri_body_01"), "independent ID, prefab defaults and copied keys");
                var narrationRow = English ? 197 : 199;
                var narration = DialogueParser.Parse(source.GetLines()[narrationRow - 1]);
                var opening = narration.dialoguesData.segments[0];
                var caption = new StageSpeech(source.SegmentSource(narrationRow - 1, 1).Value, null,
                    narration.speakerData.charName, "", "", opening.dialogues, opening.speechSpeed);
                presenter.Restore(new StageState(guest.Actors, caption));
                Check(Game.isnarrator && !Game.ischaracter && !Game.dialogueContainer.nameContainer.nameText.isActiveAndEnabled &&
                    Game.dialogueContainer.nameContainer.nameText.text == "" && Text.currentText == caption.Text,
                    "narration clears prior label");
                Check(!Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any(), "no slot or preview");
                break;
            }
            Time.timeScale = 1;
            BeforeHome(pass);
            VNMenuManager.instance.Home();
            while (MainMenu.instance == null || Game != null) yield return null;
            yield return null;
            AfterHome(pass);
            Check(manager == null && system == null && initial.tmpro == null && yuri.root == null && session != VNManager.Session,
                "scene and session retired");
        }
        Check(errors == 0, "no runtime errors");
        EmitEvidence();
        stage = "complete";
    }
}

// AudioManager routes effects and voice through this root. Observe additions even within one frame.
public sealed class StageCueObserver : MonoBehaviour
{
    internal int Additions;
    private int count;
    private void Awake() => count = transform.childCount;
    private void OnTransformChildrenChanged()
    {
        int next = transform.childCount;
        if (next > count) Additions += next - count;
        count = next;
    }
}
#endif
