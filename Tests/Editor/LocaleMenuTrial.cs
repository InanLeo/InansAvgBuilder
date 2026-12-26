#if UNITY_EDITOR
// Copy into the disposable Assets root only. Run -executeMethod LocaleMenuTrial.Begin
// without -quit. Use -earlyLocale to exercise a same-frame uGUI selection.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(20000)]
[InitializeOnLoad]
public sealed class LocaleMenuTrial : MonoBehaviour
{
    private const string Deadline = "Goldfish.LocaleMenuTrial.Deadline";
    private const string English = "en";
    private const string Chinese = "zh-Hans";
    private static int checks, failures, preloadErrors, requests, transitions, inputClicks, pending;
    private static bool early;
    private static LocalSelector selector;
    private static InputSettings original;
    private static Mouse mouse;

    static LocaleMenuTrial() => EditorApplication.update += CheckDeadline;

    private static void CheckDeadline()
    {
        float end = SessionState.GetFloat(Deadline, 0);
        if (end > 0 && EditorApplication.timeSinceStartup > end) Finish(3);
    }

    public static void Begin()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(root, ".git")) ||
            File.Exists(Path.Combine(root, ".git")) || !Application.companyName.StartsWith("P8TraceB5caf58") ||
            !Application.productName.StartsWith("GoldfishTrace") || FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use a private locale gate copy.");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Deadline, (float)EditorApplication.timeSinceStartup + 90);
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SessionState.GetFloat(Deadline, 0) <= 0 || !Application.isBatchMode) return;
        early = Array.IndexOf(Environment.GetCommandLineArgs(), "-earlyLocale") >= 0;
        Application.logMessageReceived += Log;
        new GameObject(nameof(LocaleMenuTrial)).AddComponent<LocaleMenuTrial>();
    }

    private static void Log(string message, string stack, LogType kind)
    {
        if (message.Contains("Failed to initialize localization") || message.Contains("preload asset tables"))
            preloadErrors++;
    }

    private static void Check(bool ok, string message)
    {
        checks++;
        if (ok) return;
        failures++;
        Debug.Log("LOCALE FAIL " + message);
    }

    private static void Finish(int result)
    {
        SessionState.EraseFloat(Deadline);
        Application.logMessageReceived -= Log;
        LocalizationSettings.SelectedLocaleChanged -= Changed;
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        if (original != null) InputSystem.settings = original;
        Debug.Log($"LOCALE exit={result} early={early} checks={checks} failures={failures} preloadErrors={preloadErrors} " +
            $"dispatches={requests} transitions={transitions} mouseClicks={inputClicks} pending={pending}");
        EditorApplication.Exit(result);
    }

    private static string Selected => LocalizationSettings.SelectedLocale?.Identifier.Code;
    private static bool Busy => !LocalizationSettings.InitializationOperation.IsDone;

    private static void Changed(Locale locale)
    {
        transitions++;
        Debug.Log($"LOCALE changed={locale.Identifier.Code} selected={Selected} frame={Time.frameCount}");
    }

    private static void Icons(string language)
    {
        bool zh = language == Chinese;
        Check(selector.englishButton.image.sprite == (zh ? selector.englishDefaultSprite : selector.englishSelectedSprite) &&
            selector.chineseButton.image.sprite == (zh ? selector.chineseSelectedSprite : selector.chineseDefaultSprite),
            "icons " + language);
    }

    private static IEnumerator Settled(string expected)
    {
        float deadline = Time.realtimeSinceStartup + 10f;
        while ((Busy || Selected != expected) && Time.realtimeSinceStartup < deadline) yield return null;
        for (int i = 0; i < 4; i++) yield return null;
        Check(Selected == expected && LocalizationSettings.InitializationOperation.Status == AsyncOperationStatus.Succeeded,
            "wanted " + expected + " got " + Selected + " busy=" + Busy);
        var locale = LocalizationSettings.SelectedLocale;
        Check(LocalizationSettings.AssetDatabase.IsTableLoaded("RawImage", locale) &&
            LocalizationSettings.StringDatabase.IsTableLoaded("UIStringTable", locale) &&
            LocalizationSettings.StringDatabase.IsTableLoaded("DialogueLocalTable", locale), "cached tables");
        Icons(expected);
    }

    // Deliberately deliver same-frame events for the race. Real pointer input is exercised separately.
    private static void Deliver(Button button)
    {
        requests++;
        Check(ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current)
            { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler), "uGUI dispatch");
    }

    private static IEnumerator MouseClick(Button button, string language)
    {
        Canvas.ForceUpdateCanvases();
        var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var rect = (RectTransform)button.transform;
        var position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        var events = EventSystem.current;
        var hits = new List<RaycastResult>();
        events.RaycastAll(new PointerEventData(events) { position = position }, hits);
        var target = hits.Count == 0 ? null : ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
        Check(events.currentInputModule is InputSystemUIInputModule && button.IsInteractable() &&
            target == button.gameObject, "pointer route " + language);
        Debug.Log($"LOCALE mouse={language} module={events.currentInputModule} position={position} " +
            $"hit={target?.name} focus={Application.isFocused} size={Screen.width}x{Screen.height}");
        int before = inputClicks;
        int changed = transitions;
        var state = new MouseState { position = position };
        InputSystem.QueueStateEvent(mouse, state);
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = position }.WithButton(MouseButton.Left));
        yield return null;
        yield return null;
        Check(mouse.leftButton.isPressed && inputClicks == before, "press and hold");
        InputSystem.QueueStateEvent(mouse, state);
        yield return null;
        yield return null;
        Check(!mouse.leftButton.isPressed && inputClicks == before + 1, "one click on release");
        yield return Settled(language);
        Check(transitions == changed + 1, "one locale event");
    }

    private IEnumerator Start()
    {
        selector = FindFirstObjectByType<LocalSelector>();
        Check(SceneManager.GetActiveScene().name == "Main Menu" && selector != null, "menu");
        var english = selector.englishButton;
        var chinese = selector.chineseButton;
        LocalizationSettings.SelectedLocaleChanged += Changed;
        Debug.Log($"LOCALE first frame={Time.frameCount} busy={Busy} early={early}");
        Icons(Chinese);
        if (early)
        {
            if (Busy) pending++;
            Deliver(english);
            Icons(English);
            yield return Settled(English);
            Deliver(chinese);
        }
        yield return Settled(Chinese);

        // A second selection during the first load cannot replace the active operation.
        Deliver(english);
        bool loading = Busy;
        var handle = LocalizationSettings.InitializationOperation;
        Deliver(chinese);
        Icons(Chinese);
        if (loading)
        {
            pending++;
            Check(handle.Equals(LocalizationSettings.InitializationOperation), "in-flight operation replaced");
        }
        yield return Settled(Chinese);

        // Disabling the selector cancels the queued switch, removes listeners and retains the active locale.
        Deliver(english);
        loading = Busy;
        if (loading)
        {
            pending++;
            Deliver(chinese);
        }
        selector.enabled = false;
        Deliver(chinese);
        float deadline = Time.realtimeSinceStartup + 10f;
        while (Busy && Time.realtimeSinceStartup < deadline) yield return null;
        Check(Selected == English, "disabled listener or stale request");
        selector.enabled = true;
        yield return Settled(English);
        Check(pending > 0, "no real pending operation observed");

        original = InputSystem.settings;
        InputSystem.settings = Instantiate(original);
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        mouse = InputSystem.AddDevice<Mouse>();
        english.onClick.AddListener(() => inputClicks++);
        chinese.onClick.AddListener(() => inputClicks++);
        yield return null;
        yield return MouseClick(chinese, Chinese);
        yield return MouseClick(english, English);
        Check(preloadErrors == 0, "preload failure");
        Finish(failures == 0 ? 0 : 2);
    }
}
#endif
