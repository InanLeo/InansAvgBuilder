using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SaveAndLoadPageNavigationBar : MonoBehaviour
{
    [SerializeField] private SaveAndLoadMenu menu;

    private bool initialized = false;

    [SerializeField] private GameObject buttonPrefab;
    [SerializeField] private GameObject previousButton;
    [SerializeField] private GameObject nextButton;

    private const int MAX_BUTTONS = 5;

    public int SelectedPage { get; private set; } = 1;

    private int maxPages = 0;

    // Start is called before the first frame update
    void Start()
    {
        InitializeMenu();
    }

    // Update is called once per frame
    private void InitializeMenu()
    {
        if (initialized)
        {
            return;
        }

        initialized = true;

        maxPages = Mathf.CeilToInt((float)SaveAndLoadMenu.MAX_FILES/ menu.slotsPerPage);
        int pageButtonLimit = MAX_BUTTONS < maxPages? MAX_BUTTONS : maxPages;

        for (int i = 0; i <= pageButtonLimit; i++)
        {
            GameObject ob = Instantiate(buttonPrefab.gameObject, buttonPrefab.transform.parent);
            ob.SetActive(true);

            Button button = ob.GetComponent<Button>();

            ob.name = i.ToString();
            TextMeshProUGUI tet = button.GetComponentInChildren<TextMeshProUGUI>();
            tet.text = i.ToString();
            int closureIndex = i;
            button.onClick.AddListener(()=>SelectSaveFilePage(closureIndex));
            ob.transform.SetSiblingIndex(i+1);
        }

        previousButton.SetActive(pageButtonLimit < maxPages);
        nextButton.SetActive(pageButtonLimit < maxPages);

        nextButton.transform.SetAsLastSibling();
    }

    private void SelectSaveFilePage(int pageNumber)
    {
        SelectedPage = pageNumber;
        menu.PopulateSaveSlotForPage(pageNumber);
    }

    public void ToNextPage()
    {
        if (SelectedPage < maxPages)
        {
            SelectSaveFilePage(SelectedPage + 1);
        }
    }

    public void ToPreviousPage()
    {
        if (SelectedPage > 1)
        {
            SelectSaveFilePage(SelectedPage - 1);
        }
    }
}
