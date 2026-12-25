using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;

public class LocalizationManager
{
    private static LocalizationManager _instance;
    public static LocalizationManager Instance => _instance ??= new LocalizationManager();

    private readonly Dictionary<string, Dictionary<string, string>> _localizationData;

    private LocalizationManager()
    {
        _localizationData = new Dictionary<string, Dictionary<string, string>>
        {
            { "hello", new Dictionary<string, string> { { "en", "Hello" }, { "zh-Hans", "你好" } } },
            { "newGame", new Dictionary<string, string> { { "en", "Start a new game?" }, { "zh-Hans", "开始新游戏？" } } },
            { "quit", new Dictionary<string, string> { { "en", "Want to exit the game?" }, { "zh-Hans", "确定要退出吗？" } } },
            { "mainMenu", new Dictionary<string, string> { { "en", "Want to return to the main menu? " }, { "zh-Hans", "确定要返回主菜单吗？" } } },
            { "unreadableSave", new Dictionary<string, string> { { "en", "Unreadable save" }, { "zh-Hans", "存档无法读取" } } },
            { "coverSave", new Dictionary<string, string> { { "en", "Want to overwrite the save file?" }, { "zh-Hans", "确定要覆盖存档吗？" } } },
           { "deleteSave", new Dictionary<string, string> { { "en", "Want to delete the save file?" }, { "zh-Hans", "确定要删除存档吗？" } } },
            { "end", new Dictionary<string, string> { { "en", "Thank you playing! Please support us on steam and various social media if you like this game!" }, { "zh-Hans", "感谢您游玩我们的测试版内容！如果您喜欢这款游戏，请在steam和各种社交媒体上支持我们，关注最新消息！" } } },
            { "exit", new Dictionary<string, string> { { "en", "Exit" }, { "zh-Hans", "退出" } } }
        };
    }

    // 获取 Unity 当前 Locale 的 Identifier（如 "en", "zh-Hans"）
    private string GetCurrentLocale()
    {
        if (LocalizationSettings.SelectedLocale != null)
        {
            return LocalizationSettings.SelectedLocale.Identifier.Code;
        }
        return "en"; // 默认返回英文
    }

    public string GetLocalizedString(string key)
    {
        string currentLocale = GetCurrentLocale();

        if (_localizationData.TryGetValue(key, out var translations) &&
            translations.TryGetValue(currentLocale, out var localizedText))
        {
            return localizedText;
        }

        return key; // 如果找不到翻译，就返回 key 本身
    }
}