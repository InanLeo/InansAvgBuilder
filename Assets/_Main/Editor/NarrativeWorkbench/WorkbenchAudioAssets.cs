using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal static class WorkbenchAudioAssets
    {
        internal const string PathName = "Assets/_Main/Resources/GoldfishAudioBank.asset";
        internal static GoldfishAudioBank Saved => AssetDatabase.LoadAssetAtPath<GoldfishAudioBank>(PathName);
        internal static readonly string[] Kinds = { "音效", "环境声", "音乐", "语音（兼容）" };
        internal static readonly string[] Actions = { "启动", "停止", "替换" };
        internal static readonly string[] Layers = { "底层", "中层", "近景" };
        internal static IEnumerable<string> Paths() => AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("/Resources/") &&
                AssetImporter.GetAtPath(p) is AudioImporter).OrderBy(p => p, StringComparer.Ordinal);

        internal const string PlaceholderFolder = "Assets/_Main/Editor/GoldfishPlaceholderAudio/";
        internal static string Display(BankSound sound) =>
            (sound.ReplacementRequired ? "待替换 · " : "") + sound.title;

        internal static string Describe(BankCue e) =>
            $"  ♪ {(e.after ? "行后" : "行前")}{Actions[(int)e.action]} · {(Saved?.Find(e.sound) is BankSound sound ? Display(sound) : e.sound)}" +
            $"  {e.id.Substring(4, 6)}" + (e.action == BankAction.Start ? "" : " → " + e.target.Substring(4, 6)) +
            (string.IsNullOrEmpty(e.continueTo) ? "" : "  延续至 " + e.continueTo);

        internal static void Bind(BankSound sound, AudioClip clip)
        {
            string path = AssetDatabase.GetAssetPath(clip);
            bool temporary = path.StartsWith(PlaceholderFolder, StringComparison.Ordinal);
            Require(clip && (temporary || path.StartsWith("Assets/", StringComparison.Ordinal) &&
                path.Contains("/Resources/") && !path.Contains("/Editor/")) &&
                AssetImporter.GetAtPath(path) is AudioImporter && AssetDatabase.IsMainAsset(clip),
                "请选择项目资源目录 Resources 下独立导入的声音文件。");
            Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out sound.guid, out sound.localId), "无法核对素材身份。");
            sound.resource = temporary ? BankSound.PlaceholderPrefix + sound.guid : WorkbenchCatalog.Key(path);
        }

        internal static BankSound Create(AudioClip clip)
        {
            var sound = new BankSound { title = clip.name.Replace('_', ' '), legacyKey = clip.name };
            Bind(sound, clip);
            sound.kind = sound.resource.Split('/').ElementAtOrDefault(1) switch
            {
                "Music" => BankKind.Music, "Ambience" => BankKind.Ambience, "Voices" => BankKind.Voice, _ => BankKind.Effect
            };
            if (sound.Channel >= 0) { sound.loop = true; sound.fadeIn = sound.fadeOut = 2; }
            return sound;
        }

        internal static string Problem(BankSound sound, WorkbenchCatalog catalog)
        {
            if (!sound.Valid) return "名称、身份、分类或默认参数无效";
            string path = AssetDatabase.GUIDToAssetPath(sound.guid);
            if (string.IsNullOrEmpty(path)) return "素材已丢失";
            if (sound.ReplacementRequired)
            {
                if (!path.StartsWith(PlaceholderFolder, StringComparison.Ordinal) ||
                    sound.resource != BankSound.PlaceholderPrefix + sound.guid) return "占位音绑定已变化";
            }
            else if (path.Contains("/Editor/") || WorkbenchCatalog.Key(path) != sound.resource ||
                catalog.AssetPath<AudioClip>("", sound.resource) != path) return "资源键缺失、已变化或不唯一";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            return clip && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid, out long localId) &&
                guid == sound.guid && localId == sound.localId ? null : "素材子身份不匹配";
        }

        internal static string Summary(BankSound s) => s == null ? "音频身份缺失" :
            $"{Kinds[(int)s.kind]} · {Display(s)} · 第 {s.revision} 版{(s.enabled ? "" : " · 已停用")}\n" +
            $"{(s.loop ? "循环" : "一次")}    音量 {s.Initial:0.##} → {s.volume:0.##}    音高 {s.pitch:0.##}    " +
            $"淡入 {s.fadeIn:0.##} 秒    淡出 {s.fadeOut:0.##} 秒    " +
            (s.Channel < 0 ? $"并发 {s.limit}" : s.kind == BankKind.Music ? "主音乐" : Layers[s.layer]);

        internal static bool Matches(BankSound s, string query) => string.IsNullOrWhiteSpace(query) ||
            $"{s.title} {s.tags} {s.resource} {s.id} {s.legacyKey}".IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

    }
}
