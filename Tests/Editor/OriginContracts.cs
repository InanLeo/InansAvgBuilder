// Isolated batch Editor only. -originEnglish changes locale. -chapterRead requires fresh chapter keys.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using VISUALNOVEL;

[InitializeOnLoad]
public static class OriginContracts
{
    private const string Timer = "Goldfish.OriginContracts.Deadline";
    private const string Folder = "Dialogue Files/";
    private const string Nested = "P4OriginNested";
    private static readonly string[] Chapters = { "Yuri event DEMO", "Tsumugi Dream DEMO", "Honda event DEMO", "Natasha Dream DEMO" };
    private static readonly bool English = Environment.GetCommandLineArgs().Contains("-originEnglish");
    private static readonly bool RecordEntries = Environment.GetCommandLineArgs().Contains("-chapterRead");
    private static readonly bool Replay = Environment.GetCommandLineArgs().Contains("-routeReplay");
    private static readonly bool RouteRead = Replay || Environment.GetCommandLineArgs().Contains("-routeRead");
    private static string Locale => English ? "en" : "zh-Hans";
    private static string Key(string name) => Folder + name + (English ? "_eng" : "");
    private static IEnumerator steps;
    private static int frame, checks;
    private static string stage;
    private static DialogueSystem game;
    private static ConversationManager Manager => game.conversationManager;
    private static bool Waiting => game.prormpt.isShowing && !Manager.architect.isBuilding;
    private static TextAsset synthetic;
    private static DialogueSegmentMap map;

