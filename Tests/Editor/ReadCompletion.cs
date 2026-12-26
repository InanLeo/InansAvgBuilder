// Isolated batch Editor only. Use -executeMethod ReadCompletion.Begin with -markControl on the baseline, then normally and with -ledgerCold.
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
public static class ReadCompletion
{
    private const string Timer = "Goldfish.ReadCompletion.Deadline";
    private const string Ledger = "Assets/Appdata/Profile/read-ledger.dat";
    private static bool Control => Environment.GetCommandLineArgs().Contains("-markControl");
    private static bool Cold => Environment.GetCommandLineArgs().Contains("-ledgerCold");
    private static int Slot => Control ? 73 : 74;
    private static int Cursor => Manager.conversationProgress;
    private static bool Printing => Manager.architect.isBuilding;
    private static IEnumerator steps;
    private static int frame, checks;
    private static string stage;
    private static DialogueSystem game;
    private static ConversationManager Manager => game.conversationManager;
    private static bool Waiting => game.prormpt.isShowing && !Manager.architect.isBuilding;
    static ReadCompletion() => EditorApplication.update += Tick;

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

        if (!Cold && (File.Exists(Ledger) || File.Exists(Ledger + ".bak") ||
            File.Exists(FilePaths.gameSaves + Slot + ".vns") || File.Exists(FilePaths.gameSaves + Slot + ".jpg")))
            throw new IOException("Use an empty disposable ledger and fixture slot.");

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
        Debug.Log($"P4Mark exit={result} control={Control} cold={Cold} checks={checks} stage={stage}");
        EditorApplication.Exit(result);
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(stage + " " + message);
        checks++;
        Debug.Log($"P4Mark PASS {stage} {message}");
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

    private const string Late = "zh-Hans:yuri/opening/late@1";
    private const string Greeting = "zh-Hans:yuri/opening/greeting@1";
    private const string Salesman = "zh-Hans:yuri/opening/salesman@1";
    private const string Flowers = "zh-Hans:flowers/speech/ufc27a275faaebb41@1";
    private const string Reward = "zh-Hans:flowers/higher-raelin/result@1";
    private const string Name = "zh-Hans:yuri/speech/u8b213670e12a4da5@1";
    private const string Warning = "zh-Hans:yuri/speech/u1b6f6e7676f705ec@1";
    private const string Split = "P4ManualAppend";
    private const string A = "zh-Hans:test/append/a@1";
    private static readonly string[] BeforeSplit = { Late, Greeting, Salesman, Name, Warning, Flowers, Reward };
    private static readonly string[] Final = BeforeSplit.Concat(new[] { A }).ToArray();

    private static void Expect(params string[] expected)
    {
        if (Control || expected.Length == 0)
            Check(!File.Exists(Ledger), "no ledger");
        else
        {
            string[] lines = File.ReadAllLines(Ledger);
            Check(lines.Length == expected.Length + 2 &&
                lines.Skip(1).Take(expected.Length).SequenceEqual(expected.OrderBy(x => x, StringComparer.Ordinal)),
                "exact disk set " + expected.Length);
        }
    }

    private static void Trace(string label)
    {
        var text = Manager.architect;
        Check(Waiting && text.currentText == text.fulltargetText &&
            text.tmpro.maxVisibleCharacters >= text.tmpro.textInfo.characterCount, "complete " + label);
        Debug.Log($"P4Trace {label} {Cursor} {Manager.CurrentSegment?.Segment} {text.currentText}");
    }

    private static void WriteSlot()
    {
        var data = new VN_ConversationData { conversation = Manager.conversation.GetLines(), progress = Cursor };
        var file = new VNGameSave
        {
            slotNumber = Slot, newGame = false, playerName = "Completion", timestamp = "ReadCompletion",
            activeState = HistoryState.Capture(), historyLogs = Array.Empty<HistoryState>(),
            activeConversations = new[] { JsonUtility.ToJson(data) }, variables = Array.Empty<VN_VariableData>()
        };
        FileManager.Save(file.filePath, JsonUtility.ToJson(file), VNGameSave.ENCRYPT);
    }

