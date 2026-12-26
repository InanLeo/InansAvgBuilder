#if UNITY_EDITOR
// Copy to the disposable Assets root. This trial never installs a gameplay session.
using System;
using System.Collections;
using System.IO;
using DG.Tweening;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
[DefaultExecutionOrder(25000)]
public sealed class TweenOwnerTrial : MonoBehaviour
{
    private const string Timer = "Goldfish.TweenOwnerTrial.Timeout";
    private static int checks, failures;
    private int trip, canvas, raw, other, wrongStack, canvasAtUnload, rawAtUnload;
    private int panelId, characterId, narratorId, canvasFrame, rawFrame, cursor;
    private bool link, watchRaw;
    private CanvasGroup panel;
    private RawImage character, narrator;
    private Tween departure;
    private float lastAlpha, lastElapsed;

    static TweenOwnerTrial() => EditorApplication.update += Watch;

    private static void Watch()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline > 0 && EditorApplication.timeSinceStartup > deadline)
        {
            SessionState.EraseFloat(Timer);
            EditorApplication.Exit(3);
        }
    }

    public static void Begin()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || File.Exists(Path.Combine(root, ".git")) ||
            Directory.Exists(Path.Combine(root, ".git")) || Application.companyName != "P8TraceTweenC94" ||
            !Application.productName.StartsWith("GoldfishTraceTween", StringComparison.Ordinal) ||
            FilePaths.root != Application.dataPath + "/gameData/" ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/")
            throw new InvalidOperationException("Use the private tween diagnostic copy.");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 110);
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!Application.isBatchMode || SessionState.GetFloat(Timer, 0) <= 0) return;
        var probe = new GameObject(nameof(TweenOwnerTrial));
        DontDestroyOnLoad(probe);
        probe.AddComponent<TweenOwnerTrial>();
    }

    private static void Check(bool ok, string label)
    {
        checks++;
        if (ok) return;
        failures++;
        Debug.Log("TWEEN FAIL " + label);
    }

    private static string PathOf(Component target)
    {
        string path = target.name;
        var parent = target.transform.parent;
        while (parent != null)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
        }
        return path;
    }

    private void Observe(string message, string stack, LogType type)
    {
        if (!message.Contains("Target or field is missing/null")) return;
        if (message.Contains("UnityEngine.CanvasGroup"))
        {
            canvas++;
            canvasFrame = Time.frameCount;
            cursor = DialogueSystem.instance?.conversationManager?.conversationProgress ?? -1;
        }
        else if (message.Contains("UnityEngine.UI.RawImage"))
        {
            if (raw++ == 0) rawFrame = Time.frameCount;
        }
        else other++;
        if (!message.Contains("DOFade") && !stack.Contains("DOFade")) wrongStack++;
    }

    private void Unloading(Scene scene)
    {
        int panelCount = 0, characterCount = 0, narratorCount = 0, unknown = 0;
        var playing = DOTween.PlayingTweens();
        if (playing != null)
        {
            foreach (Tween t in playing)
            {
                if (ReferenceEquals(t.target, panel) && panel is CanvasGroup && panel == null) panelCount++;
                else if (ReferenceEquals(t.target, character) && character is RawImage && character == null) characterCount++;
                else if (ReferenceEquals(t.target, narrator) && narrator is RawImage && narrator == null) narratorCount++;
                else if (t.target is Component target && target == null) unknown++;
            }
        }
        if (scene.name == MainMenu.MAIN_MENU_SCENE) canvasAtUnload = panelCount;
        else if (scene.name == "Game Scene") rawAtUnload = characterCount + narratorCount;
        Debug.Log($"TWEEN unload trip={trip} scene={scene.name} frame={Time.frameCount} " +
            $"departing={departure.IsActive()} panel={panelId}/{panelCount} lastAlpha={lastAlpha:R} " +
            $"elapsed={lastElapsed:R} character={characterId}/{characterCount} narrator={narratorId}/{narratorCount} other={unknown}");
    }

    private void LateUpdate()
    {
        if (panel != null && departure != null)
        {
            lastAlpha = panel.alpha;
            if (departure.IsActive()) lastElapsed = departure.Elapsed();
        }
        if (link && watchRaw && character != null && narrator != null)
        {
            LinkImage(character);
            LinkImage(narrator);
        }
    }

    private static void LinkImage(RawImage image)
    {
        var tweens = DOTween.TweensByTarget(image);
        if (tweens == null) return;
        foreach (Tween t in tweens) t.SetLink(image.gameObject);
    }

    private static IEnumerator WaitFor(Func<bool> test, string label)
    {
        float deadline = Time.realtimeSinceStartup + 12f;
        while (!test() && Time.realtimeSinceStartup < deadline) yield return null;
        Check(test(), label);
    }

    private IEnumerator Start()
    {
        link = Array.IndexOf(Environment.GetCommandLineArgs(), "-trialLink") >= 0;
        SceneManager.sceneUnloaded += Unloading;
        Application.logMessageReceived += Observe;
        for (trip = 1; trip <= 4; trip++)
        {
            yield return WaitFor(() => MainMenu.instance != null && MainMenu.instance.mainPanel.alpha == 1f, "menu ready");
            canvas = raw = other = wrongStack = canvasFrame = rawFrame = canvasAtUnload = rawAtUnload = 0;
            lastAlpha = lastElapsed = 0;
            cursor = -1;
            panel = MainMenu.instance.mainPanel;
            panelId = panel.GetInstanceID();
            character = narrator = null;
            Check(Time.timeScale == 1f && DOTween.TweensByTarget(panel) == null, "starting state");
            MainMenu.instance.ClickStartNewGame();
            var list = DOTween.TweensByTarget(panel);
            Check(list != null && list.Count == 1 && list[0].Duration() == 2f, "unique departure");
            departure = list[0];
            if (link) departure.SetLink(panel.gameObject);
            Debug.Log($"TWEEN start trip={trip} frame={Time.frameCount} link={link} panel={panelId} path={PathOf(panel)}");
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "Game Scene" &&
                DialogueSystem.instance != null && VNMenuManager.instance != null, "Game Scene ready");
            var ui = FindFirstObjectByType<RawImageController>();
            Check(ui != null && ui.Character != null && ui.narrator != null, "dialogue images");
            character = ui.Character;
            narrator = ui.narrator;
            characterId = character.GetInstanceID();
            narratorId = narrator.GetInstanceID();
            Debug.Log($"TWEEN dialogue trip={trip} character={characterId} path={PathOf(character)} " +
                $"narrator={narratorId} path={PathOf(narrator)} duration={ui.fadeDuration}");
            yield return WaitFor(() => DialogueSystem.instance.ischaracter || DialogueSystem.instance.isnarrator, "speech");
            var menu = VNMenuManager.instance;
            if (trip % 2 == 0)
            {
                menu.OpenConfigPage();
                yield return null;
                Check(menu.IsOpen, "settings opened");
                menu.CloseRoot();
                menu.OpenConfigPage();
                yield return null;
                Check(menu.IsOpen, "settings reopened");
                menu.CloseRoot();
                menu.ClickHome();
                yield return null;
                Check(menu.ConfirmationMenu.IsOpen, "Home prompt");
                menu.ConfirmationMenu.HideConUI();
                yield return null;
                Check(!menu.ConfirmationMenu.IsOpen && !menu.IsOpen &&
                    SceneManager.GetActiveScene().name == "Game Scene", "cancel leaves Game Scene active");
            }
            yield return new WaitForSecondsRealtime(.12f);
            watchRaw = true;
            yield return null;
            int before = (DOTween.TweensByTarget(character)?.Count ?? 0) + (DOTween.TweensByTarget(narrator)?.Count ?? 0);
            Debug.Log($"TWEEN home trip={trip} frame={Time.frameCount} pendingImages={before} alpha={character.color.a:R}/{narrator.color.a:R}");
            menu.Home();
            yield return WaitFor(() => SceneManager.GetActiveScene().name == MainMenu.MAIN_MENU_SCENE &&
                MainMenu.instance != null, "returned");
            watchRaw = false;
            yield return new WaitForSecondsRealtime(.15f);
            Check(panel == null && character == null && narrator == null, "old targets destroyed");
            Check(other == 0 && !departure.IsActive(), "no other destroyed target or surviving departure");
            if (link) Check(canvas + raw == 0, "linked targets retired without errors");
            Debug.Log($"TWEEN evidence trip={trip} link={link} canvas={canvas}/{canvasAtUnload} frame={canvasFrame} " +
                $"cursor={cursor} raw={raw}/{rawAtUnload} first={rawFrame} unknown={other} nonFade={wrongStack}");
        }
        Application.logMessageReceived -= Observe;
        SceneManager.sceneUnloaded -= Unloading;
        SessionState.EraseFloat(Timer);
        Debug.Log($"TWEEN complete link={link} checks={checks} failures={failures}");
        EditorApplication.Exit(failures == 0 ? 0 : 2);
    }
}
#endif
