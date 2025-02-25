using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

public class LocalizationLoader : MonoBehaviour
{
    public TMP_InputField inputField;               // 用户输入 key 和显示本地化文本的 InputField
    public string tableCollectionName = "LocalTable"; // Table Collection 的名称

    private StringTable stringTable;

    private void Start()
    {
        // 监听输入字段变化
        inputField.onEndEdit.AddListener(OnKeyEntered);
        StartCoroutine(LoadStringTable());
    }

    /// <summary>
    /// 加载本地化表
    /// </summary>
    private IEnumerator LoadStringTable()
    {
        var operation = LocalizationSettings.StringDatabase.GetTableAsync(tableCollectionName);
        yield return operation;

        if (operation.IsDone)
        {
            stringTable = operation.Result;
        }
        else
        {
            Debug.LogError($"无法加载表: {tableCollectionName}");
        }
    }

    /// <summary>
    /// 当用户完成输入时触发，检查 key 并替换文本
    /// </summary>
    /// <param name="key">用户输入的 key</param>
    private void OnKeyEntered(string key)
    {
        if (stringTable == null)
        {
            inputField.text = "本地化表未加载完成。";
            return;
        }

        if (string.IsNullOrEmpty(key))
        {
            inputField.text = "请输入有效的 Key。";
            return;
        }

        var entry = stringTable.GetEntry(key);
        if (entry != null)
        {
            // 找到 key，替换输入框文本为本地化字符串
            inputField.text = entry.GetLocalizedString();
        }
        else
        {
            // 没有找到 key，提示用户
            inputField.text = $"未找到 Key：{key}";
        }
    }
}
