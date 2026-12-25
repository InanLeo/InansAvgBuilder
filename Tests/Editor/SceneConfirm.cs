// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod SceneConfirm.Begin.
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
public static class SceneConfirm
{
    private const string Timer = "Goldfish.SceneConfirm.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static Button screen;
    private static int route, scenes, mark;
    private static float due;
    private static VNGameSave prior;
    private static bool Waiting => !game.conversationManager.architect.isBuilding && game.prormpt.isShowing;
    private static DialogueSystem game;

    static SceneConfirm()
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

        // The disposable Yuri snapshot at cursor 218 is read only.
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            var hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(FilePaths.gameSaves + "1.vns"))).Replace("-", "");
            if (hash != "6F157BC25557581FCF5E66A4D2673B6505E91915E31DD33281ED4B93328FBC52")
                throw new IOException("Expected the isolated P0 slot 1 fixture.");
        }
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 100);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok)
            failures++;
        Debug.Log($"P3f route={route} step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} enter={Held} space={space} action={action?.IsPressed()} prompts={prompts} errors={errors} t={Time.time:F3} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        InputSystem.onAfterUpdate -= Sample;
        SceneManager.sceneLoaded -= OnScene;
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3f exit={code} step={step} checks={checks} failures={failures}");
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
                    InputSystem.onAfterUpdate += Sample;
                    SceneManager.sceneLoaded += OnScene;
                    Send(Key.Enter);
                    Delay(0.25f);
                    break;
                case 1:
                    Check(MainMenu.instance != null && Held && DialogueSystem.instance == null, "held in menu");
                    MainMenu.instance.ClickStartNewGame();
                    Delay(2);
                    break;
                case 2:
                    if (game == null || !Waiting)
                        return;
                    screen = GameObject.Find("ScreenClick").GetComponent<Button>();
                    Check(Held && action.enabled && action.controls.Any(c => c == keyboard.enterKey), "bound held Enter");
                    Check(Cursor == Expected && prompts == mark, "initial prompt untouched");
                    Check(route == 0 ? VNGameSave.activeFile != null :
                        VNGameSave.activeFile.slotNumber == 1 && VNGameSave.activeFile != prior, "session selected");
                    Send(Key.Enter, Key.Space);
                    Delay(0.18f);
                    break;
                case 3:
                    Check(Held && space && Cursor == Expected && prompts == mark,
                        "overlapping Space waits for neutral");
                    Send(Key.Enter);
                    Delay(0.18f);
                    break;
                case 4:
                    Click();
                    Check(Held && Cursor == Expected && prompts == mark, "held Enter blocks screen click");
                    Send();
                    Delay(0.2f);
                    break;
                case 5:
                    Check(!Held && prompts == mark && Cursor == Expected, "release alone does not advance");
                    mark = prompts;
                    Send(Key.Space);
                    Delay(0.18f);
                    break;
                case 6:
                    Send();
                    Delay(1.5f);
                    break;
                case 7:
                    if (!Waiting)
                        return;
                    Check(prompts == mark + 1 && Cursor == (route == 0 ? 6 : 221), "fresh Space advances once");
                    if (route == 2)
                    {
                        Check(errors == 0 && scenes == 2, "no input errors across both scenes");
                        Finish(failures == 0 ? 0 : 2);
                        return;
                    }
                    prior = VNGameSave.activeFile;
                    mark = prompts;
                    VNMenuManager.instance.OpenLoadPage();
                    Delay(0.3f);
                    break;
                case 8:
                    Send(Key.Enter);
                    Delay(0.2f);
                    break;
                case 9:
                    Check(Held && prompts == mark, "menu owns Enter before transition");
                    route++;
                    if (route == 1)
                    {
                        LoadSlot();
                        Delay(1);
                        step = 2;
                        return;
                    }
                    action.performed -= Observe;
                    action = null;
                    VNMenuManager.instance.Home();
                    game = null;
                    Delay(2);
                    break;
                case 10:
                    if (MainMenu.instance == null)
                        return;
                    Check(Held && DialogueSystem.instance == null && prompts == mark, "held through Home");
                    VNMenuManager.instance.OpenLoadPage();
                    Delay(0.3f);
                    break;
                case 11:
                    LoadSlot();
                    Delay(2);
                    step = 2;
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
    private static int Expected => route == 0 ? 2 : 218;
    private static bool Held, space;

    // EditorApplication.update can expose Editor state instead of the player's device state.
    private static void Sample()
    {
        if (InputState.currentUpdateType != InputUpdateType.Dynamic)
            return;
        Held = keyboard.enterKey.isPressed;
        space = keyboard.spaceKey.isPressed;
    }

    private static void LoadSlot()
    {
        var menu = SaveAndLoadMenu.instance;
        menu.PopulateSaveSlotForPage(1);
        var slot = menu.saveSlots[0];
        Check(slot.fileNumber == 1 && slot.loadButton.gameObject.activeSelf && Held, "disposable load button");
        slot.loadButton.onClick.Invoke();
    }

    private static void OnScene(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Game Scene")
            return;
        scenes++;
        game = DialogueSystem.instance;
        Bind();
        game.onUserPrompt_Next += () => prompts++;
        game.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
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
    private static void Click() => Press(screen);

    private static void Press(Button button)
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
    }
}