    private static void LoadSlot()
    {
        VNMenuManager.instance.OpenLoadPage();
        var menu = SaveAndLoadMenu.instance;
        menu.PopulateSaveSlotForPage(10);
        var slot = menu.saveSlots[Slot - 73];
        Check(slot.fileNumber == Slot && slot.loadButton.gameObject.activeSelf, "load button");
        slot.loadButton.onClick.Invoke();
    }

    private static void Replay(Conversation source, int index)
    {
        game.autoReader.Disable();
        game.prormpt.Hide();
        Manager.StopConversation();
        source.SetProgress(index);
        game.Say(source);
    }

    // Only the probe adds a reviewed binding to the target of the authored next() command.
    private sealed class Manifest : ResourcesAPI
    {
        public TextAsset Asset;
        public TextAsset Append;
        protected override UnityEngine.Object Load(string path, Type type) =>
            path == DialogueSegmentMap.Resource && type == typeof(TextAsset) ? Asset :
            path == "Dialogue Files/" + Split && type == typeof(TextAsset) ? Append : base.Load(path, type);
    }

    private static IEnumerator Run()
    {
        stage = "menu";
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales
            .Single(l => l.Identifier.Code == "zh-Hans");
        if (Cold)
        {
            Expect(Final);
            LoadSlot();
            while ((game = DialogueSystem.instance) == null || !Waiting) yield return null;
            Check(VNGameSave.activeFile.slotNumber == Slot && Manager.conversation.Origin == null, "cold legacy slot");
            game.SendMessage("OnApplicationFocus", true);
            yield return null;
            VN_Configuration.activeConfig.skipUnreadText = false;
            game.autoReader.Toggle_Skip();
            Check(!game.autoReader.isOn && !game.autoReader.skip && Waiting, "cold legacy Skip blocked");
            Trace("cold");
            Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
                Resources.Load<TextAsset>, out var shipped, out _), "production manifest");
            var reopened = new ReadLedger(shipped);
            Check(reopened.Status == ReadLedger.State.Ready &&
                !reopened.HasRead(Manager.conversation, Manager.CurrentSegment), "no inference for legacy queue");
            Load("Yuri event DEMO");
            while (!Waiting || Manager.conversation.Origin == null) yield return null;
            Check(Cursor == 2 && reopened.HasRead(Manager.conversation, Manager.CurrentSegment),
                "same speech with verified origin retains credit");
            Expect(Final);
            yield break;
        }

        MainMenu.instance.ClickStartNewGame();
        while ((game = DialogueSystem.instance) == null || !Waiting) yield return null;
        game.SendMessage("OnApplicationFocus", true);
        var reader = game.autoReader;
        var yuri = Manager.conversation;
        string manifest = Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text;
        const string row = "8|2|root|yuri/opening/salesman@1";
        int insert = manifest.IndexOf(row, StringComparison.Ordinal) + row.Length;
        var append = new TextAsset("narrator \"A{a}B\"\ninput \"Name\"") { name = Split };
        string extra = $"\nDialogue Files/{Split}|zh-Hans|{DialogueSegmentMap.Version(append)}\n" +
            "1|1|root|test/append/a@1\n1|2|root|test/append/b@1";
        var provider = new Manifest
        {
            Asset = new TextAsset(manifest.Insert(insert, "\n30|1|root|test/quick/target@1") + extra),
            Append = append
        };
        if (ResourcesAPI.overrideAPI != null) throw new InvalidOperationException("Existing resource provider");
        ResourcesAPI.overrideAPI = provider;
        try
        {
            Check(DialogueSegmentMap.TryCreate(provider.Asset.text, Resources.Load<TextAsset>, out var probe,
                out int error) && probe.Count >= 338, "temporary quick and append bindings, error row " + error);
            Trace("natural");
            WriteSlot();
            Expect();
            stage = "skip";
            Replay(yuri, 2);
            while (!Printing) yield return null;
            Check(Manager.CurrentSegment?.Line == 3, "mapped reveal");
            bool savedUnread = VN_Configuration.activeConfig.skipUnreadText;
            VN_Configuration.activeConfig.skipUnreadText = true;
            reader.Toggle_Skip();
            Check(reader.isOn && reader.skip, "fast Skip");
            while (Cursor == 2) yield return null;
            reader.Disable();
            VN_Configuration.activeConfig.skipUnreadText = savedUnread;
            while (Cursor != 6 || !Waiting) yield return null;
            Trace("after-skip");
            Expect();

            stage = "history";
            var history = HistoryManager.instance;
            history.GoBack();
            Check(history.isViewHistory && !Manager.allowUserprompts, "review");
            for (int i = 0; i < 4; i++) yield return null;
            game.OnUserPrompt_next();
            for (int i = 0; i < 4; i++) yield return null;
            Check(!history.isViewHistory && Cursor == 6, "return to live");
            Expect();
            stage = "stale-auto";
            Replay(yuri, 2);
            while (!Printing) yield return null;
            reader.Toggle_Auto();
            while (!Waiting) yield return null;
            for (int i = 0; i < 4; i++) yield return null;
            game.prormpt.Hide();
            Manager.StopConversation();
            yuri.SetProgress(6);
            game.Say(yuri);
            while (!Waiting) yield return null;
            Check(Cursor == 6 && reader.isOn, "replacement during Auto delay");
            while (Cursor == 6) yield return null;
            reader.Disable();
            Expect();

            stage = "replace";
            Replay(yuri, 6);
            while (!Printing) yield return null;
            VN_Configuration.activeConfig.skipUnreadText = true;
            reader.Toggle_Skip();
            Check(reader.isOn && reader.skip, "Skip pending before slot selection");
            LoadSlot();
            while (Cursor != 2 || !Waiting) yield return null;
            Check(!reader.isOn && !reader.skip && Manager.conversation.Origin == null, "accepted load cancels Skip");
            VN_Configuration.activeConfig.skipUnreadText = savedUnread;
            Expect();
            Replay(yuri, 6);
            while (!Waiting) yield return null;
            game.OnUserPrompt_next();
            LoadSlot();
            while (Cursor != 2 || !Waiting) yield return null;
            Check(VNGameSave.activeFile.slotNumber == Slot && Manager.conversation.Origin == null, "load replaces greeting");
            Expect();
            game.OnUserPrompt_next();
            while (Cursor != 6 || !Waiting) yield return null;
            Expect();

            stage = "reveal";
            Replay(yuri, 2);
            while (!Printing) yield return null;
            game.OnUserPrompt_next();
            yield return null;
            Check(Cursor == 2 && Printing, "partial reveal");
            Expect();
            game.OnUserPrompt_next();
            while (!Waiting) yield return null;
            Trace("revealed");
            Expect();
            game.OnUserPrompt_next();
            while (Cursor != 6 || !Waiting) yield return null;
            Trace("natural-greeting");
            Expect(Late);
            game.OnUserPrompt_next();
            while (!Manager.isWaitingOnAutuTimer) yield return null;
            Expect(Late, Greeting);
            float started = Time.time;
            while (Manager.isWaitingOnAutuTimer) yield return null;
            Check(Mathf.Abs(Time.time - started - 0.5f) < 0.12f, $"append delay {Time.time - started:F3}");

            stage = "ordinary-auto";
            while (!Printing || Manager.CurrentSegment?.Segment != 2) yield return null;
            reader.Toggle_Auto();
            while (!Waiting) yield return null;
            Trace("auto-wait");
            Expect(Late, Greeting);
            started = Time.time;
            while (Cursor == 7) yield return null;
            reader.Disable();
            Check(Mathf.Abs(Time.time - started - reader.AutoDelay) < 0.12f, $"Auto delay {Time.time - started:F3}");
            Expect(Late, Greeting, Salesman);
            while (!Waiting) yield return null;
            Trace("name");
            game.OnUserPrompt_next();
            while (Cursor != 9 || !Waiting) yield return null;
            Expect(Late, Greeting, Salesman, Name);

            stage = "authored";
            Check(yuri.GetLines()[28].Trim() == "next()", "authored next");
            Replay(yuri, 27);
            while (!Waiting) yield return null;
            game.OnUserPrompt_next();
            while (Cursor != 29 || !Printing) yield return null;
            Check(reader.isOn && !reader.skip && DialogueSegmentMap.TryCreate(provider.Asset.text,
                Resources.Load<TextAsset>, out var quick, out _) &&
                quick.Resolve(yuri, Manager.CurrentSegment)?.Single() == "zh-Hans:test/quick/target@1", "mapped quick target");
            while (Cursor != 30 || !Waiting) yield return null;
            Trace("after-quick");
            Expect(Late, Greeting, Salesman, Name, Warning);

            stage = "choice";
            Load("testing/Load2");
            while (!Waiting) yield return null;
            game.OnUserPrompt_next();
            while (!ChoicePanel.instance.isWaitingOnUserChoice) yield return null;
            for (int i = 0; i < 6; i++) yield return null;
            reader.Toggle_Auto();
            game.OnUserPrompt_next();
            Check(!reader.isOn && ChoicePanel.instance.isWaitingOnUserChoice, "choice remains manual");
            Expect(Late, Greeting, Salesman, Name, Warning, Flowers);
            Answer(0);
            while (!Waiting || Manager.GetConversationQueue().Length != 2) yield return null;
            Trace("branch");
            Expect(Late, Greeting, Salesman, Name, Warning, Flowers);
            game.OnUserPrompt_next();
            while (!Waiting || Manager.GetConversationQueue().Length != 1) yield return null;
            Trace("return");
            Expect(BeforeSplit);

            stage = "input";
            game.prormpt.Hide();
            game.Say(new List<string> { "input \"Name\"", "narrator \"Name: <input>\"" });
            var input = InputPanel.instance;
            while (!input.isWaitingOnUserInput) yield return null;
            for (int i = 0; i < 6; i++) yield return null;
            reader.Toggle_Skip();
            game.OnUserPrompt_next();
            Check(input.isWaitingOnUserInput && !reader.isOn, "input remains manual");
            var serialized = new SerializedObject(input);
            var field = (TMPro.TMP_InputField)serialized.FindProperty("inputField").objectReferenceValue;
            var button = (Button)serialized.FindProperty("accpectButton").objectReferenceValue;
            field.text = "Fixture";
            yield return null;
            button.onClick.Invoke();
            while (!Waiting) yield return null;
            Check(input.lastInput == "Fixture" && Cursor == 1, "manual submit");
            Expect(BeforeSplit);

            stage = "manual append";
            Load(Split);
            while (!Waiting || Manager.CurrentSegment?.Segment != 1) yield return null;
            Check(Cursor == 0 && Manager.PendingSegment?.Segment == 2 && Manager.architect.currentText == "A" &&
                probe.Resolve(Manager.conversation, Manager.CurrentSegment)?.Single() == A, "first part waiting");
            Expect(BeforeSplit);
            int count = HistoryManager.instance.history.Count;
            game.OnUserPrompt_next();
            while (!Waiting || Manager.CurrentSegment?.Segment != 2) yield return null;
            Check(Cursor == 0 && Manager.architect.currentText == "AB" &&
                probe.Resolve(Manager.conversation, Manager.CurrentSegment)?.Single() == "zh-Hans:test/append/b@1" &&
                !input.isWaitingOnUserInput && HistoryManager.instance.history.Count == count,
                "append preserves A, no clear or input submission");
            Expect(Final);

            stage = "home";
            Replay(yuri, 29);
            while (!Printing) yield return null;
            Check(Manager.CurrentSegment?.Line == 30, "interrupt mapped line");
            VNMenuManager.instance.Home();
            while (MainMenu.instance == null || DialogueSystem.instance != null) yield return null;
            Expect(Final);
        }
        finally
        {
            ResourcesAPI.overrideAPI = null;
            UnityEngine.Object.DestroyImmediate(provider.Asset);
            UnityEngine.Object.DestroyImmediate(provider.Append);
        }
    }
}
