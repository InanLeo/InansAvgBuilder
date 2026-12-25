using System.Collections.Generic;

namespace DIALOGUE
{
    // Source coordinates describe this exact imported edition only. They are never read IDs.
    public sealed class DialogueOrigin
    {
        public enum Route { Root, Choice, If, Else }

        public string ResourceKey { get; }
        public string Locale { get; }
        public string Version { get; }
        public DialogueOrigin Parent { get; }
        public Route Branch { get; }
        public int? ChoiceIndex { get; }
        public int? BranchLine { get; }
        public int? ReturnLine { get; }

        private readonly string[] snapshot;
        private readonly int[] sourceLines;

        internal DialogueOrigin(string key, string locale, string version, List<string> lines)
        {
            ResourceKey = key;
            Locale = locale;
            Version = version;
            snapshot = lines.ToArray();
        }

        private DialogueOrigin(DialogueOrigin parent, Route branch, int? choiceIndex, int header,
            int? resume, List<string> lines, int[] sourceLines)
            : this(parent.ResourceKey, parent.Locale, parent.Version, lines)
        {
            Parent = parent;
            Branch = branch;
            ChoiceIndex = choiceIndex;
            BranchLine = header;
            ReturnLine = resume;
            this.sourceLines = sourceLines;
        }

        // Conversation.GetLines exposes mutable data. Reject changed bodies, including inserted lines.
        internal bool Matches(List<string> lines)
        {
            if (lines.Count != snapshot.Length) return false;
            for (int i = 0; i < snapshot.Length; i++)
                if (lines[i] != snapshot[i]) return false;
            return true;
        }

        // Zero-based local index to one-based physical line. Exhausted or invalid parents have no line.
        public int? SourceLine(int index)
        {
            if (index < 0 || index >= snapshot.Length) return null;
            return sourceLines == null ? index + 1 : sourceLines[index];
        }

        internal DialogueOrigin Child(Route route, int? choice, int header, int resume,
            List<string> lines, List<int> indices)
        {
            int? branchLine = SourceLine(header);
            if (!branchLine.HasValue || indices == null || indices.Count != lines.Count) return null;
            var physical = new int[lines.Count];
            for (int i = 0; i < physical.Length; i++)
            {
                int? line = SourceLine(indices[i]);
                if (!line.HasValue || snapshot[indices[i]] != lines[i]) return null;
                physical[i] = line.Value;
            }
            return new DialogueOrigin(this, route, choice, branchLine.Value, SourceLine(resume), lines, physical);
        }
    }

    public readonly struct DialogueSegmentSource
    {
        public DialogueOrigin Origin { get; }
        public int Line { get; }
        public int Segment { get; }

        internal DialogueSegmentSource(DialogueOrigin origin, int line, int segment)
        {
            Origin = origin;
            Line = line;
            Segment = segment;
        }
    }
}
