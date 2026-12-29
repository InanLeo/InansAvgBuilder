using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using static Goldfish.Narrative.Editor.WorkbenchExchange;

namespace Goldfish.Narrative.Editor
{
    // Text and paired audio share this review gate. Neither changes physical row positions.
    internal sealed class WorkbenchPublication
    {
        private const string Table = "Assets/_Main/Resources/DialogueSegmentMap.txt";
        private const string Root = "GoldfishDirector/Publications";
        private readonly string path, key;
        private readonly byte[] source, map, candidate, proposed;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        internal readonly string Review;
        internal readonly WorkbenchAudioPublication Audio;

        internal WorkbenchPublication(WorkbenchManuscript doc)
        {
            doc.Validate();
            if (doc.lines.Any(row => row.sounds.Count != 0) || WorkbenchAudioPublication.Has(doc.document))
            {
                Audio = new WorkbenchAudioPublication(doc);
                Review = Audio.Review;
                return;
            }
            key = doc.document;
            path = WorkbenchWorkingCopy.PathFor(doc);
            source = WorkbenchLocaleJournal.Read(path);
            map = WorkbenchLocaleJournal.Read(Table);
            Require(Hash(source) == doc.baseline && WorkbenchCatalog.AuthoringManifest == Hash(map) &&
                WorkbenchPair.Imported(key).bytes.SequenceEqual(source) &&
                WorkbenchPair.Imported(DialogueSegmentMap.Resource).bytes.SequenceEqual(map), "请先核对中文稿和片段表的最新版本。");
            var original = new WorkbenchPair.Edition(key, source, map);
            var current = WorkbenchDraft.Open(path);
            try
            {
                Require(current.CanEdit && current.Rows.Count == doc.lines.Count && doc.originals.SequenceEqual(current.Rows.Select(x => x.text)),
                    "仅支持原行数和位置不变的中文对白修订。");
                var detail = new StringBuilder();
                var manifest = Utf8.GetString(map).Split('\n');
                int start = Array.FindIndex(manifest, x => x.TrimEnd('\r') == key + "|zh-Hans|" + Hash(source));
                Require(start >= 0, "片段表内找不到当前章节。");
                var catalog = new WorkbenchCatalog();
                for (int i = 0; i < current.Rows.Count; i++)
                {
                    var line = doc.lines[i];
                    string raw = current.Rows[i].text;
                    Require(line.original == i + 1, "不接受移动、新增或缺失的行。");
                    if (!WorkbenchWorkingCopy.Edited(line, raw)) continue;
                    var prior = WorkbenchManuscript.Line.Read(raw, catalog, i + 1);
                    Require(prior.Speech && line.Speech && prior.actor == line.actor && raw.Count(c => c == '"') == 2 &&
                        prior.body != line.body, $"第 {i + 1} 行涉及角色、镜头或未支持的改动。");
                    new WorkbenchLocaleProtection(prior.body).Validate(line.body);
                    int open = raw.IndexOf('"');
                    string updated = raw.Substring(0, open + 1) + line.body + raw.Substring(raw.LastIndexOf('"'));
                    var check = WorkbenchManuscript.Line.Read(updated, catalog, i + 1);
                    Require(check.Speech && check.body == line.body && check.actor == line.actor, "无法无损回读对白。");
                    int changed = 0;
                    for (int j = start + 1; j < manifest.Length; j++)
                    {
                        if (manifest[j].StartsWith("Dialogue Files/")) break;
                        if (!manifest[j].StartsWith((i + 1) + "|")) continue;
                        Require(manifest[j].Contains("|root|"), "分支对白需独立核对。");
                        manifest[j] = Regex.Replace(manifest[j], @"@(\d+)", m => "@" + checked(int.Parse(m.Groups[1].Value) + 1));
                        changed++;
                    }
                    Require(changed > 0, $"第 {i + 1} 行没有可更新的已读标识。");
                    current.Rows[i].text = updated;
                    detail.AppendLine($"第 {i + 1} 行 · {changed} 个片段重新计为未读\n− {raw}\n+ {updated}");
                }
                Require(detail.Length > 0, "没有可发布的改动。");
                candidate = current.Encode();
                manifest[start] = manifest[start].Replace(Hash(source), Hash(candidate));
                proposed = Utf8.GetBytes(string.Join("\n", manifest));
                var after = new WorkbenchPair.Edition(key, candidate, proposed);
                Require(after.Map.Count == original.Map.Count, "片段数不一致。");
                Review = detail.ToString();
            }
            finally { UnityEngine.Object.DestroyImmediate(current); }
        }

