using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using Release = Goldfish.Narrative.Editor.WorkbenchTableRelease;
using Row = Goldfish.Narrative.Editor.WorkbenchLocaleSet.Row;
using Page = Goldfish.Narrative.Editor.WorkbenchDifference.Change;

namespace Goldfish.Narrative.Editor
{
    // One comparison serves both directions. Rollback compares the active
    // release with its parent, never with the author's saved working table.
    internal sealed class WorkbenchTableTransition
    {
        internal readonly WorkbenchDifference Difference;
        internal readonly string Button, History, Previous, Destination;
        internal readonly Release Next;
        private readonly byte[] package;

        internal static bool Changed(Row a, Row b) => a == null || b == null ||
            a.key != b.key || a.from != b.from || a.to != b.to || a.tableId != b.tableId ||
            a.originalLine != b.originalLine || a.speaker != b.speaker ||
            a.sourceVersion != b.sourceVersion || a.targetVersion != b.targetVersion ||
            a.reviewedSource != b.reviewedSource || a.English != b.English ||
            a.Chinese != b.Chinese || a.note != b.note;

        private static string Entry(Row row, Row match)
        {
            if (row == null) return $"原第 {match.originalLine} 行 · 此版无表项 · {match.key}";
            string note = row.note == "" ? "" : "\n备注  " + row.note;
            return $"原第 {row.originalLine} 行 · {row.speaker} · {row.Status}\n" +
                $"中文  {row.Chinese}\n英文  {row.English}{note}\n" +
                $"键  {row.key} · 编号 {row.tableId.ToString(CultureInfo.InvariantCulture)}\n" +
                $"原文版  {row.sourceVersion}\n译文版  {row.targetVersion}\n核对依据  {row.reviewedSource}";
        }

        private static string State(Release pin, WorkbenchLocaleSet model)
        {
            if (pin == null) return "无本机注册候选。工程资源保持不变。";
            string timing = !model.Unified ? "本章无专属等待" : model.useWait ?
                "英文第 82 行 · " + model.waitSeconds.ToString("R", CultureInfo.InvariantCulture) + " 秒（只存于候选）" :
                "英文第 82 行 · 沿用原稿";
            string draft = pin.Draft == Release.Empty ? "原稿" : pin.Draft;
            return $"{WorkbenchTableTarget.Name(model)} · {pin.Count} 条 · {timing}\n" +
                $"章节  {model.document}\n中文版本  {model.edition}\n保存草稿  {draft}\n" +
                $"片段映射  {model.registry}\n译表快照  {pin.Snapshot}\n工程依赖  {pin.Inputs}\n候选  {pin.Id}";
        }

        internal WorkbenchTableTransition(string history, Release active, WorkbenchLocaleSet before,
            Release next, WorkbenchLocaleSet after, byte[] delivery, bool rollback,
            string snapshot, string inputs, string draft, IReadOnlyList<(int line, string reason)> excluded)
        {
            Require((active == null) == (before == null) && (next == null) == (after == null) &&
                (next == null) == (delivery == null), "候选、快照与核验包不成套，请检查该章保存记录。");
            active?.Verify(before, active.Snapshot, active.Inputs);
            next?.Verify(after, next.Snapshot, next.Inputs);
            History = history;
            Previous = active?.Id ?? Release.Empty;
            Destination = next?.Id ?? Release.Empty;
            Next = next;
            package = delivery?.ToArray();
            Require(rollback ? active != null && active.Parent == Destination :
                next != null && next.Parent == Previous && next.Snapshot == snapshot &&
                next.Draft == draft && next.Inputs == inputs, "目标不属于当前候选，或来源已更新。");
            if (before != null && after != null)
                WorkbenchLocaleJournal.CheckPrevious(rollback ? after : before, rollback ? before : after);

            Button = !rollback ? "确认生成候选" : next == null ? "确认撤回首版" : "确认恢复上版";
            var chapter = after ?? before;
            var left = before?.rows.ToDictionary(r => r.key) ?? new Dictionary<string, Row>();
            var right = after?.rows.ToDictionary(r => r.key) ?? new Dictionary<string, Row>();
            var order = (rollback ? before : after).rows.Select(r => r.key).ToArray();
            Require(left.Keys.Union(right.Keys).Count() == order.Length, "核对范围有遗漏，请检查新增、删除或合并的条目。");
            var rows = order.Select(key => (a: left.TryGetValue(key, out var a) ? a : null,
                b: right.TryGetValue(key, out var b) ? b : null)).Where(x => Changed(x.a, x.b)).ToArray();
            var pages = new List<Page>();
            int added = rows.Count(q => q.a == null), removed = rows.Count(q => q.b == null);
            string changes = $"新增 {added} · 修改 {rows.Length - added - removed} · 移出 {removed} · 保留 {order.Length - rows.Length}";
            string historical = next != null && (snapshot != next.Snapshot || inputs != next.Inputs || draft != next.Draft) ?
                "\n回退后仅为历史候选。当前原稿、审核或依赖与该版不同，不能交接注册。" : "";
            string summary = changes + $" · 核对版范围外 {excluded.Count} 项\n" +
                "只切换本机候选。不会改写当前译表、草稿、正式资源或已读记录。" + historical;
            const int batch = 8;
            for (int i = 0; i < rows.Length; i += batch)
            {
                var group = rows.Skip(i).Take(batch).ToArray();
                string Sources() => string.Join("\n", group.Select(x =>
                {
                    var row = x.b ?? x.a;
                    return $"原第 {row.originalLine} 行 · {row.from}" + (string.IsNullOrEmpty(row.to) ? "" : " → " + row.to);
                }));
                pages.Add(new Page($"双语表项 {i + 1}–{i + group.Length} / {rows.Length}", Sources(),
                    group.Select(x => (Entry(x.a, x.b), Entry(x.b, x.a))).ToArray()));
            }
            string name = WorkbenchTableTarget.Name(chapter);
            string targets = $"拟用共享键  {name} → {WorkbenchTableTarget.SharedGroup}\n" +
                $"简中  {name}_zh-Hans → {WorkbenchTableTarget.ChineseGroup}\n" +
                $"英文  {name}_en → {WorkbenchTableTarget.EnglishGroup}\n每个语言表只使用对应语言标签，不新增预加载。";
            if (excluded.Count > 0) targets += "\n核对版未纳入，保留原有内容\n" +
                string.Join("\n", excluded.Select(q => $"原第 {q.line} 行 · {q.reason}"));
            string payload = package == null ? Release.Empty : WorkbenchExchange.Hash(package);
            string handoff = package == null ? "\n旧核验包仅作历史记录。" : "\n核验包  " + payload;
            pages.Add(new Page(0, null, null, targets, State(active, before), State(next, after) + handoff,
                caption: rollback ? "候选回退与寻址范围" : "整章候选与寻址范围"));
            Difference = new WorkbenchDifference(string.Join("\n", history, Previous, Destination,
                snapshot, inputs, draft, payload, Button), summary, pages.ToArray());
        }

        internal void Commit(string folder, string scope, Action verify, Action<string> readback)
        {
            Require(Release.History(folder) == History, "审批期间候选已切换，请重新核对。");
            Release.Switch(folder, Previous, Next, verify, readback, History, scope, package);
        }
    }
}
