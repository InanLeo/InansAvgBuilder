using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization;
using UnityEngine.ResourceManagement.AsyncOperations;

public class LocalSelector : MonoBehaviour
{
    public Button englishButton;
    public Button chineseButton;

    public Sprite englishSelectedSprite;
    public Sprite englishDefaultSprite;
    public Sprite chineseSelectedSprite;
    public Sprite chineseDefaultSprite;

    private string currentLanguage;
    private GameObject lastSelectedObject;

    [SerializeField] private Locale defaultLocale;

    private string pendingLanguage;
    private bool started;

    private void Start()
    {
        started = true;
        Bind();
        RequestLanguage(defaultLocale.Identifier.Code);
    }

    private void OnEnable()
    {
        if (!started)
            return;

        Bind();
        currentLanguage = LocalizationSettings.SelectedLocale?.Identifier.Code;
        UpdateButtonSelection();
    }

    private void Bind()
    {
        englishButton.onClick.AddListener(SelectEnglish);
        chineseButton.onClick.AddListener(SelectChinese);
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    private void SelectEnglish() => RequestLanguage("en");
    private void SelectChinese() => RequestLanguage("zh-Hans");

    private void RequestLanguage(string code)
    {
        if (!isActiveAndEnabled)
            return;

        // Keep the latest button selection visible while initialization finishes.
        pendingLanguage = code;
        currentLanguage = code;
        ApplyPendingLanguage();
        UpdateButtonSelection();
    }

    private void ApplyPendingLanguage()
    {
        if (pendingLanguage == null)
            return;

        // Changing locale releases the current preload. Recheck the active operation each
        // frame so rapid clicks never switch mid-load or restore an older request.
        var operation = LocalizationSettings.InitializationOperation;
        if (!operation.IsDone)
            return;

        string code = pendingLanguage;
        pendingLanguage = null;
        if (operation.Status != AsyncOperationStatus.Succeeded)
        {
            currentLanguage = LocalizationSettings.SelectedLocale?.Identifier.Code;
            Debug.LogWarning("Locale initialization failed. The menu kept the current language.");
            return;
        }

        var selected = LocalizationSettings.SelectedLocale;
        if (selected != null && selected.Identifier.Code == code)
            return;

        var locale = code == defaultLocale.Identifier.Code ? defaultLocale :
            LocalizationSettings.AvailableLocales.Locales.Find(item => item.Identifier.Code == code);
        if (locale != null)
            LocalizationSettings.SelectedLocale = locale;
        else
            currentLanguage = selected?.Identifier.Code;
    }

    private void OnLocaleChanged(Locale newLocale)
    {
        if (!isActiveAndEnabled || pendingLanguage != null || newLocale == null || newLocale != LocalizationSettings.SelectedLocale)
            return;

        currentLanguage = newLocale.Identifier.Code;
        UpdateButtonSelection();
    }

    private void Update()
    {
        ApplyPendingLanguage();
        UpdateButtonSelection();
    }

    private void UpdateButtonSelection()
    {
        // Update the sprite for the selected language
        if (currentLanguage == "zh-Hans")
        {
            chineseButton.GetComponent<Image>().sprite = chineseSelectedSprite;
            englishButton.GetComponent<Image>().sprite = englishDefaultSprite;
            chineseButton.Select();
            lastSelectedObject = chineseButton.gameObject;
        }
        else
        {
            englishButton.GetComponent<Image>().sprite = englishSelectedSprite;
            chineseButton.GetComponent<Image>().sprite = chineseDefaultSprite;
            englishButton.Select();
            lastSelectedObject = englishButton.gameObject;
        }
    }

    private void OnDisable()
    {
        if (!started)
            return;

        pendingLanguage = null;
        if (englishButton != null)
            englishButton.onClick.RemoveListener(SelectEnglish);
        if (chineseButton != null)
            chineseButton.onClick.RemoveListener(SelectChinese);
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }
}
