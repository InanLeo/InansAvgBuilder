using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.Linq;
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



    public static string Inject(string text, bool injectTags = true, bool injectVariables = true)
    {
        if (injectTags)
        {
            text = InjectTags(text);
        }

        if (injectVariables)
        {
            text = InjectVairiables(text);
        }
        return text;
    }

    private static string InjectTags(string value)
    {
        // 如果文本中匹配到标签
        if (tagRegex.IsMatch(value))
        {
            // 遍历所有匹配的标签
            foreach (Match match in tagRegex.Matches(value))
            {
                // 尝试获取对应标签的值
                if (tags.TryGetValue(match.Value, out var tagValueRequest))
                {
                    // 替换标签为对应的值
                    value = value.Replace(match.Value, tagValueRequest());
                }
            }
        }

        // 返回替换后的文本
        return value;
    }
    private static string InjectVairiables(string value)
    {
        var matches = Regex.Matches(value, VariableStore.REGEX_VARIABLE_IDS);
        var matchesList = matches.Cast<Match>().ToList();

        for (int i = matchesList.Count - 1; i >= 0; i--)
        {
            var match = matchesList[i];
            string variableName = match.Value.TrimStart(VariableStore.VARIABLE_ID,'!');
            bool negate = match.Value.StartsWith('!');

            bool endsInIllegalCharacter = variableName.EndsWith(VariableStore.DATABASE_VARIABEL_RELATIONAL_ID);
            if (endsInIllegalCharacter)
            {
                variableName = variableName.Substring(0, variableName.Length - 1);
            }

            if (!VariableStore.TryGetValue(variableName, out object variableValue))
            {
                UnityEngine.Debug.LogError($"Variable {variableName} not found in string assignment");
                continue;
            }

            if (negate && variableValue is bool)
            {
                variableValue = !(bool)variableValue;
            }

            int lengthToBeRemoved = match.Index + match.Length > value.Length ? value.Length-match.Index : match.Length;
            if (endsInIllegalCharacter)
                lengthToBeRemoved -= 1;

            value = value.Remove(match.Index, lengthToBeRemoved);
            value = value.Insert(match.Index, variableValue.ToString());
        }

        return value; 
    }
}