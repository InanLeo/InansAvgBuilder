using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization;
using UnityEngine.EventSystems;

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

    private void Start()
    {
        // Set the default language
        if (LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code != defaultLocale.Identifier.Code)
        {
            LocalizationSettings.SelectedLocale = defaultLocale;
        }

        // Get the current language
        currentLanguage = LocalizationSettings.SelectedLocale.Identifier.Code;

        // Bind button click events
        englishButton.onClick.AddListener(() => ChangeLanguage("en"));
        chineseButton.onClick.AddListener(() => ChangeLanguage("zh-Hans"));

        // Listen to language change events, ensuring UI also updates accordingly
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;

        // Update button states
        UpdateButtonSelection();
    }

    private void ChangeLanguage(string languageCode)
    {
        Locale selectedLocale = LocalizationSettings.AvailableLocales.Locales.Find(locale => locale.Identifier.Code == languageCode);
        if (selectedLocale != null)
        {
            LocalizationSettings.SelectedLocale = selectedLocale;
        }
    }

    private void OnLocaleChanged(Locale newLocale)
    {
        // Update current language
        currentLanguage = newLocale.Identifier.Code;

        // Update UI selection state
        UpdateButtonSelection();
    }

    private void Update()
    {
        // Ensure button sprite changes are applied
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

    private void OnDestroy()
    {
        // Unsubscribe from events to prevent memory leaks
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }
}
