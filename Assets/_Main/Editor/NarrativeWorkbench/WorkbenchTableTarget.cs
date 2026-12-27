using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Localization;
using UnityEngine.Localization;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // Read-only planning. Creating a Unity collection also registers default
    // Addressables, so the writer is confined to a separate proof fixture.
    internal static class WorkbenchTableTarget
    {
        internal const string Data = "Assets/AddressableAssetsData/";
        internal const string SettingsPath = Data + "AddressableAssetSettings.asset";
        internal const string SharedGroup = "Localization-Assets-Shared";
        internal const string ChineseGroup = "Localization-String-Tables-Chinese (Simplified) (zh-Hans)";
        internal const string EnglishGroup = "Localization-String-Tables-English (en)";
        internal static readonly string[] Groups = { SharedGroup, ChineseGroup, EnglishGroup };
        internal static string Name(WorkbenchLocaleSet set) => "GoldfishDirector." + set.Scope;

        internal static AddressableAssetSettings Settings()
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            Require(settings && AssetDatabase.GetAssetPath(settings) == SettingsPath &&
                !EditorUtility.IsDirty(settings) && settings.groups.All(g => g && !EditorUtility.IsDirty(g)),
                "默认寻址设置缺失、位置不符或尚未保存。");
            foreach (string group in Groups)
                Require(settings.groups.Count(g => g.Name == group) == 1 &&
                    AssetDatabase.GetAssetPath(settings.FindGroup(group)) == Data + "AssetGroups/" + group + ".asset",
                    "无法确认唯一的语言分组 · " + group);
            return settings;
        }

        internal static string Capture(WorkbenchLocaleSet set)
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isUpdating &&
                !EditorApplication.isCompiling && !WorkbenchGameRoute.Busy && !WorkbenchExchange.IsReceiver,
                "请先停止试演，等待导入和编译完成。");
            return Inspect(set);
        }

#if GOLDFISH_DIRECTOR_ENGLISH
        internal static string ReceiverProof(WorkbenchLocaleSet set)
        {
            Require(WorkbenchExchange.IsReceiver && WorkbenchGameRoute.Isolation() == null &&
                !EditorApplication.isUpdating && !EditorApplication.isCompiling, "无法核验独立试演工程。");
            return Inspect(set);
        }
