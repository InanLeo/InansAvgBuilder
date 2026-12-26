#if UNITY_EDITOR
// Copy to Assets/NestedInputTrial.cs in a disposable project. Needs access to the runtime assembly's internals.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;
using Result = DIALOGUE.StoryRunner.Input;

[InitializeOnLoad]
public static class NestedInputTrial
{
    private const string Timer = "Goldfish.NestedInputTrial.Deadline";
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
    static NestedInputTrial() => EditorApplication.update += Tick;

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
            if (Trial?.Diagnostic != null) throw new InvalidDataException(Trial.Diagnostic);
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
        Debug.Log($"P5b nested exit={result} checks={checks} errors={errors} stage={stage}");
        EditorApplication.Exit(result);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(stage + " " + label);
        checks++;
    }

    private const string Variable = "VN.mainCharName";
    private const string Answer = "Ada Lin";

    private static Conversation Fixture()
    {
        var rows = new System.Collections.Generic.List<string>
        {
            "if (1 == 1)", "{", "if (2 > 1)", "{",
            "input \"What is your name\"", "$VN.mainCharName = \"<input>\"",
            "narrator \"Inner $VN.mainCharName\"", "}", "narrator \"Outer\"", "}", "narrator \"Root\""
        };
        var source = new Conversation(rows);
        source.SetOrigin(new DialogueOrigin(StoryRunner.InputKey, "zh-Hans", "1", rows));
        return source;
    }

    private static void Simulate()
    {
        stage = "simulation";
        var source = Fixture();
        var runner = VNManager.BeginInputTrial(source);
        runner.BeginTextInput(source);
        Check(runner.Current.Reason == Wait.Unsupported && runner.Diagnostic.StartsWith(StoryRunner.InputKey + ":6:"),
            "missing variable diagnostic");
        VNManager.BeginSession(null);

        source = Fixture();
        runner = VNManager.BeginInputTrial(source);
        VariableStore.CreateVariable(Variable, "before");
        runner.BeginTextInput(source);
        source.GetLines()[5] = "edited";
        Check(!runner.SubmitText(runner.Current, Answer) && runner.Current.Reason == Wait.Unsupported &&
            VariableStore.TryGetValue(Variable, out var original) && Equals(original, "before"), "changed before submit");
        VNManager.BeginSession(null);

        source = Fixture();
        runner = VNManager.BeginInputTrial(source);
        VariableStore.CreateVariable(Variable, "before");
        runner.BeginTextInput(source);
        var cancelled = runner.Current;
        Check(runner.CancelText(cancelled) && !runner.CancelText(cancelled) && !runner.SubmitText(cancelled, Answer) &&
            VariableStore.TryGetValue(Variable, out var prior) && Equals(prior, "before"), "no write after cancel");
        VNManager.BeginSession(null);

        source = Fixture();
        runner = VNManager.BeginInputTrial(source);
        int writes = 0;
        string value = "before";
        StoryRunner.Step input = null;
        VariableStore.CreateVariable(Variable, value, () => value, text =>
        {
            writes++;
            Check(runner.Current.Reason == Wait.Assignment && runner.Current.Instruction == 5 &&
                !runner.CancelText(input) && !runner.SubmitText(input, "reentrant"), "retired before setter");
            value = text;
        });
        runner.BeginTextInput(source);
        input = runner.Current;
        Check(input.Reason == Wait.TextInput && input.Instruction == 4 && input.NextInstruction == 5 &&
            runner.InputTitle == "What is your name", "input request");
        Check(!runner.SubmitText(input, null) && !runner.SubmitText(input, "") &&
            !runner.SubmitText(cancelled, Answer) && !runner.CancelText(cancelled) && !runner.Complete(input) &&
            runner.Confirm(input, 1) == Result.Rejected && writes == 0 && value == "before", "no implicit commit");
        Check(runner.SubmitText(input, Answer) && !runner.SubmitText(input, "duplicate") &&
            writes == 1 && value == Answer, "exactly one committed value");

        for (int i = 0; i < 3; i++)
        {
            int index = 6 + 2 * i;
            var reveal = runner.Current;
            Check(reveal.Reason == Wait.Reveal && reveal.Instruction == index &&
                reveal.NextInstruction == (i == 2 ? 11 : index + 2), "physical next " + index);
            Check(runner.Origin.SourceLine(i == 0 ? 2 : i == 1 ? 6 : 10) == index + 1 &&
                runner.Origin.BranchLine == (i == 0 ? 3 : i == 1 ? 1 : (int?)null) &&
                runner.Origin.ReturnLine == (i == 0 ? 9 : i == 1 ? 11 : (int?)null), "parent chain " + index);
            Check(runner.Complete(reveal) && !runner.Complete(reveal), "completion once");
            var confirm = runner.Current;
            Check(runner.Confirm(confirm, i + 2) == Result.Advance && runner.Confirm(confirm, i + 3) == Result.Rejected &&
                !runner.SubmitText(input, "late") && !runner.CancelText(input), "return once");
        }
        Check(writes == 1 && value == Answer && runner.Current.Reason == Wait.Finished &&
            runner.Origin == source.Origin && source.GetProgress() == 0, "finished at root");
        VNManager.BeginSession(null);
        Debug.Log($"P5b nested simulated checks={checks}");
    }

    private static void Click(GameObject target)
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(target, data, ExecuteEvents.pointerClickHandler);
    }

    private static Conversation MixedFixture()
    {
        var rows = new System.Collections.Generic.List<string>
        {
            "if (1 == 1)", "{", "choice \"Route?\"", "{",
            "- Early", "input \"Name?\"", "$VN.mainCharName = \"<input>\"", "narrator \"Early\"",
            "- Late", "if (2 > 1)", "{", "input \"Name?\"", "$VN.mainCharName = \"<input>\"",
            "narrator \"Late\"", "}", "narrator \"After inner\"", "}",
            "narrator \"After choice\"", "}", "narrator \"Root\""
        };
        var source = new Conversation(rows);
        source.SetOrigin(new DialogueOrigin(StoryRunner.MixedKey, "zh-Hans", "1", rows));
        return source;
    }

    private static void MixedSimulation()
    {
        stage = "mixed simulation";
        for (int option = 0; option < 2; option++)
        {
            var source = MixedFixture();
            var runner = VNManager.BeginInputTrial(source);
            VariableStore.CreateVariable(Variable, "before");
            runner.BeginTextInput(source);
            var choice = runner.Current;
            Check(choice.Reason == Wait.Choice && runner.Origin.BranchLine == 1 &&
                runner.ChoiceTitles.SequenceEqual(new[] { " Early", " Late" }) && !runner.Choose(choice, 2),
                "choice within condition " + runner.Diagnostic);
            Check(runner.Choose(choice, option) && !runner.Choose(choice, 1 - option), "answer once");
            var input = runner.Current;
            Check(input.Reason == Wait.TextInput && input.Instruction == (option == 0 ? 5 : 11) &&
                VariableStore.TryGetValue(Variable, out object before) && Equals(before, "before"), "waiting before commit");
            Check(runner.SubmitText(input, Answer) && !runner.SubmitText(input, "late") &&
                runner.NameCommits == 1 && VariableStore.TryGetValue(Variable, out object after) && Equals(after, Answer),
                "one name per selected arm");

            int[] rows = option == 0 ? new[] { 8, 18, 20 } : new[] { 14, 16, 18, 20 };
            foreach (int row in rows)
            {
                var step = runner.Current;
                Check(step.Reason == Wait.Reveal && step.Instruction == row - 1 &&
                    runner.Origin.ReturnLine == (row == 14 ? 16 : row == 18 ? 20 : row == 20 ? (int?)null : 18),
                    "physical return " + row);
                Check(runner.Complete(step) && !runner.Complete(step), "single completion");
                var confirm = runner.Current;
                Check(runner.Confirm(confirm, row) == Result.Advance && runner.Confirm(confirm, row + 1) == Result.Rejected,
                    "single return");
            }
            Check(runner.Current.Reason == Wait.Finished && source.GetProgress() == 0 && runner.Origin == source.Origin,
                "parent ended once");
            VNManager.BeginSession(null);
        }
        var invalid = MixedFixture();
        var bad = VNManager.BeginInputTrial(invalid);
        invalid.GetLines()[4] = "- Changed";
        bad.BeginTextInput(invalid);
        Check(bad.Current.Reason == Wait.Unsupported && bad.Diagnostic.StartsWith(StoryRunner.MixedKey), "edited fixture");
        VNManager.BeginSession(null);
        Debug.Log($"P5b mixed simulated checks={checks}");
    }

    private static IEnumerator Authored(int route)
    {
        stage = "authored input " + route;
        var asset = Resources.Load<TextAsset>(StoryRunner.AuthoredKey);
        var source = FileManager.ReadConversation(asset, StoryRunner.AuthoredKey);
        var runner = VNManager.BeginInputTrial(source);
        MainMenu.instance.ContinueGame();
        while (Game == null || InputPanel.instance == null || InputPanel.instance.ActiveTrial == null) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        yield return null;
        var ui = new SerializedObject(InputPanel.instance);
        var field = (TMPro.TMP_InputField)ui.FindProperty("inputField").objectReferenceValue;
        var button = (Button)ui.FindProperty("accpectButton").objectReferenceValue;
        var screen = GameObject.Find("ScreenClick");
        var input = runner.Current;
        string value = route == 0 ? "Spiderman" : route == 1 ? "Ada Lin" : "A, B == C";
        Check(input.Instruction == 14 && input.NextInstruction == 17 && runner.InputTitle == "What is your name" &&
            runner.Origin.ResourceKey == StoryRunner.AuthoredKey && runner.NameCommits == 0, "authored input and name command");
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var registry = typeof(COMMANDS.CommandManager).GetField("database", flags).GetValue(COMMANDS.CommandManager.instance);
        var table = (System.Collections.Generic.Dictionary<string, Delegate>)registry.GetType().GetField("database", flags).GetValue(registry);
        var setName = (Action<string>)table["setplayername"];
        int calls = 0;
        table["setplayername"] = new Action<string>(argument =>
        {
            calls++;
            Check(argument == value && runner.Current.Reason == Wait.Assignment && runner.Current.Instruction == 17 &&
                !runner.SubmitText(input, "reentrant"), "registry received exactly one literal");
            setName(argument);
        });
        try
        {
            field.text = value;
            Click(button.gameObject);
            button.onClick.Invoke();
            while (runner.Current == input) yield return null;
        }
        finally { table["setplayername"] = setName; }
        Check(calls == 1 && runner.NameCommits == 1 && VNGameSave.activeFile.playerName == value &&
            !runner.SubmitText(input, "duplicate"), "single registry write through player name link");

        int[] expected = route == 0 ? new[] { 22, 23, 24, 24, 33, 37, 38, 39, 42, 43, 44, 56, 57 } :
            route == 1 ? new[] { 28, 29, 29, 30, 33, 37, 38, 39, 46, 47, 48, 56, 57 } :
            new[] { 28, 29, 29, 30, 33, 51, 52, 53, 56, 57 };
        StoryRunner.Step retired = null;
        foreach (int row in expected)
        {
            stage = "route " + route + " row " + row;
            if (row == 33 || row == 39)
            {
                while (!ChoicePanel.instance.isWaitingOnUserChoice) yield return null;
                var request = runner.Current;
                var layout = (VerticalLayoutGroup)new SerializedObject(ChoicePanel.instance).FindProperty("buttonLayoutGroup").objectReferenceValue;
                var buttons = layout.GetComponentsInChildren<Button>().Where(b => b.gameObject.activeInHierarchy).ToArray();
                int answer = row == 33 ? (route == 2 ? 1 : 0) : route;
                Check(buttons.Length == 2 && request.Reason == Wait.Choice && request.Instruction == row - 1 &&
                    !runner.Choose(retired, 0), "current authored choice only");
                Click(buttons[answer].gameObject);
                buttons[1 - answer].onClick.Invoke();
                while (runner.Current == request) yield return null;
                Check(!runner.Choose(request, answer) && runner.Origin.ChoiceIndex == answer, "selected arm");
                retired = request;
                continue;
            }
            while (!Game.prormpt.isShowing || Text.isBuilding || runner.Current.Reason != Wait.Confirm) yield return null;
            var step = runner.Current;
            Check(step.Instruction == row - 1 && runner.Line.rawData == source.GetLines()[row - 1] &&
                !Manager.isRunning && Manager.GetConversationQueue().Length == 0, "authored row " + row + " got " + (step.Instruction + 1));
            if (row == 22 || row == 28)
                Check(Text.currentText.Contains(value) && runner.Origin.BranchLine == 20, "actual name substitution");
            if (row >= 56) Check(runner.Origin == source.Origin, "back to physical root");
            Click(screen);
            Click(screen);
            while (runner.Current == step) yield return null;
        }
        while (Game.prormpt.isShowing) yield return null;
        yield return null;
        var history = HistoryManager.instance.history;
        Check(runner.Current.Reason == Wait.Finished && runner.Current.NextInstruction == 57 &&
            source.GetProgress() == 0 && runner.NameCommits == 1 &&
            history.Count(h => h.dialogue.currentDialogue == DialogueParser.Parse(source.GetLines()[55]).dialoguesData.rawData) == 1 &&
            history.Count(h => h.dialogue.currentDialogue == DialogueParser.Parse(source.GetLines()[56]).dialoguesData.rawData) == 1,
            "parent history exactly once");
        Debug.Log($"P5b mixed route={route} rows={string.Join(",", expected)} calls={calls} history={history.Count}");
        VNMenuManager.instance.Home();
        while (Game != null || MainMenu.instance == null) yield return null;
        yield return null;
        Check(Trial == null && VNGameSave.activeFile == null, "no residue");
    }

    private static IEnumerator Run()
    {
        while (MainMenu.instance == null || !LocalizationSettings.InitializationOperation.IsDone) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == "zh-Hans");
        Application.logMessageReceived += ObserveLog;
        if (Environment.GetCommandLineArgs().Contains("-p5Mixed"))
        {
            MixedSimulation();
            for (int route = 0; route < 3; route++)
            {
                var steps = Authored(route);
                try { while (steps.MoveNext()) yield return null; }
                finally { (steps as IDisposable)?.Dispose(); }
            }
            Check(errors == 0, "no runtime errors");
            stage = "mixed complete";
            yield break;
        }
        Simulate();

        StoryRunner.Step previous = null;
        for (int mode = 0; mode < 3; mode++)
        {
            stage = "panel " + mode;
            var source = Fixture();
            var runner = VNManager.BeginInputTrial(source);
            MainMenu.instance.ContinueGame();
            while (Game == null || InputPanel.instance == null || InputPanel.instance.ActiveTrial == null) yield return null;
            Game.SendMessage("OnApplicationFocus", true);
            yield return null;
            var panel = InputPanel.instance;
            var ui = new SerializedObject(panel);
            var field = (TMPro.TMP_InputField)ui.FindProperty("inputField").objectReferenceValue;
            var button = (Button)ui.FindProperty("accpectButton").objectReferenceValue;
            var screen = GameObject.Find("ScreenClick");
            var request = runner.Current;
            var ticket = panel.ActiveTrial;
            var file = VNGameSave.activeFile;
            string initial = file.playerName;
            Check(!Manager.isRunning && Manager.GetConversationQueue().Length == 0 &&
                request.Reason == Wait.TextInput && panel.isWaitingOnUserInput, "single writer");
            button.onClick.Invoke();
            Click(screen);
            field.text = Answer;
            yield return null;
            Check(button.gameObject.activeSelf && panel.ActiveTrial == ticket && ticket.Accepted == null &&
                request == runner.Current && file.playerName == initial && !runner.SubmitText(previous, Answer),
                "empty submit, screen, old request and editing cannot commit");
            previous = request;
            if (mode < 2)
            {
                if (mode == 0) panel.Hide();
                else Manager.StopConversation();
                button.onClick.Invoke();
                while (runner.Current.Reason != Wait.Cancelled) yield return null;
                Check(!panel.isWaitingOnUserInput && panel.ActiveTrial == null && ticket.Accepted == null &&
                    !runner.SubmitText(request, Answer) && file.playerName == initial &&
                    HistoryManager.instance.history.Count == 0, "cancel without commit " + mode);
            }
            else
            {
                Click(button.gameObject);
                field.text = "late";
                button.onClick.Invoke();
                Check(!panel.isWaitingOnUserInput && ticket.Accepted == Answer && panel.lastInput == Answer &&
                    file.playerName == initial, "button captures value before runner commit");
                var history = HistoryManager.instance.history;
                string[] expected = { "Inner " + Answer, "Outer", "Root" };
                for (int i = 0; i < expected.Length; i++)
                {
                    stage = "return " + i;
                    while (!Game.prormpt.isShowing || Text.isBuilding || runner.Current.Reason != Wait.Confirm) yield return null;
                    Check(runner.Current.Instruction == 6 + 2 * i && Text.currentText == expected[i] &&
                        history.Count == i && file.playerName == Answer && !runner.SubmitText(request, "late"),
                        "visible once " + i + " got " + Text.currentText);
                    var confirm = runner.Current;
                    Click(screen);
                    Click(screen);
                    while (runner.Current == confirm || history.Count == i) yield return null;
                    Check(history.Count == i + 1 && history[i].dialogue.currentDialogue == expected[i],
                        "one history entry " + i);
                }
                Check(runner.Current.Reason == Wait.Finished && runner.Current.NextInstruction == 11 &&
                    runner.Origin == source.Origin && source.GetProgress() == 0 && file.playerName == Answer &&
                    !Manager.isRunning && Manager.GetConversationQueue().Length == 0, "exact root end");
                Debug.Log("P5b nested rows=7,9,11 history=3 name=" + file.playerName);
            }
            VNMenuManager.instance.Home();
            while (Game != null || MainMenu.instance == null) yield return null;
            yield return null;
            Check(Trial == null && VNGameSave.activeFile == null && !VariableStore.HasVariable(Variable),
                "no residue " + mode);
        }
        Check(errors == 0, "no runtime errors");
        stage = "complete";
    }
}
#endif
