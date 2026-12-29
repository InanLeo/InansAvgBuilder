using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // This is the only mutable document. Nothing in this type is a project asset.
    internal sealed class WorkbenchDraft : ScriptableObject
    {
        [Serializable]
        internal sealed class Row
        {
            public int sourceLine;
            public string original;
            public string text;
            public string ending;
            // Local to this Undo target. Never encoded into dialogue or a save.
            public string spriteProof;
            public string logicProof;
            public bool Changed => sourceLine == 0 || text != original;
        }

        [SerializeField] private string sourcePath;
        [SerializeField] private byte[] originalBytes;
        [SerializeField] private string reviewedSource, sourceProblem;
        [SerializeField] private List<Row> rows = new();
        [SerializeField] private int codePage;
        [SerializeField] private bool bom;
        [SerializeField] private string defaultEnding;
        [SerializeField] private string lastExport;
        [SerializeField] private string recordPath, recordEvidence;
        internal string SavedDraftPath => recordPath;
        [SerializeField] private int revision;
        [SerializeField] internal string dialogueLayouts = "";
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
        [SerializeField] internal string plateTrial = "";
#endif
        public int Revision => revision;

        public string SourcePath => sourcePath;
        public string LastExport => lastExport;
        public IReadOnlyList<Row> Rows => rows;
        public bool Changed => rows.Any(r => r.Changed);
        public string EncodingLabel => codePage == 936 ? "GBK" :
            codePage == 65001 ? (bom ? "UTF-8 BOM" : "UTF-8") : "原始字节 · 只读";
        // Standalone scratch documents have no registered execution identity.
        internal string ReviewedSource => reviewedSource;
        private bool ProjectStory => sourcePath != null && sourcePath.StartsWith("Assets/", StringComparison.Ordinal) &&
            WorkbenchCatalog.Key(sourcePath).StartsWith("Dialogue Files/", StringComparison.Ordinal);
        internal string SourceProblem => !string.IsNullOrEmpty(reviewedSource) || !ProjectStory ? null :
            string.IsNullOrEmpty(sourceProblem) ? "原稿解码版本待重新核验，当前只读。" : sourceProblem;
        public bool CanEdit => codePage != 28591 && SourceProblem == null;
        public bool Matches(byte[] bytes) => originalBytes.SequenceEqual(bytes);
        public bool Current => File.Exists(sourcePath) && Matches(File.ReadAllBytes(sourcePath));

        private static Encoding Strict(int page) => Encoding.GetEncoding(page,
            EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

        internal static WorkbenchDraft AudioStructure(string path, IEnumerable<string> lines)
        {
            var draft = CreateInstance<WorkbenchDraft>();
            draft.hideFlags = HideFlags.HideAndDontSave;
            draft.sourcePath = "Audit/" + path;
            draft.rows = lines.Select((raw, i) => new Row { original = raw, text = raw, sourceLine = i + 1, ending = "\n" }).ToList();
            return draft;
        }

        public static WorkbenchDraft Open(string path)
        {
            var draft = CreateInstance<WorkbenchDraft>();
            draft.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                draft.sourcePath = path;
                draft.originalBytes = File.ReadAllBytes(path);
                draft.Read();
                return draft;
            }
            catch
            {
                DestroyImmediate(draft);
                throw;
            }
        }

        // Shared by the author document and the transient import comparison.
        // Return only exact round trips. The byte view remains read-only.
        internal static string Decode(byte[] bytes, out int codePage, out bool bom)
        {
            bom = bytes.Take(3).SequenceEqual(new byte[] { 0xef, 0xbb, 0xbf });
            foreach (int page in new[] { 65001, 936, 28591 })
            {
                try
                {
                    Encoding encoding = Strict(page);
                    int start = bom ? 3 : 0;
                    var decoded = encoding.GetString(bytes, start, bytes.Length - start);
                    if (!encoding.GetBytes(decoded).SequenceEqual(bytes.Skip(start))) continue;
                    codePage = page;
                    return decoded;
                }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
            }
            throw new InvalidDataException("源文件编码无法无损读取。");
        }

        private void Read()
        {
            var edition = ProjectStory ? WorkbenchSourceReading.Original(WorkbenchCatalog.Key(sourcePath),
                WorkbenchCatalog.Locale(sourcePath), originalBytes, out sourceProblem) : null;
            reviewedSource = edition?.ExecutionVersion;
            string text;
            if (edition == null) text = Decode(originalBytes, out codePage, out bom);
            else
            {
                text = edition.Text;
                codePage = edition.Policy == DIALOGUE.DialogueSourceEdition.Reviewed936 ? 936 : 65001;
                bom = false;
            }
            int offset = 0;
            foreach (Match newline in Regex.Matches(text, @"\r\n|\r|\n"))
            {
                AddOriginal(text.Substring(offset, newline.Index - offset), newline.Value);
                offset = newline.Index + newline.Length;
            }
            if (offset < text.Length || rows.Count == 0) AddOriginal(text.Substring(offset), "");
            defaultEnding = rows.FirstOrDefault(r => r.ending.Length > 0)?.ending ?? "\n";
        }

        private void AddOriginal(string line, string ending) =>
            rows.Add(new Row { sourceLine = rows.Count + 1, original = line, text = line, ending = ending });

        public void Edit(int index, string value, bool insertBefore = false, string spriteProof = null, string logicProof = null)
        {
            if (!insertBefore && rows[index].text == value) return;
            Change(index, value, insertBefore, true);
            if (!insertBefore)
            {
                rows[index].spriteProof = spriteProof;
                rows[index].logicProof = logicProof;
            }
        }

        // Preview works on a disposable snapshot. Never use the live Undo stack for a proposal.
        public WorkbenchDraft Candidate(int index, string value, bool insertBefore)
        {
            var candidate = Instantiate(this);
            candidate.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                candidate.Change(index, value, insertBefore, false);
                return candidate;
            }
            catch { DestroyImmediate(candidate); throw; }
        }

        private void Change(int index, string value, bool insertBefore, bool record)
        {
            if (!CanEdit) throw new InvalidOperationException(SourceProblem ?? "无法确认编码，已禁用编辑。");
            if (value == null || value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new InvalidDataException("一条指令或对白只能占一行。");
            var row = rows[index];
            if (!insertBefore && value == row.text) return;
            if (record) Undo.RegisterCompleteObjectUndo(this, insertBefore ? "插入演出指令" : "修改剧本行");
            if (insertBefore)
            {
                var indent = row.text.Substring(0, row.text.Length - row.text.TrimStart().Length);
                rows.Insert(index, new Row { original = "", text = indent + value,
                    ending = row.ending.Length > 0 ? row.ending : defaultEnding });
            }
            else
            {
                row.text = value;
                row.spriteProof = null;
                row.logicProof = null;
            }
            revision++;
            if (record) EditorUtility.SetDirty(this);
        }

        public void Revert(int index)
        {
            var row = rows[index];
            if (!row.Changed) return;
            Undo.RegisterCompleteObjectUndo(this, "还原剧本行");
            if (row.sourceLine == 0) rows.RemoveAt(index);
            else
            {
                row.text = row.original;
                row.spriteProof = null;
                row.logicProof = null;
            }
            revision++;
            EditorUtility.SetDirty(this);
        }

        internal bool SavedDraftMatches(WorkbenchScript current)
        {
            if (string.IsNullOrEmpty(recordPath) || current.Draft != this || current.Revision != revision) return false;
            try
            {
                if (!Current) return false;
                WorkbenchDraftRecord.Read(sourcePath, recordPath).Verify(WorkbenchDraftRecord.Capture(
                    sourcePath, current.Version, WorkbenchExchange.Hash(Encode()), recordEvidence, rows));
                return true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                return false;
            }
        }

        internal void MarkRecord(string path, string evidence)
        {
            recordPath = path;
            recordEvidence = evidence;
        }

        internal WorkbenchDraft PreviewRecord(WorkbenchDraftRecord record)
        {
            var rebuilt = record.Rebuild(sourcePath, WorkbenchExchange.Hash(originalBytes), rows);
            var copy = Instantiate(this);
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.rows = rebuilt;
            copy.revision++;
            return copy;
        }

        // Called only after the detached candidate and every diff page have
        // been checked against the current project. Do not restore an old revision.
        internal void RestoreRecord(WorkbenchDraftRecord record, string path, string evidence)
        {
            var rebuilt = record.Rebuild(sourcePath, WorkbenchExchange.Hash(originalBytes), rows);
            if (!CanEdit || !Current || Changed) throw new InvalidDataException("原稿或当前草稿已变化，已取消恢复。");
            Undo.RegisterCompleteObjectUndo(this, "恢复本机剧本草稿");
            rows = rebuilt;
            MarkRecord(path, evidence);
            revision++;
            EditorUtility.SetDirty(this);
        }

        // A prior valid edit must not be blamed for an unrepresentable later row.
        internal int EncodingIssue()
        {
            var codec = Strict(codePage);
            int first = -1;
            for (int i = 0; i < rows.Count; ++i)
            {
                var row = rows[i];
                if (!row.Changed) continue;
                if (first < 0) first = i;
                try
                {
                    if (codec.GetString(codec.GetBytes(row.text)) != row.text) return i;
                }
                catch (ArgumentException) { return i; }
            }
            return Math.Max(0, first);
        }

        public byte[] Encode()
        {
            if (!Changed) return (byte[])originalBytes.Clone();
            string text = string.Concat(rows.Select(r => r.text + r.ending));
            Encoding encoding = Strict(codePage);
            byte[] payload;
            try { payload = encoding.GetBytes(text); }
            catch (EncoderFallbackException)
            {
                throw new InvalidDataException("改动包含原编码无法表示的字符。请检查新增内容。");
            }
            if (encoding.GetString(payload) != text)
                throw new InvalidDataException("编码回读与草稿不一致，已取消导出。");
            return bom ? new byte[] { 0xef, 0xbb, 0xbf }.Concat(payload).ToArray() : payload;
        }

        [Serializable]
        private sealed class Conflict
        {
            public string resource, encoding, baseline, candidate;
            public int[] lines;
            public Row[] edits;
        }

        // A conflict record is evidence for a manual merge. It has no Apply path.
        public string ExportConflict()
        {
            if (!Changed || Current) throw new InvalidOperationException("请先确认原稿冲突和待保留的改动。");
            var record = new Conflict
            {
                resource = WorkbenchCatalog.Key(sourcePath), encoding = EncodingLabel,
                baseline = WorkbenchExchange.Hash(originalBytes), candidate = WorkbenchExchange.Hash(Encode()),
                lines = rows.Select((row, i) => row.Changed ? i + 1 : 0).Where(i => i != 0).ToArray(),
                edits = rows.Where(r => r.Changed).ToArray()
            };
            string folder = Directory.CreateDirectory("Library/GoldfishWorkbench/Conflicts").FullName;
            string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".json");
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(record, true));
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            if (!File.ReadAllBytes(path).SequenceEqual(bytes)) throw new IOException("冲突补丁回读失败。");
            return path;
        }

        public string Export(WorkbenchCatalog catalog)
        {
            if (SourceProblem != null) throw new InvalidDataException(SourceProblem);
            if (!Changed) throw new InvalidOperationException("尚无改动。");
            var review = new WorkbenchScript(this, catalog);
            if (review.Blocked) throw new InvalidDataException(review.Temporary?.Reason ?? "请先修复变更中的错误，再导出副本。");
            byte[] bytes = Encode();
            if (!Current) throw new IOException("源文件已变化或丢失，请先核对原稿。");
            WorkbenchSpriteReview.VerifyTracked(review);
            // A delayed scratch export must still match the same imported
            // edition and both original result addresses after a map reimport.
            if (rows.Any(r => !string.IsNullOrEmpty(r.logicProof)))
                WorkbenchReviewArchive.InspectChanges(review, false);
            string directory = Path.GetFullPath("Library/GoldfishWorkbench/Exports");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, Path.GetFileNameWithoutExtension(sourcePath) + "-" +
                Guid.NewGuid().ToString("N") + ".txt");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(bytes, 0, bytes.Length);
            if (!bytes.SequenceEqual(File.ReadAllBytes(path))) throw new IOException("导出副本校验失败。");
            lastExport = path;
            return path;
        }
    }
}
