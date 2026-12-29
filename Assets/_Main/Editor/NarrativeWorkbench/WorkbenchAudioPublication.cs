using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;
using static Goldfish.Narrative.Editor.WorkbenchExchange;

namespace Goldfish.Narrative.Editor
{
    // A single, atomically replaced Resources table keeps paired audio out of Legacy line coordinates.
    internal sealed class WorkbenchAudioPublication
    {
        internal const string FileName = "Assets/_Main/Resources/GoldfishPublishedAudio.json";
        private const string Archive = "GoldfishDirector/Publications/Audio";
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly byte[] before, after;
        private readonly string document, manuscript;
        internal readonly string Review;
        internal PublishedAudio Candidate => PublishedAudio.Read(Utf8.GetString(after));
        internal byte[] CandidateBytes => (byte[])after.Clone();
        private static string Digest(object value) => value == null ? "empty" : Hash(Utf8.GetBytes(JsonUtility.ToJson(value)));
        private static byte[] Live()
        {
            var asset = WorkbenchPair.Imported(PublishedAudio.Resource);
            Require(AssetDatabase.GetAssetPath(asset) == FileName, "正式声音表资源冲突。");
            return asset.bytes;
        }
        private static PublishedAudio.Chapter Find(PublishedAudio table, string key) => table.chapters.SingleOrDefault(c => c.key == key);
        private static byte[] Bytes(string path) => WorkbenchLocaleJournal.Read(path);
        private static string Source(string key) => Hash(WorkbenchPair.Imported(key).bytes);
        internal static bool Has(string key) => Find(PublishedAudio.Read(Utf8.GetString(Live())), key) != null;

        internal static void Initialize(WorkbenchManuscript doc)
        {
            if (doc.document == WorkbenchBranchReview.Resource || string.IsNullOrEmpty(doc.document)) return;
            var chapter = Find(PublishedAudio.Read(Utf8.GetString(Live())), doc.document);
            doc.audioParent = Digest(chapter);
            doc.audioEnglish = Source(doc.document + "_eng");
            doc.audioMap = WorkbenchCatalog.AuthoringManifest;
            if (chapter == null) return;
            Require(chapter.chinese == doc.baseline && chapter.english == doc.audioEnglish, "已发布的声音来自不同版本，请核对双语来源。");
            foreach (var entry in chapter.entries)
            {
                var row = doc.lines.SingleOrDefault(l => l.original == entry.chineseLine);
                Require(row != null && row.origin == Origin(entry.chineseUnit), "已发布的声音行身份已变化。");
                row.id = entry.lineId;
                row.pairedAudioUnit = entry.englishUnit;
                row.sounds.Add(entry.cue);
            }
        }

        internal static void Pin(BankCue cue, BankSound sound)
        {
            cue.bankRevision = Saved.revision;
            cue.soundRevision = sound.revision;
            cue.binding = Digest(sound) + "/" + AssetDatabase.GetAssetDependencyHash(AssetDatabase.GUIDToAssetPath(sound.guid));
        }

        internal static void RefreshPins(WorkbenchManuscript doc)
        {
            Require(WorkbenchLocaleChapter.Scope(doc.document) != null && doc.document != WorkbenchBranchReview.Resource &&
                Source(doc.document) == doc.baseline, "请先核对中文章节。");
            if (string.IsNullOrEmpty(doc.audioParent))
            {
                Require(!Has(doc.document), "当前已有另一份正式声音编排，不能自动覆盖。");
                doc.audioParent = "empty";
            }
            var english = Source(doc.document + "_eng");
            Require(string.IsNullOrEmpty(doc.audioEnglish) || doc.audioEnglish == english, "英文原稿发生变化，请重新核对配对。");
            doc.audioEnglish = english;
            doc.audioMap = WorkbenchCatalog.AuthoringManifest;
            foreach (var e in doc.lines.SelectMany(l => l.sounds))
            {
                var sound = Saved.Find(e.sound);
                Require(sound != null && sound.enabled && sound.kind == e.kind, "声音条目已停用、缺失或分类变化。");
                Pin(e, sound);
            }
        }

        internal sealed class Anchor
        {
            internal int line;
            internal string speaker, unit, raw;
        }

