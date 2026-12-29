#if UNITY_EDITOR
// Install in the runtime assembly of the assigned QA session only. Use Launch after installing the Editor-only Gallery profile redirect.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DIALOGUE;
using History;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using VISUALNOVEL;

[InitializeOnLoad]
public sealed class GallerySmoke : MonoBehaviour
{
    private const string KeyName = "Goldfish.GallerySmoke";
    private const string First = "fixture.0";
    private const string Last = "fixture.16";
    private static int checks;
    private static string Root => SessionState.GetString(KeyName, "");
    private static string Canonical(string path) => Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/') + "/";
    private static bool Isolated(string root) => root != "" && FilePaths.DirectorRoot == null &&
        Canonical(FilePaths.root).StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
        Canonical(FilePaths.runtimePath).StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
        Canonical(FilePaths.gameSaves).StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
        Canonical(Path.GetDirectoryName(GalleryConfig.filePath)).StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
        Canonical(Path.GetDirectoryName(VN_Configuration.filePath)).StartsWith(root, StringComparison.OrdinalIgnoreCase);

    static GallerySmoke()
    {
        EditorApplication.update += () =>
        {
            if (Root != "" && EditorApplication.timeSinceStartup > SessionState.GetFloat(KeyName + ".end", 0))
                Finish("timeout");
        };
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredEditMode || Root == "") return;
            Restore();
        };
    }

    private static bool Cold => SessionState.GetBool(KeyName + ".cold", false);

    public static string Launch(bool cold = false)
    {
        if (Root != "" || SessionState.GetString(KeyName + ".id", "") != "" || FilePaths.DirectorRoot != null ||
            EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("编辑器正在处理其他任务。");
        string token = cold ? Guid.ParseExact(SessionState.GetString(KeyName + ".prior", ""), "N").ToString("N")
            : Guid.NewGuid().ToString("N");
        string path = Canonical("Library/GalleryQA/" + token);
        for (var parent = new DirectoryInfo(path); parent != null; parent = parent.Parent)
            if (parent.Exists && (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked test path.");
        if (cold)
        {
            if (!File.Exists(Path.Combine(path, "gallery.vng"))) throw new IOException("Missing test profile.");
        }
        else
        {
            if (Directory.Exists(path)) throw new IOException("Unique folder required.");
            Directory.CreateDirectory(path);
        }
        SessionState.SetBool(KeyName + ".cold", cold);
        SessionState.SetString(KeyName + ".id", token);
        SessionState.SetString(KeyName + ".result", "starting");
        try
        {
            Begin(path);
            return path;
        }
        catch
        {
            if (Root != "") Restore();
            SessionState.EraseString(KeyName + ".id");
            throw;
        }
    }

    private static void Restore()
    {
        bool coldFinished = Cold;
        string previous = SessionState.GetString(KeyName + ".scene", "");
        EditorSceneManager.playModeStartScene = previous == "" ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
        SessionState.EraseString(KeyName);
        SessionState.EraseString(KeyName + ".scene");
        SessionState.EraseFloat(KeyName + ".end");
        SessionState.EraseString(KeyName + ".id");
        SessionState.EraseBool(KeyName + ".cold");
        if (coldFinished) SessionState.EraseString(KeyName + ".prior");
    }

    private static void Begin(string directory)
    {
        string root = Canonical(directory);
        if (Root != "" || !Isolated(root) || !root.StartsWith(Canonical("Library"), StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(new DirectoryInfo(directory).Name, "N", out _) || !Directory.Exists(directory) ||
            (!Cold && Directory.EnumerateFileSystemEntries(directory).Any()) || EditorApplication.isPlayingOrWillChangePlaymode ||
            EditorApplication.isCompiling || EditorApplication.isUpdating || EditorSettings.enterPlayModeOptionsEnabled)
            throw new InvalidOperationException("请先配置全新的隔离测试目录并确认编辑器空闲。");
        for (var dir = new DirectoryInfo(directory); dir != null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked root.");
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            if (EditorSceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("请先处理未保存的场景。");
        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Main Menu.unity");
        if (!scene) throw new InvalidOperationException("未找到主菜单场景。");
        SessionState.SetString(KeyName + ".scene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) ?? "");
        SessionState.SetString(KeyName, root);
        SessionState.SetFloat(KeyName + ".end", (float)EditorApplication.timeSinceStartup + 100f);
        EditorSceneManager.playModeStartScene = scene;
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Root == "") return;
        if (!Isolated(Root)) { Finish("isolation"); return; }
        SessionState.SetBool(KeyName + ".background", Application.runInBackground);
        Application.runInBackground = true;
        var go = new GameObject(nameof(GallerySmoke));
        DontDestroyOnLoad(go);
        go.AddComponent<GallerySmoke>();
    }

    private static void Finish(string result)
    {
        if (result == "passed" && !Cold)
            SessionState.SetString(KeyName + ".prior", SessionState.GetString(KeyName + ".id", ""));
        SessionState.SetString(KeyName + ".result", result + " checks=" + checks);
        SessionState.SetFloat(KeyName + ".end", float.MaxValue);
        Debug.Log($"GALLERY result={result} checks={checks}");
        Application.runInBackground = SessionState.GetBool(KeyName + ".background", false);
        SessionState.EraseBool(KeyName + ".background");
        EditorApplication.ExitPlaymode();
    }

    private static void Check(bool ok, string label)
    {
        SessionState.SetString(KeyName + ".result", "testing " + checks + " " + label);
        Debug.Log("GALLERY " + label + " " + ok);
        if (!ok) throw new InvalidOperationException(label);
        checks++;
    }

    private static GalleryMenu Menu => FindFirstObjectByType<GalleryMenu>();
    private static T Field<T>(string name) => (T)typeof(GalleryMenu)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Menu);
    private static Button[] Frames => Field<Button[]>("galleryPreviewButtons");
    private static bool Preview => Field<CanvasGroup>("previewPanel").blocksRaycasts;
    private static bool Open => Field<CanvasGroup>("root").blocksRaycasts;
    private static Texture Art => Field<RawImage>("image").texture;
    private static DialogueSystem Game => DialogueSystem.instance;
    private static GalleryCatalog catalog;
    private static Mouse mouse;
    private static Keyboard keys;
    private static InputSettings previous;
    private static GalleryCatalog original;
    private static FieldInfo Cache => typeof(GalleryCatalog).GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
    private static string profile => GalleryConfig.filePath;

    private static void Fixture(int count)
    {
        var icon = Resources.Load<Sprite>("Graphics/GalleryIcon/001");
        catalog.entries = Enumerable.Range(0, count).Select(i => new GalleryCatalog.Entry
        {
            id = "fixture." + i,
            chapter = "Dialogue Files/Yuri event DEMO",
            panel = "Cinematic",
            thumbnail = icon,
            fullImage = i == 16 ? "Graphics/BG Images/Shot20" : "Graphics/Gallery/001",
            chinese = "Graphics/BG Images/" + (i == 0 ? "Shot19" : i == 16 ? "Shot20" : "Unused" + i),
            english = "Graphics/BG Images/" + (i == 0 ? "Shot19" : i == 16 ? "Shot20" : "Unused" + i)
        }).ToArray();
        Check(icon && catalog.TryRead(out _), "fixture " + count);
    }

    private static Button Entry(string method) => FindObjectsByType<Button>(FindObjectsSortMode.None)
        .First(b => b.IsInteractable() && (method != "Open" || b.name == "照片") &&
            Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i => b.onClick.GetPersistentMethodName(i) == method));

    private static IEnumerator Click(Button button)
    {
        Canvas.ForceUpdateCanvases();
        var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
        var rect = (RectTransform)button.transform;
        var pos = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null : canvas.worldCamera, rect.TransformPoint(rect.rect.center));
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pos }, hits);
        var hit = hits.FirstOrDefault().gameObject;
        Check(hit && hit.GetComponentInParent<Button>() == button && button.IsInteractable(),
            "pointer " + button.name + " at " + pos + " hit " + hit?.name);
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pos });
        yield return null;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pos }.WithButton(MouseButton.Left));
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pos });
        yield return null;
        yield return null;
    }

    private static IEnumerator Press(Key key)
    {
        InputSystem.QueueStateEvent(keys, new KeyboardState(key));
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(keys, new KeyboardState());
        yield return null;
        yield return null;
    }

    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(Run());
        while (stack.Count > 0)
        {
            object next;
            try
            {
                if (!Isolated(Root)) throw new InvalidOperationException("Profile changed.");
                if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                next = stack.Peek().Current;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Finish("failed");
                yield break;
            }
            if (next is IEnumerator child && !(next is CustomYieldInstruction)) stack.Push(child);
            else yield return next;
        }
        Finish("passed");
    }

    private void OnDestroy()
    {
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        if (keys != null && keys.added) InputSystem.RemoveDevice(keys);
        if (previous)
        {
            var temporary = InputSystem.settings;
            InputSystem.settings = previous;
            if (temporary != previous) Destroy(temporary);
        }
        Cache.SetValue(null, original);
        if (catalog) Destroy(catalog);
    }

    private static IEnumerator Run()
    {
        previous = InputSystem.settings;
        InputSystem.settings = Instantiate(previous);
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        mouse = InputSystem.AddDevice<Mouse>();
        keys = InputSystem.AddDevice<Keyboard>();
        yield return new WaitUntil(() => MainMenu.instance && LocalizationSettings.InitializationOperation.IsDone);
        yield return new WaitForSecondsRealtime(0.75f);
        Check(Cold == File.Exists(profile) && original == null, "expected profile");
        Check(LocalizationSettings.SelectedLocale.Identifier.Code == "zh-Hans", "Chinese opening");
        original = GalleryCatalog.Load();
        catalog = Instantiate(original);
        Cache.SetValue(null, catalog);
        if (Cold)
        {
            var bytes = File.ReadAllBytes(profile);
            Fixture(17);
            yield return Click(Entry("Open"));
            Check(Open && Field<TMP_Text>("count").text.Contains("2 / 17") &&
                GalleryConfig.activeConfig.unlockedImages.SequenceEqual(new[] { First, Last }) &&
                GalleryConfig.activeConfig.newImages.Count == 0, "persisted across Play reload");
            yield return Click(Frames[0]);
            Check(Preview && Art == Resources.Load<Texture>("Graphics/Gallery/001") &&
                bytes.SequenceEqual(File.ReadAllBytes(profile)), "cold preview no new write");
            yield return Press(Key.Escape);
            yield return Press(Key.Escape);
            Check(!Open, "cold close");
            yield break;
        }
        foreach (int n in new[] { 0, 1, 16, 17 })
        {
            Fixture(n);
            yield return Click(Entry("Open"));
            Check(Open && !Preview && !Art && Frames.Length == 16 &&
                Frames.Count(f => f.image.enabled) == Math.Min(16, n), "visible frames " + n);
            Check(Field<TMP_Text>("count").text.Contains("0 / " + n) &&
                Field<Button>("next").gameObject.activeSelf == (n == 17), "count and navigation " + n);
            if (n == 17 || n == 0) ScreenCapture.CaptureScreenshot(Path.Combine(Root, $"grid-{n}.png"));
            if (n > 0)
            {
                yield return Click(Frames[0]);
                Check(!Preview && !Art && Field<Image[]>("icons").All(i => !i.sprite) && !File.Exists(profile), "locked " + n);
            }
            if (n == 17)
            {
                yield return Press(Key.RightArrow);
                Check(EventSystem.current.currentSelectedGameObject == Frames[1].gameObject, "keyboard focus");
                yield return Press(Key.LeftArrow);
                Check(EventSystem.current.currentSelectedGameObject == Frames[0].gameObject, "keyboard previous");
                yield return Press(Key.PageDown);
                Check(Field<int>("page") == 1 && Frames.Count(f => f.image.enabled) == 1, "page two");
                yield return Click(Field<Button>("previous"));
                Check(Field<int>("page") == 0, "page one");
            }
            yield return Press(Key.Escape);
            Check(!Open && EventSystem.current.currentSelectedGameObject == Entry("Open").gameObject, "return focus");
        }

        var last = catalog.entries[16];
        last.id = First;
        Check(!catalog.TryRead(out _), "duplicate identifier refused");
        last.id = Last;
        last.english = catalog.entries[0].english;
        Check(!catalog.TryRead(out _), "ambiguous translation refused");
        Fixture(17);
        yield return Click(Entry("ClickStartNewGame"));
        yield return new WaitUntil(() => Game && Game.conversationManager.StableSpeech);
        yield return new WaitUntil(() => VNGameSave.activeFile.StablePoint());
        yield return null;
        var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0);
        var view = layer.currentGraphic.renderer;
        var texture = view.texture ? view.texture : view.material.GetTexture("_MainTex");
        Check(Game.conversationManager.conversation.Origin?.Locale == "zh-Hans" &&
            texture == Resources.Load<Texture>("Graphics/BG Images/Shot19"), "live Shot19");
        Check(File.Exists(profile) && GalleryConfig.ImageIsUnlocked(First) &&
            GalleryConfig.activeConfig.newImages.SequenceEqual(new[] { First }), "production unlock");
        var firstBytes = File.ReadAllBytes(profile);
        GalleryConfig.UnlockImage(First);
        Check(firstBytes.SequenceEqual(File.ReadAllBytes(profile)), "duplicate has no write");
        VNGameSave.activeFile.Save();
        string slot = VNGameSave.activeFile.filePath;
        Check(File.Exists(slot), "early slot");
        Game.OnUserPrompt_next();
        yield return new WaitUntil(() => Game.conversationManager.conversationProgress == 6 &&
            VNGameSave.activeFile.StablePoint());
        Check(GalleryConfig.ImageIsUnlocked(Last) && layer.currentGraphic.graphicName == "Shot20", "second live unlock");
        var both = File.ReadAllBytes(profile);
        catalog.entries[0].id = "fixture.replay";
        catalog.entries[16].id = "fixture.return";
        var history = HistoryManager.instance;
        history.GoBack();
        yield return null;
        Check(history.isViewHistory, "entered history");
        history.GoForward();
        yield return null;
        Check(!history.isViewHistory && both.SequenceEqual(File.ReadAllBytes(profile)), "history preserved profile");
        Check(VNGameSave.Load(slot, true) != null, "restore early slot");
        yield return new WaitForSecondsRealtime(0.7f);
        Check(layer.currentGraphic.graphicName == "Shot19" && both.SequenceEqual(File.ReadAllBytes(profile)),
            "slot rollback preserved profile");
        SlotPreview.Delete(slot, Path.ChangeExtension(slot, ".jpg"));
        Check(!File.Exists(slot) && both.SequenceEqual(File.ReadAllBytes(profile)), "slot deletion preserved profile");
        Game.Say(new List<string> { "SetLayerMedia(Cinematic Shot19 -i true)", "narrator \"Draft\"" });
        yield return new WaitForSecondsRealtime(0.6f);
        Check(layer.currentGraphic.graphicName == "Shot19" && Game.conversationManager.conversation.Origin == null &&
            both.SequenceEqual(File.ReadAllBytes(profile)), "inline draft presentation refused");
        var opening = Resources.Load<TextAsset>("Dialogue Files/Yuri event DEMO");
        Game.Say(FileManager.ReadConversation(opening));
        yield return new WaitUntil(() => FindFirstObjectByType<GalleryDisplay>() != null);
        var old = FindFirstObjectByType<GalleryDisplay>();
        layer.Clear(immediate: true);
        old.Complete();
        yield return new WaitForSecondsRealtime(0.6f);
        Check(both.SequenceEqual(File.ReadAllBytes(profile)), "cancel and stale completion refused");
        catalog.entries[0].fullImage = "Graphics/Gallery/AbsentFixture";
        Game.Say(FileManager.ReadConversation(opening));
        yield return new WaitUntil(() => FindFirstObjectByType<GalleryDisplay>());
        yield return new WaitUntil(() => Game.conversationManager.StableSpeech && !FindFirstObjectByType<GalleryDisplay>());
        Check(layer.currentGraphic.graphicName == "Shot19" && both.SequenceEqual(File.ReadAllBytes(profile)),
            "missing collection resource refused");
        Fixture(17);
        VNMenuManager.instance.Home();
        yield return new WaitUntil(() => MainMenu.instance && LocalizationSettings.InitializationOperation.IsDone);
        yield return new WaitForSecondsRealtime(0.8f);
        Check(GalleryConfig.activeConfig.newImages.Count == 2, "persisted across menu");
        yield return Click(Entry("Open"));
        Check(Field<TMP_Text>("count").text.Contains("2 / 17") && Field<Image[]>("icons")[0].sprite &&
            Field<TMP_Text[]>("marks")[0].text != "", "thumbnail and new marker");
        ScreenCapture.CaptureScreenshot(Path.Combine(Root, "collected.png"));
        yield return Click(Frames[0]);
        Check(Preview && Art == Resources.Load<Texture>("Graphics/Gallery/001"), "001 full image");
        ScreenCapture.CaptureScreenshot(Path.Combine(Root, "preview.png"));
        yield return Press(Key.RightArrow);
        Check(Art == Resources.Load<Texture>("Graphics/BG Images/Shot20"), "next skips locks");
        yield return Click(Field<Button>("previous"));
        Check(Art == Resources.Load<Texture>("Graphics/Gallery/001"), "previous");
        yield return Press(Key.Escape);
        Check(!Preview && !Art && Field<int>("page") == 0, "preview back");
        yield return Click(Field<Button>("next"));
        yield return Press(Key.Enter);
        Check(Preview && Art == Resources.Load<Texture>("Graphics/BG Images/Shot20"), "submit page two");
        yield return Press(Key.LeftArrow);
        yield return Click(Field<Button>("BackButton"));
        Check(!Preview && Field<int>("page") == 1 && EventSystem.current.currentSelectedGameObject == Frames[0].gameObject,
            "original page and focus retained");
        GalleryConfig.Load();
        Check(GalleryConfig.activeConfig.newImages.Count == 0 && GalleryConfig.activeConfig.unlockedImages.Count == 2,
            "viewed state cold decode");
        yield return Click(Field<Button>("close"));
        Check(!Open, "close");
        var viewed = File.ReadAllBytes(profile);
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == "en");
        yield return new WaitForSecondsRealtime(0.8f);
        yield return Click(Entry("Open"));
        Check(Field<TMP_Text>("count").text == "Collected  2 / 17", "English profile");
        yield return Click(Field<Button>("close"));
        yield return Click(Entry("ClickStartNewGame"));
        yield return new WaitUntil(() => Game && Game.conversationManager.StableSpeech);
        yield return new WaitUntil(() => VNGameSave.activeFile.StablePoint());
        var translated = Game.conversationManager.conversation.Origin;
        Check(translated.Locale == "en" && catalog.entries[0].Matches(translated, "Graphics/BG Images/Shot19", "Cinematic", 0) &&
            viewed.SequenceEqual(File.ReadAllBytes(profile)), "English replay retained identity and viewed state");
    }
}
#endif
