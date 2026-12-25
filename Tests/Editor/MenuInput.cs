// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod MenuInput.Begin.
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
public static class MenuInput
{
    private const string Timer = "Goldfish.MenuInput.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static Button screen;
    private static int closeFrame;
    private static bool echoSubmit;
    private static DialogueSystem game;

    static MenuInput()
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
        Debug.Log($"P3 step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} held={action?.IsPressed()} prompts={prompts} errors={errors} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3 exit={code} step={step} checks={checks} failures={failures}");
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
            next = now + 0.3;
            switch (step)
            {
                case 0:
                    Application.logMessageReceived += OnLog;
                    previous = InputSystem.settings;
                    InputSystem.settings = UnityEngine.Object.Instantiate(previous);
                    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    keyboard = InputSystem.AddDevice<Keyboard>();
                    Bind();
                    Send(Key.Space);
                    break;
                case 1:
                    Check(performed == 1 && errors == 0 && DialogueSystem.instance == null, "main menu Space");
                    Send();
                    break;
                case 2:
                    action.performed -= Observe;
                    MainMenu.instance.ClickStartNewGame();
                    next = now + 2;
                    break;
                case 3:
                    game = DialogueSystem.instance;
                    if (game == null || !game.prormpt.isShowing)
                        return;
                    Bind();
                    game.onUserPrompt_Next += () => prompts++;
                    screen = GameObject.Find("ScreenClick").GetComponent<Button>();
                    Check(Cursor == 2 && screen.IsInteractable(), "opening");
                    VNMenuManager.instance.OpenConfigPage();
                    break;
                case 4:
                    Send(Key.Enter);
                    break;
                case 5:
                    Check(performed == 1 && action.IsPressed(), "Enter held in settings");
                    Check(prompts == 0 && Cursor == 2, "menu owns Enter");
                    ConfigMenu.instance.Close(true);
                    closeFrame = Time.frameCount;
                    Click();
                    break;
                case 6:
                    Check(action.IsPressed() && Time.frameCount > closeFrame && prompts == 0 && Cursor == 2,
                        "held through dismissal and same-frame click");
                    Click();
                    break;
                case 7:
                    Check(prompts == 0 && Cursor == 2, "still held");
                    Send();
                    break;
                case 8:
                    Check(!action.IsPressed() && prompts == 0 && Cursor == 2, "release is neutral");
                    VNMenuManager.instance.OpenLoadPage();
                    break;
                case 9:
                    Click();
                    Send(Key.Space, Key.Backquote);
                    break;
                case 10:
                    Check(performed == 2 && prompts == 0 && Cursor == 2, "load page owns Space and click");
                    Check(!HistoryManager.instance.logManager.isOpen, "no history shortcut under load");
                    Send();
                    SaveAndLoadMenu.instance.Close(true);
                    break;
                case 11:
                    UIConfirmationMenu.instance.Show("Test", new UIConfirmationMenu.ConfirmationButton(null));
                    Send(Key.Space);
                    break;
                case 12:
                    Check(performed == 3 && prompts == 0 && Cursor == 2, "confirmation owns Space");
                    Send();
                    UIConfirmationMenu.instance.Hide();
                    break;
                case 13:
                    echoSubmit = true;
                    Send(Key.Enter);
                    break;
                case 14:
                    Check(!echoSubmit && performed == 4 && prompts == 1, "fresh Enter and button forwarded once");
                    Send();
                    next = now + 2;
                    break;
                case 15:
                    Check(Cursor == 6 && game.prormpt.isShowing && prompts == 1, "one advance after release");
                    Click();
                    Click();
                    Check(prompts == 2, "one intent from duplicate button events");
                    next = now + 2;
                    break;
                case 16:
                    Check(Cursor > 6 && prompts == 2, "button advances after keyboard");
                    Check(errors == 0, "no input callback errors");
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
        if (echoSubmit)
        {
            echoSubmit = false;
            Click();
        }
    }

    private static void Send(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

    // Dispatch to the scene's bound button without OS input or a physical pointer raycast.
    private static void Click()
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(screen.gameObject, data, ExecuteEvents.pointerClickHandler);
    }
}
