#if UNITY_EDITOR
// For disposable, graphics-enabled batch copies only. This trace creates temporary saves via real menu buttons.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VISUALNOVEL;

[InitializeOnLoad]
[DefaultExecutionOrder(20000)]
public sealed class SlotPreviewTrial : MonoBehaviour
{
    private const string Deadline = "Goldfish.SlotPreviewTrial.Timeout";
    private static int checks, failures;
    private static int Page => int.Parse(Environment.GetCommandLineArgs().Single(x => x.StartsWith("-previewPage")).Substring(12));
    private static int First => 8 * (Page - 1) + 1;
    private static bool Control => Environment.GetCommandLineArgs().Contains("-staleControl");
    private static SaveAndLoadMenu Menu => SaveAndLoadMenu.instance;
    private static VNMenuManager Manager => VNMenuManager.instance;
    private static UIConfirmationMenu Dialog => Manager.ConfirmationMenu;
    private static SaveLoadSlot A => Menu.saveSlots[0];
    private static SaveLoadSlot B => Menu.saveSlots[1];
    private static string Record(int slot) => FilePaths.gameSaves + slot + VNGameSave.FILE_TYPE;
    private static string Image(int slot) => Path.ChangeExtension(Record(slot), VNGameSave.SCREENSHOT_FILT_TYPE);

    static SlotPreviewTrial() => EditorApplication.update += Watch;

