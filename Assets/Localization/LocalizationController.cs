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
            { "readContinue", new Dictionary<string, string> { { "en", "Continue \u00b7 {0} \u00b7 Line {1}, part {2}" }, { "zh-Hans", "\u7ee7\u7eed\u9605\u8bfb \u00b7 {0} \u00b7 \u7b2c{1}\u884c\u7b2c{2}\u6bb5" } } },
            { "readChapterYuri", new Dictionary<string, string> { { "en", "Yuri" }, { "zh-Hans", "\u4f91\u91cc" } } },
            { "readChapterHonda", new Dictionary<string, string> { { "en", "Honda" }, { "zh-Hans", "\u672c\u591a" } } },
            { "readChapterTsumugi", new Dictionary<string, string> { { "en", "Tsumugi" }, { "zh-Hans", "\u7d2c" } } },
            { "readChapterNatasha", new Dictionary<string, string> { { "en", "Natasha" }, { "zh-Hans", "\u5a1c\u5854\u838e" } } },
            { "saveNotReady", new Dictionary<string, string> { { "en", "Wait for a stable line" }, { "zh-Hans", "\u8bf7\u7b49\u5f85\u5bf9\u767d\u4e0e\u6f14\u51fa\u7ed3\u675f" } } },
            { "savePending", new Dictionary<string, string> { { "en", "Saving\u2026 Tap to cancel" }, { "zh-Hans", "\u7b49\u5f85\u4fdd\u5b58\uff0c\u70b9\u6309\u53d6\u6d88" } } },
            { "saveFailed", new Dictionary<string, string> { { "en", "Save failed" }, { "zh-Hans", "\u4fdd\u5b58\u5931\u8d25" } } },
            { "deleteFailed", new Dictionary<string, string> { { "en", "Delete failed" }, { "zh-Hans", "\u5220\u9664\u5931\u8d25" } } },
            { "saveNoPreview", new Dictionary<string, string> { { "en", "Saved without preview" }, { "zh-Hans", "\u5df2\u4fdd\u5b58\uff0c\u65e0\u9884\u89c8\u56fe" } } },
            { "readReveal", new Dictionary<string, string> { { "en", "Reading" }, { "zh-Hans", "\u663e\u5b57\u4e2d" } } },
            { "readWait", new Dictionary<string, string> { { "en", "Continue" }, { "zh-Hans", "\u7b49\u5f85\u7ee7\u7eed" } } },
            { "readAuto", new Dictionary<string, string> { { "en", "Auto" }, { "zh-Hans", "\u81ea\u52a8\u9605\u8bfb" } } },
            { "readSkip", new Dictionary<string, string> { { "en", "Skip read" }, { "zh-Hans", "\u8df3\u8fc7\u5df2\u8bfb" } } },
            { "readAll", new Dictionary<string, string> { { "en", "Skip all" }, { "zh-Hans", "\u5168\u90e8\u8df3\u8fc7" } } },
            { "readStop", new Dictionary<string, string> { { "en", "Unread \u00b7 stopped" }, { "zh-Hans", "\u672a\u8bfb\uff0c\u5df2\u505c\u6b62" } } },
            { "readChoice", new Dictionary<string, string> { { "en", "Choose" }, { "zh-Hans", "\u7b49\u5f85\u9009\u62e9" } } },
            { "readInput", new Dictionary<string, string> { { "en", "Enter text" }, { "zh-Hans", "\u7b49\u5f85\u8f93\u5165" } } },
            { "readReview", new Dictionary<string, string> { { "en", "History" }, { "zh-Hans", "\u56de\u770b\u4e2d" } } },
            { "readPaused", new Dictionary<string, string> { { "en", "Paused" }, { "zh-Hans", "\u6682\u505c" } } },
            { "readHide", new Dictionary<string, string> { { "en", "Hide  H" }, { "zh-Hans", "\u9690\u85cf  H" } } },
            { "readBack", new Dictionary<string, string> { { "en", "Back" }, { "zh-Hans", "\u4e0a\u4e00\u53e5" } } },
            { "readForward", new Dictionary<string, string> { { "en", "Next" }, { "zh-Hans", "\u4e0b\u4e00\u53e5" } } },
            { "readLive", new Dictionary<string, string> { { "en", "Return" }, { "zh-Hans", "\u56de\u5230\u5f53\u524d" } } },
            { "overwriteSlot", new Dictionary<string, string> { { "en", "Overwrite slot {0}?" }, { "zh-Hans", "\u786e\u5b9a\u8986\u76d6\u5b58\u6863 {0} \u5417\uff1f" } } },
            { "deleteSlot", new Dictionary<string, string> { { "en", "Delete save in slot {0}?" }, { "zh-Hans", "\u786e\u5b9a\u5220\u9664\u5b58\u6863 {0} \u5417\uff1f" } } },
            { "slotSavedAt", new Dictionary<string, string> { { "en", "Saved on {0}" }, { "zh-Hans", "\u539f\u5b58\u6863\u65f6\u95f4  {0}" } } },
            { "slotOnlyImage", new Dictionary<string, string> { { "en", "Screenshot only. No save data." }, { "zh-Hans", "\u4ec5\u6709\u622a\u56fe\uff0c\u6ca1\u6709\u5b58\u6863\u6570\u636e" } } },
            { "slotNoTime", new Dictionary<string, string> { { "en", "Save time unavailable" }, { "zh-Hans", "\u539f\u5b58\u6863\u65f6\u95f4\u672a\u77e5" } } },
            { "slotUnreadable", new Dictionary<string, string> { { "en", "Save data unreadable" }, { "zh-Hans", "\u5b58\u6863\u6570\u636e\u65e0\u6cd5\u8bfb\u53d6" } } },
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