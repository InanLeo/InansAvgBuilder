using UnityEngine;
using TMPro;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.Localization.Settings;
using System.Collections;

public class DynamicLocalization : MonoBehaviour
{
    public TextMeshProUGUI textComponent;
    public string tableReference = "LocalTable"; // Localization表的名字

    private string currentKey = "";
    private StringTable stringTable;

    void Start()
    {
        StartCoroutine(LoadLocalizationTable());
    }

    IEnumerator LoadLocalizationTable()
    {
        var tableLoadOperation = LocalizationSettings.StringDatabase.GetTableAsync(tableReference);
        yield return tableLoadOperation;

        if (tableLoadOperation.IsDone)
        {
            stringTable = tableLoadOperation.Result as StringTable;
            if (stringTable == null)
            {
                Debug.LogError($"无法加载表: {tableReference}");
            }
        }
    }

    void Update()
    {
        if (stringTable != null && textComponent != null)
        {
            string inputText = textComponent.text;
            if (!string.IsNullOrEmpty(inputText) && inputText != currentKey)
            {
                currentKey = inputText;
                UpdateLocalizedText(currentKey);
            }
        }
    }

    void UpdateLocalizedText(string key)
    {
        if (stringTable != null)
        {
            var entry = stringTable[key];
            if (entry != null && !string.IsNullOrEmpty(entry.LocalizedValue))
            {
                textComponent.text = entry.LocalizedValue;
            }
            else
            {
                //Debug.LogWarning($"未在Localization Table中找到Key: {key}");
            }
        }
    }
}