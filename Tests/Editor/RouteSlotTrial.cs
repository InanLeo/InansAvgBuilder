#if UNITY_EDITOR
// Copy only to the Assets root of a private test export. All writes use generated fixtures.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using VISUALNOVEL;

[InitializeOnLoad]
public sealed class RouteSlotTrial : MonoBehaviour
{
    private const string WatchKey = "Goldfish.RouteSlotDeadline";
    private static readonly string[] Args = Environment.GetCommandLineArgs();
    private static bool Seed => Args.Contains("-seedLegacy");
    private static bool Proof => Args.Contains("-withPreview");
    private static int Page => int.Parse(Args.Single(x => x.StartsWith("-slotPage")).Substring(9));
    private static SaveAndLoadMenu Menu => SaveAndLoadMenu.instance;
    private static UIConfirmationMenu Dialog => VNMenuManager.instance.ConfirmationMenu;
    private static SaveLoadSlot A => Menu.saveSlots[0];
    private static SaveLoadSlot B => Menu.saveSlots[1];
    private static SaveLoadSlot C => Menu.saveSlots[2];
    private static string Ledger => Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat");
    private static int checks, errors;
    private static int beforeSlots = -1;

    static RouteSlotTrial() => EditorApplication.update += Watch;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Application.companyName != "P0Isolation" ||
            Application.productName != "GoldfishP6aCore0444" || Proof != SlotPreview.Enabled || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Seed == Args.Contains("-goldfishYuriRoute") ||
            FilePaths.root != YuriJourney.Profile + "gameData/" ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != YuriJourney.Profile + "Appdata/Save Files/" ||
            Page < 5 || Page > 10 || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
            throw new InvalidOperationException("仅允许已核验的隔离测试副本。");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(WatchKey, (float)EditorApplication.timeSinceStartup + 95);
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (SessionState.GetFloat(WatchKey, 0) <= 0 || !Application.isBatchMode) return;
        var probe = new GameObject(nameof(RouteSlotTrial));
        DontDestroyOnLoad(probe);
        probe.AddComponent<RouteSlotTrial>();
        Application.logMessageReceived += Observe;
    }

    private static void Observe(string message, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception) errors++;
    }

    private static void Watch()
    {
        float end = SessionState.GetFloat(WatchKey, 0);
        if (end > 0 && EditorApplication.timeSinceStartup > end) Finish(8);
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(WatchKey);
        Application.logMessageReceived -= Observe;
        if (code == 0 && errors > 0) code = 7;
        Debug.Log($"SLOT page={Page} seed={Seed} proof={Proof} checks={checks} beforeSlots={beforeSlots} errors={errors} exit={code}");
        EditorApplication.Exit(code);
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        ++checks;
        Debug.Log("SLOT pass " + label);
    }

    private static string Digest(string path)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }

    // Compare names, bytes and write times before any explicit load or subsequent legacy write.
    private static string Files() => string.Join("|", new[] { FilePaths.runtimePath, FilePaths.root }
        .SelectMany(root => Directory.GetFiles(root, "*", SearchOption.AllDirectories))
        .Where(path => !path.EndsWith(".meta")).OrderBy(path => path, StringComparer.Ordinal)
        .Select(path => path + "=" + Digest(path) + "@" + File.GetLastWriteTimeUtc(path).Ticks));

    private static void PageAt(int page, bool save)
    {
        if (save) VNMenuManager.instance.OpenSavePage();
        else VNMenuManager.instance.OpenLoadPage();
        Menu.PopulateSaveSlotForPage(page);
        Check(Menu.slotsPerPage == 8 && A.fileNumber == 8 * (page - 1) + 1 &&
            Menu.saveSlots.All(s => s.filePath == FilePaths.gameSaves + s.fileNumber + ".vns"), "slot paths");
    }

    private static void Answer(bool accept)
    {
        Check(Dialog.IsOpen, "confirmation presented");
        var button = (Button)new SerializedObject(Dialog).FindProperty(accept ? "yesButton" : "noButton").objectReferenceValue;
        button.onClick.Invoke();
        Check(!Dialog.IsOpen, "confirmation closed");
    }

    private static void LegacySave(SaveLoadSlot slot, string label)
    {
        Check(VNManager.Session.Route == null && slot.saveButton.gameObject.activeSelf, "legacy save enabled");
        VNGameSave.activeFile.playerName = label;
        slot.saveButton.onClick.Invoke();
        if (Dialog.IsOpen) Answer(true);
        var record = VNGameSave.Read(slot.filePath);
        Check(record?.playerName == label && record.slotNumber == slot.fileNumber &&
            record.timestamp == slot.date.text && slot.PreviewImage.texture != Menu.emptyFileImage &&
            File.Exists(record.screenshotPath) && File.Exists(slot.filePath + ".preview") == Proof, "saved " + label);
    }

    private static void SeedPage(int page)
    {
        PageAt(page, true);
        Check(Menu.saveSlots.All(s => !File.Exists(s.filePath) && !File.Exists(Path.ChangeExtension(s.filePath, ".jpg")) &&
            !File.Exists(s.filePath + ".preview") && !File.Exists(s.filePath + ".preview.pending")), "unused fixture page");
        LegacySave(A, "A" + page);
        LegacySave(B, "B" + page);
        Menu.Close(true);
    }

    private IEnumerator Run()
    {
        yield return new WaitForSecondsRealtime(4);
        MainMenu.instance.ClickStartNewGame();
        while (!DialogueSystem.instance || !DialogueSystem.instance.prormpt.isShowing) yield return null;
        yield return new WaitForSecondsRealtime(.5f);
        var game = DialogueSystem.instance;
        var story = game.conversationManager;
        var session = VNManager.Session;
        var live = VNGameSave.activeFile;
        beforeSlots = errors;
        Debug.Log($"SLOT begin errors={beforeSlots}");
        Check((session.Route == null) == Seed && story.conversationProgress == 2 && live.newGame, "new game owner");
        if (Seed)
        {
            SeedPage(Page);
            if (Page == 5) SeedPage(6);
            game.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSecondsRealtime(.5f);
            while (!story.CanAdvance || !game.Inputs.CanRoute) yield return null;
            game.OnUserPrompt_next();
            while (!File.Exists(Ledger)) yield return null;
            Check(File.Exists(VN_Configuration.filePath), "config and genuine read ledger");
            yield break;
        }
        Check(File.Exists(Ledger) && File.Exists(VN_Configuration.filePath), "prior ledger and settings");
        int presentation = story.Presentation;
        string initial = Files();
        string meta = JsonUtility.ToJson(live);
        bool Unchanged() => session == VNManager.Session && live == VNGameSave.activeFile && session.Route != null &&
            story.Presentation == presentation && story.conversationProgress == 2 && meta == JsonUtility.ToJson(live) &&
            Files() == initial && !Dialog.IsOpen;
        PageAt(Page, true);
        var oldA = VNGameSave.Read(A.filePath);
        var oldB = VNGameSave.Read(B.filePath);
        Check(oldA?.playerName == "A" + Page && oldB?.playerName == "B" + Page &&
            A.date.text == oldA.timestamp && A.PreviewImage.texture != Menu.emptyFileImage && !File.Exists(C.filePath) &&
            Unchanged(), "read-only inspection");
        Debug.Log($"SLOT route saveVisible={A.saveButton.gameObject.activeSelf} deleteVisible={A.deleteButton.gameObject.activeSelf}");
        A.saveButton.onClick.Invoke();
        if (Dialog.IsOpen) Answer(true);
        Debug.Log($"SLOT after overwrite slot={live.slotNumber} new={live.newGame} metaEqual={meta == JsonUtility.ToJson(live)} filesEqual={initial == Files()}");
        Check(Unchanged(), "occupied save blocked");
        Check(Menu.saveSlots.All(s => !s.saveButton.gameObject.activeSelf && !s.deleteButton.gameObject.activeSelf), "no writable controls");
        C.Save();
        Check(Unchanged(), "empty save blocked");
        B.deleteButton.onClick.Invoke();
        Check(Unchanged(), "delete blocked");
        live.Save();
        Check(Unchanged(), "active file direct write blocked");
        string detached = JsonUtility.ToJson(oldA);
        oldA.Save();
        Check(Unchanged() && detached == JsonUtility.ToJson(oldA), "detached direct write blocked");

        // Simulate an already issued confirmation, independently of the hidden public entry.
        const BindingFlags privateMethod = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (var name in new[] { "OnConfirmSave", "OnConfirmDelete" })
        {
            var method = typeof(SaveLoadSlot).GetMethod(name, privateMethod);
            var commit = (Action)Delegate.CreateDelegate(typeof(Action), A, method);
            typeof(SaveLoadSlot).GetMethod("Confirm", privateMethod).Invoke(A, new object[] { "test", commit });
            Answer(true);
            Check(Unchanged(), "late " + name + " blocked");
        }
        Menu.Close(true);
        PageAt(Page, false);
        Check(A.loadButton.gameObject.activeSelf && A.loadButton.interactable && !A.deleteButton.gameObject.activeSelf &&
            !C.loadButton.gameObject.activeSelf && Unchanged(), "load remains available");
        Debug.Log("SLOT protected " + initial);
        A.loadButton.onClick.Invoke();
        while (!game.prormpt.isShowing) yield return null;
        Check(VNManager.Session != session && VNManager.Session.Route == null && VNGameSave.activeFile.playerName == "A" + Page &&
            story.conversationProgress == 2 && ConversationManager.YuriRouteRequested(), "explicit legacy load with opt-in still requested");
        PageAt(Page, true);
        string before = Files();
        A.saveButton.onClick.Invoke();
        Answer(false);
        Check(Files() == before, "cancel overwrite");
        A.deleteButton.onClick.Invoke();
        Answer(false);
        Check(Files() == before, "cancel delete");
        var bImage = Digest(oldB.screenshotPath);
        LegacySave(A, "A-replaced");
        string aRecord = Digest(A.filePath), aPreview = Digest(oldA.screenshotPath);
        B.deleteButton.onClick.Invoke();
        Answer(true);
        Check(!File.Exists(B.filePath) && Digest(oldB.screenshotPath) == bImage && Digest(A.filePath) == aRecord &&
            Digest(oldA.screenshotPath) == aPreview, "legacy confirmed delete only B");
        B.saveButton.onClick.Invoke();
        Answer(false);
        Check(!File.Exists(B.filePath) && Digest(oldB.screenshotPath) == bImage, "cancel reuse orphan");
        Menu.Close(true);
        PageAt(Page, false);
        Check(A.loadButton.gameObject.activeSelf && A.PreviewImage.texture != Menu.emptyFileImage &&
            !B.loadButton.gameObject.activeSelf && B.PreviewImage.texture == Menu.emptyFileImage, "reopen legacy results");
    }

    private IEnumerator Start()
    {
        var run = Run();
        while (true)
        {
            bool more;
            try { more = run.MoveNext(); }
            catch (Exception e) { Debug.LogException(e); Finish(4); yield break; }
            if (!more) break;
            yield return run.Current;
        }
        Finish(0);
    }
}
#endif
