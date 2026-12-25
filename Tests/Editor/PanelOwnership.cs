// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod PanelOwnership.Begin.
using System;
using System.IO;
using System.Linq;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;

[InitializeOnLoad]
public static class PanelOwnership
{
    private const string Timer = "Goldfish.PanelOwnership.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static Button screen;
    private static int branch;
    private static float due;
    private static bool release;
    private static ChoicePanel choice;
    private static Button[] buttons;
    private static InputPanel input;
    private static TMPro.TMP_InputField field;
    private static Button accept;

    private static void Tap(params Key[] keys)
    {
        Send(keys);
        release = true;
        Delay(0.12f);
    }
    private static int mark;
    private static bool Waiting => !game.conversationManager.architect.isBuilding && game.prormpt.isShowing;
    private static DialogueSystem game;

    static PanelOwnership()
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

    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok)
            failures++;
        Debug.Log($"P3e step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} held={action?.IsPressed()} prompts={prompts} errors={errors} t={Time.time:F3} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3e exit={code} step={step} checks={checks} failures={failures}");
        if (previous != null)
            InputSystem.settings = previous;
        EditorApplication.Exit(code);
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0)
            return;

        double now = EditorApplication.timeSinceStartup;
        if (now > deadline)
        {
            Finish(3);
            return;
        }
        if (!EditorApplication.isPlaying || Time.frameCount < 10 || now < next)
            return;

        try
        {
            if (Time.time < due)
                return;
            if (release)
            {
                release = false;
                Send();
                Delay(0.12f);
                return;
            }
            next = now;
            switch (step)
            {
                case 0:
                    Application.logMessageReceived += OnLog;
                    previous = InputSystem.settings;
                    InputSystem.settings = UnityEngine.Object.Instantiate(previous);
                    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    keyboard = InputSystem.AddDevice<Keyboard>();
                    MainMenu.instance.ClickStartNewGame();
                    break;
                case 1:
                    game = DialogueSystem.instance;
                    if (game == null || !Waiting)
                        return;
                    Bind();
                    Focus(true);
                    screen = GameObject.Find("ScreenClick").GetComponent<Button>();
                    game.onUserPrompt_Next += () => prompts++;
                    Check(Cursor == 2 && !game.autoReader.isOn, "manual opening");
                    choice = ChoicePanel.instance;
                    input = InputPanel.instance;
                    field = (TMPro.TMP_InputField)new SerializedObject(input).FindProperty("inputField").objectReferenceValue;
                    accept = (Button)new SerializedObject(input).FindProperty("accpectButton").objectReferenceValue;
                    Flowers();
                    break;
                case 2:
                    if (!choice.isWaitingOnUserChoice)
                        return;
                    mark = prompts;
                    Check(Cursor == 9 && Values(32, 27), "flower setup");
                    var layout = (VerticalLayoutGroup)new SerializedObject(choice).FindProperty("buttonLayoutGroup").objectReferenceValue;
                    buttons = layout.GetComponentsInChildren<Button>().Where(b => b.gameObject.activeInHierarchy).ToArray();
                    Check(buttons.Length == 2, "two scene choices");
                    Tap(Key.Backquote);
                    break;
                case 3:
                    Check(!HistoryManager.instance.logManager.isOpen, "choice owns log shortcut");
                    HistoryManager.instance.logManager.Close();
                    Delay(0.15f);
                    break;
                case 4:
                    Send(Key.Enter);
                    Delay(0.15f);
                    break;
                case 5:
                    Check(action.IsPressed() && prompts == mark && choice.isWaitingOnUserChoice,
                        "held Enter cannot confirm dialogue behind choice");
                    // A genuine pointer dispatch followed by forced duplicate listener delivery.
                    Press(buttons[branch]);
                    Check(!choice.isWaitingOnUserChoice && choice.lastDecision.answerIndex == branch, "first selection");
                    buttons[branch].onClick.Invoke();
                    buttons[1 - branch].onClick.Invoke();
                    Check(choice.lastDecision.answerIndex == branch, "duplicate and conflicting callbacks ignored");
                    Click();
                    Delay(0.3f);
                    break;
                case 6:
                    if (!Waiting)
                        return;
                    Click();
                    Check(prompts == mark, "held confirm cannot skip branch narration");
                    Check(Outcome && game.conversationManager.conversation.fileStartIndex == (branch == 0 ? 19 : 23),
                        "selected child and exactly one affection change");
                    Tap();
                    break;
                case 7:
                    mark = prompts;
                    Tap(Key.Space);
                    break;
                case 8:
                    if (!Waiting)
                        return;
                    Check(Outcome && Cursor == 27 && game.conversationManager.GetConversationQueue().Length == 1 &&
                        prompts == mark + 1, "one fresh confirm returns to parent once");
                    if (branch++ == 0)
                    {
                        Flowers();
                        step = 2;
                        return;
                    }
                    game.prormpt.Hide();
                    game.Say(new System.Collections.Generic.List<string>
                    {
                        "input \"What is your name\"", "narrator \"Name: <input>\"", "narrator \"Next\""
                    });
                    break;
                case 9:
                    if (!input.isWaitingOnUserInput)
                        return;
                    mark = prompts;
                    accept.onClick.Invoke();
                    Check(input.isWaitingOnUserInput && !accept.gameObject.activeSelf, "empty text rejected");
                    field.text = "Test Name";
                    Check(accept.gameObject.activeSelf, "nonempty text enables submit");
                    Tap(Key.Space);
                    break;
                case 10:
                    Check(prompts == mark && Cursor == 0, "space in text entry stays with panel");
                    Send(Key.Enter);
                    Delay(0.15f);
                    break;
                case 11:
                    Check(prompts == mark && input.isWaitingOnUserInput && action.IsPressed(), "Enter stays with text entry");
                    Press(accept);
                    Check(!input.isWaitingOnUserInput && input.lastInput == "Test Name", "accepted original text");
                    field.text = "Late";
                    accept.onClick.Invoke();
                    Check(input.lastInput == "Test Name", "duplicate submit cannot replace accepted text");
                    Click();
                    Delay(0.3f);
                    break;
                case 12:
                    if (!Waiting)
                        return;
                    Click();
                    Check(Cursor == 1 && prompts == mark && game.dialogueContainer.dialogueText.text.Contains("Test Name"),
                        "held Enter leaves interpolated line intact");
                    Tap();
                    break;
                case 13:
                    mark = prompts;
                    Tap(Key.Space);
                    break;
                case 14:
                    Check(Cursor == 2 && prompts == mark + 1, "fresh confirm advances after text submission");
                    Check(errors == 0, "no input errors");
                    Finish(failures == 0 ? 0 : 2);
                    return;
            }
            step++;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Finish(4);
        }
    }

    private static void Delay(float seconds) => due = Time.time + seconds;
    private static void Focus(bool value) =>
        game.SendMessage("OnApplicationFocus", value, SendMessageOptions.DontRequireReceiver);

    private static void Flowers()
    {
        game.prormpt.Hide();
        game.Say(new Conversation(FileManager.ReadTextAsset(Resources.Load<TextAsset>("Dialogue Files/testing/Load2")), 6));
    }

    private static bool Values(int a, int b) =>
        VariableStore.TryGetValue("Raelin.love", out var first) && Convert.ToInt32(first) == a &&
        VariableStore.TryGetValue("Stella.love", out var second) && Convert.ToInt32(second) == b;

    private static bool Outcome => branch == 0 ? Values(42, 27) : Values(32, 37);

    private static int Cursor => game.conversationManager.conversationProgress;

    private static void Bind()
    {
        var player = UnityEngine.Object.FindFirstObjectByType<PlayerInput>();
        UnityEngine.InputSystem.Users.InputUser.PerformPairingWithDevice(keyboard, player.user);
        player.actions.devices = new InputDevice[] { keyboard };
        action = player.actions["Next"];
        performed = 0;
        action.performed += Observe;
        Check(action.enabled, "Next enabled");
    }

    private static void OnLog(string message, string stack, LogType type)
    {
        if ((type == LogType.Exception || type == LogType.Error) &&
            (message.Contains("Next") || stack.Contains("PlayerInputManager")))
            errors++;
    }

    private static void Observe(InputAction.CallbackContext context)
    {
        performed++;
    }

    private static void Send(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

    // Dispatch to the scene's bound button without OS input or a physical pointer raycast.
    private static void Click() => Press(screen);

    private static void Press(Button button)
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
    }
}
