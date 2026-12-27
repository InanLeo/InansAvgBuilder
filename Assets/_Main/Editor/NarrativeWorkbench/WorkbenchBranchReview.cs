using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using DIALOGUE.LogicalLines;
using UnityEditor;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;

namespace Goldfish.Narrative.Editor
{
    // Dedicated read-only comparison for the mapped, unpaired Load2 document.
    // It neither builds a candidate map nor alters the publication gate.
    internal static class WorkbenchBranchReview
    {
        internal const string Resource = "Dialogue Files/testing/Load2";

        private static void Require(bool value, string why)
        {
            if (!value) throw new InvalidDataException(why);
        }

        internal static WorkbenchDifference Inspect(WorkbenchScript opening, WorkbenchCatalog catalog,
            SortedDictionary<string, byte[]> inputs, string inventory, WorkbenchTextEvidence text, string scope)
        {
            var draft = opening.Draft;
            string path = draft.SourcePath;
            string key = WorkbenchCatalog.Key(path), locale = WorkbenchCatalog.Locale(path);
            Require(key == Resource && locale == "zh-Hans" && catalog.Alternate(path) == null &&
                catalog.MapIssue == null && catalog.BindingCount == 1117 &&
                inputs.ContainsKey(key) && draft.Matches(inputs[key]) &&
                AssetDatabase.GetAssetPath(WorkbenchPair.Imported(key)) == path,
                "分支原稿、语言、路径或映射与已核验的单语样本不一致。");
            byte[] registry = inputs[DialogueSegmentMap.Resource];
            string source = WorkbenchExchange.Hash(inputs[key]);
            string manifest = WorkbenchExchange.Hash(registry);
            WorkbenchDifference.CheckEdition(key, locale, source, manifest, registry,
                opening.Version, WorkbenchCatalog.AuthoringManifest);
            var baseline = WorkbenchDraft.Open(path);
            try
            {
                var original = new WorkbenchScript(baseline, catalog);
                var current = new WorkbenchScript(draft, catalog);
                Require(!current.Blocked && original.Version == source && current.Version == source &&
                    baseline.Matches(inputs[key]) && !string.IsNullOrEmpty(draft.ReviewedSource) &&
                    draft.ReviewedSource == baseline.ReviewedSource && current.Temporary != null &&
                    current.Temporary.Observed != null, "原稿、读取契约或临时文本已改变，无法核对分支。");
                var entries = Compare(original.Beats, original.Flow, current.Beats, current.Flow,
                    index => catalog.SingleUnit(baseline, index), current.Logical);
                var bytes = draft.Encode();
                string candidate = WorkbenchExchange.Hash(bytes);
                var temporary = current.Temporary.Observed;
                Require(source != candidate && candidate == temporary.RawVersion, "临时文本与草稿字节不一致。");
                var reading = text.Review(key, source, draft.Rows, bytes, temporary.Text);
                Require(draft.Current && opening.Revision == draft.Revision &&
                    inventory == WorkbenchImportedEdition.InventoryVersion(), "核对期间剧本、映射或导入结果已变化。");
                string proof = string.Join("\n", path, locale, manifest, inventory, source, candidate, draft.ReviewedSource,
                    temporary.ExecutionVersion, reading.proof, WorkbenchExchange.Revision());
                string summary = scope + $"分支字段与结果 · {key} · {locale} · 单语原稿\n" +
                    $"原稿 {source.Substring(0, 12)} → 草稿 {candidate.Substring(0, 12)} · {entries.Length} 处\n" +
                    $"原映射 {manifest.Substring(0, 12)} · 9 份原稿 · 1117 项。片段标识仅属于原稿。\n" +
                    "只核对来源及差异。逻辑改动可能改变结果，未执行选择、条件或赋值，未生成新映射，未写入或转移已读。\n" +
                    reading.notice + "本次核对不能代替游戏试演、双语整版预检或正式送审。";
                return new WorkbenchDifference(proof, summary, entries, draft.Revision);
            }
            finally { UnityEngine.Object.DestroyImmediate(baseline); }
        }

