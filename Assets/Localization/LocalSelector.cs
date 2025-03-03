using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization;
using UnityEngine.EventSystems;

public class LocalSelector : MonoBehaviour
{
    public Button englishButton;
    public Button chineseButton;

    private string currentLanguage;
    private GameObject lastSelectedObject;

    [SerializeField] private Locale defaultLocale;

    private void Start()
    {
        // 先设置默认语言
        if (LocalizationSettings.SelectedLocale == null || LocalizationSettings.SelectedLocale.Identifier.Code != defaultLocale.Identifier.Code)
        {
            LocalizationSettings.SelectedLocale = defaultLocale;
        }

        // 获取当前语言
        currentLanguage = LocalizationSettings.SelectedLocale.Identifier.Code;

        // 绑定按钮点击事件
        englishButton.onClick.AddListener(() => ChangeLanguage("en"));
        chineseButton.onClick.AddListener(() => ChangeLanguage("zh-Hans"));

        // 监听语言变更事件，确保 UI 也能跟着变化
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;

        // 更新按钮状态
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
        // 更新当前语言
        currentLanguage = newLocale.Identifier.Code;

        // 更新 UI 选择状态
        UpdateButtonSelection();
    }

    private void Update()
    {
        // 获取当前选中的 UI 元素
        GameObject selectedObject = EventSystem.current.currentSelectedGameObject;

        // 如果当前没有选中任何 UI 元素，或者选中的不是语言按钮，则重新选中当前语言对应的按钮
        if (selectedObject == null || (selectedObject != englishButton.gameObject && selectedObject != chineseButton.gameObject))
        {
            if (lastSelectedObject == null || lastSelectedObject != selectedObject)
            {
                UpdateButtonSelection();
            }
        }
        else
        {
            lastSelectedObject = selectedObject;
        }
    }

    private void UpdateButtonSelection()
    {
        if (currentLanguage == "zh-Hans")
        {
            chineseButton.Select();
            lastSelectedObject = chineseButton.gameObject;
        }
        else
        {
            englishButton.Select();
            lastSelectedObject = englishButton.gameObject;
        }
    }

    private void OnDestroy()
    {
        // 解绑事件，防止内存泄漏
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }
}
