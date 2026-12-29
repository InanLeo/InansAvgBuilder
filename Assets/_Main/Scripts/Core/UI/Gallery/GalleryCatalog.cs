using System;
using System.Collections.Generic;
using DIALOGUE;
using UnityEngine;

public sealed class GalleryCatalog : ScriptableObject
{
    [Serializable]
    internal sealed class Entry
    {
        [InspectorName("永久收藏编号"), Tooltip("全局唯一，中英共用。发布后不要更改或复用。")]
        public string id;
        [InspectorName("缩略图"), Tooltip("仅在解锁后显示。请指定精灵。")]
        public Sprite thumbnail;
        [InspectorName("大图路径"), Tooltip("相对 Resources 的完整路径，不带扩展名。例如 Graphics/Gallery/001")]
        public string fullImage;
        [InspectorName("正式章节"), Tooltip("中文章节的完整资源路径。英文使用同路径加 _eng。")]
        public string chapter;
        [InspectorName("演出面板"), Tooltip("与游戏场景中的面板名称一致。")]
        public string panel = "Cinematic";
        [InspectorName("图层深度"), Min(0)] public int depth;
        [InspectorName("中文演出图片路径"), Tooltip("例如 Graphics/BG Images/Shot19。仅登记经作者批准的插画。")]
        public string chinese;
        [InspectorName("英文演出图片路径"), Tooltip("中英同图时填写相同路径。")]
        public string english;

        internal bool Matches(DialogueOrigin source, string path, string panelName, int layer) =>
            source != null && panelName == panel && layer == depth &&
            ((source.Locale == "zh-Hans" && source.ResourceKey == chapter && path == chinese) ||
             (source.Locale == "en" && source.ResourceKey == chapter + "_eng" && path == english));

        internal bool Valid => Key(id) && Key(fullImage) && Key(chapter) &&
            chapter.StartsWith("Dialogue Files/", StringComparison.Ordinal) &&
            Key(panel) && depth >= 0 && Key(chinese) && Key(english);

        private static bool Key(string key) => !string.IsNullOrWhiteSpace(key) && key == key.Trim() &&
            !key.Contains("\\") && !key.Contains("..") && !key.StartsWith("/") && !key.EndsWith("/");
    }

    [Serializable]
    internal sealed class Labels
    {
        [InspectorName("收集数量（保留两个占位符）")] public string collected;
        [InspectorName("未解锁")] public string locked;
        [InspectorName("新获得")] public string fresh;
        [InspectorName("空相册")] public string empty;
        [InspectorName("图片不可用")] public string unavailable;
        [InspectorName("收藏数据异常")] public string error;
    }

    [SerializeField, InspectorName("简体中文文案")] internal Labels zh;
    [SerializeField, InspectorName("英文文案")] internal Labels en;
    [SerializeField, InspectorName("收藏列表（按显示顺序）")]
    internal Entry[] entries = Array.Empty<Entry>();

    private static GalleryCatalog current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() => current = null;

    internal static GalleryCatalog Load()
    {
        if (!current) current = Resources.Load<GalleryCatalog>("GoldfishGallery");
        return current;
    }

    // Reject ambiguous registrations in either language, including the first competing entry.
    internal bool TryRead(out Entry[] items) => TryRead(entries, out items);

    internal static bool TryRead(Entry[] entries, out Entry[] items)
    {
        items = Array.Empty<Entry>();
        if (entries == null) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var triggers = new HashSet<(string, string, int, string, string)>();
        foreach (var item in entries)
        {
            if (item == null || !item.Valid || !ids.Add(item.id) ||
                !triggers.Add((item.chapter, item.panel, item.depth, "zh-Hans", item.chinese)) ||
                !triggers.Add((item.chapter, item.panel, item.depth, "en", item.english))) return false;
        }
        items = entries;
        return true;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (!TryRead(out _))
            Debug.LogWarning("相册登记有缺失或重复项。请检查永久编号、章节、面板、深度及中英资源路径。", this);
    }
#endif
}