        internal static List<Anchor> Anchors(string path, WorkbenchCatalog catalog)
        {
            var draft = WorkbenchDraft.Open(path);
            try
            {
                var result = new List<Anchor>();
                for (int i = 0; i < draft.Rows.Count; i++)
                {
                    var (unit, route) = catalog.SingleUnit(draft, i);
                    if (unit == null || route != "root") continue;
                    var raw = draft.Rows[i].text;
                    int quote = raw.IndexOf('"');
                    if (quote < 1 || raw.Count(c => c == '"') != 2 || !raw.TrimEnd().EndsWith("\"")) continue;
                    var parsed = DialogueParser.Parse(raw);
                    if (!parsed.hasDialogue || parsed.hasComands || parsed.dialoguesData.segments.Count != 1) continue;
                    result.Add(new Anchor { line = i + 1, speaker = raw.Substring(0, quote).Trim(), unit = unit, raw = raw });
                }
                return result;
            }
            finally { UnityEngine.Object.DestroyImmediate(draft); }
        }

        internal static string Pair(WorkbenchManuscript doc, WorkbenchManuscript.Line row) =>
            string.IsNullOrEmpty(row.pairedAudioUnit) ? Destination(doc.document, row.origin, row.original, row.actor) : row.pairedAudioUnit;

