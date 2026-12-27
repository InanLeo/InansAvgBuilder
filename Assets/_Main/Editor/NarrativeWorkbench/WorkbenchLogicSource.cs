using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using DIALOGUE.LogicalLines;

namespace Goldfish.Narrative.Editor
{
    // A short-lived source view, never a runtime variable store. Every edit
    // goes through Core twice: at proposal time and on replay from the original.
    internal sealed class WorkbenchLogicSource
    {
        private readonly DialogueSourceEdition edition;
        private readonly string[] original, rows;
        private readonly string identity;
        private readonly Dictionary<int, LogicProjection> headers = new();

        private WorkbenchLogicSource(WorkbenchSourceReading reading, IEnumerable<WorkbenchDraft.Row> lines)
        {
            edition = reading.Reviewed;
            original = lines.Select(l => l.original).ToArray();
            rows = lines.Select(l => l.text).ToArray();
            identity = string.Join("\n", edition.ResourceKey, edition.Locale, edition.Policy,
                edition.RawVersion, reading.Proof);
        }

        internal static WorkbenchLogicSource Open(WorkbenchSourceReading reading, IReadOnlyList<WorkbenchDraft.Row> lines)
        {
            var source = reading?.Reviewed;
            if (source == null || source.ResourceKey != WorkbenchBranchReview.Resource || source.Locale != "zh-Hans" ||
                reading.Observed.RawVersion != source.RawVersion || !reading.ImportedLines.SequenceEqual(lines.Select(l => l.original)) ||
                lines.Where((l, i) => l.sourceLine != i + 1).Any() ||
                string.Concat(lines.Select(l => l.original + l.ending)) != source.Text) return null;
            return new WorkbenchLogicSource(reading, lines);
        }

        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        private static string Digest(string value) => WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(value));

        private LogicProjection Read(IReadOnlyList<string> input, int header) =>
            WorkbenchCommandAdapter.ProjectLogic(edition, input, header);

        internal LogicProjection Project(Beat beat, WorkbenchFlow flow)
        {
            if (!WorkbenchLogic.Locked(beat.Kind) || beat.Kind is BeatKind.Block or BeatKind.Else) return null;
            int header = beat.Index + 1;
            if (beat.Kind == BeatKind.Option)
            {
                var owner = flow.Containing(beat.Index);
                if (owner == null || !owner.Choice) return null;
                header = owner.Header + 1;
            }
            if (!headers.TryGetValue(header, out var p)) headers.Add(header, p = Read(rows, header));
            return p;
        }

        internal string InputKey(int line, int header, int revision) =>
            Digest($"{identity}\n{line}\n{header}\n{revision}\n" + string.Join("\n", rows));

        internal static LogicField[] Fields(LogicProjection p, int line) =>
            p?.Fields.Where(f => f.Line == line).ToArray() ?? Array.Empty<LogicField>();

        private string Stamp(int line, int header, string row) =>
            row == original[line - 1] ? null : Digest($"{identity}\n{header}\n{line}\n{row}");

        // Multiple controls in one row are one Undo transaction. Each successive
        // offset comes from a fresh projection, never from local string math.
        private string Rewrite(LogicProjection bound, int line, IReadOnlyList<string> values, string[] input)
        {
            Require(bound != null && bound.Diagnostic == null, Problem(bound?.Diagnostic));
            int header = bound.HeaderLine;
            var fields = Fields(bound, line);
            Require(fields.Length > 0 && values?.Count == fields.Length, "逻辑字段数量已变化，请重新选择该行。");
            var work = (string[])input.Clone();
            var snapshot = bound;
            bool changed = false;
            for (int n = 0; n < fields.Length; ++n)
            {
                if (values[n] == fields[n].Raw) continue;
                var active = Fields(snapshot, line);
                Require(active.Length == fields.Length && active[n].Role == fields[n].Role &&
                    active[n].Kind == fields[n].Kind && active[n].Raw == fields[n].Raw, "逻辑字段原文不符。");
                var current = Read(work, header);
                if (!snapshot.TryRewrite(active[n], values[n], current, out string replacement, out string problem))
                    throw new InvalidDataException($"第 {line} 行第 {fields[n].Column} 列 · {Problem(problem)}");
                work[line - 1] = replacement;
                snapshot = Read(work, header);
                changed = true;
            }
            Require(changed, "没有可应用的逻辑字段改动。");
            return work[line - 1];
        }

        internal (string row, string proof) Prepare(LogicProjection captured, int line, int revision,
            string key, IReadOnlyList<string> values)
        {
            Require(captured != null && line >= 1 && line <= rows.Length &&
                key == InputKey(line, captured.HeaderLine, revision), Problem("stale-source"));
            string row = Rewrite(captured, line, values, rows);
            return (row, Stamp(line, captured.HeaderLine, row));
        }

