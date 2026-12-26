using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.IO;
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
            byte[] data = SlotPreview.Enabled ? SlotPreview.Read(filePath, PreviewPath) : File.ReadAllBytes(PreviewPath);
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

    private void Confirm(string title, System.Action action)
    {
        int slot = fileNumber;
        string path = filePath;
        SaveAndLoadMenu.instance.ConfirmSlot(Dialog, title, () =>
        {
            if (this != null && fileNumber == slot && filePath == path)
                action();
        });
    }

    public void Delete()
    {
        if (!VNGameSave.LegacyWritesAllowed) return;
        string localizedText = LocalizationManager.Instance.GetLocalizedString("deleteSave");

        Confirm(localizedText, OnConfirmDelete);
    }

    private void OnConfirmDelete()
    {
        if (!VNGameSave.LegacyWritesAllowed) return;
        bool marked = SlotPreview.Enabled && SlotPreview.Begin(filePath);
        try { File.Delete(filePath); }
        catch
        {
            if (marked) SlotPreview.UndoMark(filePath);
            throw;
        }
        PopulatedDetails(SaveAndLoadMenu.instance.menuFunction);
    }

    private void OnConfirmSave()
    {
        if (!VNGameSave.LegacyWritesAllowed) return;
        if (HistoryManager.instance.isViewHistory)
        {
            Dialog.Show("you can not save while viewing history", new UIConfirmationMenu.ConfirmationButton(null), new UIConfirmationMenu.ConfirmationButton(null));
            return;
        }
        var activeSave = VNGameSave.activeFile;

        activeSave.slotNumber = fileNumber;

        activeSave.Save();

        PopulatedDetails(SaveAndLoadMenu.instance.menuFunction);
    }

    public void Load()
    {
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
        if (File.Exists(filePath) || File.Exists(PreviewPath))
        {
            string localizedText = LocalizationManager.Instance.GetLocalizedString("coverSave");

            Confirm(localizedText, OnConfirmSave);
        }
        else
        {
            OnConfirmSave();
        }
    }

}
