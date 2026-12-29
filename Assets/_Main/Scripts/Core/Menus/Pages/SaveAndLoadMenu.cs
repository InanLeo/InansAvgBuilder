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

    public enum MenuFunction {save,load}
    public MenuFunction menuFunction = MenuFunction.save;

    public SaveLoadSlot[] saveSlots;
    public int slotsPerPage => saveSlots.Length;

    public Texture emptyFileImage;

    private System.Action cancelConfirmation;
    private Coroutine pending;
    private SaveLoadSlot pendingSlot;

    internal void WaitForPoint(SaveLoadSlot slot, IEnumerator request)
    {
        pendingSlot = slot;
        pending = StartCoroutine(WaitForPoint(request));
    }

    private IEnumerator WaitForPoint(IEnumerator request)
    {
        yield return null;
        yield return request;
        pending = null;
        pendingSlot = null;
    }

    internal bool CancelPending(SaveLoadSlot slot)
    {
        bool same = pending != null && pendingSlot == slot;
        if (pending != null)
        {
            StopCoroutine(pending);
            pending = null;
            if (pendingSlot) pendingSlot.PopulatedDetails(menuFunction);
            pendingSlot = null;
        }
        return same;
    }

    private void OnDisable() => CancelConfirmation();
    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    internal void ConfirmSlot(UIConfirmationMenu dialog, string title, System.Action confirm)
    {
        CancelConfirmation();
        cancelConfirmation = dialog.ShowCancelable(title, confirm);
    }

    internal void CancelConfirmation()
    {
        CancelPending(null);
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

        PopulateSaveSlotForPage(currentPage);
    }

    public void PopulateSaveSlotForPage(int pageNumber)
    {
        CancelConfirmation();
        if (slotsPerPage == 0) return;
        currentPage = Mathf.Clamp(pageNumber, 1, (MAX_FILES + slotsPerPage - 1) / slotsPerPage);
        int startingFile = ((currentPage - 1) * slotsPerPage) +1;
        int endingFile = startingFile + slotsPerPage - 1;

        for (int i = 0; i < slotsPerPage; i++)
        {
            int fileNum = startingFile + i;
            SaveLoadSlot slot = saveSlots[i];

            if (fileNum <= MAX_FILES)
            {
                // All four slots in this row share the serialized root.
                slot.root.SetActive(true);
                slot.gameObject.SetActive(true);
                string filePath = $"{FilePaths.gameSaves}{fileNum}{VNGameSave.FILE_TYPE}";
                slot.fileNumber = fileNum;
                slot.filePath = filePath;
                slot.PopulatedDetails(menuFunction);
            }
            else
            {
                slot.fileNumber = 0;
                slot.filePath = "";
                slot.gameObject.SetActive(false);
            }
        }
    }
}