    static OriginContracts() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.persistentDataPath.EndsWith("/P0Isolation/" + Application.productName) ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/" ||
            FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use an isolated Editor copy with a disposable product identity.");

        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 150);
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
        Debug.Log($"P4g exit={result} locale={Locale} checks={checks} stage={stage}");
        EditorApplication.Exit(result);
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(stage + " " + message);
        checks++;
        Debug.Log($"P4g PASS {stage} {message}");
    }

    private static void Observe(string chapter, int row, int part, string path = "", string unit = null)
    {
        var asset = Resources.Load<TextAsset>(Key(chapter));
        string raw = asset.text.Replace("\r\n", "\n").Split('\n')[row - 1];
        var speech = DialogueParser.Parse(raw).dialoguesData;
        string text = string.Concat(speech.segments.Take(part).Select(s => TagManager.Inject(s.dialogues)));
        if (Manager.conversation.CurrentLine() != raw || Manager.architect.currentText != text)
            Debug.Log($"P4mismatch cursor={Manager.conversationProgress} count={Manager.conversation.Count} raw={Manager.conversation.CurrentLine() == raw} target={text.Length} actual={Manager.architect.currentText.Length} found={Array.IndexOf(asset.text.Replace("\r\n", "\n").Split('\n'), Manager.conversation.CurrentLine()) + 1}");
        Check(Waiting && Manager.conversation.CurrentLine() == raw && Manager.architect.currentText == text,
            $"speech {chapter} {row}.{part}");
        Debug.Log($"P4route {Locale} {chapter} {row}.{part} cursor={Manager.conversationProgress} depth={Manager.GetConversationQueue().Length}");
        var current = Manager.CurrentSegment.Value;
        var origin = current.Origin;
        using (var sha = SHA256.Create())
            Check(current.Line == row && current.Segment == part && origin.ResourceKey == Key(chapter) &&
                origin.Locale == Locale && origin.Version == BitConverter.ToString(sha.ComputeHash(asset.bytes)).Replace("-", "") &&
                origin == Manager.conversation.Origin, "resolved source and version");
        var route = new List<string>();
        for (var p = origin; p.Parent != null; p = p.Parent)
            route.Add($"{p.Branch}{p.ChoiceIndex}@{p.BranchLine}>{p.ReturnLine}");
        Check(string.Join("/", route) == path, "branch and return " + string.Join("/", route));
        var resolved = map.Resolve(Manager.conversation, current);
        Check(unit == null ? resolved == null : resolved?.Single() == Locale + ":" + unit,
            $"binding {chapter} {row}.{part} {unit ?? "unknown"}");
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

    private sealed class Provider : ResourcesAPI
    {
        protected override UnityEngine.Object Load(string path, Type type) =>
            path == Folder + Nested && type == typeof(TextAsset) ? synthetic : base.Load(path, type);
    }

    // Observe the exact frame of the assignment without replacing the backing value.
    private sealed class Reward : VariableStore.Variable
    {
        public readonly VariableStore.Variable Original;
        public Conversation Writer;
        public Reward(VariableStore.Variable original) => Original = original;
        public override object Get() => Original.Get();
        public override void Set(object value)
        {
            Writer = Manager.conversation;
            Original.Set(value);
        }
    }

    // Load2 does not initialize the operands of its comparison exercises. Seed this disposable session only.
    private static IEnumerator Comparisons(bool alternate)
    {
        stage = "comparisons " + alternate;
        var created = new List<string>();
        void Bind<T>(string name, T value)
        {
            Check(VariableStore.CreateVariable(name, value), "seed " + name);
            created.Add(name);
        }
        try
        {
            Bind("boolTrue", true);
            Bind("boolFalse", alternate);
            Bind("numberOne", alternate ? 2d : 1d);
            Bind("numberTwo", 2d);
            Bind("numberThree", alternate ? 1d : 3d);
            Bind("numberFive", alternate ? 0d : 5d);
            Bind("stringOne", "Hello");
            Bind("stringHello", alternate ? "Other" : "Hello");
            Bind("stringTwo", alternate ? "Hello" : "Other");

            const string chapter = "testing/Load2";
            var rows = alternate ? new[] { 31,44,53,62,67,80,83,86,99,102,104,107,110,113,115,122,125,132,141,146 } :
                new[] { 35,40,49,58,67,76,83,90,95,102,104,107,110,113,115,118,125,128,137,146 };
            int[] headers = { 29,38,47,56,65,74,84,93,116,126,135 };
            var expected = Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text.Split('\n')
                .Where(line => line.Contains("|flowers/speech/")).Select(line => line.TrimEnd().Split('|'))
                .ToDictionary(fields => int.Parse(fields[0]), fields => fields[3]);
            foreach (int row in rows)
            {
                game.OnSystemPrompt_next();
                yield return null;
                while (!Waiting)
                {
                    if (Manager.architect.isBuilding) game.OnSystemPrompt_next();
                    yield return null;
                }
                int header = headers.SingleOrDefault(h => row == h + 2 || row == h + 6);
                string path = header == 0 ? "" : (row == header + 2 ? "If" : "Else") + "@" + header + ">" + (header + 8);
                string id = row is 83 or 102 or 115 or 125 or 146 ? null : expected[row];
                Observe(chapter, row, 1, path, id);
                Check(Manager.GetConversationQueue().Length == (header == 0 ? 1 : 2), "expected queue depth");
                if (alternate && row == 86)
                    Check(VariableStore.TrySetValue("boolTrue", false) && VariableStore.TrySetValue("boolFalse", false),
                        "exercise false OR");
                if (alternate && row == 115)
                    Check(VariableStore.TrySetValue("boolFalse", true), "exercise false negation");
            }
        }
        finally
        {
            foreach (string name in created) VariableStore.RemoveVariable(name);
        }
    }

    private static IEnumerator Run()
    {
        stage = "mapping";
        var manifest = Resources.Load<TextAsset>(DialogueSegmentMap.Resource);
        Check(DialogueSegmentMap.TryCreate(manifest.text, Resources.Load<TextAsset>, out map, out int errorRow)
            && map.Count >= 1117, "partial manifest, error row " + errorRow);
        Check(EditorApplication.ExecuteMenuItem("金鱼综合征/校验对白片段映射"), "validator entry");
        stage = "opening";
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        MainMenu.instance.ClickStartNewGame();
        while ((game = DialogueSystem.instance) == null || !Waiting) yield return null;
        Observe(Chapters[0], 3, 1, unit: "yuri/opening/late@1");
        var opening = Manager.CurrentSegment;
        var first = Manager.conversation;
        var encode = typeof(VNGameSave).GetMethod("GetConversationData", BindingFlags.NonPublic | BindingFlags.Instance);
        var decode = typeof(VNGameSave).GetMethod("ReadConversation", BindingFlags.NonPublic | BindingFlags.Static);
        var saved = ((string[])encode.Invoke(new VNGameSave(), null)).Single();
        var restored = (Conversation)decode.Invoke(null, new object[] { saved });
        Check(saved == JsonUtility.ToJson(new VN_ConversationData { conversation = first.GetLines(), progress = 2 }) &&
            restored.CurrentLine() == first.CurrentLine() && first.file == "", "unchanged inline save and restore");
        Check(restored.Origin == null, "legacy inline has no origin");
        var compressed = new VN_ConversationdataCompressed {
            fileName = Folder + Chapters[0], startIndex = 2, endIndex = 2, Compressedprogress = 0
        };
        var ranged = (Conversation)decode.Invoke(null, new object[] { JsonUtility.ToJson(compressed) });
        Check(ranged.CurrentLine() == first.CurrentLine() && ranged.Origin == null,
            "unversioned range has no origin even with matching text");
        game.OnSystemPrompt_next();
        yield return null;
        while (!Waiting || Manager.conversationProgress != 6) yield return null;
        Observe(Chapters[0], 7, 1, unit: "yuri/opening/greeting@1");
        game.OnSystemPrompt_next();
        while (!Manager.isWaitingOnAutuTimer) yield return null;
        float start = Time.time;
        Check(Manager.PendingSegment?.Line == 8 && Manager.PendingSegment?.Segment == 2 &&
            Manager.CurrentSegment?.Segment == 1, "timed append pending");
        while (Manager.isWaitingOnAutuTimer) yield return null;
        float delay = Time.time - start;
        Debug.Log($"P4time {Locale} append={delay:F3}");
        Check(Mathf.Abs(delay - 0.5f) < 0.12f, "authored append timing");
        while (!Waiting) yield return null;
        Observe(Chapters[0], 8, 2, unit: "yuri/opening/salesman@1");

        stage = "Yuri coverage";
        string repeated = null;
        foreach (var sample in new (int row, int part, string id)[]
        {
            (9, 1, English ? "u053185b01e6e51da" : "u8b213670e12a4da5"),
            (16, 3, null), // Empty speed reset after the last spoken part.
            (19, 1, English ? "uc1f9d578d361bc0d" : "u46468c11ccf89601"),
            (21, 1, English ? "uc84e2bed88ca1b84" : "u829e195584456895"),
            (30, 1, null), // Reserved for authored quick-read review.
            (110, English ? 1 : 2, English ? "u2627ed7018fcee84" : "ued9aa38236282057"),
            (257, 1, English ? null : "u0447a1adb994c955"),
            (445, English ? 1 : 2, English ? "u9aea7ba4e02c1807" : "u44f0dde813f5f3e2")
        })
        {
            game.prormpt.Hide();
            Manager.StopConversation();
            first.SetProgress(sample.row - 1);
            game.Say(first);
            while (!Waiting) yield return null;
            Observe(Chapters[0], sample.row, sample.part,
                unit: sample.id == null ? null : "yuri/speech/" + sample.id + "@1");
            if (sample.row == 19) repeated = Manager.architect.currentText;
            if (sample.row == 21) Check(repeated == Manager.architect.currentText, "same visible answer, separate keys");
        }

        for (int i = 1; i < Chapters.Length; i++)
        {
            stage = Chapters[i];
            var previous = Manager.conversation;
            Check(previous.GetLines().Last().Contains("Load("), "authored exit");
            float settle = Time.time + 2f;
            while (Time.time < settle) yield return null;
            game.prormpt.Hide();
            Manager.StopConversation();
            // Let StartCoroutine publish its handle before synchronous Load replaces the queue.
            game.Say(new Conversation(new List<string> { "wait(0.1)", previous.GetLines().Last() }));
            while (Manager.conversation == previous || Manager.conversation == null || Manager.conversationProgress < 2 || !Waiting) yield return null;
            if (i == 3)
            {
                Observe(Chapters[i], 12, 1, unit: English ? "natasha/speech/u02b0cc5a5d4488ac@1" :
                    "natasha/speech/u7b8a721a11fc7497@1");
                continue;
            }

            bool dream = i == 1;
            string prefix = dream ? "tsumugi/speech/" : "honda/speech/";
            string entry = dream ? (English ? "u0553b0cf3369a7ee" : "ucdab6364ba9b1210") :
                (English ? "u8d08e04d56c112da" : "u3561eb1f2cd27703");
            entry = prefix + entry + "@1";
            var active = Manager.conversation;
            Observe(Chapters[i], 3, 1, unit: entry);
            if (RecordEntries)
            {
                game.SendMessage("OnApplicationFocus", true);
                yield return null;
                Check(!new ReadLedger(map).HasRead(active, Manager.CurrentSegment), "natural reveal still unread");
                game.OnUserPrompt_next();
                while (Manager.conversationProgress != 4 || !Waiting) yield return null;
                string second = dream ? (English ? "u25865e7825dc9c98" : "uc94e53c092721ee2") :
                    (English ? "u432d74bc4d27348d" : "u41c1eb4bb63bfebb");
                Observe(Chapters[i], 5, 1, unit: prefix + second + "@1");
                string path = Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat");
                Check(File.ReadAllLines(path).Contains(Locale + ":" + entry) &&
                    !new ReadLedger(map).HasRead(active, Manager.CurrentSegment), "manual advance credited only the entry");
            }

            var samples = dream ? new (int row, int part, string id)[]
            {
                (24, 3, English ? null : "u3e40984343cb987c"),
                (277, 1, English ? null : "uda378cc5761fde80")
            } : new (int row, int part, string id)[]
            {
                (8, 1, English ? null : "ua7d5f76b9a32ea91"),
                (72, 1, English ? "u4aaf4f4531ae9ca5" : "u220175ee3a483066"),
                (334, 2, English ? "u30a72a73cfeba781" : "u38fe0da1683ae1bd")
            };
            string pause = null;
            foreach (var sample in samples)
            {
                game.prormpt.Hide();
                Manager.StopConversation();
                active.SetProgress(sample.row - 1);
                game.Say(active);
                while (!Waiting) yield return null;
                Observe(Chapters[i], sample.row, sample.part, unit: sample.id == null ? null : prefix + sample.id + "@1");
                if (sample.row == 72) pause = Manager.architect.currentText;
                if (sample.row == 334) Check(pause == Manager.architect.currentText, "repeated pause has distinct units");
                if (English && (sample.row == 277 || sample.row == 8))
                {
                    string inner = dream ? "Hagoromo" : "Revive the Honda family";
                    Check(active.CurrentLine().Contains(inner) && !Manager.architect.currentText.Contains(inner),
                        "legacy inner quote truncates display, left unbound");
                }
            }
        }

        var natasha = Manager.conversation;
        if (RouteRead)
        {
            stage = "append replay";
            game.SendMessage("OnApplicationFocus", true);
            yield return null;
            int row = English ? 36 : 35;
            string[] ids = English ? new[] { "u8b2ecae9aee137e4", "u121e383425acaddc", "ube58a2b10b47051d" } :
                new[] { "u3407da30b3c66026", "uabe8a1d6da6d90a8", "ud7db904381b69a12" };
            for (int pass = 0; pass < 2; pass++)
            {
                game.prormpt.Hide();
                Manager.StopConversation();
                natasha.SetProgress(row - 1);
                game.Say(natasha);
                for (int part = 1; part <= 3; part++)
                {
                    while (!Waiting || Manager.CurrentSegment?.Segment != part) yield return null;
                    Observe(Chapters[3], row, part, unit: "natasha/speech/" + ids[part - 1] + "@1");
                    bool seen = part == 1 && (pass == 1 || Replay);
                    Check(new ReadLedger(map).HasRead(natasha, Manager.CurrentSegment) == seen,
                        "disk read state at pass " + pass + " part " + part);
                    if (part == 3) break;
                    Check(Manager.PendingSegment?.Segment == part + 1, "next part pending");
                    if (part == 1 && pass == 0 && !Replay) game.OnUserPrompt_next();
                    else game.OnSystemPrompt_next();
                    yield return null;
                }
            }
        }

        stage = "offset";
        int seat = English ? 356 : 360;
        foreach (int sourceRow in English ? new[] { 27, 28, 64, seat, seat + 1, 360 } :
            new[] { 27, 64, seat, seat + 1, 364 })
        {
            game.prormpt.Hide();
            Manager.StopConversation();
            natasha.SetProgress(sourceRow - 1);
            game.Say(natasha);
            int part = sourceRow == 64 ? (English ? 7 : 6) : 1;
            for (int next = 2; next <= part; next++)
            {
                while (!Manager.isWaitingOnAutuTimer || Manager.PendingSegment?.Segment != next) yield return null;
                Check(Manager.CurrentSegment?.Segment == next - 1 &&
                    map.Resolve(natasha, Manager.CurrentSegment) == null, "timed part has no credit");
                float began = Time.time;
                while (Manager.isWaitingOnAutuTimer) yield return null;
                Check(Mathf.Abs(Time.time - began - 0.8f) < 0.12f, "authored 0.8 second wait");
            }
            while (!Waiting) yield return null;
            string unit = sourceRow == seat ? "natasha/room/seat@1" :
                sourceRow == seat + 1 ? "natasha/room/draft@1" :
                sourceRow == 27 ? (English ? null : "natasha/speech/uecf08ab577e7a4f6@1") :
                sourceRow == 28 ? null :
                sourceRow == 64 ? (English ? "natasha/speech/u28ae86d08027002d@1" : "natasha/speech/u615bcbe7e40a250f@1") :
                English ? "natasha/speech/u4ce0c2f853277089@1" : "natasha/speech/ufdbbc64211c22093@1";
            Observe(Chapters[3], sourceRow, part, unit: unit);
        }

        stage = "reload";
        game.prormpt.Hide();
        game.Say(restored);
        while (!Waiting) yield return null;
        Check(Manager.architect.currentText == DialogueParser.Parse(first.GetLines()[2]).dialoguesData.rawData,
            "restored visible opening");
        Check(!Manager.CurrentSegment.HasValue && !Manager.PendingSegment.HasValue, "no stale origin on restore");
        Check(map.Resolve(restored, Manager.CurrentSegment) == null && map.Resolve(restored, opening) == null,
            "legacy and stale observations unresolved");
        first.GetLines().Insert(0, "inserted");
        Check(first.Origin == null, "mutated source rejected");
        if (English) yield break;

        for (int option = 0; option < 2; option++)
        {
            stage = "flowers" + option;
            const string flowers = "testing/Load2";
            Load(flowers);
            while (!Waiting) yield return null;
            Observe(flowers, 5, 1, unit: "flowers/speech/ufc27a275faaebb41@1");
            game.OnSystemPrompt_next();
            while (!ChoicePanel.instance.isWaitingOnUserChoice) yield return null;
            for (int t = 0; t < 4; t++) yield return null;
            var variables = VariableStore.GetDatabase(option == 0 ? "Raelin" : "Stella").Variables;
            var reward = new Reward(variables["love"]);
            variables["love"] = reward;
            try
            {
                Answer(option);
                while (!Waiting || Manager.GetConversationQueue().Length != 2) yield return null;
            }
            finally { variables["love"] = reward.Original; }
            var arm = reward.Writer.Origin;
            Check(arm.Branch == DialogueOrigin.Route.Choice && arm.ChoiceIndex == option &&
                arm.BranchLine == 10 && arm.SourceLine(0) == (option == 0 ? 13 : 15) &&
                arm.ReturnLine == 17 && arm.Parent == Manager.conversation.Origin.Parent, "choice assignment source");
            Observe(flowers, option == 0 ? 20 : 24, 1, option == 0 ? "If@18>26" : "Else@18>26",
                option == 0 ? "flowers/higher-raelin/result@1" : "flowers/higher-stella/result@1");
            Check(VariableStore.TryGetValue("Raelin.love", out var r) && Convert.ToInt32(r) == (option == 0 ? 42 : 32) &&
                VariableStore.TryGetValue("Stella.love", out var s) && Convert.ToInt32(s) == (option == 0 ? 27 : 37),
                "single reward");
            var outcome = Manager.conversation;
            var observed = Manager.CurrentSegment;
            if (RouteRead)
            {
                game.SendMessage("OnApplicationFocus", true);
                yield return null;
                Check(new ReadLedger(map).HasRead(outcome, observed) == Replay, "independent outcome before confirm");
            }
            if (RouteRead && !Replay) game.OnUserPrompt_next();
            else game.OnSystemPrompt_next();
            while (!Waiting || Manager.GetConversationQueue().Length != 1) yield return null;
            Observe(flowers, 28, 1);
            if (RouteRead)
            {
                string unit = option == 0 ? "flowers/higher-raelin/result@1" : "flowers/higher-stella/result@1";
                string path = Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat");
                Check(File.ReadAllLines(path).Contains(Locale + ":" + unit), "persisted after branch return");
                var comparisons = Comparisons(option == 1);
                try { while (comparisons.MoveNext()) yield return comparisons.Current; }
                finally { (comparisons as IDisposable)?.Dispose(); }
            }
        }

        stage = "nested";
        if (ResourcesAPI.overrideAPI != null) throw new InvalidOperationException("Existing resource provider");
        synthetic = new TextAsset(string.Join("\n", new[] {
            "choice \"outer\"", "{", "-path", "choice \"nested\"", "{", "-inside",
            "if ($p4Number > 0)", "{", "narrator \"same\"", "}", "else", "{", "narrator \"same\"", "}", "innerReturn",
            "-alternate", "other", "}", "outerReturn", "-outside", "outside", "}", "rootReturn"
        })) { name = Nested };
        ResourcesAPI.overrideAPI = new Provider();
        try
        {
            Check(VariableStore.CreateVariable("p4Number", 42), "fixture variable");
            foreach (bool positive in new[] { true, false })
            {
                VariableStore.TrySetValue("p4Number", positive ? 42 : 0);
                Load(Nested);
                for (int i = 0; i < 2; i++)
                {
                    while (!ChoicePanel.instance.isWaitingOnUserChoice) yield return null;
                    for (int t = 0; t < 4; t++) yield return null;
                    Answer(0);
                }
                while (!Waiting) yield return null;
                // Existing nested offset defect skips the inner return and loses the false arm.
                if (positive)
                {
                    Observe(Nested, 9, 1, "If@7>/Choice0@4>19/Choice0@1>23");
                    game.OnSystemPrompt_next();
                    while (!Waiting || Manager.GetConversationQueue().Length != 2) yield return null;
                }
                Observe(Nested, 19, 1, "Choice0@1>23");
                game.OnSystemPrompt_next();
                while (!Waiting || Manager.GetConversationQueue().Length != 1) yield return null;
                Observe(Nested, 23, 1);
            }
            stage = "edits";
            const string header = "goldfish-segments|1|dialogue-1\n" + Folder + Nested + "|zh-Hans|";
            const string a = "demo/main/a@1", b = "demo/main/b@1";
            const string echo = "narrator \"echo\"";
            UnityEngine.Object.Destroy(synthetic);
            synthetic = new TextAsset(echo + "\n" + echo) { name = Nested };
            var original = header + DialogueSegmentMap.Version(synthetic) + "\n1|1|root|" + a + "," + b;
            Check(DialogueSegmentMap.TryCreate(original, Resources.Load<TextAsset>, out var before, out _),
                "explicit combined unit binding");
            Load(Nested);
            while (!Waiting) yield return null;
            Check(before.Resolve(Manager.conversation, Manager.CurrentSegment)
                .SequenceEqual(new[] { Locale + ":" + a, Locale + ":" + b }), "combined coverage");
            game.OnSystemPrompt_next();
            while (!Waiting || Manager.conversationProgress != 1) yield return null;
            Check(before.Resolve(Manager.conversation, Manager.CurrentSegment) == null, "same text stays separate");

            UnityEngine.Object.Destroy(synthetic);
            synthetic = new TextAsset(echo + "\nnarrator \"ec{a}ho\"\n" + echo) { name = Nested };
            Check(!DialogueSegmentMap.TryCreate(original, Resources.Load<TextAsset>, out _, out _),
                "old manifest rejected on changed source");
            string reviewed = header + DialogueSegmentMap.Version(synthetic) + "\n2|1|root|" + a + "\n2|2|root|" + b;
            Check(DialogueSegmentMap.TryCreate(reviewed, Resources.Load<TextAsset>, out var after, out _),
                "explicit rebind after insertion and split");
            Load(Nested);
            while (!Waiting) yield return null;
            Check(before.Resolve(Manager.conversation, Manager.CurrentSegment) == null &&
                after.Resolve(Manager.conversation, Manager.CurrentSegment) == null, "unmapped insertion at former span");
            foreach (string unit in new[] { a, b })
            {
                game.OnSystemPrompt_next();
                yield return null;
                while (!Waiting || Manager.conversationProgress != 1 ||
                    Manager.CurrentSegment?.Segment != (unit == a ? 1 : 2)) yield return null;
                Check(after.Resolve(Manager.conversation, Manager.CurrentSegment)?.Single() == Locale + ":" + unit,
                    "split coverage " + unit);
            }
            UnityEngine.Object.Destroy(synthetic);
            synthetic = new TextAsset(string.Join("\n", new[] {
                "if ($p4Number > 0)", "{", echo, "}", "else", "{", echo, "}", "rootReturn"
            })) { name = Nested };
            string twins = header + DialogueSegmentMap.Version(synthetic) + "\n3|1|If@1>9|" + a + "\n7|1|Else@1>9|" + b;
            Check(DialogueSegmentMap.TryCreate(twins, Resources.Load<TextAsset>, out var branches, out _),
                "identical speech on opposite arms");
            foreach (bool positive in new[] { true, false })
            {
                VariableStore.TrySetValue("p4Number", positive ? 1 : 0);
                Load(Nested);
                while (!Waiting) yield return null;
                Observe(Nested, positive ? 3 : 7, 1, positive ? "If@1>9" : "Else@1>9");
                Check(branches.Resolve(Manager.conversation, Manager.CurrentSegment)?.Single() ==
                    Locale + ":" + (positive ? a : b), "same text has a distinct arm key");
                game.OnSystemPrompt_next();
                while (!Waiting || Manager.GetConversationQueue().Length != 1) yield return null;
                Observe(Nested, 9, 1);
            }
        }
        finally
        {
            ResourcesAPI.overrideAPI = null;
            UnityEngine.Object.Destroy(synthetic);
            VariableStore.RemoveVariable("p4Number");
        }
    }
}
