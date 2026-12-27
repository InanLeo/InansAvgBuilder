using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // The Unity CSV importer can clear cells or create keys. Only the two editable
    // text columns reach our proposal. Every other field is checked against the
    // immutable export, including the textual revision tokens. No numeric IDs.
    internal sealed class WorkbenchLocaleCsv
    {
        private static readonly string[] Header =
            { "Key", "中文", "English", "说话人", "状态", "原文版本", "译文版本", "章节", "备注", "批次" };
        private static readonly UTF8Encoding Utf8 = new(true, true);
        private static readonly int[] Fixed = { 0, 1, 3, 4, 5, 6, 7 };
        private const string Prefix = "gf.csv.";
        internal const int ByteLimit = 4 * 1024 * 1024;
        internal readonly byte[] Baseline, Handoff;
        internal readonly string Batch;

        internal WorkbenchLocaleCsv(WorkbenchLocaleSet set, bool incremental)
        {
            set.Validate();
            var rows = set.rows.Where(r => !incremental || !r.Approved)
                .Select(r => new[] { r.key, r.Chinese, r.English, set.Chapter ? r.speaker : "Yuri", r.Status, r.sourceVersion,
                    r.targetVersion, set.Chapter ? $"{set.document} · 原第 {r.originalLine} 行" : "Yuri event DEMO", r.note, "" }).ToArray();
            Require(rows.Length > 0, "译文均已核对，没有需要交翻的内容。");
            Baseline = Encode(rows);
            Batch = Prefix + WorkbenchExchange.Hash(Baseline);
            foreach (var row in rows) row[9] = Batch;
            Handoff = Encode(rows);
            Require(Handoff.Length <= ByteLimit, "翻译表过大，已停止导出。");
        }

        private static bool Risk(string text) => text.TrimStart() is { Length: > 0 } trimmed &&
            "=+-@".IndexOf(trimmed[0]) >= 0;

        internal static byte[] Encode(IEnumerable<string[]> rows)
        {
            string Cell(string value)
            {
                if (Risk(value) || value.StartsWith("'", StringComparison.Ordinal)) value = "'" + value;
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            string Line(string[] row) => string.Join(",", row.Select(Cell)) + "\r\n";
            return Utf8.GetPreamble().Concat(Utf8.GetBytes(Line(Header) + string.Concat(rows.Select(Line)))).ToArray();
        }

        // A quoted delimiter, doubled quote or Excel's optional unquoted field
        // must survive parsing. This slice deliberately rejects multiline text.
        internal static string[][] Parse(byte[] bytes)
        {
            Require(bytes != null && bytes.Length <= ByteLimit && bytes.Take(3).SequenceEqual(Utf8.GetPreamble()),
                "请用带字节顺序标记的 UTF-8 CSV，文件不能超过 4 MB。");
            string text;
            try { text = Utf8.GetString(bytes, 3, bytes.Length - 3); }
            catch (DecoderFallbackException) { throw new InvalidDataException("翻译表不是有效的 UTF-8。"); }
            var records = new List<string[]>();
            var record = new List<string>();
            var field = new StringBuilder();
            bool quoted = false, closed = false;
            for (int i = 0; i <= text.Length; i++)
            {
                char c = i == text.Length ? '\n' : text[i];
                if (quoted)
                {
                    Require(!char.IsControl(c), "本次试点不支持换行正文或未闭合的引号。");
                    if (c != '"') field.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else { quoted = false; closed = true; }
                    continue;
                }
                if (c == ',' || c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    if (record.Count == 0 && field.Length == 0 && !closed && c != ',') continue;
                    string value = field.ToString();
                    if (value.StartsWith("'", StringComparison.Ordinal) &&
                        (Risk(value.Substring(1)) || value.StartsWith("''", StringComparison.Ordinal))) value = value.Substring(1);
                    record.Add(value);
                    field.Clear();
                    closed = false;
                    Require(record.Count <= Header.Length, "列数过多，请检查逗号和引号。");
                    if (c == ',') continue;
                    Require(record.Count == Header.Length && records.Count <= WorkbenchLocaleChapter.Limit, "列不完整或超过章节交翻行数。");
                    records.Add(record.ToArray());
                    record.Clear();
                    continue;
                }
                Require(!closed && !char.IsControl(c) && (c != '"' || field.Length == 0), "翻译表含有损坏的单元格。");
                if (c == '"') quoted = true;
                else field.Append(c);
            }
            Require(records.Count > 1 && records[0].SequenceEqual(Header), "请保留导出表的全部表头和列顺序。");
            return records.Skip(1).ToArray();
        }

        // The review list is shared. Original English can only fill an empty cell.
        // An external CSV retains its existing per-row conflict and override rules.
        internal enum Origin { Return, Empty, Retained, Unbound, Protected, Excluded, EnglishOnly }

        internal sealed class Incoming
        {
            internal string Key, Reason, Original, Current, Prior, Local, Returned, Note, PriorNote, LocalNote;
            internal int Index = -1;
            internal int SourceLine, EnglishLine;
            internal string Unit, EnglishSource;
            internal Origin Kind;
            internal bool Valid, Conflict, Selected;
        }

        // A manuscript citation is editorial provenance only. It never fills a
        // runtime destination, read mapping, rehearsal field or approval.
        internal sealed class Passage
        {
            internal readonly int Line;
            internal readonly string Speaker, Raw, Body, Unit, Lead, Context, Block;

            internal Passage(int line, string speaker, string raw, string body, string unit,
                string lead, string context, string block)
            {
                Line = line;
                Speaker = speaker;
                Raw = raw;
                Body = body;
                Unit = unit;
                Lead = lead;
                Context = context;
                Block = block;
            }
        }

        internal sealed class Association
        {
            internal readonly int Index;
            internal readonly string Key, Origin, Note, Local, Reason, Block;
            internal readonly Passage Chinese, Suggested;
            internal readonly IReadOnlyList<Passage> Choices;
            internal readonly bool GroupSafe;
            internal Passage English { get; private set; }
            internal bool Selected;
            internal bool Eligible => Block == null && English?.Block == null && English != null && Choices.Contains(English);

            internal Association(int index, WorkbenchLocaleSet.Row row, Passage chinese,
                Passage suggested, Passage[] choices, string reason, string block, bool groupSafe)
            {
                Index = index;
                Key = row.key;
                Origin = row.from;
                Local = row.English;
                Note = row.note;
                Chinese = chinese;
                English = Suggested = suggested;
                Choices = Array.AsReadOnly(choices);
                Reason = reason;
                Block = block;
                GroupSafe = groupSafe;
            }

            internal void Choose(Passage next)
            {
                Require(Block == null && (next == Suggested || Choices.Contains(next)),
                    "请从当前版本同一说话人的可用英文正文中选择。");
                English = next;
                Selected = false;
            }
        }

        internal sealed class Review
        {
            internal readonly List<Incoming> Rows = new();
            private readonly WorkbenchLocaleSet previous;
            private readonly IWorkbenchLocaleSource source;
            internal readonly Action VerifyOriginal;
            internal bool FromEnglish => VerifyOriginal != null;
            private readonly Dictionary<Incoming, (int index, string key, int line, string owner, string text)> witnessed;

            internal readonly Association[] Groups;
            private (Association row, Passage selected)[] confirmed;
            internal bool Confirming => confirmed != null;

            internal Review(IWorkbenchLocaleSource source, WorkbenchLocaleSet current, Association[] groups, Action verify)
            {
                source.ValidateTable(current);
                this.source = source;
                previous = current.Copy();
                VerifyOriginal = verify ?? throw new ArgumentNullException(nameof(verify));
                Groups = groups;
                Require(groups.Length > 0 && groups.All(r => r.Index >= 0 && r.Index < previous.rows.Length &&
                    previous.rows[r.Index].key == r.Key && previous.rows[r.Index].from == r.Origin && !r.Selected) &&
                    groups.Select(r => r.Key).Distinct().Count() == groups.Length,
                    "没有可对照的条目，或中文来源不唯一。");
            }

            internal void SelectGroup(Association[] page)
            {
                Require(!Confirming && page.Length <= 8 && page.All(r => Groups.Contains(r)), "当前分组已变化。");
                var used = new HashSet<string>(Groups.Where(r => r.Selected).Select(r => r.English.Unit));
                foreach (var row in page)
                    if (row.Eligible && row.GroupSafe && row.English == row.Suggested && used.Add(row.English.Unit))
                        row.Selected = true;
            }

            private (Association row, Passage selected)[] Selection()
            {
                var selection = Groups.Where(r => r.Selected).Select(r => (row: r, selected: r.English)).ToArray();
                Require(selection.Length > 0, "请先勾选已人工核对的正文。");
                var used = new HashSet<string>(previous.rows.Where(r => !string.IsNullOrEmpty(r.referenceUnit))
                    .Select(r => r.referenceUnit));
                foreach (var (row, selected) in selection)
                {
                    var target = previous.rows[row.Index];
                    Require(row.Eligible && row.Chinese.Speaker == selected.Speaker && target.speaker == selected.Speaker &&
                        target.key == row.Key && target.from == row.Origin && target.Chinese == row.Chinese.Body &&
                        target.note == row.Note && target.English == "" && target.to == "" &&
                        string.IsNullOrEmpty(target.referenceUnit) && selected.Unit?.StartsWith("en:", StringComparison.Ordinal) == true,
                        $"中文第 {row.Chinese.Line} 行不符合引用条件。请重新核对。");
                    Require(used.Add(selected.Unit), $"英文第 {selected.Line} 行已被选用。请取消重复项或改配后再核对。");
                    source.ValidateTranslation(row.Index, selected.Body);
                }
                return selection;
            }

            internal void PreviewSelection()
            {
                VerifyOriginal();
                confirmed = Selection();
            }

            internal void ResumeSelection() => confirmed = null;

            private void ApplySelection(WorkbenchLocaleSet copy)
            {
                Require(confirmed != null && confirmed.SequenceEqual(Selection()), "勾选项已变化，请返回重新核对。");
                foreach (var (row, selected) in confirmed)
                {
                    var target = copy.rows[row.Index];
                    target.Translate(selected.Body, target.note, false);
                    target.referenceUnit = selected.Unit;
                }
                source.ValidateTable(copy);
            }

            internal Review(IWorkbenchLocaleSource source, WorkbenchLocaleSet current,
                IEnumerable<Incoming> entries, Action verify)
            {
                source.ValidateTable(current);
                this.source = source;
                previous = current.Copy();
                VerifyOriginal = verify ?? throw new ArgumentNullException(nameof(verify));
                Rows.AddRange(entries.OrderBy(r => r.Kind).ThenBy(r => r.SourceLine).ThenBy(r => r.EnglishLine));
                var eligible = Rows.Where(r => r.Valid).ToArray();
                Require(Rows.Count > 0 && eligible.All(r => r.Kind == Origin.Empty && r.Index >= 0 &&
                    r.Index < previous.rows.Length && previous.rows[r.Index].key == r.Key &&
                    previous.rows[r.Index].English == "" && r.EnglishLine > 0 && !string.IsNullOrEmpty(r.Unit)) &&
                    eligible.Select(r => r.Key).Distinct().Count() == eligible.Length &&
                    eligible.Select(r => r.Unit).Distinct().Count() == eligible.Length &&
                    eligible.Select(r => r.EnglishLine).Distinct().Count() == eligible.Length,
                    "旧英文稿缺少唯一的正文归属，请检查映射。");
                witnessed = eligible.ToDictionary(r => r, r => (r.Index, r.Key, r.EnglishLine, r.Unit, r.Returned));
            }

            internal Review(IWorkbenchLocaleSource source, WorkbenchLocaleSet current, byte[] bytes, Func<string, byte[]> receipt)
            {
                source.ValidateTable(current);
                this.source = source;
                previous = current.Copy();
                var records = Parse(bytes);
                string id = records[0][9];
                Require(id.Length == Prefix.Length + 64 && id.StartsWith(Prefix, StringComparison.Ordinal) &&
                    id.Skip(Prefix.Length).All(Uri.IsHexDigit) && records.All(r => r[9] == id), "批次缺失或混合了不同的交翻表。");
                byte[] baseline = receipt(id);
                Require(baseline != null && id == Prefix + WorkbenchExchange.Hash(baseline), "本机导出依据缺失或已改变。");
                var originals = Parse(baseline).ToDictionary(r => r[0], StringComparer.Ordinal);
                foreach (var line in records)
                {
                    var item = new Incoming { Key = line[0], Returned = line[2], Note = line[8] };
                    Rows.Add(item);
                    int i = item.Index = Array.FindIndex(current.rows, r => r.key == item.Key);
                    if (records.Count(r => r[0] == item.Key) != 1)
                    {
                        item.Reason = "重复标识 · 拒绝全部同名行";
                        continue;
                    }
                    if (i < 0 || !originals.TryGetValue(item.Key, out var sent))
                    {
                        item.Reason = "标识不属于本次交翻 · 不会新增";
                        continue;
                    }
                    var row = current.rows[i];
                    item.Original = sent[1];
                    item.Current = row.Chinese;
                    item.Prior = sent[2];
                    item.Local = row.English;
                    item.PriorNote = sent[8];
                    item.LocalNote = row.note;
                    if (Fixed.Any(col => line[col] != sent[col])) { item.Reason = "只读列已修改"; continue; }
                    if (string.IsNullOrWhiteSpace(item.Returned)) { item.Reason = "空白译文 · 保留当前"; continue; }
                    if (item.Returned == item.Local && item.Note == row.note) { item.Reason = "译文和备注相同"; continue; }
                    if (item.Returned == item.Prior && item.Note == sent[8]) { item.Reason = "回传未改动 · 保留当前"; continue; }
                    try
                    {
                        source.ValidateTranslation(i, item.Returned);
                        Require(WorkbenchLocaleSet.ValidNote(item.Note), "备注过长或含有控制符。");
                    }
                    catch (InvalidDataException e) { item.Reason = e.Message; continue; }
                    bool changed = row.sourceVersion != sent[5] || row.Chinese != sent[1];
                    bool competing = row.targetVersion != sent[6] || row.English != sent[2] || row.note != sent[8];
                    item.Valid = true;
                    item.Conflict = changed || competing;
                    item.Selected = !item.Conflict;
                    item.Reason = (changed ? "原文已更新 · " : "") + (competing ? "译文或备注另有修改 · " : "") +
                        (item.Conflict ? "默认保留当前" : "可导入 · 待核对");
                }
            }

            internal WorkbenchLocaleSet Merge()
            {
                VerifyOriginal?.Invoke();
                var copy = previous.Copy();
                if (Groups != null) { ApplySelection(copy); return copy; }
                bool any = false;
                foreach (var item in Rows.Where(r => r.Selected))
                {
                    Require(item.Valid && item.Index >= 0 && item.Index < copy.rows.Length &&
                        copy.rows[item.Index].key == item.Key, "所选条目未通过核对。");
                    var target = copy.rows[item.Index];
                    if (FromEnglish)
                        Require(witnessed.TryGetValue(item, out var bound) && target.English == "" &&
                            bound == (item.Index, item.Key, item.EnglishLine, item.Unit, item.Returned) &&
                            target.note == item.Note, "所选英文候选、原稿归属或已有译文已改变。");
                    target.Translate(item.Returned, item.Note, false);
                    any = true;
                }
                Require(any, "没有勾选可导入的译文。");
                source.ValidateTable(copy);
                return copy;
            }
        }
    }
}
