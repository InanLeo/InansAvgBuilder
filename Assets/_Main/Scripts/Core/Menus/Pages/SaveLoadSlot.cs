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
    public void PopulatedDetails(SaveAndLoadMenu.MenuFunction function)
    {
        if (File.Exists(filePath))
        {
            VNGameSave file = VNGameSave.Read(filePath);
            populatgeDetailsFromFile(function, file);
        }
        else
        {
            populatgeDetailsFromFile(function, null);
        }
    }

    private void populatgeDetailsFromFile(SaveAndLoadMenu.MenuFunction function, VNGameSave file)
    {
        if (file == null)
        {
            date.text = $"EMPTY FILE";
            number.text = $"{fileNumber}";
            deleteButton.gameObject.SetActive(false);
            loadButton.gameObject.SetActive(false);

            saveButton.gameObject.SetActive(function == SaveAndLoadMenu.MenuFunction.save);
            PreviewImage.texture = SaveAndLoadMenu.instance.emptyFileImage;
        }
        else
        {
            number.text = $"{fileNumber}";
            date.text = $"{file.timestamp}";
            deleteButton.gameObject.SetActive(true);
            loadButton.gameObject.SetActive(function == SaveAndLoadMenu.MenuFunction.load);
            saveButton.gameObject.SetActive(function == SaveAndLoadMenu.MenuFunction.save);

            byte[] data = File.ReadAllBytes(file.screenshotPath);

            Texture2D screenshotPreview = new Texture2D(1, 1);
            ImageConversion.LoadImage(screenshotPreview, data);
            PreviewImage.texture = screenshotPreview;
        }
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
        string localizedText = LocalizationManager.Instance.GetLocalizedString("deleteSave");

        Confirm(localizedText, OnConfirmDelete);
    }

    private void OnConfirmDelete()
    {
        File.Delete(filePath);
        PopulatedDetails(SaveAndLoadMenu.instance.menuFunction);
    }

    private void OnConfirmSave()
    {
        if (HistoryManager.instance.isViewHistory)
        {
            Dialog.Show("you can not save while viewing history", new UIConfirmationMenu.ConfirmationButton(null), new UIConfirmationMenu.ConfirmationButton(null));
            return;
        }
        var activeSave = VNGameSave.activeFile;

        activeSave.slotNumber = fileNumber;

        activeSave.Save();

        populatgeDetailsFromFile(SaveAndLoadMenu.instance.menuFunction, activeSave);
    }

    public void Load()
    {
        VNGameSave file = VNGameSave.Load(filePath, false);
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
        if (File.Exists(filePath))
        {
            string localizedText = LocalizationManager.Instance.GetLocalizedString("deleteSave");

            Confirm(localizedText, OnConfirmSave);
        }
        else
        {
            OnConfirmSave();
        }
    }

}
