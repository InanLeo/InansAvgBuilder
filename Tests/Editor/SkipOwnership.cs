// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod SkipOwnership.Begin.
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
public static class SkipOwnership
{
    private const string Timer = "Goldfish.SkipOwnership.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static AutoReader reader;
    private static bool savedUnread;
    private static System.Collections.Generic.List<string> lines;
    private static float start, due;
    private static Button skipButton;
    private static int mark;
    private static bool Waiting => !game.conversationManager.architect.isBuilding && game.prormpt.isShowing;
    private static bool Printing => game.conversationManager.architect.isBuilding;
    private static DialogueSystem game;

    static SkipOwnership()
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
        Debug.Log($"P3i step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} held={action?.IsPressed()} prompts={prompts} errors={errors} t={Time.time:F3} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        if (reader != null) VN_Configuration.activeConfig.skipUnreadText = savedUnread;
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3i exit={code} step={step} checks={checks} failures={failures}");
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
                    Focus(true);
                    // These timing tests intentionally fast-forward an unversioned queue.
                    savedUnread = VN_Configuration.activeConfig.skipUnreadText;
                    VN_Configuration.activeConfig.skipUnreadText = true;
                    reader = game.autoReader;
                    lines = game.conversationManager.conversation.GetLines();
                    game.onUserPrompt_Next += () => prompts++;
                    skipButton = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                        .Single(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i =>
                            b.onClick.GetPersistentTarget(i) == reader && b.onClick.GetPersistentMethodName(i) == "Toggle_Skip"));
                    Replay();
                    break;
                case 2:
                case 7:
                    if (!Printing)
                        return;
                    mark = prompts;
                    start = Time.time;
                    skipButton.onClick.Invoke();
                    Check(reader.isOn && reader.skip && prompts == mark, "Skip enabled during reveal");
                    if (step == 7)
                        Focus(false);
                    Delay(0.02f);
                    break;
                case 3:
                    VNMenuManager.instance.OpenConfigPage();
                    Delay(0.3f);
                    break;
                case 4:
                    Check(reader.isOn && reader.skip && Cursor == 2 && prompts == mark, "settings pause Skip");
                    Focus(false);
                    ConfigMenu.instance.Close(true);
                    Delay(0.2f);
                    break;
                case 5:
                    Check(reader.isOn && prompts == mark && Cursor == 2, "focus loss survives menu close");
                    Focus(true);
                    start = Time.time;
                    break;
                case 6:
                    if (prompts == mark && Time.time - start < 0.5f)
                        return;
                    float elapsed = Time.time - start;
                    Check(prompts == mark + 1 && elapsed >= 0.015f && elapsed < 0.05f,
                        $"remaining Skip time {elapsed:F3}");
                    reader.Disable();
                    Replay();
                    break;
                case 8:
                    Delay(0.25f);
                    break;
                case 9:
                    Check(Cursor == 2 && prompts == mark, "focus loss pauses Skip independently");
                    reader.Disable();
                    Focus(true);
                    Delay(0.2f);
                    break;
                case 10:
                    Check(!reader.isOn && !reader.skip && prompts == mark, "no resume after cancellation");
                    Replay();
                    break;
                case 11:
                    if (!Printing)
                        return;
                    mark = prompts;
                    start = Time.time;
                    skipButton.onClick.Invoke();
                    break;
                case 12:
                    if (prompts == mark && Time.time - start < 0.5f)
                        return;
                    float control = Time.time - start;
                    Check(prompts == mark + 1 && control >= 0.045f && control < 0.08f, $"Skip control {control:F3}");
                    Send(Key.Space);
                    Delay(0.18f);
                    break;
                case 13:
                    Send();
                    Check(!reader.isOn && prompts == mark + 2, "manual takeover stops Skip");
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

}