        internal static void Replace(string file, byte[] expected, byte[] next)
        {
            string staged = file + "." + Guid.NewGuid().ToString("N") + "~";
            WorkbenchLocaleJournal.Create(staged, next);
            try
            {
                Require(WorkbenchLocaleJournal.Read(staged).SequenceEqual(next) &&
                    WorkbenchLocaleJournal.Read(file).SequenceEqual(expected), "文件已变化，拒绝覆盖。");
                File.Replace(staged, file, null);
            }
            finally { File.Delete(staged); }
        }

        private static void Swap(string script, string table, byte[] a, byte[] b, byte[] c, byte[] d)
        {
            Require(WorkbenchLocaleJournal.Read(table).SequenceEqual(b), "片段表已变化。");
            Replace(script, a, c);
            try
            {
                Replace(table, b, d);
                try
                {
                    Require(WorkbenchLocaleJournal.Read(script).SequenceEqual(c) &&
                        WorkbenchLocaleJournal.Read(table).SequenceEqual(d), "发布回读失败。");
                }
                catch { Replace(table, d, b); throw; }
            }
            catch { Replace(script, c, a); throw; }
        }

        internal void DryRun()
        {
            if (Audio != null) { Audio.DryRun(); return; }
            string folder = Directory.CreateDirectory("Library/DirectorPublication-" + Guid.NewGuid().ToString("N")).FullName;
            string script = Path.Combine(folder, "chapter"), table = Path.Combine(folder, "map");
            WorkbenchLocaleJournal.Create(script, source);
            WorkbenchLocaleJournal.Create(table, map);
            Swap(script, table, source, map, candidate, proposed);
            bool rejected = false;
            try { Swap(script, table, source, map, candidate, proposed); }
            catch (InvalidDataException) { rejected = true; }
            Require(rejected, "冲突检查失败。");
            Swap(script, table, candidate, proposed, source, map);
            File.Delete(script);
            File.Delete(table);
            Directory.Delete(folder);
        }

