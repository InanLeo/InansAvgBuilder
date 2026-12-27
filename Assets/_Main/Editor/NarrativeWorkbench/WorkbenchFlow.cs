using System;
using System.Collections.Generic;
using System.Linq;

namespace Goldfish.Narrative.Editor
{
    // Authored topology only. No expression evaluation, branch selection, or live progression.
    internal sealed class WorkbenchFlow
    {
        internal sealed class Node
        {
            public Beat First;
            public int Last, Column, Rank, Landing;
            public float Center;
            public string Caption;
            public readonly List<Node> Next = new();
        }

        // Physical source extents reused by the inspector. A source option does
        // not prove the result of a later condition or grant runtime authority.
        internal sealed class Block
        {
            internal int Header, Close;
            internal bool Choice;
            internal readonly List<(int marker, int first, int limit)> Arms = new();
        }

        internal readonly List<Block> Blocks = new();
        internal Block Containing(int index) => Blocks.FirstOrDefault(b => b.Header <= index && index <= b.Close);

        internal Node Fork(int index)
        {
            var block = Containing(index);
            if (block == null) return null;
            var fork = Owner[block.Header];
            return fork.Next.Count == 2 ? fork : null;
        }

        // Fit the direct alternatives and their landing rows together. Longer
        // paths still support manual pan and zoom, with the active node in view.
        internal (float x, float y, float scale) Focus(int index, float width, float height, float initial)
        {
            var active = Owner[index];
            var fork = Fork(index);
            if (fork == null) return (active.Center * 211, active.Rank * 83, initial);
            float left = fork.Next.Min(n => n.Center), right = fork.Next.Max(n => n.Center);
            float bottom = fork.Next.Max(n => Owner[n.Landing].Rank);
            if (active.Rank > bottom + 1) bottom = active.Rank;
            float span = 182 + (right - left) * 211;
            float depth = 51 + (bottom - fork.Rank) * 83;
            float scale = Math.Max(0.53f, Math.Min(1f, Math.Min((width - 14) / span, (height - 12) / depth)));
            float y = (fork.Rank + bottom) * 41.5f;
            if (depth * scale > height - 12 || active.Rank > bottom) y = active.Rank * 83;
            return ((left + right) * 105.5f, y, scale);
        }

        private readonly WorkbenchScript script;
        private List<Beat> Beats => script.Beats;
        public readonly List<Node> Nodes = new();
        public readonly Node[] Owner;
        private readonly Dictionary<int, int> ends = new();
        private readonly List<int> scope = new();

        public WorkbenchFlow(WorkbenchScript script)
        {
            this.script = script;
            Owner = new Node[Beats.Count];
            var stack = new Stack<int>();
            foreach (var beat in Beats)
            {
                if (beat.Text.Trim() == "{") stack.Push(beat.Index);
                if (beat.Text.Trim() != "}") continue;
                if (stack.Count > 0) ends[stack.Pop()] = beat.Index;
                else Malformed(beat, "没有匹配的左花括号。");
            }
            foreach (int open in stack) Malformed(Beats[open], "区块缺少右花括号。");
            Visit(0, Beats.Count, 0, 0, null);
        }

        private void Malformed(Beat beat, string text) =>
            script.Issues.Add(new WorkbenchScript.Issue(beat.Index, text, script.Draft.Changed));

        private Node Add(int first, int last, int column, int rank, Node previous, string label = null)
        {
            var node = new Node
            {
                First = Beats[first], Last = last, Landing = first, Column = column, Center = column, Rank = rank, Caption = label
            };
            Nodes.Add(node);
            if (previous != null && previous.First.Kind != BeatKind.End) previous.Next.Add(node);
            for (int i = first; i <= last; i++)
            {
                Owner[i] = node;
                Beats[i].Arms.AddRange(scope);
                if (string.IsNullOrEmpty(node.Caption) && Beats[i].Kind != BeatKind.Blank)
                {
                    var beat = Beats[i];
                    var cue = beat.Cues.FirstOrDefault();
                    if (cue != null && cue.Media) node.Caption = (cue.Key ?? "清除") + "  ·  " + cue.Panel + "  " + cue.Layer;
                    else if (beat.Kind == BeatKind.Choice) node.Caption = beat.Parsed.dialoguesData.rawData;
                    else if (beat.Kind == BeatKind.Speech) node.Caption = beat.Speaker + "  " + beat.Summary;
                    else node.Caption = beat.Text.Trim();
                }
            }
            node.Caption ??= "空行";
            return node;
        }

