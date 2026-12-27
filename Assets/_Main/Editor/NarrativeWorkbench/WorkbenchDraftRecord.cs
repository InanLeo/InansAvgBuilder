using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Row = Goldfish.Narrative.Editor.WorkbenchDraft.Row;

namespace Goldfish.Narrative.Editor
{
    // Local, reversible row replacements only. There is no approval bit, ticket,
    // mutable "current" pointer, resource import, or destination inside Assets.
    internal sealed class WorkbenchDraftRecord
    {
        private const string Schema = "GFD1";
        private const int Limit = 4 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private readonly byte[] contents;
        private readonly string document;
        internal readonly string Id;
        // A private copy keeps a self-contained reconstruction record. It is
        // never installed as a saved draft or trusted without re-projection.
        internal byte[] ForCopy() => (byte[])contents.Clone();
        internal static WorkbenchDraftRecord FromCopy(string sourcePath, byte[] bytes) =>
            new(sourcePath, (byte[])bytes.Clone());

        internal string ShortId => Id.Substring(0, 12);

        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        private static string Digest(string value) => WorkbenchExchange.Hash(Utf8.GetBytes(value));
        private static string Pack(string value) => Convert.ToBase64String(Utf8.GetBytes(value ?? ""));

        private static string Unpack(string field)
        {
            try
            {
                string value = Utf8.GetString(Convert.FromBase64String(field));
                Require(Pack(value) == field && value.IndexOf('\0') < 0, "草稿字段无效。");
                return value;
            }
            catch (Exception e) when (e is FormatException or DecoderFallbackException)
            {
                throw new InvalidDataException("草稿字段损坏，请选择其他版本。", e);
            }
        }

        private WorkbenchDraftRecord(string sourcePath, byte[] bytes)
        {
            Require(bytes.Length > 0 && bytes.Length <= Limit, "草稿文件为空或超过 4 MB。");
            document = Digest(sourcePath);
            Id = WorkbenchExchange.Hash(bytes);
            contents = bytes;
        }

        internal static WorkbenchDraftRecord Capture(string sourcePath, string source, string candidate,
            string evidence, IReadOnlyList<Row> rows)
        {
            var text = new StringBuilder(string.Join("|", Schema, Digest(sourcePath), source, candidate, evidence));
            int edits = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                Require(row.sourceLine == i + 1, "本机草稿不支持增删行或调整行序，请另行导出副本。");
                if (!row.Changed) continue;
                text.Append('\n').Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append('|')
                    .Append(Pack(row.original)).Append('|').Append(Pack(row.text)).Append('|')
                    .Append(Pack(row.spriteProof)).Append('|').Append(Pack(row.logicProof));
                edits++;
            }
            Require(edits > 0 && candidate != source, "未发现可保存的草稿差异。");
            return new WorkbenchDraftRecord(sourcePath, Utf8.GetBytes(text.ToString()));
        }

        internal static WorkbenchDraftRecord Capture(WorkbenchScript script, WorkbenchDifference compared) =>
            Capture(script.Draft.SourcePath, script.Version, WorkbenchExchange.Hash(script.Draft.Encode()),
                compared.Evidence, script.Draft.Rows);

        // Never trust the stored typed proof. The caller must re-run InspectChanges
        // on these rows and compare a complete re-encoding before offering or applying them.
        internal List<Row> Rebuild(string sourcePath, string source, IReadOnlyList<Row> clean)
        {
            string[] lines;
            try { lines = Utf8.GetString(contents).Split('\n'); }
            catch (DecoderFallbackException e) { throw new InvalidDataException("草稿文件编码无效。", e); }
            var header = lines[0].Split('|');
            Require(header.Length == 5 && header[0] == Schema && header[1] == Digest(sourcePath) &&
                header[2] == source && header[3] != source && lines.Length > 1 && lines.Length <= clean.Count + 1,
                "草稿所属剧本、语言、原稿版本或格式不符，请检查当前剧本。");
            var result = new List<Row>(clean.Count);
            foreach (var row in clean)
            {
                Require(!row.Changed && row.sourceLine == result.Count + 1,
                    "请先保存或撤销当前改动，再从未改动的原稿恢复。");
                result.Add(new Row { sourceLine = row.sourceLine, original = row.original,
                    text = row.original, ending = row.ending });
            }
            int previous = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                var fields = lines[i].Split('|');
                bool valid = int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int line);
                Require(fields.Length == 5 && valid && line > previous && line <= result.Count,
                    "草稿行号重复、乱序或超出原稿范围。");
                Row row = result[line - 1];
                string after = Unpack(fields[2]);
                Require(Unpack(fields[1]) == row.original && after != row.original &&
                    after.IndexOfAny(new[] { '\r', '\n' }) < 0, $"第 {line} 行原文或改动无法核实。");
                row.text = after;
                row.spriteProof = fields[3] == "" ? null : Unpack(fields[3]);
                row.logicProof = fields[4] == "" ? null : Unpack(fields[4]);
                previous = line;
            }
            return result;
        }

        internal void Verify(WorkbenchDraftRecord current) =>
            Require(current != null && contents.SequenceEqual(current.contents),
                "剧本、差异、导入资源、片段映射或执行版本已改变，不能沿用本机草稿。");

        private static void Plain(string path)
        {
            Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0,
                "草稿目录或文件含有链接，已停止操作。");
        }

