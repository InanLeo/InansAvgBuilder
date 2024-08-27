using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.Text.RegularExpressions;

public class TagManager
{
    // 使用字典存储标签及其对应的值生成函数
    private static Dictionary<string, Func<string>> tags = new Dictionary<string, Func<string>>()
    {
        {"<mainChar>", () => "summer"},
        {"<time>", () => DateTime.Now.ToString("hh:mm tt")},
        {"<playerLevel>", () => "15"},
        {"<input>", () => InputPanel.instance.lastInput},
      
    };
    // 定义正则表达式，用于匹配标签格式
    private static readonly Regex tagRegex = new Regex("<\\w+>");



    public static string Inject(string text)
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