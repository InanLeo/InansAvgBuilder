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

    [SerializeField] private Button[] pageButtons = new Button[5]; // 直接挂载5个UI按钮
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;

    private const int MAX_BUTTONS = 5;

    public int SelectedPage = 1;
    private int maxPages = 5;
    public int pNumber;
    private GameObject lastSelectedObject; // 记录上次选中的按钮

    void Start()
    {
        InitializeMenu();
    }

    private void InitializeMenu()
    {
        if (initialized) return;

        initialized = true;
        maxPages = Mathf.CeilToInt((float)SaveAndLoadMenu.MAX_FILES / menu.slotsPerPage);
        int pageButtonLimit = Mathf.Min(MAX_BUTTONS, maxPages);

        for (int i = 0; i < MAX_BUTTONS; i++)
        {
            if (i < pageButtonLimit)
            {
                int pageNumber = i + 1;
                pageButtons[i].gameObject.SetActive(true);

                pageButtons[i].onClick.RemoveAllListeners();
                pageButtons[i].onClick.AddListener(() => SelectSaveFilePage(pageNumber));
            }
            else
            {
                pageButtons[i].gameObject.SetActive(false);
            }
        }

        SelectedPage = menu.currentPage;
        UpdateButtonSelection(1); // 确保初始化时正确选中当前页按钮
    }

    private void SelectSaveFilePage(int pageNumber)
    {
        if (pageNumber < 1 || pageNumber > maxPages) return;

        SelectedPage = pageNumber;
        
        menu.PopulateSaveSlotForPage(pageNumber);

        
    }

    public void ToNextPage()
    {
        SelectedPage = menu.currentPage;
        if (SelectedPage < maxPages)
        {
            SelectedPage++; // 先更新页码
            SelectSaveFilePage(SelectedPage);
            UpdateButtonSelection(SelectedPage);


        }
    }


    public void ToPreviousPage()
    {
        SelectedPage = menu.currentPage;
        if (SelectedPage > 1)
        {
            SelectedPage--; // 先更新页码
            SelectSaveFilePage(SelectedPage);
            UpdateButtonSelection(SelectedPage);


        }
    }


    private void UpdateButtonSelection(int number)
    {
        // 确保当前选中的 UI 按钮高亮
        if (SelectedPage >= 1 && SelectedPage <= pageButtons.Length)
        {
            int buttonIndex = number - 1; // 修正索引
            Button currentButton = pageButtons[buttonIndex];
            currentButton.Select();
            lastSelectedObject = currentButton.gameObject;
        }
    }

    private void Update()
    {
        // 获取当前选中的 UI 元素
        GameObject selectedObject = EventSystem.current.currentSelectedGameObject;

        // 如果当前没有选中任何 UI 元素，或者选中的不是分页按钮，则重新选中当前页码按钮
        if (selectedObject == null || !IsPageButton(selectedObject) )
        {
            if (lastSelectedObject == null || lastSelectedObject != selectedObject)
            {
                int Page = Mathf.Clamp(menu.currentPage, 1, 5);
                UpdateButtonSelection(Page);
            }
        }
        else
        {
            lastSelectedObject = selectedObject;
        }
        
    }

    private bool IsPageButton(GameObject obj)
    {
        foreach (Button btn in pageButtons)
        {
            if (btn.gameObject == obj || nextButton.gameObject ==obj || previousButton.gameObject == obj)
                return true;
        }
        return false;
    }
}
