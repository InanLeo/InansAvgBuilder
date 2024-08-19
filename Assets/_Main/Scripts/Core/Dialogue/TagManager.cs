using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.Text.RegularExpressions;

public class TagManager
{
    // 使用字典存储标签及其对应的值生成函数
    private readonly Dictionary<string, Func<string>> tags = new Dictionary<string, Func<string>>();
    // 定义正则表达式，用于匹配标签格式
    private readonly Regex tagRegex = new Regex("<\\w+>");

    public TagManager()
    {
        // 初始化标签及其值
        InitializeTags();
    }

    private void InitializeTags()
    {
        tags["<mainChar>"] = () => "Summer"; // 动态生成
        tags["<time>"] = () => DateTime.Now.ToString("hh:mm tt");
        tags["<playerLevel>"] = () => "15";
        tags["<tempVall>"] = () => "42";
        tags["<input>"] = () => InputPanel.instance.lastInput;

        //after get steam api we could have
        tags["<steamName>"] = () => "inan(xianshiban)";
    }

    public string Inject(string text)
    {
        // 如果文本中匹配到标签
        if (tagRegex.IsMatch(text))
        {
            // 遍历所有匹配的标签
            foreach (Match match in tagRegex.Matches(text))
            {
                // 尝试获取对应标签的值
                if (tags.TryGetValue(match.Value, out var tagValueRequest))
                {
                    // 替换标签为对应的值
                    text = text.Replace(match.Value, tagValueRequest());
                }
            }
        }

        // 返回替换后的文本
        return text;
    }
}