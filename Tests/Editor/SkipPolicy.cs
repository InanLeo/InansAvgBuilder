// Disposable batch Editor only. Run SkipPolicy.Begin with -prefsMissing or -prefs00 through -prefs11.
using UnityEngine.EventSystems;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using VISUALNOVEL;

[InitializeOnLoad]
public static class SkipPolicy
{
    private const string Timer = "Goldfish.SkipPolicy.Deadline";
    private static string Expected => Environment.GetCommandLineArgs().Single(x => x.StartsWith("-prefs")).Substring(6);
    private static bool English => Environment.GetCommandLineArgs().Contains("-originEnglish");
    private static bool Exercise => Environment.GetCommandLineArgs().Contains("-exerciseSkip");
    private static bool ReplayOnly => Environment.GetCommandLineArgs().Contains("-replaySkip");
    private static string Locale => English ? "en" : "zh-Hans";
    private static VN_Configuration Config => VN_Configuration.activeConfig;
    private static AutoReader Reader => game.autoReader;
    private static Button skipButton;
    private static int prompts;
    private static DialogueSegmentMap map;
    private static int Cursor => Manager.conversationProgress;
    private static bool Printing => Manager.architect.isBuilding;
    private static IEnumerator steps;
    private static int frame, checks;
    private static string stage;
    private static DialogueSystem game;
    private static ConversationManager Manager => game.conversationManager;
    private static bool Waiting => game.prormpt.isShowing && !Manager.architect.isBuilding;
    static SkipPolicy() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.productName.StartsWith("P4Mark", StringComparison.Ordinal) ||
            !Application.persistentDataPath.EndsWith("/P0Isolation/" + Application.productName) ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/" ||
            FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use an isolated Editor copy with a disposable product identity.");