        internal static string ConditionRoute(DialogueOrigin.Route arm, int header, int resume) =>
            FormattableString.Invariant($"{arm}@{header}>{resume}");

        private static string MissingReason(int line) =>
            $"第 {line} 行缺少可核实的单段来源。本组两侧均无法分支核对。可保留正文草稿。";

        // An early negative indication only. Absence of a warning grants no
        // approval. The actual review always reimports and checks both routes.
        internal static string MissingResult(WorkbenchFlow.Block block, Func<int, (string unit, string route)> read)
        {
            if (block == null || block.Choice || block.Arms.Count != 2 ||
                block.Arms.Any(a => a.first + 1 != a.limit)) return null;
            foreach (var arm in block.Arms)
                if (string.IsNullOrEmpty(read(arm.first).unit)) return MissingReason(arm.first + 1);
            return null;
        }

        // Only the existing private receiver's root and single-condition samples.
        // A non-root origin alone cannot distinguish the two sides of an if.
        internal static bool MatchesOrigin(DialogueOrigin live, string expected)
        {
            if (live == null || string.IsNullOrEmpty(expected)) return false;
            if (live.Parent == null) return live.Branch == DialogueOrigin.Route.Root && expected == "root";
            var parent = live.Parent;
            return live.ResourceKey == Resource && parent.Parent == null && parent.Branch == DialogueOrigin.Route.Root &&
                parent.ResourceKey == live.ResourceKey && parent.Locale == live.Locale && parent.Version == live.Version &&
                live.Branch is DialogueOrigin.Route.If or DialogueOrigin.Route.Else && !live.ChoiceIndex.HasValue &&
                live.BranchLine is int header && live.ReturnLine is int resume &&
                expected == ConditionRoute(live.Branch, header, resume);
        }

        // No execution or answer inference. Cross-check existing graph extents
        // with Core's detached block reader and both validated manifest entries.
        private static (string route, int other, string label) Address(IReadOnlyList<Beat> beats,
            WorkbenchFlow flow, int index, Conversation raw)
        {
            var block = flow.Containing(index);
            Require(block != null && !block.Choice && block.Arms.Count == 2 &&
                beats[block.Header].Kind == BeatKind.Condition && beats[block.Header].Arms.Count == 0 &&
                new LL_Condition().Matches(new DialogueLine(beats[block.Header].Text, null, null, null)),
                "仅核对最外层条件下成对的单行结果对白。");
            var yes = block.Arms[0];
            var no = block.Arms[1];
            Require(yes.marker == block.Header + 1 && yes.limit == no.marker - 1 &&
                beats[no.marker].Kind == BeatKind.Else && no.limit == block.Close &&
                yes.limit == yes.first + 1 && no.limit == no.first + 1 &&
                (index == yes.first || index == no.first) && beats[index].Arms.Count == 1 &&
                beats[index].Arms[0] == (index == yes.first ? yes.marker : no.marker) &&
                block.Close + 1 < beats.Count, "条件、结果或返回位置无法逐行确认。");
            var first = RipEncapsulationData(raw, block.Header);
            var second = RipEncapsulationData(raw, no.marker);
            Require(first.endingIndex == yes.limit && second.endingIndex == no.limit &&
                first.lines.Count == 1 && second.lines.Count == 1 &&
                first.lines[0] == beats[yes.first].Text && second.lines[0] == beats[no.first].Text,
                "共享区块读取结果与分镜范围不同。");
            bool positive = index == yes.first;
            int header = block.Header + 1, resume = block.Close + 2;
            var arm = positive ? DialogueOrigin.Route.If : DialogueOrigin.Route.Else;
            return (ConditionRoute(arm, header, resume), positive ? no.first : yes.first,
                $"{(positive ? "成立区" : "否则区")} · 条件第 {header} 行 · 返回第 {resume} 行\n{beats[block.Header].Text}");
        }