    private static void Watch()
    {
        float end = SessionState.GetFloat(Deadline, 0);
        if (end > 0 && EditorApplication.timeSinceStartup > end) Finish(3);
    }

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            Application.productName != "GoldfishP6aCore0444" || !SlotPreview.Enabled ||
            FilePaths.root != YuriJourney.Profile + "gameData/" ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != YuriJourney.Profile + "Appdata/Save Files/" ||
            Page < 5 || Page > 10 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            throw new InvalidOperationException("请使用隔离副本及空白测试页。");
        for (int n = First; n < First + 8; n++)
            if (File.Exists(Record(n)) || File.Exists(Image(n)) || File.Exists(Record(n) + ".preview") ||
                File.Exists(Record(n) + ".preview.pending"))
                throw new InvalidOperationException("测试页已有数据。");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Deadline, (float)EditorApplication.timeSinceStartup + 100f);
        EditorApplication.EnterPlaymode();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!Application.isBatchMode || SessionState.GetFloat(Deadline, 0) <= 0) return;
        var probe = new GameObject(nameof(SlotPreviewTrial));
        DontDestroyOnLoad(probe);
        probe.AddComponent<SlotPreviewTrial>();
    }

    private static void Check(bool valid, string message)
    {
        checks++;
        if (!valid) failures++;
        Debug.Log("PREVIEW " + (valid ? "PASS " : "FAIL ") + message);
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Deadline);
        Debug.Log($"PREVIEW exit={code} control={Control} page={Page} checks={checks} failures={failures}");
        EditorApplication.Exit(code);
    }

    private static void Open(bool save)
    {
        if (save) Manager.OpenSavePage();
        else Manager.OpenLoadPage();
        Menu.PopulateSaveSlotForPage(Page);
        if (Menu.slotsPerPage != 8 || A.fileNumber != First || B.fileNumber != First + 1 ||
            A.filePath != Record(First) || B.filePath != Record(First + 1))
            throw new InvalidOperationException("Unexpected slot assignment.");
    }

    private static void Answer(bool accept, string key, SaveLoadSlot slot)
    {
        var view = new SerializedObject(Dialog);
        var title = (TMPro.TMP_Text)view.FindProperty("title").objectReferenceValue;
        var button = (Button)view.FindProperty(accept ? "yesButton" : "noButton").objectReferenceValue;
        var action = string.Format(LocalizationManager.Instance.GetLocalizedString(key), slot.fileNumber);
        Check(Dialog.IsOpen && title.text.StartsWith(action + "\n", StringComparison.Ordinal) && title.text.Length > action.Length + 1,
            "bound confirmation " + key);
        if (!Dialog.IsOpen) throw new InvalidOperationException("Missing confirmation.");
        button.onClick.Invoke();
    }

    private static bool EmptyPreview(SaveLoadSlot slot) => slot.PreviewImage.texture == Menu.emptyFileImage;
    private static bool Matches(string path, byte[] data) => File.Exists(path) && data.SequenceEqual(File.ReadAllBytes(path));

    private static void Save(SaveLoadSlot slot, string label)
    {
        VNGameSave.activeFile.playerName = label;
        slot.saveButton.onClick.Invoke();
        if (Dialog.IsOpen) Answer(true, "overwriteSlot", slot);
        var record = VNGameSave.Read(slot.filePath);
        Check(record != null && record.playerName == label && record.slotNumber == slot.fileNumber &&
            record.timestamp == slot.date.text && !EmptyPreview(slot) && File.Exists(Image(slot.fileNumber)),
            "new record and bound preview " + label);
    }

    private static void FailWrite(SaveLoadSlot slot, string label)
    {
        int index = slot.fileNumber;
        byte[] old = File.ReadAllBytes(Image(index));
        VNGameSave.activeFile.playerName = label;
        slot.saveButton.onClick.Invoke();
        bool threw = false;
        using (var held = new FileStream(Image(index), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { Answer(true, "overwriteSlot", slot); }
            catch (IOException e)
            {
                threw = true;
                Debug.Log($"PREVIEW expectedWriteFailure slot={index} type={e.GetType().Name} screenshot={e.StackTrace.Contains("ScreenShotMaster")}");
            }
        }
        var record = VNGameSave.Read(Record(index));
        bool committed = record != null && record.playerName == label;
        bool previous = Matches(Image(index), old);
        Debug.Log($"PREVIEW write slot={index} threw={threw} committed={committed} unchangedImage={previous} " +
            $"immediateEmpty={EmptyPreview(slot)} currentDate={slot.date.text == record?.timestamp}");
        Check(previous && !Dialog.IsOpen, "failed replacement preserves old image and retires prompt");
        Check(Control ? threw && committed : !threw && committed && EmptyPreview(slot) && slot.date.text == LocalizationManager.Instance.GetLocalizedString("saveNoPreview"),
            "write result under preview lock");
    }

    private static void Reopen()
    {
        Menu.Close(true);
        Open(false);
    }

    private static void CheckPair(SaveLoadSlot slot, string label, int width, int height)
    {
        var record = VNGameSave.Read(slot.filePath);
        var tex = slot.PreviewImage.texture;
        bool reused = !EmptyPreview(slot) && tex.width == width && tex.height == height;
        bool updated = record != null && record.playerName == label;
        bool canLoad = slot.loadButton.gameObject.activeSelf;
        Debug.Log($"PREVIEW reopen slot={slot.fileNumber} updated={updated} oldPreview={reused} " +
            $"placeholder={EmptyPreview(slot)} size={tex?.width}x{tex?.height} load={canLoad}");
        Check(Control ? updated && reused && canLoad : updated && EmptyPreview(slot) && canLoad,
            "reopened pair " + label);
    }

    private static void VerifyProofFailures()
    {
        // Exercise real writes and real button refresh, on our fresh two-slot page only.
        var slot = A;
        var path = slot.filePath;
        string proof = path + ".preview", pending = proof + ".pending";
        var photo = Image(slot.fileNumber);
        var record = File.ReadAllBytes(path);
        var original = File.ReadAllBytes(photo);
        var binding = File.ReadAllBytes(proof);
        bool Ready() => !EmptyPreview(slot) && Matches(photo, original) && Matches(proof, binding);
        bool Hidden() => EmptyPreview(slot) && slot.loadButton.gameObject.activeSelf;

        Reopen();
        Check(Ready(), "unchanged proven pair survives browse");
        File.Move(proof, proof + ".held");
        Reopen();
        Check(Hidden() && Matches(path, record) && Matches(photo, original), "legacy unverified image hidden without altering either file");
        File.Move(proof + ".held", proof);
        var invalid = (byte[])binding.Clone();
        invalid[0] ^= 1;
        File.WriteAllBytes(proof, invalid);
        Reopen();
        Check(Hidden(), "unknown proof version or header hidden");
        File.WriteAllBytes(proof, binding);
        File.Move(photo, photo + ".held");
        Reopen();
        Check(Hidden(), "missing image still permits load");
        File.Move(photo + ".held", photo);
        var changed = VNGameSave.Read(path);
        changed.playerName = "different-record-same-date";
        FileManager.Save(path, JsonUtility.ToJson(changed), VNGameSave.ENCRYPT);
        Reopen();
        Check(Hidden() && Matches(photo, original), "different record with same timestamp hidden");
        File.WriteAllBytes(path, record);
        Reopen();
        Check(Ready(), "matching bytes restore the valid preview");

        Menu.Close(true);
        Open(true);
        slot.saveButton.onClick.Invoke();
        Answer(false, "overwriteSlot", slot);
        Check(Ready() && !File.Exists(pending) && Matches(path, record), "cancel leaves the previous proven pair intact");

        bool blocked = false;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            slot.saveButton.onClick.Invoke();
            Answer(true, "overwriteSlot", slot);
            blocked = slot.date.text == LocalizationManager.Instance.GetLocalizedString("saveFailed");
        }
        Reopen();
        Check(blocked && Ready() && !File.Exists(pending) && Matches(path, record),
            "rejected story write leaves the valid preview usable");

        Menu.Close(true);
        Open(true);
        using (new FileStream(proof, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            VNGameSave.activeFile.playerName = "proof-failure";
            slot.saveButton.onClick.Invoke();
            Answer(true, "overwriteSlot", slot);
        }
        Reopen();
        Check(VNGameSave.Read(path).playerName == "proof-failure" && Hidden() && File.Exists(pending) &&
            Matches(proof, binding) && Matches(photo, original), "locked proof preserves old files and hides mismatched pair");

        Menu.Close(true);
        Open(true);
        Save(slot, "A-after-proof");
        Check(!File.Exists(pending), "successful retry retires pending flag");
        var previous = File.ReadAllBytes(photo);
        var camera = VNManager.instance.mainCamera;
        try
        {
            VNManager.instance.mainCamera = null;
            VNGameSave.activeFile.playerName = "capture-failure";
            slot.saveButton.onClick.Invoke();
            Answer(true, "overwriteSlot", slot);
        }
        finally { VNManager.instance.mainCamera = camera; }
        Reopen();
        Check(VNGameSave.Read(path).playerName == "capture-failure" && Hidden() && File.Exists(pending) &&
            Matches(photo, previous), "missing camera leaves previous bytes and new record without preview");

        Menu.Close(true);
        Open(true);
        Save(slot, "A-recovered");
        Check(!File.Exists(pending), "successful recovery from interrupted capture");
    }

    private static IEnumerator Run()
    {
        yield return new WaitForSecondsRealtime(2f);
        MainMenu.instance.ClickStartNewGame();
        while (SceneManager.GetActiveScene().name != "Game Scene" || !DialogueSystem.instance ||
            !DialogueSystem.instance.prormpt.isShowing) yield return null;
        yield return new WaitForSecondsRealtime(1f);
        var live = VNGameSave.activeFile;
        int cursor = DialogueSystem.instance.conversationManager.conversationProgress;
        Open(true);
        yield return null;
        Check(EmptyPreview(A) && EmptyPreview(B), "fresh page");
        Save(A, "A-original");
        Save(B, "B-original");
        byte[] initialA = File.ReadAllBytes(A.filePath);
        if (Environment.GetCommandLineArgs().Contains("-proofFaults")) VerifyProofFailures();
        // Give the genuine prior capture a distinct resolution so a stale UI binding is observable.
        var small = ScreenShotMaster.CaptureScreenshot(VNManager.instance.mainCamera, 67, 39, 1f, Image(B.fileNumber));
        Destroy(small);
        Menu.PopulateSaveSlotForPage(Page);
        Check(Control ? B.PreviewImage.texture.width == 67 && B.PreviewImage.texture.height == 39 : EmptyPreview(B),
            "independent old image binding policy");
        byte[] priorB = File.ReadAllBytes(B.filePath);
        byte[] priorImage = File.ReadAllBytes(Image(B.fileNumber));

        yield return new WaitForSecondsRealtime(1.1f);
        Save(A, "A-overwrite");
        Check(!Matches(A.filePath, initialA) && Matches(B.filePath, priorB) && Matches(Image(B.fileNumber), priorImage),
            "successful overwrite changes only A");
        int width = A.PreviewImage.texture.width, height = A.PreviewImage.texture.height;
        byte[] savedA = File.ReadAllBytes(A.filePath);
        byte[] imageA = File.ReadAllBytes(Image(A.fileNumber));
        A.deleteButton.onClick.Invoke();
        Answer(false, "deleteSlot", A);
        Check(Matches(A.filePath, savedA) && Matches(Image(A.fileNumber), imageA), "cancel delete A");
        B.deleteButton.onClick.Invoke();
        Answer(true, "deleteSlot", B);
        Reopen();
        Check(!File.Exists(B.filePath) && EmptyPreview(B) && !B.loadButton.gameObject.activeSelf &&
            !B.deleteButton.gameObject.activeSelf, "deleted B is empty and cannot load");
        bool orphan = Matches(Image(B.fileNumber), priorImage);
        Check(orphan && Matches(A.filePath, savedA) && Matches(Image(A.fileNumber), imageA), "B image survives and A intact");
        Check(VNGameSave.activeFile == live && cursor == DialogueSystem.instance.conversationManager.conversationProgress,
            "delete and browsing preserve progress");
        Menu.Close(true);
        Open(true);
        B.saveButton.onClick.Invoke();
        Answer(false, "overwriteSlot", B);
        Check(!File.Exists(B.filePath) && Matches(Image(B.fileNumber), priorImage), "cancel reuse of B");

        yield return new WaitForSecondsRealtime(1.1f);
        FailWrite(B, "B-new");
        Reopen();
        CheckPair(B, "B-new", 67, 39);
        Check(Matches(A.filePath, savedA) && Matches(Image(A.fileNumber), imageA), "A control after failed B preview");
        Menu.Close(true);
        Open(true);
        FailWrite(A, "A-new");
        Reopen();
        CheckPair(A, "A-new", width, height);
        CheckPair(B, "B-new", 67, 39);
        Check(VNGameSave.activeFile == live && cursor == DialogueSystem.instance.conversationManager.conversationProgress,
            "failure and reopen preserve current story");
        if (Environment.GetCommandLineArgs().Contains("-proofFaults"))
        {
            Menu.Close(true);
            Open(true);
            var c = Menu.saveSlots[2];
            var d = Menu.saveSlots[3];
            Save(c, "C-valid");
            Save(d, "D-interrupted");
            // Model an interruption after invalidation, with both old bytes still verifiable.
            using (var marker = new FileStream(d.filePath + ".preview.pending", FileMode.CreateNew, FileAccess.Write))
                marker.Flush(true);
            Reopen();
            Check(!EmptyPreview(c) && c.loadButton.gameObject.activeSelf &&
                EmptyPreview(d) && d.loadButton.gameObject.activeSelf, "valid control and interrupted pair after browse");
        }
        if (Control)
        {
            B.loadButton.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1f);
            Check(VNGameSave.activeFile != live && VNGameSave.activeFile.playerName == "B-new" &&
                VNGameSave.activeFile.slotNumber == First + 1, "load activates the new B despite stale image");
        }
    }

    private IEnumerator Start()
    {
        var work = Run();
        while (true)
        {
            bool more;
            try { more = work.MoveNext(); }
            catch (Exception e) { Debug.LogException(e); Finish(4); yield break; }
            if (!more) break;
            yield return work.Current;
        }
        Finish(failures == 0 ? 0 : 2);
    }
}
#endif
