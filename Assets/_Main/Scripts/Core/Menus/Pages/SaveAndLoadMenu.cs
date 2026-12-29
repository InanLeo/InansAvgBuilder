using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using VISUALNOVEL;
using System.IO;
using System.Linq;

public class SaveAndLoadMenu : MenuPage
{
    public static SaveAndLoadMenu instance { get; private set; }
    public const int MAX_FILES = VNGameSave.MAX_FILES;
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

    private void Start()
    {
        var rejected = VNManager.TakeRejectedMenuLoad();
        if (rejected != null) StartCoroutine(ShowRejectedSlot(rejected));
    }

    private IEnumerator ShowRejectedSlot(VNGameSave rejected)
    {
        // Wait for the menu and localized controls to finish their Start callbacks.
        yield return null;
        yield return UnityEngine.Localization.Settings.LocalizationSettings.InitializationOperation;
        if (!VNMenuManager.instance || slotsPerPage == 0 || rejected.slotNumber < 1 ||
            rejected.slotNumber > MAX_FILES || VNGameSave.activeFile != null) yield break;

        VNMenuManager.instance.OpenLoadPage();
        int index = rejected.slotNumber - 1;
        PopulateSaveSlotForPage(index / slotsPerPage + 1);
        var slot = saveSlots[index % slotsPerPage];
        if (slot.filePath == rejected.filePath && slot.date.text == rejected.timestamp)
            slot.ShowUnreadable();
    }

    public override void Open()
    {
        base.Open();

        if (MainMenu.instance && menuFunction == MenuFunction.load && slotsPerPage > 0 && OpenRecent()) return;
        PopulateSaveSlotForPage(currentPage);
    }

    private bool OpenRecent()
    {
        try
        {
            // Order by the actual publication time. Only read files until a viable wait is found.
            var files = Enumerable.Range(1, MAX_FILES)
                .Select(slot => new FileInfo($"{FilePaths.gameSaves}{slot}{VNGameSave.FILE_TYPE}"))
                .Where(file => file.Exists).OrderByDescending(file => file.LastWriteTimeUtc);
            foreach (var entry in files)
            {
                var candidate = VNGameSave.Read(entry.FullName);
                if (candidate == null || !candidate.TryGetContinueLocation(out var location)) continue;
                var strings = LocalizationManager.Instance;
                string label = string.Format(strings.GetLocalizedString("readContinue"),
                    strings.GetLocalizedString(location.ChapterKey), location.Line, location.Part);
                int index = candidate.slotNumber - 1;
                PopulateSaveSlotForPage(index / slotsPerPage + 1);
                saveSlots[index % slotsPerPage].MarkRecent(label, candidate.timestamp);
                return true;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Recent save unavailable: " + e.Message);
        }
        return false;
    }

    public void PopulateSaveSlotForPage(int pageNumber)
    {
        CancelConfirmation();
        if (slotsPerPage == 0) return;
        currentPage = Mathf.Clamp(pageNumber, 1, (MAX_FILES + slotsPerPage - 1) / slotsPerPage);
        int startingFile = ((currentPage - 1) * slotsPerPage) +1;
        foreach (var navigation in GetComponentsInChildren<SaveAndLoadPageNavigationBar>(true))
            navigation.ShowPage(currentPage);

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
