using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using COMMANDS;

namespace Goldfish.Narrative.Editor
{
    // Detached comparisons only. No approved flag, export, path, or new read identity.
    internal sealed class WorkbenchDifference
    {
        internal sealed class Change
        {
            internal readonly int Line;
            internal readonly string Unit, Axes, Label, Before, After, SpriteProof, Caption;
            internal readonly IReadOnlyList<(string before, string after)> Pairs;

            internal Change(string caption, string label, (string before, string after)[] rows)
                : this(0, null, null, label, string.Join("\n\n", rows.Select(r => r.before)),
                    string.Join("\n\n", rows.Select(r => r.after)), caption: caption)
            {
                Pairs = Array.AsReadOnly(rows.ToArray());
            }
            internal string Page => $"第 {Line} 行 · {Label}\n− {Before}\n+ {After}";
            internal Change(int line, string unit, string axes, string label, string before, string after, string spriteProof = null, string caption = null)
            {
                Line = line;
                Unit = unit;
                Axes = axes;
                SpriteProof = spriteProof;
                Caption = caption;
                Label = label;
                Before = before;
                After = after;
            }
        }

        private static void Require(bool value, string reason)
        {
            if (!value) throw new InvalidDataException(reason);
        }

        internal static void CheckEdition(string key, string locale, string source, string manifest, byte[] bytes,
            string expectedSource, string expectedManifest)
        {
            Require(source == expectedSource && manifest == expectedManifest && WorkbenchExchange.Hash(bytes) == manifest &&
                System.Text.Encoding.UTF8.GetString(bytes).Split('\n').Count(line =>
                    line.TrimEnd('\r') == $"{key}|{locale}|{source}") == 1,
                "剧本版本、语言或映射与核验版不符，不能沿用片段归属。");
        }

        internal static void CheckPositions(string key, string locale, string source, string candidate,
            byte[] original, byte[] proposed)
        {
            string text = System.Text.Encoding.UTF8.GetString(original);
            string header = key + "|" + locale + "|";
            string expected = text.Replace(header + source, header + candidate);
            Require(text != expected && System.Text.Encoding.UTF8.GetBytes(expected).SequenceEqual(proposed),
                "仅调整演出时，只能改变对应文档版本，不能改变任何片段归属。");
        }

