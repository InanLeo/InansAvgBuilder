// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod HistoryOwnership.Begin.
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
public static class HistoryOwnership
{
    private const string Timer = "Goldfish.HistoryOwnership.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static Button screen;
    private static Button auto;
    private static AutoReader reader;
    private static System.Collections.Generic.List<string> lines;
    private static float due, closed;
    private static int count;
    private static bool release, mixed;
    private static string live;
    private static HistoryManager history;
    private static HistoryLogManager log;
    private static string Text => game.dialogueContainer.dialogueText.text;
    private static bool Restored => !history.isViewHistory && reader.allowToggle &&
        game.conversationManager.allowUserprompts && Waiting && Text == live &&
        Cursor == 6 && history.history.Count == count;

    private static void Mixed(InputAction.CallbackContext context)
    {
        mixed = true;
        Click();
    }

    private static void Tap(params Key[] keys)
    {
        Send(keys);
        release = true;
        Delay(0.12f);
    }
    private static int mark;
    private static bool Waiting => !game.conversationManager.architect.isBuilding && game.prormpt.isShowing;
    private static bool Printing => game.conversationManager.architect.isBuilding;
    private static DialogueSystem game;

    static HistoryOwnership()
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
        Debug.Log($"P3d step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} held={action?.IsPressed()} prompts={prompts} errors={errors} t={Time.time:F3} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3d exit={code} step={step} checks={checks} failures={failures}");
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
                    reader = game.autoReader;
                    Focus(true);
                    lines = game.conversationManager.conversation.GetLines();
                    screen = GameObject.Find("ScreenClick").GetComponent<Button>();
                    auto = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                        .Single(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i =>
                            b.onClick.GetPersistentTarget(i) == reader && b.onClick.GetPersistentMethodName(i) == "Toggle_Auto"));
                    game.onUserPrompt_Next += () => prompts++;
                    Check(Cursor == 2 && !reader.isOn, "manual opening");
                    history = HistoryManager.instance;
                    log = history.logManager;
                    Send(Key.Space);
                    Delay(0.2f);
                    break;
                case 2:
                    Send();
                    Delay(0.25f);
                    break;
                case 3:
                    if (!Waiting)
                        return;
                    count = history.history.Count;
                    live = Text;
                    Check(Cursor == 6 && count > 0 && prompts == 1, "live line and history");
                    Tap(Key.LeftArrow);
                    break;
                case 4:
                    Check(history.isViewHistory && Text == history.history.Last().dialogue.currentDialogue &&
                        !reader.allowToggle && !game.conversationManager.allowUserprompts, "review owns input");
                    Tap(Key.Space);
                    break;
                case 5:
                    Check(Restored && prompts == 2, "Space returns without advancing");
                    Tap(Key.LeftArrow);
                    break;
                case 6:
                    Check(history.isViewHistory, "second review");
                    Tap(Key.Backquote);
                    break;
                case 7:
                    Check(log.isOpen, "log over history");
                    Tap(Key.RightArrow);
                    break;
                case 8:
                    Check(history.isViewHistory && log.isOpen, "log blocks history forward");
                    Tap(Key.Backquote);
                    break;
                case 9:
                    Check(!log.isOpen && history.isViewHistory, "toggle resumes review");
                    if (!history.isViewHistory)
                        history.GoBack();
                    action.actionMap["HistoryForward"].performed += Mixed;
                    Tap(Key.RightArrow);
                    break;
                case 10:
                    action.actionMap["HistoryForward"].performed -= Mixed;
                    Check(mixed && Restored && prompts == 2, "Right and same-frame screen click only restore live text");
                    if (!Restored)
                        Debug.Log("P3d unexpected advance before log control");
                    mark = prompts;
                    Tap(Key.Backquote);
                    break;
                case 11:
                    Check(log.isOpen, "open log over dialogue");
                    Tap(Key.LeftArrow);
                    break;
                case 12:
                    Check(!history.isViewHistory, "log blocks history back");
                    Click();
                    Delay(0.2f);
                    break;
                case 13:
                    Check(prompts == mark, "log blocks screen click");
                    Send(Key.Enter);
                    Delay(0.2f);
                    break;
                case 14:
                    Check(prompts == mark && Restored, "log blocks Enter and preserves cursor");
                    log.Close();
                    Click();
                    Delay(0.25f);
                    break;
                case 15:
                    Click();
                    Delay(0.2f);
                    break;
                case 16:
                    Check(prompts == mark && Restored, "close frame and held Enter cannot advance");
                    Tap();
                    break;
                case 17:
                    Tap(Key.Space);
                    break;
                case 18:
                    if (!Waiting)
                        return;
                    Check(prompts == mark + 1 && Cursor == 7, "fresh Space advances once");
                    Replay();
                    break;
                case 19:
                    if (!Printing)
                        return;
                    mark = prompts;
                    Toggle();
                    break;
                case 20:
                    if (!Waiting)
                        return;
                    Delay(0.45f);
                    break;
                case 21:
                    Tap(Key.Backquote);
                    break;
                case 22:
                    Check(log.isOpen && reader.isOn, "log opened during Auto");
                    Delay(2.1f);
                    break;
                case 23:
                    Check(log.isOpen && reader.isOn && Stable, "log pauses Auto past original deadline");
                    Tap(Key.Backquote);
                    break;
                case 24:
                    Check(!log.isOpen && reader.isOn && Stable, "closing log keeps remaining reading time");
                    closed = Time.time;
                    break;
                case 25:
                    float elapsed = Time.time - closed;
                    if (prompts == mark && elapsed < 4f)
                        return;
                    Check(reader.isOn && prompts == mark + 1 && elapsed > 0.5f && elapsed < 1.2f,
                        $"Auto resumes once after remaining delay, {elapsed:F3}s after close check");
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
    private static bool Stable => Cursor == 2 && prompts == mark;
    private static void Focus(bool value) =>
        game.SendMessage("OnApplicationFocus", value, SendMessageOptions.DontRequireReceiver);

    private static void Toggle() => ExecuteEvents.Execute(auto.gameObject,
        new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);

    private static void Replay()
    {
        reader.Disable();
        game.prormpt.Hide();
        game.Say(new Conversation(lines, 2));
    }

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
    private static void Click()
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(screen.gameObject, data, ExecuteEvents.pointerClickHandler);
    }
}
