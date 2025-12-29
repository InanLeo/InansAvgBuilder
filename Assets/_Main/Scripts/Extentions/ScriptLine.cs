using UnityEngine;
using Sirenix.OdinInspector;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.IO;

#if UNITY_EDITOR
using UnityEditor;
#endif

// 1. 定义每一行脚本的数据结构
[System.Serializable]
public class ScriptLine
{
    [HideInInspector]
    public string RawLine; // 原始文本，用于调试

    [EnumToggleButtons, HideLabel]
    public LineType Type;

    // --- 对白模式显示 ---
    [ShowIf("Type", LineType.Dialogue)]
    [HorizontalGroup("LineContent"), LabelWidth(60), LabelText("角色")]
    [GUIColor(0.7f, 1f, 0.7f)] // 绿色名字
    public string CharacterName;

    [ShowIf("Type", LineType.Dialogue)]
    [HorizontalGroup("LineContent"), HideLabel]
    [MultiLineProperty(3)] // 允许多行文本
    public string DialogueText;

    // --- 命令模式显示 ---
    [ShowIf("Type", LineType.Command)]
    [HorizontalGroup("LineContent"), HideLabel]
    [GUIColor(0.6f, 0.8f, 1f)] // 蓝色背景
    public string CommandText;

    // 构造函数
    public ScriptLine(string raw)
    {
        RawLine = raw;
        Parse(raw);
    }

    // 简单的解析逻辑，适配你的文本格式
    private void Parse(string line)
    {
        line = line.Trim();
        // 过滤掉 这种标签，如果你不需要显示它
        line = Regex.Replace(line, @"\", "").Trim();

        if (string.IsNullOrEmpty(line)) return;

        // 正则匹配： 角色名 "对白内容"
        // 例如：narrator "The origins..." 或 Honda "Father..."
        var match = Regex.Match(line, @"^([^\s]+)\s+""(.*)""");

        if (match.Success)
        {
            Type = LineType.Dialogue;
            CharacterName = match.Groups[1].Value;
            DialogueText = match.Groups[2].Value;
        }
        else
        {
            // 如果不是对白，我们就认为是命令（SetLayerMedia, playsfx 等）
            Type = LineType.Command;
            CommandText = line;
        }
    }
}

public enum LineType { Dialogue, Command }

// 2. 剧本容器 ScriptableObject
[CreateAssetMenu(fileName = "NewChapter", menuName = "VN/Script Chapter")]
public class VisualNovelScript : SerializedScriptableObject
{
    [Title("Visual Novel Script", "类似于 Naninovel 的可视化编辑", TitleAlignments.Centered)]

    [BoxGroup("Import Tools"), LabelText("源文本文件 (.txt)")]
    public TextAsset SourceTextFile;

    [BoxGroup("Import Tools")]
    [Button("从文本解析导入", ButtonSizes.Large), GUIColor(0, 1, 0)]
    public void ImportFromText()
    {
        if (SourceTextFile == null) return;

        Lines.Clear();
        // 按行读取
        string[] rawLines = SourceTextFile.text.Split('\n');

        foreach (var line in rawLines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            Lines.Add(new ScriptLine(line));
        }
    }

    [Space(10)]
    [ListDrawerSettings(ShowIndexLabels = true, ListElementLabelName = "GetLabel")]
    [LabelText("脚本内容")]
    public List<ScriptLine> Lines = new List<ScriptLine>();

    // 用于在列表收起时显示摘要
    private string GetLabel(ScriptLine line)
    {
        if (line.Type == LineType.Dialogue)
            return $"[{line.CharacterName}]: {line.DialogueText.Substring(0, Mathf.Min(line.DialogueText.Length, 30))}";
        else
            return $"<Command>: {line.CommandText}";
    }
}