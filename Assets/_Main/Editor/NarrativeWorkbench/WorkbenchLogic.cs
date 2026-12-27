using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DIALOGUE.LogicalLines;

namespace Goldfish.Narrative.Editor
{
    // Prefer projected roles. Fall back to lexical hits only. Never invoke injection, HasVariable, the session,
    // condition evaluation or any command. The runtime store can allocate on read.
    internal sealed class WorkbenchLogic
    {
        internal const string Reason = "只有核验原稿中共享契约授权的字段可在属性页修改。逻辑原文只读，不求值、不代选。";
        internal static bool Locked(BeatKind kind) => kind is BeatKind.Choice or BeatKind.Option or
            BeatKind.Condition or BeatKind.Else or BeatKind.Block or BeatKind.Variable or BeatKind.Input;

        internal readonly struct Use
        {
            internal readonly int Index, Column;
            internal readonly string Key, Raw, Role;
            internal readonly bool Assignment;
            internal Use(LogicField field, LogicProjection p)
            {
                Raw = field.Raw;
                Key = Raw.TrimStart('!');
                Index = field.Line - 1;
                Column = field.Column;
                Assignment = field.Use == LogicUse.Write;
                Role = field.Use switch
                {
                    LogicUse.Write => "赋值处",
                    LogicUse.ReadWrite => "运算左项 " + p.Fields.FirstOrDefault(f => f.Role == LogicRole.Operator)?.Raw,
                    LogicUse.Read => p.Kind == LogicKind.Condition ? "条件引用" : "表达式引用",
                    _ => "未核实的文字引用"
                };
            }

            internal Use(Beat beat, Match match)
            {
                Raw = match.Value;
                Key = Raw.TrimStart('!');
                Index = beat.Index;
                Column = match.Index + 1;
                Assignment = false;
                Role = "文字提及";
            }
        }

        internal readonly struct Link
        {
            internal readonly int Target;
            internal readonly string Label, Detail;
            internal Link(int target, string role, string raw)
            {
                Target = target;
                Detail = raw;
                Label = $"{role} · 第 {target + 1} 行  {raw.Trim()}";
            }
        }

        // Link to physical source only. Preserve even blank continuation rows
        // and notes. A following '#' may be presented by a legacy conversation.
        internal static IEnumerable<Link> Targets(IReadOnlyList<Beat> beats, WorkbenchFlow.Block block)
        {
            if (block == null) yield break;
            yield return new Link(block.Header, block.Choice ? "选择" : "条件", beats[block.Header].Text);
            int order = 0;
            foreach (var arm in block.Arms)
            {
                ++order;
                if (block.Choice) yield return new Link(arm.marker, $"选项 {order}", beats[arm.marker].Text);
                var first = NextSource(beats, arm.first, arm.limit);
                if (first >= 0)
                    yield return new Link(first, block.Choice ? $"选项 {order} 下方" :
                        order == 1 ? "成立区" : "否则区", beats[first].Text);
            }
            int after = block.Close + 1;
            if (after >= beats.Count) yield break;
            yield return new Link(after, "区块之后", beats[after].Text);
            int next = NextSource(beats, after, beats.Count);
            if (next > after) yield return new Link(next, "下一非空行", beats[next].Text);
        }

        internal static int NextSource(IReadOnlyList<Beat> beats, int index, int limit)
        {
            for (int i = index; i < limit; i++)
                if (!string.IsNullOrWhiteSpace(beats[i].Text)) return i;
            return -1;
        }

        private readonly Dictionary<string, List<Use>> uses = new(StringComparer.Ordinal);
        private readonly Dictionary<int, List<string>> names = new();
        private readonly HashSet<int> uncertain = new();
        internal IEnumerable<string> Names(int index) =>
            names.TryGetValue(index, out var found) ? found : Array.Empty<string>();
        internal IReadOnlyList<Use> References(string key) =>
            uses.TryGetValue(key, out var found) ? found : Array.Empty<Use>();
        internal bool Uncertain(int index) => uncertain.Contains(index);

        private void Add(Use use)
        {
            if (!uses.TryGetValue(use.Key, out var sites)) uses.Add(use.Key, sites = new List<Use>());
            sites.Add(use);
            if (!names.TryGetValue(use.Index, out var row)) names.Add(use.Index, row = new List<string>());
            if (!row.Contains(use.Key)) row.Add(use.Key);
        }

        internal WorkbenchLogic(IReadOnlyList<Beat> beats, WorkbenchLogicSource source = null, WorkbenchFlow flow = null)
        {
            foreach (var beat in beats)
            {
                if (!beat.Text.Contains(VariableStore.VARIABLE_ID) || beat.Kind == BeatKind.Note) continue;
                var projection = source?.Project(beat, flow);
                if (projection != null)
                {
                    var refs = projection.Fields.Where(f => f.Line == beat.Index + 1 && f.Kind == LogicValue.Variable).ToArray();
                    if (refs.Length != beat.Text.Count(c => c == VariableStore.VARIABLE_ID) ||
                        refs.Any(f => f.Use == LogicUse.Lexical)) uncertain.Add(beat.Index);
                    foreach (var field in refs) Add(new Use(field, projection));
                    continue;
                }
                var hits = Regex.Matches(beat.Text, VariableStore.REGEX_VARIABLE_IDS);
                if (hits.Count != beat.Text.Count(c => c == VariableStore.VARIABLE_ID)) uncertain.Add(beat.Index);
                foreach (Match token in hits)
                {
                    var use = new Use(beat, token);
                    // Keep partial matches and store aliases out of the reference
                    // list. No inference that a same-looking prefix is a symbol.
                    var components = use.Key.Substring(1).Split(VariableStore.DATABASE_VARIABEL_RELATIONAL_ID);
                    int end = token.Index + token.Length;
                    if (components.Length > 2 || components.Any(string.IsNullOrEmpty) ||
                        (token.Index > 0 && beat.Text[token.Index - 1] == VariableStore.VARIABLE_ID) ||
                        (end < beat.Text.Length && (char.IsLetterOrDigit(beat.Text, end) || char.IsSurrogate(beat.Text[end]))))
                    {
                        uncertain.Add(beat.Index);
                        continue;
                    }
                    Add(use);
                }
            }
        }
    }
}
