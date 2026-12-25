using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using VISUALNOVEL;

public class SaveAndLoadMenu : MenuPage
{
    public static SaveAndLoadMenu instance { get; private set; }
    public const int MAX_FILES = 99;
    //private string savePath = FilePaths.gameSaves;

    public int currentPage = 1;
    private bool loadedFilesForFirsttime = false;

    public enum MenuFunction {save,load}
    public MenuFunction menuFunction = MenuFunction.save;

    public SaveLoadSlot[] saveSlots;
    public int slotsPerPage => saveSlots.Length;

    public Texture emptyFileImage;

    private System.Action cancelConfirmation;

    internal void ConfirmSlot(UIConfirmationMenu dialog, string title, System.Action confirm)
    {
        CancelConfirmation();
        cancelConfirmation = dialog.ShowCancelable(title, confirm);
    }

    internal void CancelConfirmation()
    {
        cancelConfirmation?.Invoke();
        cancelConfirmation = null;
    }

    public override void Close(bool closeAllMenus = false)
    {
        CancelConfirmation();
        base.Close(closeAllMenus);
    }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
        }
        else
        {
            DestroyImmediate(gameObject);
        }
    }

    public override void Open()
    {
        base.Open();

        if (!loadedFilesForFirsttime)
        {
            PopulateSaveSlotForPage(currentPage);
        }
    }

    public void PopulateSaveSlotForPage(int pageNumber)
    {
        CancelConfirmation();
        currentPage = pageNumber;
        int startingFile = ((currentPage - 1) * slotsPerPage) +1;
        int endingFile = startingFile + slotsPerPage - 1;

        for (int i = 0; i < slotsPerPage; i++)
        {
            int fileNum = startingFile + i;
            SaveLoadSlot slot = saveSlots[i];

            if (fileNum <= MAX_FILES)
            {
                slot.root.SetActive(true);
                string filePath = $"{FilePaths.gameSaves}{fileNum}{VNGameSave.FILE_TYPE}";
                slot.fileNumber = fileNum;
                slot.filePath = filePath;
                slot.PopulatedDetails(menuFunction);
            }
            else
            {
                slot.root.SetActive(false);
            }
        }
    }
}