        internal static WorkbenchDifference.Change[] Compare(IReadOnlyList<Beat> original, WorkbenchFlow before,
            IReadOnlyList<Beat> edited, WorkbenchFlow after, Func<int, (string unit, string route)> unit,
            WorkbenchLogicSource logic = null)
        {
            Require(original.Count == edited.Count, "分支核对不接受增删或合并行。");
            var left = new Conversation(original.Select(b => b.Text).ToList());
            var right = new Conversation(edited.Select(b => b.Text).ToList());
            var changes = new List<WorkbenchDifference.Change>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            // Condition changes and result text share one address check. The
            // header token may change only through its own reviewed field page.
            (string unit, string page) Pair(int index, bool condition)
            {
                var address = Address(original, before, index, left);
                var current = Address(edited, after, index, right);
                Require(current.route == address.route && current.other == address.other, "分支或返回地址发生了变化。");
                var sibling = Address(original, before, address.other, left);
                var here = unit(index);
                var other = unit(address.other);
                if (string.IsNullOrEmpty(here.unit)) throw new InvalidDataException(MissingReason(index + 1));
                if (string.IsNullOrEmpty(other.unit)) throw new InvalidDataException(MissingReason(address.other + 1));
                Require(here.route == address.route && other.route == sibling.route &&
                    here.unit.StartsWith("zh-Hans:", StringComparison.Ordinal) &&
                    other.unit.StartsWith("zh-Hans:", StringComparison.Ordinal) &&
                    other.unit != here.unit, "两侧原稿片段、语言或条件路径无法核实。");
                return (here.unit, $"{current.label}\n原稿第 {index + 1} 行 · {address.route} · {here.unit}\n" +
                    $"另一结果第 {address.other + 1} 行 · " + (condition ? sibling.route + " · " : "") + other.unit);
            }
            for (int i = 0; i < original.Count; ++i)
            {
                int line = i + 1;
                var prior = original[i];
                var next = edited[i];
                Require(prior.Index == i && next.Index == i && prior.Row.sourceLine == line &&
                    next.Row.sourceLine == line && !prior.Row.Changed && prior.Text == next.Row.original &&
                    prior.Row.ending == next.Row.ending, $"第 {line} 行的原稿归属、顺序或换行已变化。");
                if (prior.Text == next.Text) continue;
                try
                {
                    if (WorkbenchLogic.Locked(prior.Kind))
                    {
                        Require(logic != null && prior.Kind == next.Kind, "缺少受核验的逻辑字段或类型变化。");
                        string details = logic.Verify(next, after);
                        if (prior.Kind == BeatKind.Condition)
                        {
                            var block = before.Containing(i);
                            Require(block != null && block.Header == i && block.Arms.Count == 2,
                                "此条件缺少完整的两侧结果。");
                            details += "\n" + Pair(block.Arms[0].first, true).page;
                        }
                        changes.Add(new WorkbenchDifference.Change(line, null, null, details, prior.Text, next.Text));
                        continue;
                    }
                    Require(prior.Kind == BeatKind.Speech && next.Kind == BeatKind.Speech &&
                        next.Text.IndexOfAny(new[] { '\r', '\n', '\0' }) < 0, "仅可改写已核验的逻辑字段和结果正文。");
                    var result = Pair(i, false);
                    Require(seen.Add(result.unit), "不能重复使用另一条对白的原稿片段。");
                    WorkbenchDifference.CheckText(prior, next);
                    changes.Add(new WorkbenchDifference.Change(line, result.unit, null, result.page, prior.Text, next.Text));
                }
                catch (InvalidDataException error)
                {
                    throw new InvalidDataException($"第 {line} 行 · {error.Message} 整份草稿未通过，所有改动均已保留。", error);
                }
            }
            Require(changes.Count > 0, "分支字段与原稿一致。");
            return changes.ToArray();
        }
    }
}
