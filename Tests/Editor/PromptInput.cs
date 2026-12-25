// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod PromptInput.Begin.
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
public static class PromptInput
{
    private const string Timer = "Goldfish.PromptInput.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static Button screen;
    private static int lastFrame;
    private static PointerEventData press;
    private static double oldTime;
    private static System.Collections.Generic.List<string> lines;
    private static TextArchitect Text => game.conversationManager.architect;
    private static bool Partial => Text.isBuilding && Text.tmpro.maxVisibleCharacters > 0 &&
        Text.tmpro.maxVisibleCharacters < Text.tmpro.textInfo.characterCount;
    private static bool Waiting => !Text.isBuilding && game.prormpt.isShowing;
    private static bool echoSubmit;
    private static DialogueSystem game;

    static PromptInput()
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
        Debug.Log($"P3b step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} held={action?.IsPressed()} prompts={prompts} errors={errors} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3b exit={code} step={step} checks={checks} failures={failures}");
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
            next = now;
            if (Time.frameCount == lastFrame)
                return;
            lastFrame = Time.frameCount;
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
                    if (game == null || Cursor != 2 || !Partial)
                        return;
                    Bind();
                    screen = GameObject.Find("ScreenClick").GetComponent<Button>();
                    game.onUserPrompt_Next += () => prompts++;
                    lines = game.conversationManager.conversation.GetLines();
                    Check(Partial && !Text.hurryUp, "opening partially shown");
                    Click();
                    Click();
                    Check(prompts == 1, "rapid same-frame clicks coalesced");
                    break;
                case 2:
                    if (!Text.hurryUp && Text.isBuilding)
                        return;
                    Check(Cursor == 2 && Text.hurryUp && Text.isBuilding, "first click accelerates");
                    Click();
                    next = now + 0.6;
                    break;
                case 3:
                    Check(Cursor == 2 && Waiting && Text.tmpro.maxVisibleCharacters >= Text.tmpro.textInfo.characterCount,
                        "second click completes without advancing");
                    echoSubmit = true;
                    Send(Key.Enter);
                    break;
                case 4:
                    if (performed < 1)
                        return;
                    Send();
                    Check(prompts == 3 && !echoSubmit, "fresh mixed submit once");
                    next = now + 3;
                    break;
                case 5:
                    Check(Cursor == 6 && Waiting, "fresh Enter after reveal advances once");
                    Replay();
                    break;
                case 6:
                    if (!Partial)
                        return;
                    Check(Cursor == 2, "same-frame completion fixture");
                    Click();
                    // Deterministically finish between input dispatch and the conversation coroutine's next tick.
                    Text.ForceComplete();
                    next = now + 1;
                    break;
                case 7:
                    Check(Cursor == 2 && Waiting, "reveal click cannot satisfy the following wait");
                    Replay();
                    break;
                case 8:
                    if (!Partial)
                        return;
                    oldTime = Time.realtimeSinceStartupAsDouble;
                    next = now + 0.1;
                    break;
                case 9:
                    if (!Waiting)
                        return;
                    Check(Cursor == 2 && Time.realtimeSinceStartupAsDouble > oldTime, "natural completion");
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space), oldTime);
                    next = now + 0.5;
                    break;
                case 10:
                    Check(performed == 2, "delayed keyboard event reached Next");
                    Check(Cursor == 2 && Waiting, "pre-wait timestamp rejected");
                    Send();
                    next = now + 0.3;
                    break;
                case 11:
                    Replay();
                    break;
                case 12:
                    if (!Waiting || Cursor != 2)
                        return;
                    Click();
                    Replay();
                    break;
                case 13:
                    if (!Partial)
                        return;
                    Check(!Text.hurryUp && Cursor == 2, "replacement at identical cursor starts at normal speed");
                    next = now + 0.05;
                    break;
                case 14:
                    Check(!Text.hurryUp && Cursor == 2, "retired confirmation cannot accelerate replacement");
                    break;
                case 15:
                    if (!Waiting)
                        return;
                    Send(Key.Space);
                    next = now + 0.4;
                    break;
                case 16:
                    Send();
                    next = now + 2;
                    break;
                case 17:
                    Check(performed == 3 && Cursor == 6 && Waiting, "fresh Space works on replacement");
                    Replay();
                    break;
                case 18:
                    if (!Partial)
                        return;
                    Press();
                    next = now + 0.2;
                    break;
                case 19:
                    if (!Waiting)
                        return;
                    Release();
                    next = now + 0.5;
                    break;
                case 20:
                    Check(Cursor == 2 && Waiting, "pointer started during reveal cannot advance a later wait");
                    Press();
                    Release();
                    next = now + 3;
                    break;
                case 21:
                    Check(Cursor == 6 && Waiting, "fresh pointer after completion advances once");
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

    private static void Replay()
    {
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
        if (echoSubmit)
        {
            echoSubmit = false;
            Click();
        }
    }

    private static void Send(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

    // Dispatch to the scene's bound button without OS input or a physical pointer raycast.
    private static void Press()
    {
        press = new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left,
            eligibleForClick = true,
            pointerPress = screen.gameObject
        };
        ExecuteEvents.Execute(screen.gameObject, press, ExecuteEvents.pointerDownHandler);
    }

    private static void Release()
    {
        ExecuteEvents.Execute(screen.gameObject, press, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(screen.gameObject, press, ExecuteEvents.pointerClickHandler);
    }

    private static void Click()
    {
        var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(screen.gameObject, data, ExecuteEvents.pointerClickHandler);
    }
}
