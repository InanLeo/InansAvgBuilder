// Copy to Assets/Editor only in the isolated project. Run -batchmode -executeMethod BranchContracts.Begin.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DIALOGUE.LogicalLines;
using COMMANDS;
using History;
using VISUALNOVEL;
using UnityEngine.UI;
using System.Text.RegularExpressions;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BranchContracts
{
    private const string Timer = "Goldfish.BranchContracts.Deadline";
    private static bool started;
    private static int checks, failures;
    private static IEnumerator steps;
    private static int frame = -1;
    private static readonly string[] Chapters = { "Yuri event DEMO", "Tsumugi Dream DEMO", "Honda event DEMO", "Natasha Dream DEMO" };

    static BranchContracts()
    {
        EditorApplication.update += Tick;
    }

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
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 100);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool result, string description)
    {
        checks++;
        if (!result)
            failures++;
        Debug.Log($"P4d {(result ? "PASS" : "FAIL")} {description}");
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0)
            return;

        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("Branch probe");
            if (!EditorApplication.isPlaying || Time.frameCount < 10)
                return;
            if (!started)
            {
                started = true;
                MainMenu.instance.ClickStartNewGame();
                return;
            }
            var game = DialogueSystem.instance;
            if (frame == Time.frameCount || (steps == null && (game == null || !game.prormpt.isShowing)))
                return;
            frame = Time.frameCount;
            if (steps == null)
            {
                Application.logMessageReceived += Observe;
                steps = Run(game);
            }
            if (steps.MoveNext()) return;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            failures++;
        }
        Application.logMessageReceived -= Observe;
        SessionState.EraseFloat(Timer);
        Debug.Log($"P4d exit checks={checks} failures={failures}");
        EditorApplication.Exit(failures == 0 ? 0 : 2);
    }

    private static int missing, rejected, unexpected;
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo QueueField = typeof(ConversationManager).GetField("conversationQueue", Private);
    private static readonly MethodInfo AdvanceMethod = typeof(ConversationManager).GetMethod("TryAdanceConversation", Private);
    private static readonly MethodInfo Encode = typeof(VNGameSave).GetMethod("GetConversationData", Private);
    private static readonly MethodInfo Decode = typeof(VNGameSave).GetMethod("ReadConversation", BindingFlags.NonPublic | BindingFlags.Static);
    private static ConversationManager manager;
    private static ConversationQueue queue;
    private const string PathKey = "P4Probe/BranchOnly";
    private const string Same = "narrator \"same $p4Number\"";

    private static void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Warning && message.StartsWith("Cannot restore conversation 1 in slot ", StringComparison.Ordinal))
            rejected++;
        else if (type == LogType.Error && message.Contains("Variable p4Absent not found"))
            missing++;
        else if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            unexpected++;
    }

    // Supply a single in-memory TextAsset only during synchronous decode of the synthetic file.
    private sealed class Source : ResourcesAPI
    {
        public TextAsset Asset;
        protected override UnityEngine.Object Load(string path, Type type) =>
            path == PathKey && type == typeof(TextAsset) ? Asset : base.Load(path, type);
    }

    private static readonly List<string> Lines = new List<string>
    {
        "choice \"outer\"", "{", "-path",
        "choice \"nested\"", "{", "-inside",
        "if ($p4Number > 0)", "{", Same, "}", "else", "{", Same, "}", "innerReturn",
        "-alternate", "other", "}", "outerReturn",
        "-outside", "outside", "}", "rootReturn"
    };

    // Only expose the probe queue to runtime methods while executing one synchronous operation.
    private static void InQueue(Action action)
    {
        object previous = QueueField.GetValue(manager);
        try
        {
            QueueField.SetValue(manager, queue);
            action();
        }
        finally { QueueField.SetValue(manager, previous); }
    }

    private static void Advance(Conversation parent) =>
        InQueue(() => AdvanceMethod.Invoke(manager, new object[] { parent }));

    private static IEnumerator SelectBranch(int branch)
    {
        var parent = queue.top;
        var op = new LL_Choice().Execute(DialogueParser.Parse(parent.CurrentLine()));
        InQueue(() => Check(op.MoveNext() && ChoicePanel.instance.isWaitingOnUserChoice,
            $"choice at {parent.fileStartIndex + parent.GetProgress()} opened"));
        for (int i = 0; i < 4; i++) yield return null;
        var layout = (VerticalLayoutGroup)new SerializedObject(ChoicePanel.instance)
            .FindProperty("buttonLayoutGroup").objectReferenceValue;
        var buttons = layout.GetComponentsInChildren<Button>().Where(b => b.gameObject.activeInHierarchy).ToArray();
        if (buttons.Length != 2) throw new InvalidOperationException("Expected two options");
        buttons[branch].onClick.Invoke();
        Check(!ChoicePanel.instance.isWaitingOnUserChoice && ChoicePanel.instance.lastDecision.answerIndex == branch,
            $"selected option {branch}");
        InQueue(() =>
        {
            if (op.MoveNext()) throw new InvalidOperationException("Unsettled choice");
        });
        Advance(parent);
        for (int i = 0; i < 4; i++) yield return null;
    }

    private static string[] Snapshot()
    {
        string[] result = null;
        InQueue(() => result = (string[])Encode.Invoke(new VNGameSave(), null));
        return result;
    }

    private static ConversationQueue Restore(string[] data, List<string> source = null)
    {
        var restored = new ConversationQueue();
        var previous = ResourcesAPI.overrideAPI;
        if (previous != null) throw new InvalidOperationException("Resource provider already active");
        TextAsset asset = source == null ? null : new TextAsset(string.Join("\n", source));
        try
        {
            if (asset != null) ResourcesAPI.overrideAPI = new Source { Asset = asset };
            foreach (string item in data)
            {
                var entry = (Conversation)Decode.Invoke(null, new object[] { item });
                if (entry == null) return null;
                restored.Enqueue(entry);
            }
            return restored;
        }
        finally
        {
            ResourcesAPI.overrideAPI = previous;
            if (asset != null) UnityEngine.Object.Destroy(asset);
        }
    }

    private static string Positions(ConversationQueue current) => string.Join("|",
        current.GetReadonly().Select(c => $"{c.fileStartIndex}-{c.fileEndIndex}@{c.GetProgress()}"));

    private static void Condition()
    {
        var parent = queue.top;
        var op = new LL_Condition().Execute(DialogueParser.Parse(parent.CurrentLine()));
        InQueue(() => { while (op.MoveNext()) { } });
        Advance(parent);
    }

    // Consume marker rows without playing dialogue. Mirror the top-of-loop exhausted-parent check.
    private static string ReturnSequence()
    {
        var rows = new List<string>();
        while (!queue.isEmpty())
        {
            if (queue.top.HasReachEnd()) queue.Dequeue();
            else
            {
                rows.Add(queue.top.CurrentLine());
                Advance(queue.top);
            }
            if (rows.Count > 12) throw new InvalidOperationException("Unexpected tail length");
        }
        return string.Join("|", rows);
    }

    private static void RejectOverrun(string[] data)
    {
        var candidate = new VNGameSave
        {
            newGame = false,
            activeState = new HistoryState { dialogue = new DialogueData() },
            variables = Array.Empty<VN_VariableData>(),
            historyLogs = Array.Empty<HistoryState>(),
            activeConversations = data
        };
        var original = VNGameSave.activeFile;
        var previous = ResourcesAPI.overrideAPI;
        if (previous != null) throw new InvalidOperationException("Resource provider already active");
        var asset = new TextAsset(string.Join("\n", Lines));
        try
        {
            ResourcesAPI.overrideAPI = new Source { Asset = asset };
            bool accepted = (bool)typeof(VNGameSave).GetMethod("TryBeginLoad", Private).Invoke(candidate, null);
            Check(!accepted && rejected == 1 && VNGameSave.activeFile == original, "overrun rejected without replacing active file");
        }
        finally
        {
            ResourcesAPI.overrideAPI = previous;
            UnityEngine.Object.Destroy(asset);
        }
    }

    private static void CompareReturns(string[] saved, bool named, bool positive)
    {
        queue = Restore(saved, named ? Lines : null);
        string id = $"named={named} trueArm={positive}";
        VariableStore.TrySetValue("p4Number", positive ? 42 : 0);
        var restored = queue.GetReadonly();
        Check(restored.Length == 3 && restored[0].GetLines().SequenceEqual(Lines.GetRange(6, 9)) &&
            restored[1].GetLines().SequenceEqual(Lines.GetRange(3, 16)) &&
            restored[2].GetLines().SequenceEqual(Lines), id + " exact queue bodies");
        Check(Positions(queue) == (named ? "6-14@0|3-18@15|0-22@22" : "0-8@0|0-15@15|0-22@22"),
            id + " decoded coordinates " + Positions(queue));
        Condition();
        Debug.Log($"P4d trace {id} after condition {Positions(queue)}");
        if (named && positive)
        {
            Check(Positions(queue) == "8-8@0|6-14@10|3-18@15|0-22@22", "true child overrun in suspended parent");
            var deep = Snapshot();
            var roundTrip = Restore(deep, Lines);
            Check(Positions(roundTrip) == Positions(queue) && roundTrip.top.CurrentLine() == Same,
                "four entries decode before validation");
            if (roundTrip.GetReadonly()[1].GetProgress() > roundTrip.GetReadonly()[1].Count)
                RejectOverrun(deep);
            var inserted = new List<string>(Lines);
            inserted.Insert(0, "inserted");
            var moved = Restore(saved, inserted);
            Check(Positions(moved) == "6-14@0|3-18@15|0-22@22" && moved.top.CurrentLine() == "-inside",
                "same valid coordinates now target a choice marker instead of the condition");
            var shifted = Restore(deep, inserted);
            Check(shifted != null && shifted.top.CurrentLine() == "{", "in-range source drift decodes a brace instead of speech");
            Check(Restore(deep, Lines.Take(22).ToList()) == null, "shortened source rejects out-of-range root");
        }
        if (named && !positive)
            Check(Positions(queue) == "3-18@15|0-22@22", "false child discarded before else");
        if (!named)
            Check(queue.top.fileStartIndex == (positive ? 2 : 6) && queue.top.CurrentLine() == Same,
                id + " equal text on distinct local arms");
        string tail = ReturnSequence();
        string expected = (positive || !named ? Same + "|" : "") + (named ? "" : "innerReturn|") + "outerReturn|rootReturn";
        Check(tail == expected, $"{id} tail={tail}");
    }

    private static IEnumerator Run(DialogueSystem game)
    {
        manager = game.conversationManager;
        var opening = manager.conversation;
        var active = VNGameSave.activeFile;
        Check(opening.GetProgress() == 2, "opening cursor");
        const string sample = "Dialogue Files/testing/Load2";
        var text = FileManager.ReadTextAsset(Resources.Load<TextAsset>(sample));
        for (int option = 0; option < 2; option++)
        {
            queue = new ConversationQueue();
            queue.Enqueue(new Conversation(text, 9, sample));
            var select = SelectBranch(option);
            while (select.MoveNext()) yield return null;
            var copy = Restore(Snapshot());
            int first = 12 + option * 2;
            Check(Positions(copy) == $"{first}-{first}@0|0-{text.Count - 1}@16" && copy.top.CurrentLine() == text[first],
                $"Load2 {option} compressed {Positions(copy)}");
            queue = copy;
            Advance(copy.top);
            Check(copy.top.GetProgress() == 16 && copy.top.CurrentLine() == text[16], $"Load2 {option} resumes line 17");
        }

        if (!VariableStore.CreateVariable("p4Number", 42)) throw new InvalidOperationException("Variable collision");
        try
        {
            foreach (bool named in new[] { true, false })
            foreach (bool positive in new[] { true, false })
            {
                queue = new ConversationQueue();
                queue.Enqueue(new Conversation(Lines, file: named ? PathKey : ""));
                for (int level = 0; level < 2; level++)
                {
                    var select = SelectBranch(0);
                    while (select.MoveNext()) yield return null;
                }
                Check(Positions(queue) == "6-14@0|3-18@15|0-22@22", $"named={named} original {Positions(queue)}");
                var saved = Snapshot();
                // Compare with the actual pre-restore queue, preserving both original parent offsets.
                VariableStore.TrySetValue("p4Number", positive ? 42 : 0);
                Condition();
                string before = ReturnSequence();
                Check(before == (positive ? Same + "|" : "") + "outerReturn|rootReturn",
                    $"unrestored named={named} trueArm={positive} tail={before}");
                CompareReturns(saved, named, positive);
            }
            VariableStore.TrySetValue("p4Number", 42);
            ProductionAnchors();
            InferredValues();
            Placeholders();
        }
        finally { VariableStore.RemoveVariable("p4Number"); }
        Check(unexpected == 0 && missing == 2, $"missing diagnostics={missing} unexpected errors={unexpected}");
        Check(manager.conversation == opening && opening.GetProgress() == 2 && VNGameSave.activeFile == active,
            "opening queue, cursor and active file preserved");
    }

    private static void ProductionAnchors()
    {
        const string key = "Dialogue Files/Natasha Dream DEMO";
        var zh = FileManager.ReadTextAsset(Resources.Load<TextAsset>(key));
        var en = FileManager.ReadTextAsset(Resources.Load<TextAsset>(key + "_eng"));
        Check(zh[357] == en[353] && zh[357].Contains("Background15") &&
            zh[358] == en[354] && zh[358].Contains("ClearLayerMedia"), "Natasha ordered action pair 358-359 / 354-355");
        Check(string.IsNullOrWhiteSpace(en[357]) && zh[353].Contains("Shot81"),
            "equal physical positions have different actions");
        queue = new ConversationQueue();
        queue.Enqueue(new Conversation(zh.GetRange(357, 2), file: key, fileStartIndex: 357, fileEndIndex: 358));
        var exact = Restore(Snapshot());
        Check(exact.top.GetLines().SequenceEqual(zh.GetRange(357, 2)) && Positions(exact) == "357-358@0",
            "compressed production pair resolves through real Resources path");

        // Swap text at an isolated key, not the locale or the production resource.
        queue = new ConversationQueue();
        queue.Enqueue(new Conversation(zh.GetRange(357, 2), file: PathKey, fileStartIndex: 357, fileEndIndex: 358));
        var data = Snapshot();
        var againstEnglish = Restore(data, en);
        Check(Positions(againstEnglish) == "357-358@0" && againstEnglish.top.GetLines().All(string.IsNullOrWhiteSpace),
            "same range in imported English yields two blanks without a range error");
        Check(DialogueParser.Parse(zh[26]).hasSpeaker && !DialogueParser.Parse(en[26]).hasSpeaker &&
            !DialogueParser.Parse(en[27]).hasSpeaker && DialogueParser.Parse(en[26]).hasDialogue &&
            DialogueParser.Parse(en[27]).hasDialogue, "Natasha 27 / 27-28 split retains distinct speaker structure");

        // Inspect only the video call site and default argument. Never prepare a player.
        var video = DialogueParser.Parse(zh[289]).commandData.commands.Single();
        Check(zh[289] == en[286] && video.name == "SetLayerMedia" &&
            video.arguments.SequenceEqual(new[] { "Cinematic", "ShotVedio01", "-l", "0", "-i", "true" }),
            "Natasha video 290 / 287 immediate with no audio flag");
        var parameters = new CommandParameters(video.arguments);
        bool specified = parameters.TryGetValue(new[] { "-aud", "-audio" }, out bool audio, false);
        var clipMethod = typeof(GraphicLayer).GetMethods().Single(m => m.Name == "SetVideo" &&
            m.GetParameters()[0].ParameterType == typeof(UnityEngine.Video.VideoClip));
        Check(!specified && !audio && Equals(clipMethod.GetParameters().Single(p => p.Name == "useAudio").DefaultValue, true),
            "command audio defaults false while clip overload defaults true");
    }

    private static void InferredValues()
    {
        string[] names = { "p4Zeros", "p4Literal", "p4Word" };
        if (names.Any(n => VariableStore.TryGetValue(n, out _))) throw new InvalidOperationException("Variable collision");
        try
        {
            VariableStore.CreateVariable(names[0], "007");
            VariableStore.CreateVariable(names[1], "false");
            VariableStore.CreateVariable(names[2], "plain");
            const string pattern = "$p4Zeros/!$p4Literal/$p4Word";
            Check(TagManager.Inject(pattern) == "007/false/plain", "untyped-looking strings before save");
            var save = new VNGameSave();
            var all = (VN_VariableData[])typeof(VNGameSave).GetMethod("GetVariableData", Private).Invoke(save, null);
            save.variables = all.Where(v => names.Any(n => v.name == "Default." + n)).ToArray();
            if (save.variables.Length != 3) throw new InvalidOperationException("Unexpected variable capture");
            foreach (string name in names) VariableStore.RemoveVariable(name);
            typeof(VNGameSave).GetMethod("SetVariableData", Private).Invoke(save, null);
            Check(VariableStore.TryGetValue(names[0], out var number) && number is int &&
                VariableStore.TryGetValue(names[1], out var flag) && flag is bool &&
                VariableStore.TryGetValue(names[2], out var word) && word is string,
                "restore infers int, bool and string on fresh keys");
            Check(TagManager.Inject(pattern) == "7/True/plain", "zero padding and negation change after type inference");
        }
        finally
        {
            foreach (string name in names) VariableStore.RemoveVariable(name);
        }
    }

    private static void Placeholders()
    {
        int reads = 0;
        if (!VariableStore.CreateVariable("p4Next", 0, () => ++reads) ||
            !VariableStore.CreateVariable("p4Yes", true) ||
            !VariableStore.CreateVariable("p4Text", "$p4Number <mainChar>") ||
            !VariableStore.CreateVariable("p4Pair", "a b"))
            throw new InvalidOperationException("Probe variable collision");
        try
        {
            Check(TagManager.Inject("$p4Next/$p4Next/$p4Next") == "3/2/1" && reads == 3,
                "repeated getter reads right to left");
            Check(TagManager.Inject("$p4Number$p4Number.") == "4242.", "adjacent values and trailing period");
            Check(TagManager.Inject("!$p4Yes $p4Yes !$p4Number") == "False True 42", "negation consumes marker for non-bool");
            Check(TagManager.Inject(@"\$p4Number $$p4Number") == @"\42 $42", "prefix characters do not escape interpolation");
            Check(TagManager.Inject("$p4Text") == "$p4Number <mainChar>", "no recursive or second tag pass");
            Check(TagManager.Inject("<mainChar>/<mainChar>/<missing>") == "summer/summer/<missing>", "repeat built-in and preserve unknown tag");
            Check(TagManager.Inject("$p4Absent $p4Absent") == "$p4Absent $p4Absent", "two missing values remain literal");
            const string source = "wait($p4Number),wait($p4Number),wait(1)";
            var parsed = DialogueParser.Parse(source);
            var expanded = TagManager.Inject(source);
            string Offsets(string value) => string.Join(",", Regex.Matches(value, "wait").Cast<Match>().Select(m => m.Index + 1));
            Check(Offsets(source) == "1,17,33" && Offsets(expanded) == "1,10,19" &&
                parsed.commandData.commands.Select(c => c.arguments.Single()).SequenceEqual(new[] { "42", "42", "1" }),
                $"repeated wait start columns {Offsets(source)} -> {Offsets(expanded)}");
            var split = DialogueParser.Parse("Load($p4Pair),Load(\"$p4Pair\")").commandData.commands;
            Check(split[0].arguments.SequenceEqual(new[] { "a", "b" }) && split[1].arguments.Single() == "a b",
                "injected spaces retokenized unless quoted");
            var speech = DialogueParser.Parse("narrator \"$p4Number{wa 0.8}$p4Number\"").dialoguesData.segments;
            Check(speech.Count == 2 && speech.All(s => s.dialogues == "$p4Number") &&
                TagManager.Inject(speech[0].dialogues) == "42", "speech variables retained across segment boundary");
            VariableStore.TrySetValue("p4Number", 7);
            Check(TagManager.Inject(speech[1].dialogues) == "7" && parsed.commandData.commands[0].arguments.Single() == "42",
                "later segment sees changed variable while parsed command stays bound");
            int production = 0, sample = 0;
            var names = Chapters.SelectMany(c => new[] { c, c + "_eng" }).Concat(new[] { "testing/Load2" });
            foreach (string name in names)
            {
                string text = Resources.Load<TextAsset>("Dialogue Files/" + name).text;
                int count = Regex.Matches(text, VariableStore.REGEX_VARIABLE_IDS).Count +
                    Regex.Matches(text, "<(mainChar|time|playerLevel|input)>").Count;
                if (name == "testing/Load2") sample = count;
                else production += count;
            }
            Check(production == 0 && sample > 0, $"raw placeholder occurrences production={production} Load2={sample}");
        }
        finally
        {
            foreach (string name in new[] { "p4Next", "p4Yes", "p4Text", "p4Pair" })
                VariableStore.RemoveVariable(name);
        }
    }
}
