#if UNITY_EDITOR
// Copy to Assets/ResumeCandidateTrial.cs in an isolated P0 project. No test files belong in live Assets.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using Wait = DIALOGUE.StoryRunner.Wait;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

[InitializeOnLoad]
public static partial class ResumeCandidateTrial
{
    private const string Timer = "Goldfish.ResumeCandidateTrial.Deadline";
    private const string Yuri = "Dialogue Files/Yuri event DEMO";
    private static readonly bool English = Environment.GetCommandLineArgs().Contains("-trialEnglish");
    private static readonly string Edition = English
        ? "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13"
        : "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B";
    private static string Locale => English ? "en" : "zh-Hans";
    private static DialogueSystem Game => DialogueSystem.instance;
    private static ConversationManager Story => Game.conversationManager;
    private static int checks, frame, errors;
    private static string stage = "start";
    private static IEnumerator steps;
    private static DialogueSegmentMap map;
    private static readonly ResumeAddress[] Empty = Array.Empty<ResumeAddress>();

    static ResumeCandidateTrial() => EditorApplication.update += Tick;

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
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup +
            (Environment.GetCommandLineArgs().Any(a => a == "-activateResume" || a == "-resumeFiles") ? 240 : 120));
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
        Debug.Log($"P7 candidate exit={exit} locale={Locale} checks={checks} errors={errors} stage={stage}");
        EditorApplication.Exit(exit);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(stage + " " + label);
        checks++;
    }


    private static Conversation Read(string key) => FileManager.ReadConversation(Resources.Load<TextAsset>(key), key);

    private static Dictionary<string, object> Seeds() => new Dictionary<string, object>
    {
        { "code", "007" }, { "flag", false }
    };

    private static Dictionary<string, Type> Types() => new Dictionary<string, Type>
    {
        { "code", typeof(string) }, { "flag", typeof(bool) }
    };

    private static string Seal(string payload)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-", "") + "\n" +
            payload.Length.ToString("D8", System.Globalization.CultureInfo.InvariantCulture) + "\n" + payload;
    }

    private static ResumeCandidate RoundTrip(ResumeCatalog catalog, ResumeCandidate input, out string data)
    {
        data = ResumeMemory.Encode(input);
        Check(ResumeMemory.TryPrepare(data, catalog, out var result, out var reason), "decode " + reason);
        Check(result != input && input.Variables != result.Variables && data == ResumeMemory.Encode(result) &&
            (input.Stage == null || input.Stage != result.Stage && input.Stage.Speech != result.Stage.Speech),
            "independent canonical round trip");
        Debug.Log($"P7 candidate {stage} {result.Boundary.Current.Id} row={result.Boundary.Current.Row} " +
            $"part={result.Boundary.Current.Part} next={result.Boundary.Next?.Row} frames={result.Boundary.Stack.Count} digest={data.Substring(0, 16)}");
        return result;
    }

    private static void Refuse(ResumeCatalog catalog, string data, string issue = null)
    {
        Check(!ResumeMemory.TryPrepare(data, catalog, out var prepared, out var actual) &&
            prepared == null && actual != null && (issue == null || issue == actual), $"expected {issue}, got {actual}");
    }

    // Recompute the transport checksum after every semantic mutation.
    private static void Change(ResumeCatalog catalog, string data, Action<JObject> edit, string issue = null)
    {
        var document = JObject.Parse(data.Substring(74));
        edit(document);
        Refuse(catalog, Seal(document.ToString(Newtonsoft.Json.Formatting.None)), issue);
    }

    private static void InvalidCapture(Action capture)
    {
        try { capture(); }
        catch (InvalidDataException) { checks++; return; }
        catch (ArgumentException) { checks++; return; }
        throw new InvalidDataException(stage + " accepted invalid capture");
    }

    private static Dictionary<string, object> Scores()
    {
        var result = Seeds();
        foreach (string name in new[] { "Raelin.love", "Stella.love" })
        {
            Check(VariableStore.TryGetValue(name, out object value), "real score " + name);
            result.Add(name, value);
        }
        return result;
    }

    private static void Flowers(int answer)
    {
        stage = "choose" + answer;
        var story = Read(StoryRunner.FlowerKey);
        var runner = VNManager.BeginFlowerTrial();
        runner.BeginFlowers(story);
        var choice = runner.Current;
        var reference = Read(StoryRunner.FlowerKey);
        reference.SetProgress(9);
        var types = Types();
        types.Add("Raelin.love", typeof(int));
        types.Add("Stella.love", typeof(int));
        var rule = new ResumeRule(map, reference, Wait.Choice, 0, null, Empty, types, null,
            "zh-Hans:flowers/prompt/gift@1", "Give flowers to who?", new[] { "Raelin", "Stella" });
        var book = new ResumeCatalog("zh-Hans", rule);
        var captured = book.Capture(runner, choice, null, Scores(), Empty);
        var frozen = RoundTrip(book, captured, out var data);
        Check(frozen.Boundary.Next == null && frozen.Boundary.Options.SequenceEqual(runner.ChoiceTitles) &&
            frozen.Stage == null && runner.Current == choice, "unanswered choice without a manufactured destination");
        Change(book, data, d => d["boundary"]["options"][1] = "Raelin", "bad-wait");
        Change(book, data, d => d["boundary"]["prompt"] = null, "bad-wait");
        Check(runner.Choose(choice, answer) && !runner.Choose(choice, 1 - answer), "consume original choice once");
        InvalidCapture(() => book.Capture(runner, choice, null, Scores(), Empty));
        Check(frozen.Variables["Raelin.love"].Equals(32) && frozen.Variables["Stella.love"].Equals(27) &&
            data == ResumeMemory.Encode(frozen), "choice detached after actual reward");

        stage = "return" + answer;
        var reveal = runner.Current;
        InvalidCapture(() => book.Capture(runner, reveal, null, Scores(), Empty));
        Check(runner.Complete(reveal), "runner reached child wait");
        var wait = runner.Current;
        int row = answer == 0 ? 20 : 24;
        var arm = answer == 0 ? DialogueOrigin.Route.If : DialogueOrigin.Route.Else;
        var body = new List<string> { reference.GetLines()[row - 1] };
        var child = new Conversation(body);
        child.SetOrigin(reference.Origin.Child(arm, null, 17, 25, body, new List<int> { row - 1 }));
        var line = DialogueParser.Parse(body[0]);
        // The branch-only runner has no presenter. Supply a detached narration layout for this probe.
        var speech = new StageSpeech(child.SegmentSource(0, 1).Value, null, "narrator", "", "",
            line.dialoguesData.segments[0].dialogues, 1);
        var layout = new StageState(Array.Empty<StageActor>(), speech,
            new StageVisuals(false, false, new StagePanel("Background"), new StagePanel("Cinematic"),
                new StagePanel("ForeGround")), new StageAudio());
        types[answer == 0 ? "Raelin.love" : "Stella.love"] = typeof(double);
        var heading = new ResumeAddress(reference.Origin, "zh-Hans:flowers/parent/heading@1", 28, 1);
        var next = new ResumeRule(map, child, Wait.Confirm, 1, heading, Empty, types, layout);
        var expanded = new ResumeCatalog("zh-Hans", rule, next);
        var branch = RoundTrip(expanded, expanded.Capture(runner, wait, layout, Scores(), Empty), out var returned);
        var frame = branch.Boundary.Stack.Single();
        Check(frame.Arm == arm && frame.Header == 18 && frame.ReturnRow == 26 && branch.Boundary.Next.Row == 28 &&
            branch.Variables[answer == 0 ? "Raelin.love" : "Stella.love"].Equals(answer == 0 ? 42d : 37d),
            "physical return and executable continuation differ, reward is double");
        Change(expanded, returned, d => d["boundary"]["stack"][0]["resume"] = 28, "bad-return");
        Change(expanded, returned, d => d["boundary"]["stack"][0]["arm"] = "Choice", "bad-return");
        Change(expanded, returned, d => d["boundary"]["next"]["row"] = 26, "bad-wait");
        Check(runner.Current == wait && runner.Confirm(wait, 3) == StoryRunner.Input.Advance &&
            runner.Current.Instruction == heading.Row - 1 && runner.Origin == story.Origin,
            "original runner still owns parent return");
        VNManager.BeginSession(null);
    }

    private static void NestedInput()
    {
        stage = "text-input";
        var rows = new List<string>
        {
            "if (1 == 1)", "{", "if (2 > 1)", "{",
            "input \"What is your name\"", "$VN.mainCharName = \"<input>\"",
            "narrator \"Inner $VN.mainCharName\"", "}", "narrator \"Outer\"", "}", "narrator \"Root\""
        };
        var source = new Conversation(rows);
        source.SetOrigin(new DialogueOrigin(StoryRunner.InputKey, "zh-Hans", "1", rows));
        var runner = VNManager.BeginInputTrial(source);
        const string variable = "VN.mainCharName";
        VariableStore.CreateVariable(variable, "before");
        runner.BeginTextInput(source);
        var request = runner.Current;
        var outerBody = rows.GetRange(2, 7);
        var outer = source.Origin.Child(DialogueOrigin.Route.If, null, 0, 10, outerBody, Enumerable.Range(2, 7).ToList());
        var innerBody = rows.GetRange(4, 3);
        var input = new Conversation(innerBody);
        input.SetOrigin(outer.Child(DialogueOrigin.Route.If, null, 0, 6, innerBody, new List<int> { 2, 3, 4 }));
        var next = new ResumeAddress(source.Origin, "zh-Hans:fixture/input/assignment@1", 6);
        var rule = new ResumeRule(map, input, Wait.TextInput, 0, next, Empty,
            new Dictionary<string, Type> { { variable, typeof(string) } }, null,
            "zh-Hans:fixture/input/name@1", "What is your name");
        var catalog = new ResumeCatalog("zh-Hans", rule);
        Check(VariableStore.TryGetValue(variable, out var name), "name before submission");
        var values = new Dictionary<string, object> { { variable, name } };
        var result = RoundTrip(catalog, catalog.Capture(runner, request, null, values, Empty), out var text);
        Check(result.Boundary.Stack.Select(f => f.ReturnRow).SequenceEqual(new[] { 11, 9 }) &&
            result.Boundary.Next.Row == 6 && result.Boundary.Prompt == runner.InputTitle, "nested continuation");
        Change(catalog, text, d => d["boundary"]["stack"][1]["resume"] = 11, "bad-return");
        rows[5] = "replaced";
        InvalidCapture(() => catalog.Capture(runner, request, null, values, Empty));
        Check(runner.Current == request && runner.NameCommits == 0, "invalid source did not consume input");
        rows[5] = "$VN.mainCharName = \"<input>\"";
        Check(runner.SubmitText(request, "Ada") && !runner.SubmitText(request, "Eve") &&
            result.Variables[variable].Equals("before") && ResumeMemory.Encode(result) == text, "input detached");
        VNManager.BeginSession(null);
    }

    private static IEnumerator Run()
    {
        while (MainMenu.instance == null || !LocalizationSettings.InitializationOperation.IsDone) yield return null;
        Application.logMessageReceived += Observe;
        Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
            Resources.Load<TextAsset>, out map, out _), "verified map");
        if (Environment.GetCommandLineArgs().Contains("-reviewSpeech"))
        {
            var review = ReviewSpeech();
            while (review.MoveNext()) yield return null;
            yield break;
        }
        if (Environment.GetCommandLineArgs().Contains("-resumeFiles"))
        {
            var filing = FileSessions();
            while (filing.MoveNext()) yield return null;
            yield break;
        }
        if (Environment.GetCommandLineArgs().Contains("-activateResume"))
        {
            var activation = Activation();
            while (activation.MoveNext()) yield return null;
            yield break;
        }
        if (!English)
        {
            Flowers(0);
            Flowers(1);
            NestedInput();
        }
        stage = "actor";
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
        var view = Read(Yuri);
        int row = English ? 215 : 217;
        view.SetProgress(row - 1);
        Check(view.Origin.Version == Edition && view.Origin.Locale == Locale, "pinned edition");
        var next = new ResumeAddress(view.Origin, Locale + ":yuri/honda/change-face@1", row + 1);
        var visuals = new StageVisuals(true, false, new StagePanel("Background",
            new StageLayer(0, FilePaths.resources_backgroundImages + "Background09")),
            new StagePanel("Cinematic", new StageLayer(0)), new StagePanel("ForeGround"));
        var audio = new StageAudio(new StageTrack(1, FilePaths.resources_music + "Honda_and_Asako_maou_bgm_healing12b"));
        var layout = ActorStageTrial.ReviewedYuri(view).WithVisuals(visuals).WithAudio(audio);
        var rule = new ResumeRule(map, view, Wait.Confirm, 1, next, Empty, Types(), layout);
        var catalog = new ResumeCatalog(Locale, rule);
        var runner = VNManager.BeginStageTrial(StoryRunner.StageSample.Actors);
        MainMenu.instance.ContinueGame();
        while (runner.PendingStage == null && runner.Diagnostic == null) yield return null;
        Check(runner.Diagnostic == null, runner.Diagnostic);
        var reveal = runner.Current;
        InvalidCapture(() => catalog.Capture(runner, reveal, layout, Seeds(), Empty));
        Game.SendMessage("OnApplicationFocus", true);
        Time.timeScale = 4;
        while (runner.Current.Reason != Wait.Confirm || !Game.prormpt.isShowing)
        {
            if (runner.Diagnostic != null) throw new InvalidDataException(runner.Diagnostic);
            yield return null;
        }
        var wait = runner.Current;
        var actor = runner.ConfirmedStage;
        Check(wait.Instruction == row - 1 && wait.NextInstruction == row && actor.Speech.ActorId == "HondaL",
            "real confirmed runner instruction");
        InvalidCapture(() => catalog.Capture(runner, wait, layout, Seeds(), Empty));
        InvalidCapture(() => catalog.Capture(runner, wait, actor, Seeds(), Empty));
        while (AudioManager.instance.channels.Values.Any(c => !c.StageIdle)) yield return null;
        var panels = StageVisualPresenter.Bind(GraphicPanelManager.instance, MemoryController.instance, MaterialSwitchController.instance);
        var sound = StageAudioPresenter.Bind(AudioManager.instance);
        var image = panels.Restore(visuals);
        var music = sound.Restore(audio);
        Check(panels.TryConfirm(image, out var art), "real image confirmation");
        Check(sound.TryConfirm(music, out var mix), "real audio confirmation");
        yield return null;
        var stageState = actor.WithVisuals(art).WithAudio(mix);
        var session = VNManager.Session;
        var count = HistoryManager.instance.history.Count;
        var activeTrack = AudioManager.instance.channels[1].activeTrack;
        var oldText = Story.architect.currentText;
        var values = Seeds();
        var snapshot = catalog.Capture(runner, wait, stageState, values, Empty);
        var detached = RoundTrip(catalog, snapshot, out var data);
        Check(detached.Boundary.Current.Row == row && detached.Boundary.Next.Row == row + 1 &&
            detached.Stage.Speech.ActorId == "HondaL" && detached.Stage.Speech.Label == "Honda" &&
            !detached.Stage.Actors.Single(a => a.Id == "Yuri").Visible && detached.Stage.Visuals.Memory &&
            detached.Stage.Visuals.Panels[1].Layers.Single().Empty && detached.Stage.Audio.Tracks.Single().Channel == 1 &&
            detached.Variables["code"].Equals("007") && detached.Variables["flag"].Equals(false), "all media and typed values");
        Check(ResumeReadback.Matches(detached.Stage, out var issue), "settled bindings " + issue);
        var moving = CHARACTERS.CharacterManager.instance.GetCharacter("Asako");
        var target = moving.targetPosition;
        var offset = new Vector2(.1f, 0);
        moving.root.anchorMin += offset;
        moving.root.anchorMax += offset;
        Check(moving.targetPosition == target && !moving.isMoving &&
            !ResumeReadback.Matches(detached.Stage, out issue) && issue == "unsettled-actor",
            "correct target with stale live anchors");
        InvalidCapture(() => catalog.Capture(runner, wait, stageState, values, Empty));
        moving.MovetoPosition(target, .5f);
        Check(moving.isMoving && !ResumeReadback.Matches(detached.Stage, out _) &&
            runner.Current == wait && Game.prormpt.isShowing, "motion blocks capture only");
        Game.ConfirmAt(Story.PromptStartedAt - 1);
        Check(runner.Current == wait, "input older than the visible wait");
        while (moving.isMoving) yield return null;
        Check(ResumeReadback.Matches(detached.Stage, out _) && runner.Current == wait,
            "capture eligible again after the actual move");

        var mover = CHARACTERS.CharacterManager.instance.GetCharacter("Asako");
        var position = mover.targetPosition;
        var min = mover.root.anchorMin;
        var max = mover.root.anchorMax;
        var shift = new Vector2(.12f, -.04f);
        try
        {
            mover.root.anchorMin = min + shift;
            mover.root.anchorMax = max + shift;
            Check(mover.targetPosition == position && !mover.isMoving &&
                !ResumeReadback.Matches(detached.Stage, out issue) && issue == "unsettled-actor",
                "stale anchors despite correct target");
            InvalidCapture(() => catalog.Capture(runner, wait, stageState, values, Empty));
            mover.root.anchorMin = min;
            Check(!ResumeReadback.Matches(detached.Stage, out _), "drifted upper anchor");
            Check(runner.Current == wait && Game.prormpt.isShowing && runner.ConfirmedStage == actor,
                "skipping cache preserves playable ownership");
        }
        finally
        {
            mover.root.anchorMin = min;
            mover.root.anchorMax = max;
        }
        Check(ResumeReadback.Matches(detached.Stage, out _), "actual anchors match prefab-relative target");
        var surface = GraphicPanelManager.instance.GetPanel("Background").GetLayer(0).currentGraphic;
        var original = surface.renderer.texture;
        try
        {
            surface.renderer.texture = Resources.Load<Texture>(FilePaths.resources_backgroundImages + "Background07");
            Check(surface.renderer.texture != null && surface.renderer.texture != original &&
                !ResumeReadback.Matches(detached.Stage, out issue) && issue == "unsettled-visuals",
                "same key and wrong real texture cannot certify a stage");
            InvalidCapture(() => catalog.Capture(runner, wait, stageState, values, Empty));
            Check(ResumeMemory.TryPrepare(data, catalog, out var prepared, out _) &&
                !ResumeReadback.Matches(prepared.Stage, out _), "data validity does not prove presentation");
        }
        finally { surface.renderer.texture = original; }
        var source = activeTrack.StageSource;
        var clip = source.clip;
        try
        {
            source.clip = Resources.Load<AudioClip>(FilePaths.resources_ambience + "RainyMood");
            Check(source.clip != null && !ResumeReadback.Matches(detached.Stage, out issue) &&
                issue == "unsettled-audio", "track identity alone cannot certify the clip");
        }
        finally { source.clip = clip; }
        Check(ResumeReadback.Matches(detached.Stage, out _), "test bindings repaired");
        var reverse = values.Reverse().ToDictionary(p => p.Key, p => p.Value);
        Check(ResumeMemory.Encode(catalog.Capture(runner, wait, stageState, reverse, Empty)) == data,
            "ordinal variable ordering");
        values["flag"] = true;
        values["code"] = 7;
        InvalidCapture(() => catalog.Capture(runner, wait, stageState, values, Empty));
        Check(ResumeMemory.Encode(snapshot) == data, "detached store");

        stage = "reject";
        Refuse(catalog, data.Substring(0, 24), "truncated");
        Refuse(catalog, data.Substring(0, data.Length - 1), "truncated");
        Refuse(catalog, data.Replace("Background09", "Background07"), "corrupt");
        Refuse(catalog, Seal("null"));
        Refuse(catalog, Seal("{\"schema\":1,\"schema\":1}"));
        Refuse(catalog, Seal("{}"));
        Refuse(catalog, Seal(data.Substring(74) + "junk"));
        Refuse(new ResumeCatalog(English ? "zh-Hans" : "en", rule), data, "locale-mismatch");
        Refuse(new ResumeCatalog(Locale, rule, rule), data, "ambiguous-id");
        Change(catalog, data, d => d["schema"] = 2, "future-schema");
        Change(catalog, data, d => d["schema"] = 0, "unsupported-schema");
        Change(catalog, data, d => d["boundary"]["current"]["version"] = "unknown", "unmapped-edition");
        Change(catalog, data, d => d["boundary"]["current"]["id"] = "unknown", "unknown-id");
        Change(catalog, data, d => d["boundary"]["next"]["row"] = row + 2, "bad-wait");
        Change(catalog, data, d => d["boundary"]["current"]["part"] = 2, "bad-wait");
        Change(catalog, data, d => d["boundary"]["wait"] = "Reveal", "bad-wait");
        Change(catalog, data, d => d["variables"][0]["type"] = "int", "bad-type");
        Change(catalog, data, d => d["variables"][1]["value"] = "1");
        Change(catalog, data, d => d["variables"][0]["name"] = "flag");
        Change(catalog, data, d => d["stage"]["actors"][0]["sprites"][2] = "missing", "unknown-sprite");
        Change(catalog, data, d => d["stage"]["actors"].Single(a => (string)a["id"] == "Yuri").Remove(), "missing-actor");
        Change(catalog, data, d => d["stage"]["actors"][0]["scale"][0] = "NaN");
        Change(catalog, data, d => d["stage"]["speech"]["label"] = "HondaL", "bad-speech");
        Change(catalog, data, d => d["stage"]["panels"][1]["layers"][0].Remove(), "unknown-layer");
        Change(catalog, data, d => d["stage"]["tracks"][0]["gain"] = "9");
        Change(catalog, data, d => d["stage"]["tracks"][0]["asset"] = FilePaths.resources_music + "Missing", "unknown-track");
        Change(catalog, data, d => d["stage"]["oneShots"] = new JArray("effect"), "noncanonical");
        Change(catalog, data, d => d["callback"] = "stale", "noncanonical");
        Change(catalog, data, d => d["stage"]["memory"] = 1, "noncanonical");
        // A synthetic reviewed queue deliberately keeps a valid head while invalidating the tail.
        var tail = new[] { next, new ResumeAddress(view.Origin, Locale + ":yuri/asako/reply@1", row + 2, 2) };
        var queued = new ResumeCatalog(Locale, new ResumeRule(map, view, Wait.Confirm, 1, next, tail, Types(), layout));
        var queuedSnapshot = queued.Capture(runner, wait, stageState, Seeds(), tail);
        RoundTrip(queued, queuedSnapshot, out var queueData);
        tail[1] = next;
        InvalidCapture(() => queued.Capture(runner, wait, stageState, Seeds(), tail));
        Change(queued, queueData, d => d["boundary"]["queue"][1]["id"] = "unknown", "invalid-tail");
        Check(queuedSnapshot.Boundary.Queue[1].Row == row + 2, "independent tail");
        Check(session == VNManager.Session && runner.Current == wait && runner.ConfirmedStage == actor &&
            HistoryManager.instance.history.Count == count && Story.architect.currentText == oldText &&
            activeTrack == AudioManager.instance.channels[1].activeTrack && activeTrack.StageStarts == 1 &&
            MemoryController.instance.StageEnabled && Game.prormpt.isShowing, "unchanged live scene and owner");
        // Exercise real nonblocking movement without delaying the authored confirmation. Even if
        // the rect reaches its target this frame the coroutine can still own a pending mutation.
        mover.root.anchorMin = min + shift;
        mover.root.anchorMax = max + shift;
        mover.MovetoPosition(position, .05f);
        Check(mover.isMoving && mover.targetPosition == position && mover.root.anchorMin != min &&
            !ResumeReadback.Matches(stageState, out issue) && issue == "unsettled-actor", "movement in flight");
        mover.root.anchorMin = min;
        mover.root.anchorMax = max;
        Check(mover.isMoving && !ResumeReadback.Matches(stageState, out _), "pending ownership after convergence");
        InvalidCapture(() => catalog.Capture(runner, wait, stageState, Seeds(), Empty));
        Check(Game.prormpt.isShowing && runner.Current == wait, "motion does not block prompt");
        Game.OnUserPrompt_next();
        Check(runner.Current != wait && runner.Confirm(wait, Time.frameCount + 1) == StoryRunner.Input.Rejected,
            "immediate advance and stale input rejected");
        InvalidCapture(() => catalog.Capture(runner, wait, stageState, Seeds(), Empty));
        Check(data == ResumeMemory.Encode(detached) && data == ResumeMemory.Encode(snapshot), "old candidate after runner advance");
        Check(!Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any() && errors == 0, "no slots or runtime errors");
        stage = "complete";
    }
}

// Reuse the isolated P6 actor expectations, independently of the running command projection.
public static partial class ActorStageTrial
{
    internal static StageState ReviewedYuri(Conversation view, int index = 0)
    {
        source = view;
        return Target(index);
    }
}
#endif
