using UnityEngine;
using Sirenix.OdinInspector;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// -----------------------------------------------------------
// 1. 数据结构 (ScriptLine)
// -----------------------------------------------------------
[System.Serializable]
[HideReferenceObjectPicker] // 隐藏对象选择器
[InlineProperty]            // 【核心修复】让内容直接显示，彻底去掉折叠箭头和"Element X"
public class ScriptLine
{
    [HideInInspector] public string RawLine;
    [HideInInspector] public LineType Type;

    // --- 界面布局 (Naninovel 风格) ---

    // ================== 对白模式 (Dialogue) ==================
    // 布局逻辑：[角色名(80px)] [内容(自动填充)]

    [ShowIf("Type", LineType.Dialogue)]
    [HorizontalGroup("Row", Width = 80)] // 左侧：固定宽度显示角色名
    [HideLabel]                          // 隐藏 "CharacterName" 字样
    [GUIColor(1f, 0.8f, 0.6f)]           // 模仿 Naninovel 的橙色名字
    [VerticalGroup("Row/Left")]
    public string CharacterName;

    [ShowIf("Type", LineType.Dialogue)]
    [HorizontalGroup("Row")]             // 右侧：剩余空间全部给对白
    [HideLabel]
    [TextArea(1, 10)]                    // 允许文本自动换行
    [VerticalGroup("Row/Right")]
    public string DialogueText;

    // ================== 命令模式 (Command) ==================
    // 布局逻辑：[整行显示命令]

    [ShowIf("Type", LineType.Command)]
    [HorizontalGroup("Row")]
    [HideLabel]
    [GUIColor(0.65f, 0.75f, 0.85f)]      // 模仿 Naninovel 的蓝灰色命令条
    [TextArea(1, 10)]
    public string CommandText;

    // --- 构造与解析 ---
    public ScriptLine(string raw) { RawLine = raw; Parse(raw); }
    public ScriptLine() { }

    private void Parse(string line)
    {
        line = line.Trim();
        try { line = Regex.Replace(line, @"\", "").Trim(); } catch { }

        if (string.IsNullOrEmpty(line)) return;

        int firstQuote = line.IndexOf('"');
        // 简单判断：有引号且不以 @ 或 # 开头，视为对白
        if (firstQuote > 0 && !line.StartsWith("@") && !line.StartsWith("#"))
        {
            string namePart = line.Substring(0, firstQuote).Trim();
            if (!namePart.Contains("(") && !namePart.Contains(")"))
            {
                Type = LineType.Dialogue;
                CharacterName = namePart;
                string content = line.Substring(firstQuote + 1);
                if (content.EndsWith("\"")) content = content.Substring(0, content.Length - 1);
                DialogueText = content;
                return;
            }
        }

        Type = LineType.Command;
        CommandText = line;
    }
}

public enum LineType { Dialogue, Command }

// -----------------------------------------------------------
// 2. 脚本容器 (ScriptableObject)
// -----------------------------------------------------------
[CreateAssetMenu(fileName = "NewChapter", menuName = "VN/Script Chapter")]
public class VisualNovelScript : SerializedScriptableObject
{
    

    // --- 工具栏 ---
    [HorizontalGroup("Toolbar", PaddingRight = 5)]
    [BoxGroup("Toolbar/File", ShowLabel = false)]
    [HideLabel]
    [LabelWidth(60)]
    [SuffixLabel("拖入 .txt", Overlay = true)]
    public TextAsset SourceFile;

    [BoxGroup("Toolbar/Actions", ShowLabel = false)]
    [Button("Import / Reload", ButtonSizes.Medium), GUIColor(0.2f, 0.8f, 0.4f)]
    public void Import()
    {
        if (SourceFile == null) return;
        Lines.Clear();
        string[] rawLines = SourceFile.text.Split('\n');
        foreach (var line in rawLines)
        {
            if (!string.IsNullOrWhiteSpace(line)) Lines.Add(new ScriptLine(line));
        }
    }

    [Space(5)]

    // --- 核心列表设置 ---
    [ListDrawerSettings(
        ShowIndexLabels = true,      // 保留左侧的 0, 1, 2 行号 (模仿代码编辑器)
        DraggableItems = true,       // 允许拖拽
        ShowPaging = false,          // 关掉分页，让它像长文本一样滚动
        ShowItemCount = false,       // 隐藏右下角的 "List<ScriptLine>" 计数
        CustomAddFunction = "AddLine"
    )]
    [LabelText(" ")] // 隐藏列表标题
    public List<ScriptLine> Lines = new List<ScriptLine>();

    private ScriptLine AddLine()
    {
        return new ScriptLine() { Type = LineType.Dialogue, CharacterName = "New", DialogueText = "..." };
    }
}