#if GOLDFISH_DIRECTOR_ENGLISH
        internal static WorkbenchDraftRecord FromAuthor(string author, string source, string expected)
        {
            Require(WorkbenchExchange.IsReceiver && expected?.Length == 64 && expected.All(Uri.IsHexDigit),
                "中文草稿编号无效。");
            foreach (var part in new[] { "Library", "GoldfishWorkbench", "Drafts", Digest(source) })
            {
                author = Path.Combine(author, part);
                Plain(author);
            }
            var record = new WorkbenchDraftRecord(source,
                WorkbenchLocaleJournal.Read(Path.Combine(author, expected + ".gfdraft"), Limit));
            Require(record.Id == expected, "中文草稿版本不符。");
            return record;
        }
#endif

        private static string Folder(string key, bool create)
        {
            string folder = Path.GetFullPath("Library");
            foreach (var part in new[] { "", "GoldfishWorkbench", "Drafts", key })
            {
                folder = Path.Combine(folder, part);
                if (create && part.Length != 0) Directory.CreateDirectory(folder);
                Require(Directory.Exists(folder), "当前剧本没有本机草稿。");
                Plain(folder);
            }
            return Path.GetFullPath(folder);
        }

        internal static string Location(string sourcePath) => Folder(Digest(sourcePath), false);

        internal static WorkbenchDraftRecord Read(string sourcePath, string path)
        {
            string full = Path.GetFullPath(path);
            Require(Path.GetDirectoryName(full) == Location(sourcePath) &&
                Path.GetExtension(full) == ".gfdraft" && File.Exists(full),
                "请从当前剧本的本机草稿目录选择已保存的版本。");
            Plain(full);
            using var file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
            Require(file.Length > 0 && file.Length <= Limit, "草稿文件为空或超过 4 MB。");
            using var reader = new BinaryReader(file);
            var record = new WorkbenchDraftRecord(sourcePath, reader.ReadBytes((int)file.Length));
            Require(Path.GetFileNameWithoutExtension(full) == record.Id && record.contents.Length == file.Length,
                "本机草稿内容已变化或文件名不符，请保留原文件并检查版本。");
            return record;
        }

        internal string Save(string sourcePath, Action validate)
        {
            Require(document == Digest(sourcePath), "当前剧本已改变。");
            string path = Path.Combine(Folder(document, true), Id + ".gfdraft");
            if (File.Exists(path))
            {
                Verify(Read(sourcePath, path));
                validate();
                Verify(Read(sourcePath, path));
                return path;
            }
            string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".pending");
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(contents, 0, contents.Length);
                file.Flush(true);
            }
            bool Owned()
            {
                Require(Folder(document, false) == Path.GetDirectoryName(temp), "草稿目录已改变。");
                Plain(temp);
                return new FileInfo(temp).Length == contents.Length && File.ReadAllBytes(temp).SequenceEqual(contents);
            }
            try
            {
                validate();
                Require(Owned(), "本机草稿回读失败，未完成保存。");
                File.Move(temp, path);
            }
            finally
            {
                // A stale preflight may only retire its own still-identical staging file.
                if (File.Exists(temp) && Owned()) File.Delete(temp);
            }
            Verify(Read(sourcePath, path));
            return path;
        }
    }
}