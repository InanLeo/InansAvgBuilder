using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;

public class LocalizationButtonController : MonoBehaviour
{
    [SerializeField] private Button generalCN;
    [SerializeField] private Button generalEN;
    [SerializeField] private Button audioCN;
    [SerializeField] private Button audioEN;
    [SerializeField] private Button contentCN;
    [SerializeField] private Button contentEN;

    void Start()
    {
        UpdateButtonVisibility();

        // 如果支持动态语言切换，可以监听 Locale 变化
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    private void UpdateButtonVisibility()
    {
        string currentLocale = LocalizationSettings.SelectedLocale.Identifier.Code;

        bool isChinese = currentLocale == "zh-Hans";

        generalCN.gameObject.SetActive(isChinese);
        audioCN.gameObject.SetActive(isChinese);
        contentCN.gameObject.SetActive(isChinese);

        generalEN.gameObject.SetActive(!isChinese);
        audioEN.gameObject.SetActive(!isChinese);
        contentEN.gameObject.SetActive(!isChinese);
    }

    private void OnLocaleChanged(UnityEngine.Localization.Locale newLocale)
    {
        UpdateButtonVisibility();
    }

    private void OnDestroy()
    {
        // 取消监听，避免错误
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }
}