        internal static void Guard()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isUpdating &&
                !EditorApplication.isCompiling && !WorkbenchExchange.IsReceiver && !WorkbenchGameRoute.Busy,
                "请退出试读并等待编辑器空闲。");
            foreach (var dir in new[] { "GoldfishDirector", Root, "Assets", "Assets/_Main", "Assets/_Main/Resources",
                "Assets/_Main/Resources/Dialogue Files" })
                Require((Directory.CreateDirectory(dir).Attributes & FileAttributes.ReparsePoint) == 0, "不接受链接目录。");
        }

        internal void Publish()
        {
            Guard();
            if (Audio != null) { Audio.Publish(); return; }
            Require(!WorkbenchAudioPublication.Has(key), "本章已发布声音，请重新核对。");
            string folder = Directory.CreateDirectory(Root + "/" + Hash(proposed)).FullName;
            string receipt = Path.Combine(folder, "receipt");
            Require((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0, "不接受链接目录。");
            void Preserve(string file, byte[] data)
            {
                if (!File.Exists(file)) WorkbenchLocaleJournal.Create(file, data);
                Require(WorkbenchLocaleJournal.Read(file).SequenceEqual(data), "发布记录与此次内容不一致。");
            }
            Preserve(Path.Combine(folder, "source"), source);
            Preserve(Path.Combine(folder, "map"), map);
            Preserve(receipt, Utf8.GetBytes(string.Join("\n", key, Hash(source), Hash(map), Hash(candidate), Hash(proposed))));
            AssetDatabase.StartAssetEditing();
            try { Swap(path, Table, source, map, candidate, proposed); }
            finally { AssetDatabase.StopAssetEditing(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); }
        }

        internal static void Rollback(WorkbenchManuscript doc)
        {
            Guard();
            Require(!WorkbenchAudioPublication.Has(doc.document), "请先撤回该章的声音发布。");
            var current = WorkbenchLocaleJournal.Read(Table);
            var folder = Root + "/" + Hash(current) + "/";
            string[] receipt = Utf8.GetString(WorkbenchLocaleJournal.Read(folder + "receipt")).Split('\n');
            string path = WorkbenchWorkingCopy.PathFor(doc);
            var latest = WorkbenchLocaleJournal.Read(path);
            var source = WorkbenchLocaleJournal.Read(folder + "source");
            var map = WorkbenchLocaleJournal.Read(folder + "map");
            Require(receipt.SequenceEqual(new[] { doc.document, Hash(source), Hash(map), Hash(latest), Hash(current) }),
                "发布后有其他修改或章节不匹配，拒绝回滚。");
            _ = new WorkbenchPair.Edition(doc.document, source, map);
            if (!EditorUtility.DisplayDialog("回滚最近一次发布", doc.document + "\n还原该次发布前的中文正文与片段映射。工作稿保持不变。", "回滚", "取消")) return;
            AssetDatabase.StartAssetEditing();
            try { Swap(path, Table, latest, current, source, map); }
            finally { AssetDatabase.StopAssetEditing(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); }
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        partial void PublicationTools()
        {
            if (Bar("发布预检")) Act(() =>
            {
                publication = null;
                var check = new WorkbenchPublication(Doc);
                check.DryRun();
                diff = check.Review.Split('\n');
                diffPage = 0;
                showImport = false;
                notice = draft.Dirty ? "预检通过。请先保存工作稿，再次预检后确认发布。" : "隔离写入、冲突和回滚通过。请核对全部差异。";
                publication = check;
                reviewed = draft.Revision;
            });
            if (Bar("撤回发布")) Act(() =>
            {
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent("撤回对白发布"), false, () => Act(() => WorkbenchPublication.Rollback(Doc)));
                menu.AddItem(new GUIContent("撤回双语声音发布"), false, () => Act(() =>
                {
                    WorkbenchPublication.Guard();
                    WorkbenchAudioPublication.Rollback(Doc);
                    publication = null;
                }));
                menu.ShowAsContext();
            });
        }
        private WorkbenchPublication publication;
        private string reviewed;

        private void ConfirmPublication()
        {
            if (publication == null || draft.Revision != reviewed || diff == null || draft.Dirty) return;
            bool audio = publication.Audio != null;
            if (GUILayout.Button(audio ? "确认发布双语声音编排" : "确认写入正式中文章和片段表")) Act(() =>
            {
                if (!EditorUtility.DisplayDialog("正式发布 · " + Doc.document,
                    publication.Review + (audio ? "\n立即对后续新读取的中英文章节生效。" :
                        "\n将更新正式中文剧本及已读映射。英文保留，需另行复核。旧存档不迁移。"), "确认发布", "取消")) return;
                Require(draft.persisted && System.Text.Encoding.UTF8.GetString(WorkbenchLocaleJournal.Read(
                    Path.Combine(WorkbenchSceneDraft.Folder(), Doc.id + ".json"), WorkbenchManuscript.Bytes)) == reviewed,
                    "磁盘工作稿已更改，请重新核对。");
                publication.Publish();
                publication = null;
                if (audio)
                {
                    draft.Change("记录声音发布基准", WorkbenchAudioPublication.Adopt);
                    Rebuild();
                }
                notice = audio ? "双语声音已发布，请保存工作稿的新基准。" : "已发布，请重新核对来源与翻译。";
            });
        }
    }
}
