using System;
using System.Linq;
using System.Text;
using DIALOGUE;
using Signal = DIALOGUE.DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal;

namespace Goldfish.Narrative.Editor
{
    // A projection of one confirmed source row. The parser owns segment
    // boundaries. Existing placeholder tokens only prove a literal
    // reconstruction of its separators, including their original spelling.
    internal sealed class WorkbenchSpeechParts
    {
        private readonly string[] signals;
        private readonly string[] original;
        private readonly string[] current;
        internal readonly string Origin;
        internal int Count => current.Length;
        internal string[] Copy() => (string[])current.Clone();

        internal static WorkbenchSpeechParts For(WorkbenchScript script, Beat row)
        {
            if (row.Kind != BeatKind.Speech || row.Index >= 71 || (row.Parsed?.dialoguesData?.segments?.Count ?? 0) < 2 ||
                script.Version != WorkbenchGameRoute.Version || script.Draft.SourceProblem != null ||
                script.Draft.SourcePath != script.Catalog.StartingPath ||
                WorkbenchCatalog.Key(script.Draft.SourcePath) != WorkbenchGameRoute.Key) return null;
            var parts = Project(row);
            return parts != null && script.Catalog.CheckPrompt(script.Draft, row.Index, parts.Count,
                WorkbenchCatalog.AuthoringManifest) == null ? parts : null;
        }

        private WorkbenchSpeechParts(Beat row, string[] markers, string[] before, string[] after)
        {
            signals = markers;
            original = before;
            current = after;
            Origin = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(WorkbenchGameRoute.Version + "\n" +
                row.Row.sourceLine + "\n" + row.Row.original + "\n" + row.Text));
        }

        // Called only on the approved root after source validation. A repeated
        // payload is located by parser index. Never search for the text.
        internal static WorkbenchSpeechParts Project(Beat row)
        {
            if (row.Kind != BeatKind.Speech || row.Index < 0 || row.Index >= 71 ||
                row.Row.sourceLine != row.Index + 1 || row.Arms.Count != 0 || row.Cues.Count != 0 ||
                !row.HasQuote || row.Parsed?.dialoguesData is not DL_DIALOGUE_DATA changed ||
                changed.segments.Count < 2) return null;
            string source = row.Row.original;
            int first = source.IndexOf('"'), last = source.LastIndexOf('"');
            if (first < 0 || first >= last || source.Count(c => c == '"') != 2 || row.Text.Count(c => c == '"') != 2 ||
                source.Substring(0, first + 1) != row.Text.Substring(0, row.OpenQuote + 1) ||
                source.Substring(last) != row.Text.Substring(row.CloseQuote) ||
                source.Substring(last + 1).Trim().Length != 0) return null;
            var before = new DL_DIALOGUE_DATA(source.Substring(first + 1, last - first - 1));
            string[] markers = WorkbenchScript.Tokens(before.rawData).ToArray();
            if (markers.Length + 1 != before.segments.Count || before.segments.Count != changed.segments.Count ||
                before.segments.Skip(1).Any(s => s.startSignal is not (Signal.WA or Signal.S)) ||
                changed.rawData != row.Text.Substring(row.OpenQuote + 1, row.CloseQuote - row.OpenQuote - 1)) return null;
            var prior = before.segments.Select(s => s.dialogues).ToArray();
            var next = changed.segments.Select(s => s.dialogues).ToArray();
            var result = new WorkbenchSpeechParts(row, markers, prior, next);
            if (!result.Safe(prior) || !result.Safe(next) || result.Join(prior) != before.rawData ||
                result.Join(next) != changed.rawData) return null;
            return result;
        }

        internal bool Writable(int i) => !string.IsNullOrWhiteSpace(original[i]);
        internal string Label(int i) => i == 0 ? "第 1 段" : $"第 {i + 1} 段  ·  {signals[i - 1]}";
        internal int ChangedPart
        {
            get
            {
                int part = 0;
                for (int i = 0; i < Count; ++i)
                {
                    if (original[i] == current[i]) continue;
                    if (part != 0) return -1;
                    part = i + 1;
                }
                return part;
            }
        }

        private static readonly char[] Unsupported = { '{', '}', '<', '>', '$', '\\', '"', '\0', '\r', '\n' };
        private bool Safe(string[] values)
        {
            if (values == null || values.Length != Count) return false;
            for (int i = 0; i < Count; ++i)
            {
                string value = values[i];
                if (value == null || value.IndexOfAny(Unsupported) >= 0 ||
                    (Writable(i) ? string.IsNullOrWhiteSpace(value) : original[i] != value)) return false;
            }
            return true;
        }

        private string Join(string[] values)
        {
            var body = new StringBuilder(values[0]);
            for (int i = 1; i < Count; ++i) body.Append(signals[i - 1]).Append(values[i]);
            return body.ToString();
        }

        internal string Build(string[] values, string origin)
        {
            if (origin != Origin) throw new InvalidOperationException("分段正文的原稿或位置已变化，请重新选择。");
            if (!Safe(values)) throw new InvalidOperationException("请保留每段正文。此处不能插入标签、变量、换行或转义。");
            string body = Join(values);
            if (!new DL_DIALOGUE_DATA(body).segments.Select(s => s.dialogues).SequenceEqual(values))
                throw new InvalidOperationException("分段结果不一致，未修改草稿。");
            return body;
        }
    }
}
