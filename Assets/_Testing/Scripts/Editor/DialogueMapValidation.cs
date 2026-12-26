using DIALOGUE;
using UnityEditor;
using UnityEngine;

public static class DialogueMapValidation
{
    [MenuItem("金鱼综合征/校验对白片段映射")]
    public static void Validate()
    {
        var manifest = Resources.Load<TextAsset>(DialogueSegmentMap.Resource);
        if (manifest == null)
        {
            Debug.LogError("未找到对白映射文件 DialogueSegmentMap.txt。");
            return;
        }

        if (DialogueSegmentMap.TryCreate(manifest.text, Resources.Load<TextAsset>, out var map, out int row))
        {
            Debug.Log($"对白映射基础校验通过，共 {map.Count} 个片段。未列出的片段保持未知。分支路径和译文含义仍需在实际剧情中核对。", manifest);
            return;
        }

        string line = manifest.text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')[row - 1];
        var fields = line.Split('|');
        string hint = "请检查格式、片段范围、分支路径以及重复的标识或位置。";
        if (fields.Length == 3 && row > 1)
        {
            var asset = Resources.Load<TextAsset>(fields[0]);
            hint = asset == null ? "请检查资源路径和大小写。" :
                $"当前资源版本为 {DialogueSegmentMap.Version(asset)}。请先核对原文、语言和全部映射，勿直接替换版本号。";
        }
        Debug.LogError($"对白映射第 {row} 行校验失败。{hint}", manifest);
    }
}
