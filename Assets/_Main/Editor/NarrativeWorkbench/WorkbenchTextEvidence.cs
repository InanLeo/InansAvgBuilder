using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // Only Core owns the accepted byte/locale combinations. A Unity observation
    // can be compared with the original but cannot promote a draft to that edition.
    internal sealed class WorkbenchSourceReading
    {
        internal readonly DialogueSourceEdition Reviewed, Observed;
        internal readonly string Problem;
        internal readonly string[] ImportedLines;

        internal static DialogueSourceEdition Original(string key, string locale, byte[] bytes, out string problem)
        {
            try
            {
                var source = DialogueSourceEdition.ReadAuthoring(key, locale, bytes, WorkbenchCatalog.AuthoringManifest);
                problem = null;
                return source;
            }
            catch (InvalidDataException)
            {
                problem = $"此版本只读 · {key}（{locale}）的资源名、语言、字节或解码结果未通过核心核验。原稿与现有草稿保留。";
                return null;
            }
        }

        internal WorkbenchSourceReading(string key, string locale, byte[] bytes, string imported)
        {
            Reviewed = Original(key, locale, bytes, out Problem);
            Observed = DialogueSourceEdition.ObserveLegacy(key, locale, bytes, imported);
            ImportedLines = WorkbenchTextEvidence.Lines(imported);
        }

        internal string Proof
        {
            get
            {
                if (Reviewed == null) throw new InvalidDataException(Problem);
                return Reviewed.ExecutionVersion + "|" + Observed.ExecutionVersion;
            }
        }

        // The request uses the logical opening key. The isolated physical key is
        // independently checked against the one-time request at handoff.
        internal static string LegacyTrial(string inventory, string key, string locale, byte[] candidate, string imported)
        {
            if (inventory?.Length != 64) throw new InvalidDataException("缺少剧本与映射核验记录。");
            var active = DialogueSourceEdition.ObserveLegacy(key, locale, candidate, imported);
            return WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(inventory + "\n" + active.ExecutionVersion));
        }
    }

    // Observe a disposable TextAsset once per edited projection, not per repaint.
    // The raw draft remains available for Undo and correction after a refusal.
    internal sealed class WorkbenchDraftReading
    {
        internal readonly string[] Lines;
        internal readonly DialogueSourceEdition Observed;
        internal readonly List<WorkbenchScript.Issue> Errors = new();
        internal string Reason => Errors.Count == 0 ? null : Errors[0].Message;

        private WorkbenchDraftReading(int index, string reason) =>
            Errors.Add(new WorkbenchScript.Issue(index, reason, true));

        internal static WorkbenchDraftReading Inspect(WorkbenchDraft draft, WorkbenchSourceReading source)
        {
            if (!draft.Changed || string.IsNullOrEmpty(draft.ReviewedSource)) return null;
            if (source?.Reviewed?.ExecutionVersion != draft.ReviewedSource)
                return new WorkbenchDraftReading(0, "当前导入版本与草稿来源不同。请刷新并核对原稿，草稿已保留。");
            try
            {
                byte[] bytes = draft.Encode();
                using var temporary = new WorkbenchPair.Asset(bytes);
                return new WorkbenchDraftReading(source, draft.Rows, bytes, temporary.Value.text);
            }
            catch (InvalidDataException error)
            {
                return new WorkbenchDraftReading(draft.EncodingIssue(), error.Message);
            }
        }

        internal WorkbenchDraftReading(WorkbenchSourceReading source, IReadOnlyList<WorkbenchDraft.Row> rows,
            byte[] bytes, string text)
        {
            var original = source.Reviewed ?? throw new InvalidDataException(source.Problem);
            Observed = DialogueSourceEdition.ObserveLegacy(original.ResourceKey, original.Locale, bytes, text);
            Lines = WorkbenchTextEvidence.Lines(text);
            if (Lines.Length != rows.Count)
            {
                Errors.Add(new WorkbenchScript.Issue(0, "草稿临时文本行数变化，无法逐行核对，请检查换行。", true));
                return;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                int prior = row.sourceLine - 1;
                if (prior < -1 || prior >= source.ImportedLines.Length)
                {
                    Errors.Add(new WorkbenchScript.Issue(i, "此行原稿位置已失效，无法比较导入文本。", true));
                    continue;
                }
                // An insertion has no inherited decoder discrepancy. A later
                // original still compares against its own physical source row.
                try
                {
                    WorkbenchTextEvidence.ValidateLine(i + 1, row.original,
                        prior < 0 ? "" : source.ImportedLines[prior], row.text, Lines[i]);
                }
                catch (InvalidDataException error)
                {
                    Errors.Add(new WorkbenchScript.Issue(i, error.Message, true));
                }
            }
        }
    }

    // Compare the two current readers. Keep the raw edition and read units
    // unchanged. No correction, import, locale switch or command execution.
    internal sealed class WorkbenchTextEvidence
    {
        private readonly WorkbenchCommandAdapter commands;
        private readonly SortedDictionary<string, Input> inputs = new(StringComparer.Ordinal);
        private sealed class Input
        {
            internal string Version, Readers, Locale;
            internal string[] Source, Imported;
            internal readonly List<int> Differences = new();
            internal int SoundKeys;
        }

        internal WorkbenchTextEvidence(WorkbenchCommandAdapter commands) => this.commands = commands;

        // FileManager.ReadConversation keeps blank lines and uses StringReader.
        internal static string[] Lines(string text)
        {
            using var reader = new StringReader(text);
            var rows = new List<string>();
            while (reader.ReadLine() is string line) rows.Add(line);
            return rows.ToArray();
        }

        internal static (int ordinal, int column, string original, string loaded) SoundDifference(
            WorkbenchCommandAdapter commands, string key, int line, string source, string imported)
        {
            foreach (var call in commands.Project(key, line, source))
            {
                var cue = new Cue(call, source);
                if (cue.Operation != "playsfx" || !cue.Supported) continue;
                string original = cue.Get<string>("key");
                if (string.IsNullOrEmpty(original)) continue;
                var next = commands.Project(key, line, imported).FirstOrDefault(c => c.Ordinal == call.Ordinal);
                var current = next == null ? null : new Cue(next, imported);
                string loaded = current is { Supported: true, Operation: "playsfx" } ? current.Get<string>("key") : null;
                if (original != loaded)
                    return (call.Ordinal, cue.Value("key").Source?.Column ?? call.Column, original, loaded);
            }
            return default;
        }

        // Map the original physical location to the current row even after an
        // insertion. A prior discrepancy is a warning, never a replacement edit.
        internal static WorkbenchSourceReading Annotate(WorkbenchScript script, TextAsset asset)
        {
            var draft = script.Draft;
            byte[] bytes = asset.bytes;
            if (!draft.Matches(bytes))
            {
                script.Issues.Add(new WorkbenchScript.Issue(0, "资源版本与原稿不符，暂停导入文本核对。请刷新并检查冲突。", false));
                return null;
            }
            string key = WorkbenchCatalog.Key(draft.SourcePath);
            var reading = string.IsNullOrEmpty(key) ? null :
                new WorkbenchSourceReading(key, WorkbenchCatalog.Locale(draft.SourcePath), bytes, asset.text);
            var view = reading?.ImportedLines ?? Lines(asset.text);
            bool Resolves(string name) => script.Catalog.AssetPath<AudioClip>(WorkbenchCatalog.AudioRoot("playsfx"), name) != null;
            foreach (var beat in script.Beats)
            {
                int line = beat.Row.sourceLine;
                if (line == 0) continue;
                if (line > view.Length)
                {
                    script.Issues.Add(new WorkbenchScript.Issue(beat.Index, "缺少对应的 Unity 导入行。请检查编码和导入版本。", false));
                    break;
                }
                if (beat.Row.original != view[line - 1])
                    script.Issues.Add(Describe(script.Catalog.Commands, key, draft.EncodingLabel, beat, view[line - 1], Resolves));
            }
            return reading;
        }

        internal static WorkbenchScript.Issue Describe(WorkbenchCommandAdapter commands, string key,
            string codec, Beat beat, string imported, Func<string, bool> resolves)
        {
            var row = beat.Row;
            var sound = SoundDifference(commands, key, row.sourceLine, row.original, imported);
            string message = $"原稿第 {row.sourceLine} 行 · {codec} 与 Unity 导入文本不同。";
            if (sound.ordinal > 0)
            {
                bool found = !string.IsNullOrEmpty(sound.loaded) && resolves(sound.loaded);
                message += $"原指令 {sound.ordinal} 第 {sound.column} 列 · 音效名“{sound.original}”导入为“{sound.loaded ?? "无法解析"}”。" +
                    (found ? "请核对播放目标。" : "导入后的音效名未匹配资源。");
            }
            else
            {
                var gap = Gap(row.original, imported);
                string First(string text) => text.Length == 0 ? "空" : $"U+{(int)text[0]:X4}";
                message += $"首处差异在第 {gap.head.Length + 1} 列（{First(gap.source)} → {First(gap.view)}）。游戏读取导入文本。";
            }
            // An original ordinal is not necessarily a current one after editing.
            return new WorkbenchScript.Issue(beat.Index, message, false, row.Changed ? 0 : sound.ordinal);
        }

        // The inventory supplies both views of the very same TextAsset. No
        // persistent cache and no second resource lookup during confirmation.
        internal void Capture(WorkbenchSourceReading reading)
        {
            var key = reading.Observed.ResourceKey;
            var entry = new Input
            {
                Readers = reading.Proof,
                Locale = reading.Observed.Locale,
                Version = reading.Reviewed.RawVersion,
                Source = Lines(reading.Reviewed.Text),
                Imported = reading.ImportedLines
            };
            if (entry.Source.Length != entry.Imported.Length || inputs.ContainsKey(key))
                throw new InvalidDataException($"无法核验原稿编码或导入行号 · {key}");
            for (int i = 0; i < entry.Source.Length; ++i)
            {
                if (entry.Source[i] == entry.Imported[i]) continue;
                entry.Differences.Add(i + 1);
                if (SoundDifference(commands, key, i + 1, entry.Source[i], entry.Imported[i]).ordinal > 0)
                    ++entry.SoundKeys;
            }
            inputs.Add(key, entry);
        }

        // A legacy mismatch may survive an edit entirely to one side of it.
        // Preserve both differing spans and an unchanged anchor on the other
        // side. Reject moved, expanded, newly introduced or ambiguous spans.
        private static (string head, string source, string view, string tail) Gap(string source, string view)
        {
            int start = 0, end = 0, count = Math.Min(source.Length, view.Length);
            while (start < count && source[start] == view[start]) ++start;
            while (start + end < count && source[source.Length - end - 1] == view[view.Length - end - 1]) ++end;
            return (source.Substring(0, start), source.Substring(start, source.Length - start - end),
                view.Substring(start, view.Length - start - end), source.Substring(source.Length - end));
        }

        internal static void ValidateLine(int line, string source, string imported, string draft, string projected)
        {
            if (draft == source)
            {
                if (projected != imported) throw new InvalidDataException($"第 {line} 行未编辑，但导入文本发生了变化。");
                return;
            }
            if (draft == projected) return;
            var before = Gap(source, imported);
            var after = Gap(draft, projected);
            if (source == imported || before.source != after.source || before.view != after.view ||
                (before.head != after.head && before.tail != after.tail))
                throw new InvalidDataException($"第 {line} 行 · 本次编辑新增或改变了 Unity 解码差异。请核对正文与指令参数，草稿保留。");
        }

        private static string TextHash(string text) => WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(text));

        internal (string notice, string proof) Review(string key, string version, IReadOnlyList<WorkbenchDraft.Row> rows,
            byte[] encoded, string projectedText)
        {
            if (inputs.Count != 9 || !inputs.TryGetValue(key, out var active) || version != active.Version)
                throw new InvalidDataException("导入文本不属于当前剧本版本，或缺少其他章节。请重新核验。");
            var projected = Lines(projectedText);
            if (rows.Count != active.Source.Length || rows.Count != projected.Length)
                throw new InvalidDataException("候选导入文本行数不符，无法核对各项改动。");
            for (int i = 0; i < rows.Count; ++i)
            {
                if (rows[i].sourceLine != i + 1 || rows[i].original != active.Source[i])
                    throw new InvalidDataException($"第 {i + 1} 行的原稿归属发生了变化。");
                ValidateLine(i + 1, active.Source[i], active.Imported[i], rows[i].text, projected[i]);
            }
            string proof = string.Join("\n", inputs.Select(p => p.Key + "|" + p.Value.Version + "|" + p.Value.Readers));
            int count = inputs.Values.Sum(v => v.Differences.Count);
            string notice = "";
            if (count > 0)
            {
                notice = $"原稿导入差异 · 共 {count} 行，涉及 {inputs.Values.Sum(v => v.SoundKeys)} 行音效名。";
                if (active.Differences.Count > 0)
                    notice += "本稿第 " + string.Join("、", active.Differences) + " 行。";
                notice += "请查看各剧本“问题”页。映射校验不保证游戏文字或音效一致。\n";
            }
            return (notice, WorkbenchSourceReading.LegacyTrial(TextHash(proof), key, active.Locale, encoded, projectedText));
        }
    }
}