        internal WorkbenchAudioPublication(WorkbenchManuscript doc)
        {
            doc.Validate();
            document = doc.document;
            manuscript = JsonUtility.ToJson(doc);
            string path = WorkbenchWorkingCopy.PathFor(doc);
            Require(document != WorkbenchBranchReview.Resource, "该分支样例没有独立英文来源。");
            before = Live();
            var table = PublishedAudio.Read(Utf8.GetString(before));
            var old = Find(table, document);
            Require(Digest(old) == doc.audioParent, "声音事件基准缺失或已有其他发布，请核对正式版本。");
            var catalog = new WorkbenchCatalog();
            catalog.InvalidateBindings();
            var enPath = catalog.Alternate(path);
            Require(enPath != null && Source(document) == doc.baseline && Source(document + "_eng") == doc.audioEnglish &&
                Source(DialogueSegmentMap.Resource) == doc.audioMap && doc.audioMap == WorkbenchCatalog.AuthoringManifest &&
                catalog.MapIssue == null, "中文、英文或片段表已变化。");
            var chinese = Anchors(path, catalog);
            var english = Anchors(enPath, catalog);
            var lines = WorkbenchDraft.Open(path);
            try
            {
                Require(lines.CanEdit && lines.Rows.Count == doc.lines.Count && doc.originals.SequenceEqual(lines.Rows.Select(r => r.text)),
                    "声音事件仅支持源行对齐的章节。");
                for (int i = 0; i < lines.Rows.Count; ++i)
                {
                    var row = doc.lines[i];
                    var original = lines.Rows[i].text;
                    var parsed = WorkbenchManuscript.Line.Read(original, catalog, i + 1);
                    Require(row.original == i + 1 && !WorkbenchWorkingCopy.Edited(row, original) && row.Render == parsed.Render &&
                        row.kind == parsed.kind && row.slots.Length == parsed.slots.Length,
                        $"第 {i + 1} 行含非声音修改，不能与声音事件混合发布。");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(lines); }

            var bank = Saved;
            Require(bank && !EditorUtility.IsDirty(bank) && Resources.Load<GoldfishAudioBank>(GoldfishAudioBank.Key) == bank,
                "请先保存并核对音频库。");
            var chapter = new PublishedAudio.Chapter { key = document, chinese = doc.baseline, english = doc.audioEnglish,
                registry = doc.audioMap, revision = bank.revision, bank = Hash(Bytes(PathName)) };
            var details = new StringBuilder();
            details.AppendLine($"声音发布 · {document} · 库 {bank.revision} 版 · {chapter.bank.Substring(0, 12)}");
            details.AppendLine($"中文 {chapter.chinese.Substring(0, 12)} · 英文 {chapter.english.Substring(0, 12)} · 片段表 {doc.audioMap.Substring(0, 12)}");
            if (old != null)
                foreach (var prior in old.entries)
                    details.AppendLine($"− 中 {prior.chineseLine} / 英 {prior.englishLine} · {Actions[(int)prior.cue.action]} · " +
                        $"{old.Sound(prior.cue.sound).title} · {prior.cue.id} · {(prior.cue.after ? "行后" : "行前")}");
            foreach (var row in doc.lines.Where(l => l.sounds.Count > 0))
            {
                var cn = chinese.SingleOrDefault(a => a.line == row.original);
                var en = english.SingleOrDefault(a => a.unit == Pair(doc, row));
                Require(cn != null && en != null && row.Speech && cn.speaker == row.actor && cn.speaker == en.speaker &&
                    row.origin == Origin(cn.unit), $"第 {row.original} 行声音事件缺少可验证的双语配对，请在声音页核对。");
                details.AppendLine($"+ 中 {cn.line}  {cn.raw}\n+ 英 {en.line}  {en.raw}");
                foreach (var e in row.sounds.OrderBy(x => x.after))
                {
                    var s = bank.Find(e.sound);
                    Require(s != null && s.enabled && s.kind == e.kind && Problem(s, catalog) == null, "声音条目无法解析 · " + e.sound);
                    var pin = new BankCue();
                    Require(!s.ReplacementRequired, $"稿{doc.lines.IndexOf(row) + 1} · {Display(s)} · 占位音禁止正式发布");
                    Pin(pin, s);
                    Require(e.bankRevision == pin.bankRevision && e.soundRevision == pin.soundRevision && e.binding == pin.binding,
                        $"第 {row.original} 行库版本或素材发生变化，请核对后更新引用版本。");
                    Require(string.IsNullOrEmpty(e.continueTo) && (s.Channel >= 0 ? s.loop : !s.loop && e.action == BankAction.Start),
                        "仅支持章内闭合的循环音乐或环境声，以及单次音效或语音。跨章声明仅用于工作稿核查。");
                    if (chapter.Sound(s.id) == null) chapter.sounds.Add(s);
                    chapter.entries.Add(new PublishedAudio.Entry { lineId = row.id, chineseUnit = cn.unit, englishUnit = en.unit,
                        chineseLine = cn.line, englishLine = en.line, cue = e });
                    details.AppendLine(WorkbenchAudioAssets.Describe(e) + "\n" + Summary(s) + "\n" + s.resource + " · " + e.id);
                }
            }

            if (old != null) table.chapters.Remove(old);
            if (chapter.entries.Count != 0)
            {
                Require(chapter.Valid(), "双语顺序交叉、归属不唯一或持续声音未明确停止。请逐项核对启动、替换与停止。");
                Require(Digest(chapter) != Digest(old), "正式声音编排没有变化。");
                table.chapters.Add(chapter);
            }
            else Require(old != null, "没有可发布的声音事件。");
            table.previous = Hash(before);
            after = Utf8.GetBytes(JsonUtility.ToJson(table, true));
            Require(after.Length <= 8 * 1024 * 1024, "正式声音表过大。");
            var result = Candidate;
            foreach (var c in result.chapters)
                Require(Source(c.key) == c.chinese && Source(c.key + "_eng") == c.english, "其他已发布章节来源已变化。");
            new WorkbenchAudioAudit(bank).VerifyPublication(result);
            Review = details.AppendLine("仅替换双语声音表。原剧本、旧命令、已读映射及原存档文件保持不变。").ToString();
        }

        internal void Recheck()
        {
            var current = new WorkbenchAudioPublication(JsonUtility.FromJson<WorkbenchManuscript>(manuscript));
            Require(before.SequenceEqual(current.before) && after.SequenceEqual(current.after), "发布输入已更新，请重新预检。");
        }

        private static void Commit(string file, byte[] expected, byte[] next, Action verify)
        {
            WorkbenchPublication.Replace(file, expected, next);
            try
            {
                Require(Bytes(file).SequenceEqual(next), "声音表写入回读失败。");
                verify?.Invoke();
            }
            catch
            {
                WorkbenchPublication.Replace(file, next, expected);
                throw;
            }
        }

        private static void Store(string folder, string file, byte[] data)
        {
            string path = Path.Combine(folder, file);
            if (!File.Exists(path)) WorkbenchLocaleJournal.Create(path, data);
            Require(Bytes(path).SequenceEqual(data), "声音发布记录冲突。");
        }

        private void Write(string file, string archive, Action verify)
        {
            string folder = Path.Combine(archive, Hash(after));
            Require((Directory.CreateDirectory(folder).Attributes & FileAttributes.ReparsePoint) == 0, "发布目录不能是链接。");
            Store(folder, "before", before);
            Store(folder, "receipt", Utf8.GetBytes(document + "\n" + Hash(before) + "\n" + Hash(after)));
            Commit(file, before, after, verify);
        }

        private static byte[] Prior(string key, string archive, byte[] current)
        {
            string folder = Path.Combine(archive, Hash(current));
            Require(Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0, "没有可撤回的声音发布。");
            var prior = Bytes(Path.Combine(folder, "before"));
            Require(PublishedAudio.Read(Utf8.GetString(current)).previous == Hash(prior) &&
                Utf8.GetString(Bytes(Path.Combine(folder, "receipt"))) == key + "\n" + Hash(prior) + "\n" + Hash(current),
                "最近发布属于另一章或记录不一致。");
            PublishedAudio.Read(Utf8.GetString(prior));
            return prior;
        }

        internal void DryRun()
        {
            string root = Path.GetFullPath("Library/AudioPublish-" + Guid.NewGuid().ToString("N"));
            Require(!Directory.Exists(root), "隔离目录冲突。");
            Directory.CreateDirectory(root);
            string file = Path.Combine(root, "score");
            WorkbenchLocaleJournal.Create(file, before);
            try
            {
                bool interrupted = false, stale = false;
                try { Write(file, root, () => throw new OperationCanceledException()); }
                catch (OperationCanceledException) { interrupted = true; }
                Require(interrupted && Bytes(file).SequenceEqual(before), "中断恢复失败。");
                Write(file, root, () => PublishedAudio.Read(Utf8.GetString(Bytes(file))));
                try { Write(file, root, null); }
                catch (InvalidDataException) { stale = true; }
                Require(stale && Bytes(file).SequenceEqual(after), "未拦截过期写入。");
                var prior = Prior(document, root, Bytes(file));
                Commit(file, after, prior, null);
                Require(Bytes(file).SequenceEqual(before), "回滚不完整。");
            }
            finally
            {
                var folder = Path.Combine(root, Hash(after));
                File.Delete(file);
                File.Delete(Path.Combine(folder, "before"));
                File.Delete(Path.Combine(folder, "receipt"));
                if (Directory.Exists(folder)) Directory.Delete(folder);
                Directory.Delete(root);
            }
        }

        private static FileStream Lock()
        {
            Require((Directory.CreateDirectory(Archive).Attributes & FileAttributes.ReparsePoint) == 0, "声音发布目录不可用。");
            return new FileStream(Archive + "/write.lock", FileMode.CreateNew, FileAccess.Write, FileShare.None,
                1, FileOptions.DeleteOnClose);
        }

        private static void Import(byte[] expected)
        {
            AssetDatabase.ImportAsset(FileName, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Require(Live().SequenceEqual(expected), "声音表导入不一致。");
        }

        internal void Publish()
        {
            using var lease = Lock();
            Recheck();
            try { Write(FileName, Archive, () => Import(after)); }
            catch { if (Bytes(FileName).SequenceEqual(before)) Import(before); throw; }
        }

        internal static void Rollback(WorkbenchManuscript doc)
        {
            using var lease = Lock();
            var current = Live();
            var prior = Prior(doc.document, Archive, current);
            new WorkbenchAudioAudit(Saved).VerifyPublication(PublishedAudio.Read(Utf8.GetString(prior)));
            if (!EditorUtility.DisplayDialog("撤回双语声音发布", doc.document + "\n恢复上一版声音编排，不改工作稿及原剧本。", "确认撤回", "取消")) return;
            try { Commit(FileName, current, prior, () => Import(prior)); }
            catch { if (Bytes(FileName).SequenceEqual(current)) Import(current); throw; }
        }

        internal static void Adopt(WorkbenchManuscript doc)
        {
            doc.audioParent = Digest(Find(PublishedAudio.Read(Utf8.GetString(Live())), doc.document));
        }
    }
}