        private static bool Boundary(Beat beat) => beat.Structural || beat.Kind is BeatKind.Load or BeatKind.End
            or BeatKind.Variable or BeatKind.Input || beat.Cues.Any(c => c.Media);

        private Node Visit(int start, int until, int column, int rank, Node previous)
        {
            for (int i = start; i < until;)
            {
                var beat = Beats[i];
                if (beat.Kind is not (BeatKind.Choice or BeatKind.Condition) || scope.Count >= 32)
                {
                    int last = i;
                    if (!Boundary(beat) || beat.Kind == BeatKind.Command)
                        while (last + 1 < until && last - i < 9 && !Boundary(Beats[last + 1])) last++;
                    previous = Add(i, last, column, rank++, previous);
                    i = last + 1;
                    continue;
                }
                int open = i + 1;
                if (!ends.TryGetValue(open, out int end) || end >= until)
                {
                    Malformed(beat, "选择或条件下一行需要独立的花括号区块。");
                    previous = Add(i, i, column, rank++, previous);
                    i++;
                    continue;
                }
                var block = new Block { Header = i, Choice = beat.Kind == BeatKind.Choice };
                var header = Add(i, open, column, rank++, previous);
                var tails = new List<Node>();
                int nextColumn = column;
                if (beat.Kind == BeatKind.Choice)
                {
                    var options = new List<int>();
                    for (int j = open + 1; j < end; j++)
                    {
                        if (ends.TryGetValue(j, out int nested)) { j = nested; continue; }
                        if (Beats[j].Kind == BeatKind.Option) options.Add(j);
                    }
                    if (options.Count == 0) Malformed(beat, "选择区块内缺少选项。");
                    int first = options.FirstOrDefault();
                    if (options.Count == 0 || first > open + 1)
                        Add(open + 1, options.Count == 0 ? end - 1 : first - 1, column, rank++, header, "选项前内容");
                    for (int k = 0; k < options.Count; k++)
                    {
                        int stop = k + 1 < options.Count ? options[k + 1] : end;
                        int before = Nodes.Count;
                        block.Arms.Add((options[k], options[k] + 1, stop));
                        scope.Add(options[k]);
                        tails.Add(Visit(options[k], stop, nextColumn, rank, header));
                        scope.RemoveAt(scope.Count - 1);
                        nextColumn = Nodes.Skip(before).Max(n => n.Column) + 1;
                    }
                }
                else
                {
                    int before = Nodes.Count;
                    block.Arms.Add((open, open + 1, end));
                    scope.Add(open);
                    var yes = Visit(open + 1, end, column, rank, header);
                    tails.Add(yes);
                    scope.RemoveAt(scope.Count - 1);
                    int otherwise = end + 1;
                    if (otherwise + 1 < until && Beats[otherwise].Kind == BeatKind.Else &&
                        ends.TryGetValue(otherwise + 1, out int otherEnd) && otherEnd < until)
                    {
                        nextColumn = Nodes.Count == before ? column + 1 : Nodes.Skip(before).Max(n => n.Column) + 1;
                        block.Arms.Add((otherwise, otherwise + 2, otherEnd));
                        scope.Add(otherwise);
                        var other = Add(end, otherwise + 1, nextColumn, rank, header, "否则");
                        // The display node also owns the prior closing brace.
                        // Clicking it must go to the result, not to that brace.
                        int result = WorkbenchLogic.NextSource(Beats, otherwise + 2, otherEnd);
                        other.Landing = result >= 0 ? result : otherwise;
                        tails.Add(Visit(otherwise + 2, otherEnd, nextColumn, rank + 1, other));
                        scope.RemoveAt(scope.Count - 1);
                        end = otherEnd;
                    }
                    else tails.Add(header);
                }
                rank = Math.Max(rank, tails.Count > 0 ? tails.Max(t => t.Rank) + 1 : rank);
                block.Close = end;
                Blocks.Add(block);
                var join = Add(end, end, column, rank++, null, "汇合");
                if (header.Next.Count > 1)
                    header.Center = join.Center = (header.Next.Min(n => n.Center) + header.Next.Max(n => n.Center)) * 0.5f;
                foreach (Node tail in tails.Distinct())
                    if (tail.First.Kind != BeatKind.End) tail.Next.Add(join);
                previous = join;
                i = end + 1;
            }
            return previous;
        }
    }
}
