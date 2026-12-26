#if UNITY_EDITOR
// Copy to Assets/FlowerTrial.cs in a disposable project. Needs access to the runtime assembly's internals.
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
public static class FlowerTrial
{
    private const string Timer = "Goldfish.FlowerTrial.Deadline";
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
    private static readonly bool Staged = Environment.GetCommandLineArgs().Contains("-runnerStage");
    private static StoryRunner StartSample() => Staged
        ? VNManager.BeginStageTrial(StoryRunner.StageSample.Flowers) : VNManager.BeginFlowerTrial();

    static FlowerTrial() => EditorApplication.update += Tick;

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
        Debug.Log($"P5b exit={result} checks={checks} errors={errors} stage={stage}");
        EditorApplication.Exit(result);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(stage + " " + label);
        checks++;
    }

    private static DialogueSegmentMap map;

    private static Conversation Read() => FileManager.ReadConversation(
        Resources.Load<TextAsset>(StoryRunner.FlowerKey), StoryRunner.FlowerKey);

    private static void Scores(int answer)
    {
        Check(VariableStore.TryGetValue("Raelin.love", out var r) &&
            VariableStore.TryGetValue("Stella.love", out var s) &&
            Convert.ToDouble(r) == (answer == 0 ? 42 : 32) && Convert.ToDouble(s) == (answer == 1 ? 37 : 27),
            "typed scores for answer " + answer);
    }

    private static void VerifyResult(StoryRunner runner, int answer)
    {
        int row = answer == 0 ? 20 : 24;
        var reward = runner.RewardOrigin;
        var origin = runner.Origin;
        Check(reward.ChoiceIndex == answer && reward.BranchLine == 10 && reward.ReturnLine == 17 &&
            reward.SourceLine(0) == (answer == 0 ? 13 : 15), "choice assignment route");
        Check(origin.Parent == reward.Parent && origin.BranchLine == 18 && origin.ReturnLine == 26 &&
            origin.Branch == (answer == 0 ? DialogueOrigin.Route.If : DialogueOrigin.Route.Else) &&
            origin.SourceLine(0) == row, "condition route");
        Check(runner.Current.Instruction == row - 1 && runner.Current.NextInstruction == 27 &&
            runner.Current.SegmentOffset == 0, "physical result and parent heading");
        Check(runner.Line.rawData == Read().GetLines()[row - 1], "authored line");
        // A detached one-row view supplies evidence to the existing read resolver without granting credit.
        var view = new Conversation(new System.Collections.Generic.List<string> { runner.Line.rawData });
        view.SetOrigin(origin);
        var key = map.Resolve(view, view.SegmentSource(0, 1))?.Single();
        Check(key == "zh-Hans:flowers/higher-" + (answer == 0 ? "raelin" : "stella") + "/result@1",
            "verified branch identity");
        Scores(answer);
    }

    private static void Simulate()
    {
        stage = "simulation";
        var invalid = StartSample();
        var edited = Read();
        edited.GetLines()[12] = "$Raelin.love += 999";
        invalid.BeginFlowers(edited);
        Check(invalid.Current.Reason == Wait.Unsupported && invalid.Diagnostic.StartsWith(StoryRunner.FlowerKey) &&
            !VariableStore.HasVariable("Raelin.love"), "mutated source rejected before setup");
        VNManager.BeginSession(null);

        var badType = StartSample();
        badType.BeginFlowers(Read());
        VariableStore.TrySetValue("Stella.love", "27");
        Check(!badType.Choose(badType.Current, 0) && badType.Current.Reason == Wait.Unsupported &&
            badType.Diagnostic.StartsWith(StoryRunner.FlowerKey + ":13:") &&
            VariableStore.TryGetValue("Raelin.love", out var score) && (int)score == 32,
            "invalid operand rejected before reward");
        VNManager.BeginSession(null);

        var cancelled = StartSample();
        cancelled.BeginFlowers(Read());
        var old = cancelled.Current;
        cancelled.Cancel();
        Check(!cancelled.Choose(old, 0), "cancelled choice rejected");
        Scores(-1);
        VNManager.BeginSession(null);

        for (int answer = 0; answer < 2; answer++)
        {
            // The simulation has no Unity renderer. The live cases below exercise the staged route.
            var runner = VNManager.BeginFlowerTrial();
            var root = Read();
            runner.BeginFlowers(root);
            var choice = runner.Current;
            Check(choice.Reason == Wait.Choice && choice.Instruction == 9 && choice.NextInstruction == -1,
                "unresolved choice");
            Check(!runner.Choose(old, answer) && !runner.Choose(choice, -1) && !runner.Choose(choice, 2) &&
                !runner.Complete(choice) && runner.Confirm(choice, 1) == Result.Rejected, "invalid inputs");
            Scores(-1);
            // Match the legacy object-backed variable, including an integer seed and double reward.
            int writes = 0;
            var table = VariableStore.GetDatabase(answer == 0 ? "Raelin" : "Stella").Variables;
            var original = table["love"];
            table["love"] = new VariableStore.Variable<object>(null, original.Get, value =>
            {
                writes++;
                Check(value is double && runner.Current.Reason == Wait.Assignment &&
                    !runner.Choose(choice, answer), "re-entrant setter cannot repeat reward");
                original.Set(value);
            });
            Check(runner.Choose(choice, answer) && !runner.Choose(choice, answer) &&
                !runner.Choose(choice, 1 - answer), "one accepted answer");
            var reveal = runner.Current;
            VerifyResult(runner, answer);
            Check(runner.Complete(reveal) && !runner.Complete(reveal), "one completion");
            var waiting = runner.Current;
            Check(waiting.Reason == Wait.Confirm && waiting.NextInstruction == 27 &&
                runner.Confirm(waiting, 2) == Result.Advance && runner.Confirm(waiting, 3) == Result.Rejected,
                "one return to parent");
            var heading = runner.Current;
            Check(heading.Instruction == 27 && runner.Origin == root.Origin && runner.Line.rawData == root.GetLines()[27] &&
                !runner.Choose(choice, answer) && runner.Complete(heading), "parent provenance");
            Check(runner.Confirm(runner.Current, 4) == Result.Advance && runner.Current.Reason == Wait.Finished &&
                runner.Current.NextInstruction == 28 && root.GetProgress() == 0, "stop before comparisons");
            Scores(answer);
            Check(writes == 1, "single setter invocation");
            VNManager.BeginSession(null);
        }
        Debug.Log($"P5b simulated checks={checks}");
    }

    private static void Click(GameObject target)
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(target, data, ExecuteEvents.pointerClickHandler);
    }

    private static bool Waiting => Game.prormpt.isShowing && !Text.isBuilding && Trial.Current.Reason == Wait.Confirm;

    private static IEnumerator Run()
    {
        while (MainMenu.instance == null || !LocalizationSettings.InitializationOperation.IsDone) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == "zh-Hans");
        Application.logMessageReceived += ObserveLog;
        Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
            Resources.Load<TextAsset>, out map, out _), "read manifest");
        Simulate();

        stage = "cancel panel";
        var cancelled = StartSample();
        MainMenu.instance.ContinueGame();
        while (Game == null || ChoicePanel.instance == null || !ChoicePanel.instance.isWaitingOnUserChoice)
            yield return null;
        var old = cancelled.Current;
        var closed = ChoicePanel.instance;
        var decision = closed.lastDecision;
        Manager.StopConversation();
        Check(cancelled.Current.Reason == Wait.Cancelled && !closed.isWaitingOnUserChoice &&
            decision.answerIndex == -1 && !cancelled.Choose(old, 0), "cancel leaves request unanswered");
        Scores(-1);
        VNMenuManager.instance.Home();
        while (Game != null || MainMenu.instance == null) yield return null;
        yield return null;
        StoryRunner previous = null;
        StoryRunner.Step retired = null;
        for (int answer = 0; answer < 2; answer++)
        {
            stage = "live choice " + answer;
            var runner = StartSample();
            MainMenu.instance.ContinueGame();
            while (Game == null || ChoicePanel.instance == null || !ChoicePanel.instance.isWaitingOnUserChoice)
                yield return null;
            Game.SendMessage("OnApplicationFocus", true);
            yield return null;

            var panel = ChoicePanel.instance;
            var request = runner.Current;
            var layout = (VerticalLayoutGroup)new SerializedObject(panel).FindProperty("buttonLayoutGroup").objectReferenceValue;
            var buttons = layout.GetComponentsInChildren<Button>().Where(b => b.gameObject.activeInHierarchy).ToArray();
            var screen = GameObject.Find("ScreenClick");
            Check(buttons.Length == 2 && panel.lastDecision.choices.SequenceEqual(new[] { "Raelin", "Stella" }) &&
                panel.lastDecision.question == runner.Line.dialoguesData.rawData, "authored choices");
            Check(Trial == runner && request.Reason == Wait.Choice && !Manager.isRunning &&
                Manager.GetConversationQueue().Length == 0, "Say has a single owner");
            if (previous != null)
                Check(!previous.Choose(retired, answer) && !runner.Choose(retired, answer), "previous session answer");
            Click(screen);
            Check(panel.isWaitingOnUserChoice && runner.Current == request, "screen cannot choose");
            Scores(-1);
            Click(buttons[answer].gameObject);
            buttons[answer].onClick.Invoke();
            buttons[1 - answer].onClick.Invoke();
            Click(screen);
            Check(!panel.isWaitingOnUserChoice && panel.lastDecision.answerIndex == answer,
                "duplicate and conflicting answers ignored");

            stage = "live result " + answer;
            while (!Waiting) yield return null;
            VerifyResult(runner, answer);
            var branch = runner.Current;
            var confirmed = runner.ConfirmedStage;
            if (Staged)
                Check(confirmed.Speech.Line == branch.Instruction + 1 && confirmed.Speech.Label == "" &&
                    confirmed.Speech.ActorId == null && confirmed.Speech.Text == Text.currentText &&
                    runner.PendingStage == null && Game.isnarrator, "settled branch narration");
            string result = runner.Line.dialoguesData.rawData;
            Check(Text.currentText == result && HistoryManager.instance.history.Count == 0,
                "branch visible once before returning");
            buttons[1 - answer].onClick.Invoke();
            Check(!runner.Choose(request, 1 - answer) && !runner.Complete(branch), "late result rejected");
            Scores(answer);
            Click(screen);
            Click(screen);
            stage = "live parent " + answer;
            while (!Waiting || runner.Current == branch) yield return null;
            var history = HistoryManager.instance.history;
            Check(runner.Current.Instruction == 27 && runner.Origin.Parent == null &&
                Text.currentText == Read().GetLines()[27] && history.Count == 1 && history[0].dialogue.currentDialogue == result,
                "parent header after one child");
            if (Staged)
                Check(confirmed != runner.ConfirmedStage && runner.ConfirmedStage.Speech.Line == 28 &&
                    runner.ConfirmedStage.Speech.Text == Text.currentText && !runner.RestoreStage(branch),
                    "parent replaces only the confirmed child");
            var heading = Read();
            heading.SetProgress(27);
            Check(map.Resolve(heading, heading.SegmentSource(27, 1)) == null, "unmapped parent has no read ID");
            Check(runner.Confirm(branch, frame) == Result.Rejected && !runner.Choose(request, answer),
                "late confirmation cannot leave parent");
            Click(screen);
            Click(screen);
            while (runner.Current.Reason != Wait.Finished || Game.prormpt.isShowing) yield return null;
            yield return null;
            Check(history.Count == 2 && history[1].dialogue.currentDialogue == Read().GetLines()[27] &&
                runner.Current.NextInstruction == 28 && !Manager.isRunning && Manager.GetConversationQueue().Length == 0,
                "parent captured exactly once");
            Scores(answer);
            Debug.Log($"P5b route answer={answer} reward={runner.RewardOrigin.SourceLine(0)} result={branch.Instruction + 1} parent=28 history={history.Count}");
            previous = runner;
            retired = request;
            VNMenuManager.instance.Home();
            while (Game != null || MainMenu.instance == null) yield return null;
            yield return null;
            Check(Trial == null && VNGameSave.activeFile == null && !VariableStore.HasVariable("Raelin.love") &&
                !VariableStore.HasVariable("Stella.love"), "no session residue");
        }
        Check(errors == 0, "no runtime errors");
        stage = "complete";
    }
}
#endif
