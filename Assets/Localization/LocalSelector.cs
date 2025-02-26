using System.Collections;

using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;

public class LocalSelector : MonoBehaviour
{
    public Button toggleLocaleButton;  // 按钮用于切换语言
    private int currentLocaleIndex = 0;

    void Start()
    {
        // 如果按钮已分配，则添加监听器
        if (toggleLocaleButton != null)
        {
            toggleLocaleButton.onClick.AddListener(ChangeLocale);
        }
    }

    public void ChangeLocale()
    {
        currentLocaleIndex = (currentLocaleIndex + 1) % LocalizationSettings.AvailableLocales.Locales.Count;
        StartCoroutine(SetLocale(currentLocaleIndex));  // 传入 localeID
    }

    IEnumerator SetLocale(int localeID)
    {
        yield return LocalizationSettings.InitializationOperation;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales[localeID];
        Debug.Log($"语言已切换为: {LocalizationSettings.SelectedLocale.Identifier.Code}");
    }
}
