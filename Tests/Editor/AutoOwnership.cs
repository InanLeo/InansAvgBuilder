// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod AutoOwnership.Begin.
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
public static class AutoOwnership
{
    private const string Timer = "Goldfish.AutoOwnership.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static Button screen;
    private static Button auto;
    private static AutoReader reader;
    private static System.Collections.Generic.List<string> lines;
    private static float start, pausedAt, duration, due;
    private static int mark;
    private static bool Waiting => !game.conversationManager.architect.isBuilding && game.prormpt.isShowing;
    private static bool Printing => game.conversationManager.architect.isBuilding;
    private static DialogueSystem game;

    static AutoOwnership()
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
        Debug.Log($"P3c step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} held={action?.IsPressed()} prompts={prompts} errors={errors} t={Time.time:F3} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3c exit={code} step={step} checks={checks} failures={failures}");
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
                    Toggle();
                    Check(reader.isOn && prompts == 1, "Auto starts immediately on completed text");
                    Delay(0.25f);
                    break;
                case 2:
                    Replay();
                    break;
                case 3:
                case 6:
                case 12:
                case 16:
                case 21:
                    if (!Printing)
                        return;
                    mark = prompts;
                    Toggle();
                    Check(reader.isOn && prompts == mark, "Auto starts during reveal without advancing");
                    break;
                case 4:
                case 7:
                case 13:
                case 17:
                case 22:
                    if (!Waiting)
                        return;
                    Check(Cursor == 2 && prompts == mark, "completed opening waits");
                    start = Time.time;
                    if (step != 4)
                        Delay(0.55f);
                    break;
                case 5:
                    if (prompts == mark)
                        return;
                    duration = Time.time - start;
                    Check(prompts == mark + 1 && duration >= 1.4f && duration < 1.8f, $"control delay {duration:F3}");
                    Replay();
                    break;
                case 8:
                    pausedAt = Time.time;
                    VNMenuManager.instance.OpenConfigPage();
                    Delay(2.2f);
                    break;
                case 9:
                    Check(Stable && reader.isOn, "settings pause");
                    UIConfirmationMenu.instance.Show("Test", new UIConfirmationMenu.ConfirmationButton(null));
                    ConfigMenu.instance.Close(true);
                    Delay(2.1f);
                    break;
                case 10:
                    Check(Stable && reader.isOn, "modal still owns input after menu closes");
                    UIConfirmationMenu.instance.Hide();
                    start += Time.time - pausedAt;
                    break;
                case 11:
                    if (prompts == mark && Time.time - start < 2.5f)
                        return;
                    Check(prompts == mark + 1 && Mathf.Abs(Time.time - start - duration) < 0.16f,
                        $"resumes remaining delay {Time.time - start:F3}");
                    Replay();
                    break;
                case 14:
                    pausedAt = Time.time;
                    Focus(false);
                    Delay(2.2f);
                    break;
                case 15:
                    Check(Stable && reader.isOn, "focus callback pauses");
                    Focus(true);
                    start += Time.time - pausedAt;
                    step = 30;
                    return;
                case 30:
                    if (prompts == mark && Time.time - start < 2.5f)
                        return;
                    Check(prompts == mark + 1 && Mathf.Abs(Time.time - start - duration) < 0.16f,
                        $"focus resumes remaining delay {Time.time - start:F3}");
                    Replay();
                    step = 16;
                    return;
                case 18:
                    VNMenuManager.instance.OpenLoadPage();
                    Delay(0.3f);
                    break;
                case 19:
                    SaveAndLoadMenu.instance.Close(true);
                    Delay(0.15f);
                    break;
                case 20:
                    Send(Key.Enter);
                    step = 31;
                    Delay(0.2f);
                    return;
                case 31:
                    Send();
                    Check(!reader.isOn && performed == 1 && prompts == mark + 1, "fresh Enter takes over");
                    Delay(2.6f);
                    break;
                case 32:
                    Check(Cursor == 6 && !reader.isOn && prompts == mark + 1, "cancelled timer stays retired");
                    Replay();
                    step = 21;
                    return;
                case 23:
                    VNMenuManager.instance.OpenConfigPage();
                    reader.Disable();
                    Delay(0.2f);
                    break;
                case 24:
                    Toggle();
                    Check(Stable && !reader.isOn, "menu rejects new Auto work");
                    ConfigMenu.instance.Close(true);
                    Delay(2.4f);
                    break;
                case 25:
                    Check(Stable && !reader.isOn, "dismissal cannot restart cancelled Auto");
                    Replay();
                    break;
                case 26:
                    if (!Printing)
                        return;
                    reader.Enable_QuickAutoRead();
                    Check(reader.isOn && !game.prormpt.CanShowPrormpt, "quick read suppresses prompt");
                    Click();
                    Delay(2.2f);
                    break;
                case 27:
                    Check(!reader.isOn && game.prormpt.CanShowPrormpt && Cursor == 2 && Waiting,
                        "manual takeover restores continue prompt");
                    game.prormpt.CanShowPrormpt = true;
                    Replay();
                    break;
                case 28:
                    if (!Printing)
                        return;
                    mark = prompts;
                    reader.Enable_QuickAutoRead();
                    VNMenuManager.instance.OpenConfigPage();
                    Delay(2.3f);
                    break;
                case 29:
                    Check(Stable && reader.isOn, "quick-read cannot fire under menu");
                    ConfigMenu.instance.Close(true);
                    Delay(0.15f);
                    step = 33;
                    return;
                case 33:
                    Check(Stable, "quick-read keeps its delay");
                    Delay(0.65f);
                    break;
                case 34:
                    Check(prompts == mark + 1 && !reader.isOn && game.prormpt.CanShowPrormpt, "quick-read resumes once");
                    Replay();
                    break;
                case 35:
                    if (!Waiting || Cursor != 2)
                        return;
                    mark = prompts;
                    Focus(false);
                    Send(Key.Enter);
                    Delay(0.2f);
                    break;
                case 36:
                    Check(performed == 2 && action.IsPressed() && Stable, "unfocused confirm blocked");
                    Focus(true);
                    Delay(0.2f);
                    break;
                case 37:
                    Click();
                    Check(Stable, "held confirm requires release on refocus");
                    Send();
                    Delay(0.2f);
                    break;
                case 38:
                    Send(Key.Space);
                    Delay(0.2f);
                    break;
                case 39:
                    Send();
                    Check(performed == 3 && prompts == mark + 1, "fresh Space accepted after focus recovery");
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
