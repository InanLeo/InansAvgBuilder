using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems; // 需要引入EventSystem

public class SaveAndLoadPageNavigationBar : MonoBehaviour
{
    [SerializeField] private SaveAndLoadMenu menu;

    private bool initialized = false;
    private int firstPage = 1;

    [SerializeField] private CanvasGroup root;
    [SerializeField] private Button[] pageButtons = new Button[5]; // 直接挂载5个UI按钮
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;

    private const int MAX_BUTTONS = 5;

    public int SelectedPage = 1;
    private int maxPages = 5;
    public int pNumber;
    void Start()
    {
        InitializeMenu();
    }

    private void InitializeMenu()
    {
        if (initialized) return;

        initialized = true;
        maxPages = Mathf.CeilToInt((float)SaveAndLoadMenu.MAX_FILES / menu.slotsPerPage);
        int pageButtonLimit = Mathf.Min(pageButtons.Length, maxPages);

        for (int i = 0; i < pageButtons.Length; i++)
        {
            if (i < pageButtonLimit)
            {
                int offset = i;
                if (pageButtons[i] == null) // 检查 pageButtons 是否为空
                {
                    Debug.LogError($"InitializeMenu: pageButtons[{i}] 为空，检查 UI 挂载是否正确");
                    continue;
                }
                pageButtons[i].gameObject.SetActive(true);

                pageButtons[i].onClick.AddListener(() => SelectSaveFilePage(firstPage + offset));
            }
            else
            {
                pageButtons[i].gameObject.SetActive(false);
            }
        }

        SelectedPage = menu.currentPage;
        UpdateButtonSelection(); // 确保初始化时正确选中当前页按钮
    }

    internal void ShowPage(int page)
    {
        if (!initialized) return;
        SelectedPage = page;
        UpdateButtonSelection();
    }

    private void SelectSaveFilePage(int pageNumber)
    {
        if (pageNumber < 1 || pageNumber > maxPages) return;

        menu.PopulateSaveSlotForPage(pageNumber);
        if (SelectedPage != pageNumber) ShowPage(pageNumber);

        
    }

    public void ToNextPage()
    {
        SelectedPage = menu.currentPage;
        if (SelectedPage < maxPages)
        {
            SelectedPage++; // 先更新页码
            
            SelectSaveFilePage(SelectedPage);
            
        }
    }

    public void ToPreviousPage()
    {
        SelectedPage = menu.currentPage;
        if (SelectedPage > 1)
        {
            SelectedPage--; // 先更新页码
            
            SelectSaveFilePage(SelectedPage);
            ;
        }
    }



    private void UpdateButtonSelection()
    {
        firstPage = Mathf.Clamp(SelectedPage - pageButtons.Length / 2, 1,
            Mathf.Max(1, maxPages - pageButtons.Length + 1));
        for (int i = 0; i < pageButtons.Length; i++)
        {
            var button = pageButtons[i];
            if (!button) continue;
            int page = firstPage + i;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label) label.text = page.ToString();
            button.interactable = page != SelectedPage;
        }
        if (previousButton) previousButton.interactable = SelectedPage > 1;
        if (nextButton) nextButton.interactable = SelectedPage < maxPages;
    }
}
