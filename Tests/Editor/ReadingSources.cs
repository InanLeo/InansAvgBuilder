// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod ReadingSources.Begin.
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
public static class ReadingSources
{
    private const string Timer = "Goldfish.ReadingSources.Deadline";
    private static int step, failures, checks, prompts, performed, errors;
    private static double next;
    private static Keyboard keyboard;
    private static InputSettings previous;
    private static InputAction action;
    private static Button auto;
    private static AutoReader reader;
    private static System.Collections.Generic.List<string> lines;
    private static float start, due;
    private static Slider legacy;
    private static bool high;
    private static string saved;
    private static bool Near(float a, float b) => Mathf.Approximately(a, b);
    private static int mark;
    private static bool Waiting => !game.conversationManager.architect.isBuilding && game.prormpt.isShowing;
    private static bool Printing => game.conversationManager.architect.isBuilding;
    private static DialogueSystem game;

    static ReadingSources()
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
        Debug.Log($"P3g step={step} {(ok ? "PASS" : "FAIL")} {message} actions={performed} held={action?.IsPressed()} prompts={prompts} errors={errors} t={Time.time:F3} cursor={game?.conversationManager?.conversationProgress}");
    }

    private static void Finish(int code)
    {
        if (saved != null)
        {
            JsonUtility.FromJsonOverwrite(saved, VN_Configuration.activeConfig);
            VN_Configuration.activeConfig.Save();
        }
        SessionState.EraseFloat(Timer);
        Application.logMessageReceived -= OnLog;
        if (action != null)
            action.performed -= Observe;
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        Debug.Log($"P3g exit={code} step={step} checks={checks} failures={failures}");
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
                    saved = JsonUtility.ToJson(VN_Configuration.activeConfig);
                    var initial = ConfigMenu.instance.ui.architectspeed;
                    initial.value = initial.minValue;
                    Check(Near(VN_Configuration.activeConfig.dialogueTextSpeed, 0.3f), "menu records minimum");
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
                    auto = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                        .Single(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i =>
                            b.onClick.GetPersistentTarget(i) == reader && b.onClick.GetPersistentMethodName(i) == "Toggle_Auto"));
                    game.onUserPrompt_Next += () => prompts++;
                    Check(Cursor == 2 && !reader.isOn, "manual opening");
                    var ui = ConfigMenu.instance.ui;
                    var text = ui.architectspeed;
                    var architect = game.conversationManager.architect;
                    Check(Near(text.value, 0.3f) && Near(VN_Configuration.activeConfig.dialogueTextSpeed, text.value),
                        "minimum restored on slider and profile");
                    Check(Near(architect.speedMultiplier, text.value), $"minimum applied, actual {architect.speedMultiplier}");
                    foreach (var value in new[] { text.maxValue, text.minValue, 0.5f })
                    {
                        text.value = value;
                        Check(Near(architect.speedMultiplier, value) && Near(VN_Configuration.activeConfig.dialogueTextSpeed, value)
                            && Near(architect.speed, architect.baseSpeed * value * architect.CharacterMod),
                            $"live text multiplier {value}");
                    }
                    legacy = ConfigMenu.instance.GetComponentsInChildren<Slider>(true).Single(slider =>
                        Enumerable.Range(0, slider.onValueChanged.GetPersistentEventCount()).Any(i =>
                            slider.onValueChanged.GetPersistentMethodName(i) == "SetAutoSpeed"));
                    Check(legacy != ui.autoreadSpeed && reader.speed == 1f, $"separate quick callback on {legacy.name}");
                    var editor = Editor.CreateEditor(game);
                    Check(editor is DialogueSystemInspector && editor.RequiresConstantRepaint(), "live custom inspector");
                    UnityEngine.Object.DestroyImmediate(editor);
                    Check(DialogueSystemInspector.Owner(game) == "\u5bf9\u767d" &&
                        DialogueSystemInspector.WaitReason(game) == "\u7b49\u5f85\u786e\u8ba4", "manual owner and wait");
                    VNMenuManager.instance.OpenConfigPage();
                    Check(DialogueSystemInspector.Owner(game) == "\u83dc\u5355", "menu owner");
                    ConfigMenu.instance.Close(true);
                    Replay();
                    break;
                case 2:
                    if (!Printing)
                        return;
                    var slider = ConfigMenu.instance.ui.autoreadSpeed;
                    slider.value = high ? slider.maxValue : slider.minValue;
                    Check(Near(VN_Configuration.activeConfig.dialogueAutoReadSpeed, slider.value) && reader.speed == 1f,
                        $"Auto preference {slider.value} independent of quick multiplier");
                    mark = prompts;
                    Toggle();
                    break;
                case 3:
                    if (!Waiting)
                        return;
                    if (DialogueSystemInspector.Interval(reader) == "\u6682\u65e0\u8ba1\u65f6")
                        return;
                    Check(DialogueSystemInspector.Interval(reader).Contains(1.5f.ToString("0.###")) &&
                        DialogueSystemInspector.WaitReason(game) == "\u9605\u8bfb\u8ba1\u65f6", "scheduled delay and wait");
                    start = Time.time;
                    break;
                case 4:
                    if (prompts == mark)
                        return;
                    float duration = Time.time - start;
                    Check(prompts == mark + 1 && duration >= 1.4f && duration < 1.8f, $"normal Auto delay {duration:F3}");
                    reader.Disable();
                    Check(DialogueSystemInspector.Interval(reader) == "\u6682\u65e0\u8ba1\u65f6", "timer cleared");
                    if (!high)
                    {
                        high = true;
                        Replay();
                        step = 2;
                        return;
                    }
                    ConfigMenu.instance.ui.autoreadSpeed.value = 0.62f;
                    legacy.value = legacy.value == legacy.minValue ? legacy.maxValue : legacy.minValue;
                    Check(Near(reader.speed, 0.62f), "legacy callback copies Auto preference to quick multiplier");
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

}