#endif

        private static string Inspect(WorkbenchLocaleSet set)
        {
            string Package(Type t) => UnityEditor.PackageManager.PackageInfo.FindForAssembly(t.Assembly)?.version;
            Require(Package(typeof(StringTableCollection)) == "1.5.8" && Package(typeof(AddressableAssetSettings)) == "2.8.1",
                "本次仅核对过 Localization 1.5.8 和 Addressables 2.8.1。");
            var settings = Settings();
            // Addressables 2.8 removed the old Virtual Mode builder. An
            // unused legacy slot can remain serialized in the settings. Do
            // not repair it, or let a missing selected builder qualify.
            var player = settings.ActivePlayerDataBuilder as UnityEngine.Object;
            var play = settings.ActivePlayModeDataBuilder as UnityEngine.Object;
            Require(player && play && !EditorUtility.IsDirty(player) && !EditorUtility.IsDirty(play),
                "当前游戏或运行模式的寻址构建器缺失或未保存。");
            string name = Name(set);
            bool Occupied(string actual, string suffix) =>
                string.Equals(actual, name + suffix, StringComparison.OrdinalIgnoreCase) ||
                set.Unified && string.Equals(actual, "GoldfishDirector.Yuri71" + suffix, StringComparison.OrdinalIgnoreCase);
            Require(!LocalizationEditorSettings.GetStringTableCollections().Any(c =>
                !c || !c.SharedData || Occupied(c.TableCollectionName, "")),
                "同名表已注册或现有表缺失，不能覆盖。");
            foreach (string language in new[] { "zh-Hans", "en" })
            {
                var locales = LocalizationEditorSettings.GetLocales().Where(l => l && l.Identifier.Code == language).ToArray();
                Require(locales.Length == 1 && !EditorUtility.IsDirty(locales[0]) &&
                    settings.GetLabels().Contains("Locale-" + language), $"无法确认语言资源或寻址标签 · {language}");
                Require(!settings.groups.SelectMany(g => g.entries).Any(e =>
                    Occupied(e.address, "_" + language)),
                    $"目标寻址已占用 · {name}_{language}");
            }

            var evidence = new StringBuilder("director-localization-target/1\n").Append(name).Append('\n')
                .Append(WorkbenchExchange.Revision()).Append('\n').Append(WorkbenchImportedEdition.InventoryVersion()).Append('\n')
                .Append(AssetDatabase.GetAssetPath(player)).Append('\n').Append(AssetDatabase.GetAssetPath(play)).Append('\n');
            foreach (var path in AssetDatabase.GetAllAssetPaths().Where(p => p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) &&
                (p.StartsWith(Data, StringComparison.Ordinal) || p.StartsWith("Assets/Localization/", StringComparison.Ordinal)))
                .OrderBy(p => p, StringComparer.Ordinal))
            {
                string digest = WorkbenchExchange.Hash(WorkbenchLocaleJournal.Read(path, 32 * 1024 * 1024));
                string meta = WorkbenchExchange.Hash(WorkbenchLocaleJournal.Read(path + ".meta"));
                bool retired = path == Data + "DataBuilders/BuildScriptVirtualMode.asset" &&
                    digest == "FCE803D7AC634104F8016C365C23DFD35722ECAF56692B2BFCB80226428CE453" &&
                    meta == "119C3D462CE298C630FF7E060E43AAC63C147F759BB706F77BCC518B05793F3A" &&
                    AssetDatabase.GetAssetPath(player) != path && AssetDatabase.GetAssetPath(play) != path;
                var main = AssetDatabase.LoadMainAssetAtPath(path);
                Require(main ? !EditorUtility.IsDirty(main) : retired, "本地化依赖未保存或缺失 · " + path);
                evidence.Append(path).Append('|').Append(AssetDatabase.AssetPathToGUID(path)).Append('|')
                    .Append(digest).Append('|').Append(meta).Append('\n');
            }
            return WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(evidence.ToString()));
        }
    }

    internal static partial class WorkbenchLocaleJournal
    {
        internal static WorkbenchTableRelease Released(string scope, out WorkbenchLocaleSet actual)
        {
            string folder = Folder(scope: scope);
            string head = WorkbenchTableRelease.Head(folder);
            actual = null;
            if (head == WorkbenchTableRelease.Empty) return null;
            var release = WorkbenchTableRelease.Load(folder, head);
            actual = Load(folder, release.Snapshot).sidecar;
            release.Verify(actual, release.Snapshot, release.Inputs);
            return release;
        }

        internal static WorkbenchDifference.Review ReviewPin(string scope, string snapshot, string previous,
            string inputs, string draft, bool back, Action checkDraft)
        {
            string folder = Folder(scope: scope);
            void CheckOwner()
            {
                checkDraft();
                CheckLegacyWriter(scope);
                Require(!WorkbenchGameRoute.Busy && !WorkbenchExchange.IsReceiver && WorkbenchExchange.Tracked() == null,
                    "请先结束试演并结束跟踪，再核对本机候选。");
                CheckRoot(snapshot, folder);
            }

            WorkbenchTableTransition Inspect()
            {
                CheckOwner();
                string history = WorkbenchTableRelease.History(folder);
                var active = Released(scope, out var prior);
                Require((active?.Id ?? WorkbenchTableRelease.Empty) == previous,
                    "注册候选已由其他操作切换。请关闭预检并重新打开。");
                var current = Load(folder, snapshot).sidecar;
                Require(current.HasChapterIdentity, "请先确认章节身份，试点表不能单独生成注册候选。");
                Require(WorkbenchTableTarget.Capture(current) == inputs, "工程版本或寻址依赖已改变，请刷新后重新预检。");
                if (prior != null) CheckPrevious(prior, current);
                WorkbenchTableRelease target;
                WorkbenchLocaleSet proposed;
                if (back)
                {
                    Require(active != null, "没有可退回的注册候选。");
                    target = active.Parent == WorkbenchTableRelease.Empty ? null : WorkbenchTableRelease.Load(folder, active.Parent);
                    proposed = target == null ? null : Load(folder, target.Snapshot).sidecar;
                    if (proposed != null) CheckPrevious(proposed, current);
                }
                else
                {
                    Require(active?.Snapshot != snapshot || active.Inputs != inputs || active.Draft != draft,
                        "已保存相同的注册候选。可直接核验现有交接包。");
                    target = WorkbenchTableRelease.Plan(previous, snapshot, inputs, current, draft);
                    proposed = current;
                }

                // Freeze the real package, including the reconstructed source
                // and projections, before offering the approval. No staging here.
                var chapter = WorkbenchLocaleAdmission.Restore(target ?? active, proposed ?? prior) as WorkbenchLocaleChapter;
                Require(chapter != null, "候选缺少可恢复的完整章节。");
                var bytes = target == null ? null : AssemblePackage(folder, scope, target, proposed, chapter);
                if (target != null)
                {
                    var path = WorkbenchTableRelease.PackagePath(folder, scope, target.Id);
                    if (File.Exists(path))
                        Require(Read(path, PackageLimit).SequenceEqual(bytes), "同名核验包与目标版本不一致，请保留文件重新核对。");
                    else Require(!Directory.Exists(path) && target.Inputs == inputs,
                        "目标依赖已变化且缺少原核验包，无法还原该版。原候选保留。");
                }
                return new WorkbenchTableTransition(history, active, prior, target, proposed, bytes,
                    back, snapshot, inputs, draft, chapter.Excluded);
            }

            var opening = Inspect();
            void Commit()
            {
                using var writer = Lock(folder);
                void Verify()
                {
                    CheckOwner();
                    if (opening.Previous != WorkbenchTableRelease.Empty)
                    {
                        var previousPin = WorkbenchTableRelease.Load(folder, opening.Previous);
                        previousPin.Verify(Load(folder, previousPin.Snapshot).sidecar, previousPin.Snapshot, previousPin.Inputs);
                    }
                    var current = Load(folder, snapshot).sidecar;
                    Require(WorkbenchTableTarget.Capture(current) == inputs,
                        "工程依赖已变化，请重新核对原稿、包版本和寻址分组。");
                    if (opening.Next != null)
                    {
                        var target = opening.Next;
                        var proposed = Load(folder, target.Snapshot).sidecar;
                        target.Verify(proposed, target.Snapshot, target.Inputs);
                        WorkbenchLocaleAdmission.Restore(target, proposed);
                    }
                }
                opening.Commit(folder, scope, Verify, expected =>
                {
                    var found = Released(scope, out _);
                    Require((found?.Id ?? WorkbenchTableRelease.Empty) == expected, "当前候选复读不符。");
                    Verify();
                });
            }
            return new WorkbenchDifference.Review(opening.Difference, () => Inspect().Difference, opening.Button, Commit);
        }
    }
}
