using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization;
using UnityEngine.EventSystems;

public class LocalSelector : MonoBehaviour
{
    public Button englishButton;
    public Button chineseButton;

    private string currentLanguage = "zh-Hans"; // 默认语言为中文

    private void Start()
    {
        // 确保 "中文" 按钮默认选中
        currentLanguage = LocalizationSettings.SelectedLocale.Identifier.Code;
        UpdateButtonSelection();

        // 绑定按钮点击事件
        englishButton.onClick.AddListener(() => ChangeLanguage("en"));
        chineseButton.onClick.AddListener(() => ChangeLanguage("zh-Hans"));
    }

    private void ChangeLanguage(string languageCode)
    {
        // 切换语言
        Locale selectedLocale = LocalizationSettings.AvailableLocales.Locales.Find(locale => locale.Identifier.Code == languageCode);
        if (selectedLocale != null)
        {
            LocalizationSettings.SelectedLocale = selectedLocale;
            currentLanguage = languageCode; // 记录当前语言
            Debug.Log($"语言已切换至: {selectedLocale.Identifier.Code}");
        }

        UpdateButtonSelection();
    }

    private void Update()
    {
        // 获取当前选中的 UI 元素
        GameObject selectedObject = EventSystem.current.currentSelectedGameObject;

        // 如果当前没有选中任何 UI 元素，或者选中的不是两个按钮，则重新选中当前语言对应的按钮
        if (selectedObject == null || (selectedObject != englishButton.gameObject && selectedObject != chineseButton.gameObject))
        {
            UpdateButtonSelection();
        }
    }

    private void UpdateButtonSelection()
    {
        if (currentLanguage == "zh-Hans")
        {
            chineseButton.Select();
        }
        else
        {
            englishButton.Select();
        }
    }
}