        // Compare the entire immutable row sequence. Identical dialogue at different offsets
        // has different provenance. Never search for the first line matching a string.
        internal static Change[] Compare(string key, string locale, IReadOnlyList<Beat> before, IReadOnlyList<Beat> after,
            Func<int, (string unit, string route)> originalUnit, Action<int> checkStage,
            Func<int, Change> checkSprite = null, Func<int, int, string> terminalUnit = null)
        {
            Require(before.Count == after.Count, "只读预检不支持增删、拆分或合并行，所有改动均保留在草稿中。");
            var changes = new List<Change>();
            var units = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < before.Count; i++)
            {
                var prior = before[i];
                var next = after[i];
                int line = i + 1;
                Require(prior.Index == i && next.Index == i && prior.Row.sourceLine == line && next.Row.sourceLine == line &&
                    !prior.Row.Changed && prior.Text == next.Row.original && prior.Row.ending == next.Row.ending,
                    $"第 {line} 行的来源、顺序、原文或换行符已改变。");
                if (prior.Text == next.Text) continue;
                try
                {
                    Require(next.Text != null && next.Text.IndexOfAny(new[] { '\r', '\n', '\0' }) < 0 &&
                        prior.Arms.Count == 0 && next.Arms.Count == 0, "仅支持主线单行改动，分支需另行核验。");
                    Require(prior.Kind is not (BeatKind.Choice or BeatKind.Option or BeatKind.Condition),
                        "共享指令契约未提供选项或条件的执行语义，分支预检只读。");
                    if (prior.Kind == BeatKind.Speech)
                    {
                        if (prior.Parsed?.dialoguesData?.segments?.Count > 1)
                        {
                            var parts = WorkbenchSpeechParts.Project(next);
                            Require(key == WorkbenchGameRoute.Key && locale == WorkbenchGameRoute.Locale &&
                                parts != null && parts.ChangedPart > 0 &&
                                parts.Count == prior.Parsed.dialoguesData.segments.Count,
                                "分段预检仅支持核验开场内的一段正文。请保留说话人、原有标记和其他段。");
                            var target = terminalUnit?.Invoke(i, parts.Count);
                            Require(!string.IsNullOrEmpty(target) && target.StartsWith(locale + ":", StringComparison.Ordinal) &&
                                units.Add(target), "缺少唯一的原稿主线停顿，无法核对分段归属。");
                            changes.Add(new Change(line, target, null,
                                $"第 {parts.ChangedPart} 段正文 · 原稿第 {parts.Count} 段停顿\n{target}", prior.Text, next.Text));
                            continue;
                        }
                        var (unit, route) = originalUnit(i);
                        Require(route == "root" && !string.IsNullOrEmpty(unit) &&
                            unit.StartsWith(locale + ":", StringComparison.Ordinal) && units.Add(unit),
                            "缺少当前语言的唯一原稿片段，不能按相同文字或其他语言推断。");
                        CheckText(prior, next);
                        changes.Add(new Change(line, unit, null, $"对白正文 · 原稿第 1 段\n{unit}", prior.Text, next.Text));
                    }
                    else if (prior.Cues.Any(c => c.Operation == "setsprite"))
                    {
                        Require(checkSprite != null, "缺少立绘资源核验。");
                        checkStage(i);
                        var change = checkSprite(i);
                        Require(change?.Line == line && !string.IsNullOrEmpty(change.SpriteProof),
                            "立绘依据与原稿行不符。");
                        changes.Add(change);
                    }
                    else
                    {
                        string axes = CheckCoordinates(key, line, prior, next, out string fields);
                        checkStage(i);
                        changes.Add(new Change(line, null, axes, $"指令 1 · {prior.Cues[0].Name}\n{fields}", prior.Text, next.Text));
                    }
                }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException($"第 {line} 行 · {ex.Message} 整份草稿未通过，不会省略该行。", ex);
                }
            }
            Require(changes.Count > 0, "草稿与原稿一致，无需预检。");
            return changes.ToArray();
        }

        // The caller separately proves either root ownership or an exact reviewed branch pair.
        internal static void CheckText(Beat before, Beat after)
        {
            foreach (var beat in new[] { before, after })
            {
                WorkbenchReview.CheckPlainSpeech(beat);
                Require(beat.Text.Count(c => c == '"') == 2 && !beat.Text.Contains('\\') &&
                    beat.Parsed.dialoguesData.segments[0].dialogues ==
                        beat.Text.Substring(beat.OpenQuote + 1, beat.CloseQuote - beat.OpenQuote - 1),
                    "正文含有转义或无法原样解析的内容。");
            }
            Require(before.Text.Substring(0, before.OpenQuote + 1) == after.Text.Substring(0, after.OpenQuote + 1) &&
                before.Text.Substring(before.CloseQuote) == after.Text.Substring(after.CloseQuote),
                "仅可修改引号内的正文，须保留说话人和外围空白。");
        }

        internal static string CheckCoordinates(string key, int line, Beat before, Beat after, out string fields)
        {
            CommandProjection Position(Beat beat)
            {
                Require(beat.Kind == BeatKind.Command && beat.Cues.Count == 1 && beat.Cues[0].Supported &&
                    beat.Cues[0].Operation is "move" or "setposition", "仅支持现有单条角色移动或定位指令的坐标。");
                var call = beat.Cues[0].Call;
                Require(call.Resource == key && call.Line == line && call.Ordinal == 1 && call.Definition.Targets == TargetKind.Receiver &&
                    call.Receiver != null && call.Raw.Trim() == beat.Text.Trim(), "指令来源或角色无法核对。");
                return call;
            }
            var left = Position(before);
            var right = Position(after);
            Require(left.Name == right.Name && left.ExplicitWait == right.ExplicitWait, "角色、指令或等待方式已改变。");
            var spans = new List<(int start, int length, string value)>();
            var details = new List<string>();
            string axes = "";
            foreach (string name in new[] { "x", "y" })
            {
                var priorValue = left.Values.SingleOrDefault(v => v.Field.Name == name);
                var newValue = right.Values.SingleOrDefault(v => v.Field.Name == name);
                Require(priorValue != null && newValue != null, "当前指令缺少坐标契约。");
                if (priorValue.Source?.Raw == newValue.Source?.Raw)
                {
                    Require(priorValue.Supplied == newValue.Supplied && Equals(priorValue.Value, newValue.Value),
                        "未编辑的坐标绑定发生变化。");
                    continue;
                }
                var old = Coordinate(left, priorValue);
                var next = Coordinate(right, newValue);
                Require(!Equals(priorValue.Value, newValue.Value), "仅改变数字写法无法作为坐标改动核验。");
                spans.Add((old.Column - 1, old.Length, next.Raw));
                details.Add($"{name.ToUpperInvariant()}（原第 {old.Column} 列） {old.Raw} → {next.Raw}");
                axes += name;
            }
            // Also reject changed flags, spacing, trailing text and any extra tokens
            // that the legacy reader might silently ignore.
            string rebuilt = before.Text;
            foreach (var span in spans.OrderByDescending(s => s.start))
                rebuilt = rebuilt.Remove(span.start, span.length).Insert(span.start, span.value);
            Require(spans.Count > 0 && rebuilt == after.Text && left.Values.Where(v => v.Field.Name is not ("x" or "y"))
                .All(v => right.Values.Any(w => w.Field.Name == v.Field.Name && w.Supplied == v.Supplied &&
                    w.Source?.Raw == v.Source?.Raw && Equals(w.Value, v.Value))),
                "只允许替换原坐标数值，不能增删参数、改变速度或其他字段。");
            fields = string.Join(" · ", details);
            return axes;
        }

        private static CommandToken Coordinate(CommandProjection call, ArgumentValue value)
        {
            var source = value.Source;
            Require(value.Supplied && source != null && value.Value is float number && float.IsFinite(number) &&
                float.TryParse(source.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) && parsed == number,
                "坐标必须是指令实际读取的有限数值。");
            var flags = call.Tokens.Where(t => value.Field.Flags.Contains(t.Text, StringComparer.OrdinalIgnoreCase)).ToArray();
            Require(flags.Length == 1 && (value.Flag == flags[0] ||
                // A negative value is positional in the legacy reader. Its preceding
                // named flag is unused. Require both the typed binding and adjacent span.
                value.Flag == null && source.Raw.StartsWith("-", StringComparison.Ordinal) &&
                call.UnusedFlags.Contains(flags[0]) && flags[0].Column + flags[0].Length + 1 == source.Column),
                "坐标缺少唯一参数名或数字位置不明确。");
            return source;
        }

        private readonly string proof, summary;
        private readonly int revision;
        // A reopened draft has its own Edit Mode revision. Bind the content to
        // the complete reviewed edition, and keep the live revision check separate.
        internal string Evidence => WorkbenchExchange.Hash(System.Text.Encoding.UTF8.GetBytes(proof));
        private readonly Change[] changes;
        internal string Report => summary + "\n\n" + string.Join("\n\n", changes.Select(c => c.Page));

        internal WorkbenchDifference(string proof, string summary, Change[] entries, int revision = 0)
        {
            Require(entries is { Length: > 0 }, "没有可核对的差异。");
            this.proof = proof;
            this.revision = revision;
            this.summary = summary;
            changes = entries.ToArray();
        }

        internal WorkbenchDifference CopyTransition(string state, bool reverse, string sourceHeader, string targetHeader,
            string originalMap, string candidateMap)
        {
            var rows = changes.Select(c => reverse
                ? new Change(c.Line, c.Unit, c.Axes, "还原下列原始改动（说明按首次应用方向）\n" + c.Label,
                    c.After, c.Before, c.SpriteProof)
                : c).ToList();
            string a = sourceHeader + "\n映射文件版本 " + originalMap;
            string b = targetHeader + "\n映射文件版本 " + candidateMap;
            rows.Add(new Change(0, null, null, "只切换此文档的版本头。其余八份原稿及 1,117 个片段归属均保持不变。",
                reverse ? b : a, reverse ? a : b));
            return new WorkbenchDifference(proof + "\n" + state, state + "\n" + summary, rows.ToArray(), revision);
        }

        // The utility and inspection driver share one sequential, single-use review.
        // Acknowledging never issues a ticket. Returning to a source row also
        // requires a fresh match and leaves the review unacknowledged.
        internal sealed class Review
        {
            private readonly WorkbenchDifference opening;
            private Func<WorkbenchDifference> refresh;
            private readonly Action localAction;
            internal readonly string LocalButton;
            internal int Index { get; private set; }
            internal int Count => opening.changes.Length;
            internal bool Last => Index == Count - 1;
            internal Change Current => opening.changes[Index];
            internal string Summary => opening.summary;
            internal bool Switching => opening.changes[opening.changes.Length - 1].Line == 0;

            internal Review(WorkbenchDifference opening, Func<WorkbenchDifference> refresh,
                string localButton = null, Action localAction = null)
            {
                Require((localButton == null) == (localAction == null), "请核对本次操作。");
                this.opening = opening;
                this.refresh = refresh;
                LocalButton = localButton;
                this.localAction = localAction;
            }

            internal void Move(int step)
            {
                Require(refresh != null && (step == 1 && !Last || step == -1 && Index > 0),
                    "请按顺序核对差异。");
                Index += step;
            }

            internal void Cancel() => refresh = null;

            private void Recheck()
            {
                var read = refresh;
                Cancel();
                Require(read != null, "核对已结束，请重新检查全部差异。");
                var latest = read();
                Require(latest != null && opening.revision == latest.revision &&
                    opening.proof == latest.proof && Summary == latest.summary &&
                    Count == latest.changes.Length && opening.changes.Zip(latest.changes, (a, b) =>
                        a.Line == b.Line && a.Caption == b.Caption && a.Unit == b.Unit && a.Axes == b.Axes && a.Label == b.Label &&
                        a.Before == b.Before && a.After == b.After && a.SpriteProof == b.SpriteProof &&
                        (a.Pairs == null ? b.Pairs == null : b.Pairs != null && a.Pairs.SequenceEqual(b.Pairs))).All(equal => equal),
                    "核对期间剧本、映射、语言、草稿或核验依据已变化，请重新检查全部差异。");
            }

            internal void Finish()
            {
                Require(Last, "请先逐项核对全部差异。");
                Recheck();
                localAction?.Invoke();
            }

            internal int ReturnToLine()
            {
                Recheck();
                return Current.Line;
            }

            internal bool Confirm(Func<string, string, string, bool> show)
            {
                while (true)
                {
                    if (!show($"{LocalButton ?? "只读预检"} · {Index + 1}/{Count}", Summary + "\n\n" + Current.Page,
                        Last ? LocalButton ?? "已核对全部差异" : "核对下一项"))
                    {
                        Cancel();
                        return false;
                    }
                    if (Last) break;
                    Move(1);
                }
                Finish();
                return true;
            }
        }

        internal bool Confirm(Func<string, string, string, bool> show, Func<WorkbenchDifference> refresh) =>
            new Review(this, refresh).Confirm(show);
    }
}