        if ((Expected == "Missing") == File.Exists(VN_Configuration.filePath))
            throw new IOException("Unexpected config fixture.");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 200);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        double deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0) return;
        int result = 0;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException(stage + " cursor=" + game?.conversationManager?.conversationProgress);
            if (!EditorApplication.isPlaying || Time.frameCount < 10 || frame == Time.frameCount) return;
            frame = Time.frameCount;
            steps ??= Run();
            if (steps.MoveNext()) return;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            result = 2;
        }
        (steps as IDisposable)?.Dispose();
        SessionState.EraseFloat(Timer);
        Debug.Log($"SkipPolicy exit={result} locale={Locale} prefs={Expected} checks={checks} stage={stage}");
        EditorApplication.Exit(result);
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(stage + " " + message);
        checks++;
        Debug.Log($"SkipPolicy PASS {stage} {message}");
    }

    private static void Answer(int option)
    {
        var panel = ChoicePanel.instance;
        var layout = (VerticalLayoutGroup)new SerializedObject(panel).FindProperty("buttonLayoutGroup").objectReferenceValue;
        var buttons = layout.GetComponentsInChildren<Button>().Where(b => b.gameObject.activeInHierarchy).ToArray();
        Check(panel.isWaitingOnUserChoice && buttons.Length == 2, "waiting for manual choice");
        buttons[option].onClick.Invoke();
        Check(!panel.isWaitingOnUserChoice && panel.lastDecision.answerIndex == option, "answer " + option);
    }

    private static void Load(string name)
    {
        game.prormpt.Hide();
        game.Say(new Conversation(new List<string> { "wait(0.1)", "Load(\"" + name + "\")" }));
    }


    private static void Click(Toggle toggle)
    {
        Check(toggle.IsActive() && toggle.IsInteractable(), "active control " + toggle.name);
        ExecuteEvents.Execute(toggle.gameObject, new PointerEventData(EventSystem.current)
            { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
    }

    private static string Values(VN_Configuration value) =>
        (value.skipUnreadText ? "1" : "0") + (value.continueSkippingAfterChoice ? "1" : "0");

    private static void Apply(string value)
    {
        Config.skipUnreadText = value[0] == '1';
        Config.continueSkippingAfterChoice = value[1] == '1';
        Config.Load();
    }

    private static IEnumerable Preferences(string scene)
    {
        stage = scene;
        var page = ConfigMenu.instance;
        var unread = page.ui.skipUnreadText;
        var stop = page.ui.StopSkipBeforeChoice;
        string expected = Expected == "Missing" ? "00" : Expected;
        void Verify(string flags)
        {
            Check(Values(Config) == flags && unread.isOn == (flags[0] == '1') && stop.isOn == (flags[1] == '0'),
                "stored and displayed " + flags);
        }
        Verify(expected);
        VNMenuManager.instance.OpenConfigPage();
        float ready = Time.time + 0.6f;
        while (Time.time < ready) yield return null;
        Verify(expected);
        foreach (var toggle in new[] { unread, stop })
            Check(toggle.graphic.isActiveAndEnabled &&
                (toggle.graphic.canvasRenderer.GetAlpha() > 0.5f) == toggle.isOn, "restored checkmark alpha");
        int changes = 0;
        void Count(bool _) => changes++;
        unread.onValueChanged.AddListener(Count);
        stop.onValueChanged.AddListener(Count);
        foreach (string flags in new[] { "00", "01", "10", "11" })
        {
            int before = changes;
            Apply(flags);
            Verify(flags);
            Check(changes == before, "silent restore");
            Click(unread);
            Verify((flags[0] == '1' ? "0" : "1") + flags[1]);
            Click(unread);
            Click(stop);
            Verify(flags[0] + (flags[1] == '1' ? "0" : "1"));
            Click(stop);
            Verify(flags);
            Check(changes == before + 4, "one event per pointer click");
        }
        unread.onValueChanged.RemoveListener(Count);
        stop.onValueChanged.RemoveListener(Count);
        Apply(expected);
        Verify(expected);
        page.Close(true);
        yield return null;
    }

    private static void Restart(Conversation source, int row)
    {
        Reader.Disable();
        game.prormpt.Hide();
        Manager.StopConversation();
        source.SetProgress(row - 1);
        game.Say(source);
    }

    private static void Toggle() => skipButton.onClick.Invoke();
    private static bool Off => !Reader.isOn && !Reader.skip && game.prormpt.CanShowPrormpt;
    private static bool Seen => new ReadLedger(map).HasRead(Manager.conversation, Manager.CurrentSegment);

    private static void Refuse(string label)
    {
        int count = prompts;
        int cursor = Cursor;
        bool building = Printing;
        Toggle();
        Check(Off && Cursor == cursor && prompts == count && (building ? Printing : Waiting), "blocked " + label);
    }

    private static IEnumerable Unknown(Conversation source, int row)
    {
        Restart(source, row);
        while (!Printing) yield return null;
        Check(Manager.CurrentSegment?.Line == row && !Seen &&
            map.Resolve(Manager.conversation, Manager.CurrentSegment) == null, "unmapped row " + row);
        Refuse("unknown reveal " + row);
        while (!Waiting)
        {
            if (Printing) game.OnSystemPrompt_next();
            yield return null;
        }
        Refuse("unknown wait " + row);
    }

    private static IEnumerable Append(Conversation source)
    {
        stage = "Natasha";
        int row = English ? 36 : 35;
        var parts = DialogueParser.Parse(source.GetLines()[row - 1]).dialoguesData.segments;
        string ab = parts[0].dialogues + parts[1].dialogues;
        Config.skipUnreadText = false;
        Restart(source, row);
        while (!Waiting) yield return null;
        if (!ReplayOnly)
        {
            Check(!Seen, "fresh A");
            Refuse("initial A");
            game.OnUserPrompt_next();
            while (!Waiting || Manager.CurrentSegment?.Segment != 2) yield return null;
            Check(!Seen, "fresh B");
            game.OnSystemPrompt_next();
            while (!Waiting || Manager.CurrentSegment?.Segment != 3) yield return null;
            game.OnUserPrompt_next();
            while (Cursor == row - 1) yield return null;
            while (!Waiting) yield return null;
            Restart(source, row);
            while (!Waiting) yield return null;
        }

        Check(Seen && Manager.CurrentSegment?.Segment == 1, "read A");
        int count = prompts;
        Toggle();
        while (Manager.CurrentSegment?.Segment != 2 || !Printing) yield return null;
        yield return null;
        Check(Off && Printing && !Seen && prompts == count + 1, "unread B not force completed");
        while (!Waiting) yield return null;
        float until = Time.time + 0.15f;
        while (Time.time < until) yield return null;
        Check(Cursor == row - 1 && Manager.CurrentSegment?.Segment == 2 && game.prormpt.isShowing &&
            Manager.architect.currentText == ab && Manager.PendingSegment?.Segment == 3 &&
            prompts == count + 1, "A retained, B intact, C pending");
        Debug.Log($"SkipBoundary {Locale} row={row} cursor={Cursor} part=2 length={ab.Length} prompts={prompts-count}");
        Refuse("already visible B");
        Config.skipUnreadText = true;
        Toggle();
        while (Manager.CurrentSegment?.Segment != 3) yield return null;
        Reader.Disable();
        Check(Seen, "read C");
        Config.skipUnreadText = false;
        Restart(source, row);
        while (!Printing) yield return null;
        Toggle();
        while (!Waiting || Manager.CurrentSegment?.Segment != 2) yield return null;
        Check(Off && !Seen && Manager.architect.currentText == ab, "forced B did not earn credit");
        Refuse("replayed B");

        if (ReplayOnly) yield break;
        Restart(source, row);
        while (!Printing) yield return null;
        Toggle();
        Check(Reader.isOn && Reader.skip, "fast delay active");
        game.prormpt.Hide();
        Manager.StopConversation();
        source.SetProgress(11);
        game.Say(source);
        count = prompts;
        while (!Waiting) yield return null;
        Check(Off && prompts == count && Manager.CurrentSegment?.Line == 12, "new presentation cancels stale advance");

        Restart(source, 12);
        while (!Printing) yield return null;
        Config.skipUnreadText = true;
        Toggle();
        Config.skipUnreadText = false;
        count = prompts;
        while (!Waiting || Reader.isOn) yield return null;
        Check(Off && !Seen && prompts == count && Manager.CurrentSegment?.Line == 12, "policy rechecked at delay end");
    }

    // Keep the mixed-read fixtures entirely in memory. The production map still validates every edition.
    private sealed class Fixtures : ResourcesAPI, IDisposable
    {
        internal readonly Dictionary<string, TextAsset> Files = new();
        internal const string Choice = "PolicyChoice", Input = "PolicyInput";
        private const string First = "narrator \"A{a}B\"\n";

        internal Fixtures()
        {
            string manifest = Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text;
            foreach (string key in new[] { Choice, Input })
            {
                string body = First + (key == Choice ?
                    "choice \"Pick\"\n{\n-one\nnarrator \"Same\"\n-two\nnarrator \"Same\"\n}\nnarrator \"Return\"" :
                    "input \"Name\"\nnarrator \"Return\"");
                var original = new TextAsset(body) { name = key };
                string path = "Dialogue Files/" + key;
                Files.Add(path, original);
                var asset = original;
                if (English)
                {
                    path += "_eng";
                    asset = new TextAsset(body) { name = key + "_eng" };
                    Files.Add(path, asset);
                }
                string prefix = key == Choice ? "probe/choice/" : "probe/input/";
                manifest += $"\n{path}|{Locale}|{DialogueSegmentMap.Version(asset)}\n" +
                    $"1|1|root|{prefix}a@1\n1|2|root|{prefix}b@1\n";
                if (key == Choice)
                    manifest += "5|1|Choice0@2>9|probe/choice/first@1\n7|1|Choice1@2>9|probe/choice/second@1\n";
            }
            Files.Add(DialogueSegmentMap.Resource, new TextAsset(manifest));
        }

        protected override UnityEngine.Object Load(string path, Type type) =>
            type == typeof(TextAsset) && Files.TryGetValue(path, out var file) ? file : base.Load(path, type);

        public void Dispose()
        {
            ResourcesAPI.overrideAPI = null;
            foreach (var file in Files.Values) UnityEngine.Object.DestroyImmediate(file);
        }
    }

    private static IEnumerable Panels(bool choice)
    {
        stage = choice ? "choice" : "input";
        string resource = choice ? Fixtures.Choice : Fixtures.Input;
        bool Open() => choice ? ChoicePanel.instance.isWaitingOnUserChoice : InputPanel.instance.isWaitingOnUserInput;
        Config.skipUnreadText = false;
        Load(resource);
        while (!Waiting) yield return null;
        var source = Manager.conversation;
        string prefix = Locale + (choice ? ":probe/choice/" : ":probe/input/");
        string ledger = Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat");
        string[] Keys() => File.ReadAllLines(ledger).Where(x => x.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        Check(Manager.architect.currentText == "A" && Manager.PendingSegment?.Segment == 2 &&
            map.Resolve(source, Manager.CurrentSegment).Single() == prefix + "a@1" &&
            map.Resolve(source, Manager.PendingSegment).Single() == prefix + "b@1", "independent current and pending units");
        if (!ReplayOnly)
        {
            Check(!Seen && Keys().Length == 0, "first visit in this locale");
            game.OnUserPrompt_next();
            while (!Waiting || Manager.CurrentSegment?.Segment != 2) yield return null;
            Check(!Seen && Keys().SequenceEqual(new[] { prefix + "a@1" }), "A only before interruption");
            yield break;
        }

        Check(Seen && Keys().SequenceEqual(new[] { prefix + "a@1" }), "cold A only");
        byte[] before = File.ReadAllBytes(ledger);
        Toggle();
        while (!Waiting || Manager.CurrentSegment?.Segment != 2) yield return null;
        Check(Off && !Seen && Manager.architect.currentText == "AB" && !Open(), "mixed wait on B");
        Apply("10");
        Restart(source, 1);
        while (!Waiting) yield return null;
        Toggle();
        while (!Open()) yield return null;
        float deadline = Time.time + 0.2f;
        while (Time.time < deadline) yield return null;
        Check(Reader.skip && Open() && before.SequenceEqual(File.ReadAllBytes(ledger)),
            "fast unread B reaches a manual panel without credit");
        if (choice) Answer(1);
        else Submit();
        Reader.Disable();
        while (!Waiting) yield return null;
        Apply("00");
        Restart(source, 1);
        while (!Waiting) yield return null;
        Toggle();
        while (!Waiting || Manager.CurrentSegment?.Segment != 2) yield return null;
        Check(Off && !Seen && Manager.architect.currentText == "AB" && before.SequenceEqual(File.ReadAllBytes(ledger)),
            "forced B still unread before deliberate confirmation");
        game.OnUserPrompt_next();
        while (!Open()) yield return null;
        for (int i = 0; i < 5; i++) yield return null;
        Check(Keys().SequenceEqual(new[] { prefix + "a@1", prefix + "b@1" }), "manual B recorded once");
        if (choice) Answer(0);
        else Submit();
        while (!Waiting) yield return null;
        if (choice)
        {
            Check(!Seen && Manager.CurrentSegment?.Line == 5, "unread first answer");
            game.OnUserPrompt_next();
            while (!Waiting || Manager.CurrentSegment?.Line != 9) yield return null;
        }

        foreach (string flags in new[] { "00", "01", "10", "11" })
        {
            Apply(flags);
            Restart(source, 1);
            while (!Waiting) yield return null;
            Toggle();
            while (!Open()) yield return null;
            float until = Time.time + 0.2f;
            int count = prompts;
            while (Time.time < until) yield return null;
            Check(Open() && Reader.isOn && Reader.skip && count == prompts, "manual panel " + flags);
            Toggle();
            Check(Open() && count == prompts, "toggle cannot submit");
            if (!choice)
            {
                Submit();
                while (Open()) yield return null;
                Check(InputPanel.instance.lastInput == "Fixture", "explicit text accepted");
                Reader.Disable();
                while (!Waiting) yield return null;
                continue;
            }

            Answer(1);
            while (Manager.CurrentSegment?.Line != 7) yield return null;
            if (flags == "11")
            {
                Check(Reader.isOn && Reader.skip && !Seen, "continue through unread answer when enabled");
                while (Manager.CurrentSegment?.Line != 9) yield return null;
                Reader.Disable();
            }
            else
            {
                while (!Waiting) yield return null;
                Check(Off && Manager.CurrentSegment?.Line == 7 && !Seen, "manual branch stop " + flags);
            }
        }

        if (!choice) yield break;
        Apply("01");
        Restart(source, 1);
        while (!Waiting) yield return null;
        Toggle();
        while (!Open()) yield return null;
        for (int i = 0; i < 5; i++) yield return null;
        Answer(0);
        while (Manager.CurrentSegment?.Line != 5) yield return null;
        Check(Seen && Reader.isOn && Reader.skip, "resume on previously read answer");
        while (!Waiting || Manager.CurrentSegment?.Line != 9) yield return null;
        Check(Off && !Seen && Manager.architect.currentText == "Return", "stop on unknown return");
    }

    private static void Submit()
    {
        var serialized = new SerializedObject(InputPanel.instance);
        var field = (TMPro.TMP_InputField)serialized.FindProperty("inputField").objectReferenceValue;
        var button = (Button)serialized.FindProperty("accpectButton").objectReferenceValue;
        Check(field.text.Length == 0 && InputPanel.instance.isWaitingOnUserInput, "no automatic text");
        field.text = "Fixture";
        button.onClick.Invoke();
        Check(!InputPanel.instance.isWaitingOnUserInput, "manual text submit");
    }

    private static IEnumerator Run()
    {
        stage = "preferences";
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        foreach (var step in Preferences("Main Menu")) yield return step;
        MainMenu.instance.ClickStartNewGame();
        while ((game = DialogueSystem.instance) == null || !Waiting) yield return null;
        game.SendMessage("OnApplicationFocus", true);
        foreach (var step in Preferences("Game Scene")) yield return step;
        yield return null;
        skipButton = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i =>
                b.onClick.GetPersistentTarget(i) == Reader && b.onClick.GetPersistentMethodName(i) == "Toggle_Skip"));
        game.onUserPrompt_Next += () => prompts++;

        if (Exercise || ReplayOnly)
        {
            if (ResourcesAPI.overrideAPI != null) throw new InvalidOperationException("Existing provider");
            using var fixtures = new Fixtures();
            ResourcesAPI.overrideAPI = fixtures;
            Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
                Resources.Load<TextAsset>, out map, out int error), "fixture map row " + error);
            var yuri = Manager.conversation;
            stage = "entry";
            Config.skipUnreadText = false;
            Refuse("opening at rest");
            Restart(yuri, 3);
            while (!Printing) yield return null;
            Refuse("opening while typing");
            while (!Waiting) yield return null;
            Config.skipUnreadText = true;
            Toggle();
            while (Cursor != 6) yield return null;
            Reader.Disable();
            Config.skipUnreadText = false;
            Restart(yuri, 3);
            while (!Waiting) yield return null;
            Check(!Seen, "forced opening unread on replay");
            Refuse("forced opening");

            Restart(yuri, 8);
            while (!Manager.isWaitingOnAutuTimer) yield return null;
            int count = prompts;
            Toggle();
            Check(Off && prompts == count, "unbound timed prefix");
            while (!Waiting) yield return null;
            Check(Manager.CurrentSegment?.Segment == 2 && !Seen, "natural timed tail");
            Refuse("timed tail");

            if (Exercise)
            {
                stage = "authored quick";
                Restart(yuri, 28);
                while (!Waiting) yield return null;
                game.OnUserPrompt_next();
                while (Cursor != 30 || !Waiting) yield return null;
                foreach (bool force in new[] { false, true })
                {
                    Config.skipUnreadText = force;
                    Restart(yuri, 28);
                    while (!Waiting) yield return null;
                    // English ends on an empty speed reset. Its wait must stay uncredited.
                    Check(Seen == !English, "localized lead-in " + Locale);
                    if (English && !force)
                    {
                        Refuse("unbound speed reset");
                        game.OnUserPrompt_next();
                    }
                    else Toggle();
                    while (Cursor != 29) yield return null;
                    float start = Time.time;
                    Check(Reader.isOn && Reader.skip == force, "quick mode " + force);
                    while (Cursor == 29) yield return null;
                    float elapsed = Time.time - start;
                    Check(Off && (force ? elapsed >= 0.04f && elapsed < 0.12f : elapsed >= 0.48f),
                        $"one shot {force} elapsed={elapsed:F3}");
                    while (!Waiting) yield return null;
                    Check(Cursor == 30, "next line manual");
                }
                Config.skipUnreadText = false;
            }
            if (English && Exercise)
            {
                foreach (var step in Unknown(yuri, 257)) yield return step;
                Load("Tsumugi Dream DEMO");
                while (!Waiting) yield return null;
                foreach (var step in Unknown(Manager.conversation, 277)) yield return step;
                Load("Honda event DEMO");
                while (!Waiting) yield return null;
                foreach (var step in Unknown(Manager.conversation, 8)) yield return step;
            }
            Load("Natasha Dream DEMO");
            while (!Waiting) yield return null;
            var natasha = Manager.conversation;
            if (English && Exercise)
                foreach (int row in new[] { 27, 28 })
                    foreach (var step in Unknown(natasha, row)) yield return step;
            foreach (var step in Append(natasha)) yield return step;

            foreach (var step in Panels(true)) yield return step;
            foreach (var step in Panels(false)) yield return step;
            if (ReplayOnly)
            {
                stage = "wrong edition";
                Config.skipUnreadText = false;
                string path = "Dialogue Files/" + Fixtures.Choice + (English ? "_eng" : "");
                var previous = fixtures.Files[path];
                fixtures.Files[path] = new TextAsset(previous.text + "\n") { name = previous.name };
                UnityEngine.Object.DestroyImmediate(previous);
                Load(Fixtures.Choice);
                while (!Waiting) yield return null;
                Check(Manager.CurrentSegment.HasValue && !Seen, "version mismatch on previously read A");
                Refuse("stale map");
            }
            stage = "history";
            Restart(natasha, 12);
            while (!Printing) yield return null;
            Config.skipUnreadText = true;
            Toggle();
            Check(Reader.skip && Reader.isOn, "skip before review");
            HistoryManager.instance.GoBack();
            Check(!HistoryManager.instance.isViewHistory, "no review before a stable prompt");
            while (!Waiting) yield return null;
            Check(Reader.skip && Reader.isOn, "skip still active at review boundary");
            HistoryManager.instance.GoBack();
            Check(HistoryManager.instance.isViewHistory && Off, "history cancels active Skip");
            Toggle();
            Check(Off, "no Skip in history");
            game.OnSystemPrompt_next();
            yield return null;
            Check(!HistoryManager.instance.isViewHistory && Off, "return without resuming Skip");
        }

        stage = "persist";
        string next = Expected switch { "Missing" => "01", "01" => "10", "10" => "11", _ => "00" };
        var menu = ConfigMenu.instance;
        VNMenuManager.instance.OpenConfigPage();
        float ready = Time.time + 0.6f;
        while (Time.time < ready) yield return null;
        Apply("00");
        if (next[0] == '1') Click(menu.ui.skipUnreadText);
        if (next[1] == '1') Click(menu.ui.StopSkipBeforeChoice);
        Config.Save();
        Check(Values(JsonUtility.FromJson<VN_Configuration>(File.ReadAllText(VN_Configuration.filePath))) == next,
            "saved " + next);
    }
}