        // Compare field-by-field to the reviewed source. A valid new line of
        // script alone is insufficient proof that the typed control produced it.
        internal string Verify(Beat beat, WorkbenchFlow flow)
        {
            int line = beat.Index + 1;
            var after = Project(beat, flow);
            Require(after != null && after.Diagnostic == null && beat.Row.sourceLine == line &&
                rows[line - 1] == beat.Text && original[line - 1] == beat.Row.original &&
                !string.IsNullOrEmpty(beat.Row.logicProof) &&
                beat.Row.logicProof == Stamp(line, after.HeaderLine, beat.Text), "缺少当前原稿、行号或逻辑字段的编辑依据。");
            var before = Read(original, after.HeaderLine);
            var old = Fields(before, line);
            var next = Fields(after, line);
            Require(before.Kind == after.Kind && before.Diagnostic == null && old.Length == next.Length &&
                before.Parents.SequenceEqual(after.Parents) && before.AfterBlockLine == after.AfterBlockLine &&
                before.ReturnLine == after.ReturnLine && before.NextNonBlankLine == after.NextNonBlankLine &&
                before.Arms.Count == after.Arms.Count && before.Arms.Zip(after.Arms, (a, b) =>
                    a.Index == b.Index && a.Branch == b.Branch && a.MarkerLine == b.MarkerLine &&
                    a.Lines.SequenceEqual(b.Lines)).All(v => v), "分支顺序、所属区块或返回位置发生了变化。");
            string replay = Rewrite(before, line, next.Select(t => t.Raw).ToArray(), original);
            Require(replay == beat.Text, "逻辑字段之外的原稿文字或缩进发生变化。");
            var changes = new List<string>();
            for (int i = 0; i < old.Length; i++)
            {
                Require(old[i].Role == next[i].Role && old[i].Kind == next[i].Kind, "逻辑字段的类型发生了变化。");
                if (old[i].Raw != next[i].Raw)
                    changes.Add($"{Name(old[i], before)} · 原第 {old[i].Column} 列（{old[i].Length} 个 UTF-16 单元）  " +
                        $"{old[i].Raw} → {next[i].Raw}");
            }
            return string.Join("\n", changes) + "\n" + Location(after);
        }

        internal static string Location(LogicProjection p)
        {
            string parents = string.Concat(p.Parents.Select(a => $"第 {a.HeaderLine} 行 · " +
                (a.Branch == LogicBranch.Choice ? $"选项 {a.Index + 1}" : a.Branch == LogicBranch.If ? "成立区" : "否则区") + "  →  "));
            string resume = p.ReturnLine.HasValue ? $"第 {p.ReturnLine} 行" : "末尾";
            return $"{parents}区块起点第 {p.HeaderLine} 行 · 返回{resume}" +
                (p.NextNonBlankLine.HasValue ? $" · 下一非空行 {p.NextNonBlankLine}" : "");
        }

        internal static string Name(LogicField f, LogicProjection p) => f.Role switch
        {
            LogicRole.Prompt => p.Kind == LogicKind.Input ? "输入提示" : "选择提示",
            LogicRole.Label => $"选项 {p.Arms.Single(a => a.Label == f).Index + 1} 文字",
            LogicRole.Operator => p.Kind == LogicKind.Condition ? "条件运算符" : "赋值方式",
            LogicRole.Target => "目标变量", LogicRole.Left => "条件左项", LogicRole.Right => "条件右项",
            LogicRole.Value => "赋值内容", LogicRole.Reference => "变量引用", _ => "原表达式"
        };

        internal static string Problem(string code) => code switch
        {
            "source-identity" or "stale-source" => "版本、草稿或原始位置已改变，请重置输入并重新核对。",
            "physical-lines" or "nested-condition-offset" or "nesting-limit" => "无法核实嵌套区块的物理行号与返回位置。",
            "orphan-structure" or "unverified-block" or "unverified-else" => "区块范围不明确，保留原文。",
            "ambiguous-option" or "option-span" or "duplicate-option" or "missing-option" => "选项重复或文字范围不明确。",
            "dynamic-or-escaped-text" or "unverified-prompt" => "提示或选项包含动态文字、转义或未核实的指令。",
            "variable-name" => "此处只读，不能改名。", "assignment-effect" => "更换赋值方式可能改变副作用。",
            "unresolved-variable" => "仅引用原稿变量，不读取游戏中的值。",
            "condition-syntax" or "opaque-condition" or "expression-syntax" => "条件含有未核实的表达式。",
            "assignment-syntax" or "opaque-value" => "仅可改写已核实的同类型字面量。",
            "invalid-replacement" => "请输入非空单行文字或该字段允许的值。",
            "projection-drift" => "请检查重复选项、动态标记、值类型、运算符或除数。未应用改动。",
            _ => WorkbenchLogic.Reason
        };
    }
}
