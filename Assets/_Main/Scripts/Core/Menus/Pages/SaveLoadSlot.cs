using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using History;
using VISUALNOVEL;

public class SaveLoadSlot : MonoBehaviour
{
    public GameObject root;
    public RawImage PreviewImage;
    public TextMeshProUGUI number;
    public TextMeshProUGUI date;
    public Button deleteButton;
    public Button saveButton;
    public Button loadButton;

    [HideInInspector] public int fileNumber = 0;
    [HideInInspector] public string filePath = "";

    [SerializeField] private UIConfirmationMenu uiChiceMenu;

    private Texture2D preview;
    private string PreviewPath => Path.ChangeExtension(filePath, VNGameSave.SCREENSHOT_FILT_TYPE);

    public void PopulatedDetails(SaveAndLoadMenu.MenuFunction function)
    {
        bool exists = File.Exists(filePath);
        VNGameSave file = exists ? VNGameSave.Read(filePath) : null;
        bool readable = file != null && file.slotNumber == fileNumber;

        number.text = fileNumber.ToString();
        date.text = readable ? file.timestamp : exists
            ? LocalizationManager.Instance.GetLocalizedString("unreadableSave")
            : "EMPTY FILE";
        deleteButton.gameObject.SetActive(exists && VNGameSave.LegacyWritesAllowed);
        loadButton.gameObject.SetActive(readable && function == SaveAndLoadMenu.MenuFunction.load);
        saveButton.gameObject.SetActive(function == SaveAndLoadMenu.MenuFunction.save && VNGameSave.LegacyWritesAllowed);

        ReleasePreview();
        PreviewImage.texture = SaveAndLoadMenu.instance.emptyFileImage;
        if (!readable || !File.Exists(PreviewPath))
            return;

        try
        {
            byte[] data = SlotPreview.Read(filePath, PreviewPath);
            if (data == null) return;
            preview = new Texture2D(2, 2);
            if (ImageConversion.LoadImage(preview, data))
            {
                PreviewImage.texture = preview;
                return;
            }
        }
        catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException ||
                                         e is System.ArgumentException || e is UnityException)
        {
            Debug.LogWarning($"Cannot read preview for slot {fileNumber}: {e.Message}");
        }
        ReleasePreview();
    }

    private void ReleasePreview()
    {
        if (preview != null)
            Destroy(preview);
        preview = null;
    }

    private void OnDestroy()
    {
        ReleasePreview();
    }

    private UIConfirmationMenu Dialog => uiChiceMenu != null ? uiChiceMenu : VNMenuManager.instance.ConfirmationMenu;

    // Slot buttons are reused when paging. A path alone cannot identify its contents.
    private static string VersionOf(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var hash = SHA256.Create();
            return File.GetLastWriteTimeUtc(path).Ticks + "/" + System.Convert.ToBase64String(hash.ComputeHash(stream));
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private bool Capture(out (string record, string image) version)
    {
        try
        {
            version = (VersionOf(filePath), VersionOf(PreviewPath));
            return true;
        }
        catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException ||
                                         e is System.Security.SecurityException || e is CryptographicException)
        {
            version = default;
            Debug.LogWarning($"Cannot verify slot {fileNumber}: {e.Message}");
            return false;
        }
    }

    private string TargetLabel(bool hasRecord)
    {
        var strings = LocalizationManager.Instance;
        if (!hasRecord) return strings.GetLocalizedString("slotOnlyImage");
        var prior = VNGameSave.Read(filePath);
        if (prior == null || prior.slotNumber != fileNumber) return strings.GetLocalizedString("slotUnreadable");
        if (!System.DateTime.TryParseExact(prior.timestamp, new[] { "yy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return strings.GetLocalizedString("slotNoTime");
        return string.Format(strings.GetLocalizedString("slotSavedAt"), prior.timestamp);
    }

    private System.Action approvedSave;

    private void OnConfirmSave()
    {
        if (!VNGameSave.LegacyWritesAllowed) return;
        approvedSave?.Invoke();
    }

    private void Confirm(string title, System.Action action)
    {
        bool save = action == OnConfirmSave;
        int slot = fileNumber;
        string path = filePath;
        var menu = SaveAndLoadMenu.instance;
        if (!menu || slot < 1 || slot > SaveAndLoadMenu.MAX_FILES ||
            path != $"{FilePaths.gameSaves}{slot}{VNGameSave.FILE_TYPE}") return;
        var mode = menu.menuFunction;
        if (save && mode != SaveAndLoadMenu.MenuFunction.save) return;
        if (menu.CancelPending(this) && save) return;
        menu.CancelConfirmation();
        if (!Capture(out var target))
        {
            PopulatedDetails(mode);
            date.text = LocalizationManager.Instance.GetLocalizedString("slotUnreadable");
            return;
        }
        var owner = VNGameSave.activeFile;
        var manager = DIALOGUE.DialogueSystem.instance?.conversationManager;
        int presentation = manager?.Presentation ?? -1;
        bool Current() => this && menu && menu == SaveAndLoadMenu.instance && fileNumber == slot &&
            filePath == path && menu.menuFunction == mode && VNGameSave.activeFile == owner &&
            path == $"{FilePaths.gameSaves}{slot}{VNGameSave.FILE_TYPE}" &&
            Capture(out var version) && version == target;
        void Apply()
        {
            if (!Current()) { PopulatedDetails(mode); return; }
            if (!save) { action(); return; }
            approvedSave = SaveAtConfirmedPoint;
            try { action(); }
            finally { approvedSave = null; }
        }
        void SaveAtConfirmedPoint()
        {
            bool SamePoint() => manager != null && manager.Presentation == presentation && manager.Presenting &&
                !HistoryManager.instance.isViewHistory && manager.allowUserprompts;
            if (owner == null || !SamePoint()) { Feedback("saveNotReady"); return; }
            if (owner.StablePoint()) { Commit(owner, () => SamePoint() && Current()); return; }
            Feedback("savePending");
            menu.WaitForPoint(this, WaitForPoint());
            IEnumerator WaitForPoint()
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 12;
                while (SamePoint() && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    if (owner.StablePoint())
                    {
                        Commit(owner, () => SamePoint() && Current());
                        yield break;
                    }
                    yield return null;
                }
                Feedback("saveNotReady");
            }
        }
        if (target.record == null && target.image == null)
        {
            if (save) Apply();
            else PopulatedDetails(mode);
            return;
        }
        if (target.record == null && !save) { PopulatedDetails(mode); return; }
        string prompt = string.Format(title, slot) + "\n" + TargetLabel(target.record != null);
        var dialog = Dialog;
        menu.ConfirmSlot(dialog, prompt, () =>
        {
            if (!this || !menu || menu != SaveAndLoadMenu.instance || fileNumber != slot || filePath != path) return;
            if (menu.menuFunction != mode || path != $"{FilePaths.gameSaves}{slot}{VNGameSave.FILE_TYPE}" ||
                !dialog || !dialog.HasTitle(prompt) || !Capture(out var current) || current != target ||
                prompt != string.Format(title, slot) + "\n" + TargetLabel(current.record != null))
            {
                PopulatedDetails(menu.menuFunction);
                return;
            }
            Apply();
        });
    }

    public void Delete()
    {
        if (!VNGameSave.LegacyWritesAllowed) return;
        string localizedText = LocalizationManager.Instance.GetLocalizedString("deleteSlot");

        Confirm(localizedText, OnConfirmDelete);
    }

    private void OnConfirmDelete()
    {
        if (!VNGameSave.LegacyWritesAllowed) return;
        try { SlotPreview.Delete(filePath, PreviewPath); }
        catch (System.Exception e)
        {
            Debug.LogWarning($"Cannot delete slot {fileNumber}: {e.Message}");
            Feedback("deleteFailed");
            return;
        }
        PopulatedDetails(SaveAndLoadMenu.instance.menuFunction);
    }

    private void Feedback(string key) => date.text = LocalizationManager.Instance.GetLocalizedString(key);

    private void Commit(VNGameSave owner, System.Func<bool> current)
    {
        var result = owner.TrySave(fileNumber, current);
        PopulatedDetails(SaveAndLoadMenu.instance.menuFunction);
        if (result == VNGameSave.SaveResult.Failed) Feedback("saveFailed");
        if (result == VNGameSave.SaveResult.Unstable) Feedback("saveNotReady");
        if (result == VNGameSave.SaveResult.NoPreview) Feedback("saveNoPreview");
    }

    public void Load()
    {
        var menu = SaveAndLoadMenu.instance;
        if (!menu || menu.menuFunction != SaveAndLoadMenu.MenuFunction.load || fileNumber < 1 ||
            fileNumber > SaveAndLoadMenu.MAX_FILES ||
            filePath != $"{FilePaths.gameSaves}{fileNumber}{VNGameSave.FILE_TYPE}") return;
        VNGameSave file = File.Exists(filePath) ? VNGameSave.Load(filePath, false) : null;
        if (file == null)
        {
            PopulatedDetails(SaveAndLoadMenu.instance.menuFunction);
            if (File.Exists(filePath))
            {
                date.text = LocalizationManager.Instance.GetLocalizedString("unreadableSave");
                loadButton.gameObject.SetActive(false);
            }
            return;
        }

        SaveAndLoadMenu.instance.Close(closeAllMenus: true);

        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == MainMenu.MAIN_MENU_SCENE)
        {
            MainMenu.instance.LoadGame(file);
        }
        else
        {
            file.Activate();

            
        }
    }

    public void Save()
    {
        if (!VNGameSave.LegacyWritesAllowed) return;
        Confirm(LocalizationManager.Instance.GetLocalizedString("overwriteSlot"), OnConfirmSave);
    }

}
