#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DIALOGUE;
using Wait = DIALOGUE.StoryRunner.Wait;

namespace VISUALNOVEL
{
    // One-based imported rows and speech parts. Part zero denotes a non-speech instruction.
    internal sealed class ResumeAddress
    {
        internal string Resource { get; }
        internal string Version { get; }
        internal string Locale { get; }
        internal string Id { get; }
        internal int Row { get; }
        internal int Part { get; }

        internal ResumeAddress(DialogueOrigin source, string id, int row, int part = 0)
        {
            if (source == null || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(source.ResourceKey) ||
                string.IsNullOrWhiteSpace(source.Version) || string.IsNullOrWhiteSpace(source.Locale) ||
                row < 1 || part < 0) throw new ArgumentException("Invalid resume instruction.");
            var root = source;
            while (root.Parent != null) root = root.Parent;
            if (root.SourceLine(row - 1) != row) throw new ArgumentException("Instruction outside source.");
            Resource = source.ResourceKey;
            Version = source.Version;
            Locale = source.Locale;
            Id = id;
            Row = row;
            Part = part;
        }

        internal bool SameEdition(DialogueOrigin origin) => origin != null && origin.ResourceKey == Resource &&
            origin.Locale == Locale && origin.Version == Version;
        internal bool Matches(ResumeAddress other) => other != null && Resource == other.Resource &&
            Locale == other.Locale && Version == other.Version && Id == other.Id && Row == other.Row && Part == other.Part;
    }

    internal sealed class ResumeFrame
    {
        internal DialogueOrigin.Route Arm { get; }
        internal int? Option { get; }
        internal int Header { get; }
        internal int ReturnRow { get; }

        private ResumeFrame(DialogueOrigin source)
        {
            Arm = source.Branch;
            Option = source.ChoiceIndex;
            Header = source.BranchLine ?? 0;
            ReturnRow = source.ReturnLine ?? 0;
            if (Header < 1 || ReturnRow <= Header || Arm == DialogueOrigin.Route.Root ||
                !Enum.IsDefined(typeof(DialogueOrigin.Route), Arm) ||
                (Arm == DialogueOrigin.Route.Choice) != Option.HasValue || Option < 0)
                throw new ArgumentException("Incomplete branch provenance.");
        }

        internal static IReadOnlyList<ResumeFrame> Read(DialogueOrigin origin)
        {
            var stack = new Stack<ResumeFrame>();
            for (var p = origin; p.Parent != null; p = p.Parent)
            {
                if (p.ResourceKey != p.Parent.ResourceKey || p.Locale != p.Parent.Locale || p.Version != p.Parent.Version)
                    throw new ArgumentException("Branch changes edition.");
                stack.Push(new ResumeFrame(p));
            }
            return Array.AsReadOnly(stack.ToArray());
        }

        internal bool Matches(ResumeFrame frame) => Arm == frame.Arm && Option == frame.Option &&
            Header == frame.Header && ReturnRow == frame.ReturnRow;
    }

    // Only immutable values live past preflight. No runner, source body, callbacks, scene or profile.
    internal sealed class ResumeBoundary
    {
        internal ResumeAddress Current { get; }
        internal ResumeAddress Next { get; }
        internal Wait Reason { get; }
        internal IReadOnlyList<ResumeFrame> Stack { get; }
        internal IReadOnlyList<ResumeAddress> Queue { get; }
        internal string Prompt { get; }
        internal IReadOnlyList<string> Options { get; }

        internal ResumeBoundary(ResumeAddress current, Wait reason, ResumeAddress next, DialogueOrigin origin,
            IEnumerable<ResumeAddress> queue, string prompt, IEnumerable<string> options)
        {
            Current = current;
            Reason = reason;
            Next = next;
            Prompt = prompt;
            Stack = ResumeFrame.Read(origin);
            Queue = Array.AsReadOnly(queue.ToArray());
            Options = Array.AsReadOnly(options.ToArray());
            if (!current.SameEdition(origin) || (reason != Wait.Confirm && reason != Wait.Choice && reason != Wait.TextInput) ||
                (reason == Wait.Choice) != (next == null) || (reason == Wait.Confirm) != (current.Part > 0) ||
                (reason == Wait.Confirm ? prompt != null : string.IsNullOrWhiteSpace(prompt)) ||
                (reason == Wait.Choice ? Options.Count < 2 : Options.Count != 0) ||
                Options.Any(string.IsNullOrWhiteSpace) || (next != null && !next.SameEdition(origin)) ||
                Queue.Any(a => a == null || a.Locale != current.Locale))
                throw new ArgumentException("Invalid wait contract.");
        }
    }

    internal sealed class ResumeCandidate
    {
        internal const int Schema = 1;
        internal ResumeBoundary Boundary { get; }
        internal StageState Stage { get; }
        internal IReadOnlyDictionary<string, object> Variables { get; }

        internal ResumeCandidate(ResumeBoundary boundary, StageState stage, IDictionary<string, object> values)
        {
            Boundary = boundary;
            Stage = stage;
            var copy = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (var item in values)
            {
                var value = item.Value;
                if (string.IsNullOrWhiteSpace(item.Key) || !(value is int || value is bool || value is string ||
                    value is double d && !double.IsNaN(d) && !double.IsInfinity(d) ||
                    value is float f && !float.IsNaN(f) && !float.IsInfinity(f)))
                    throw new ArgumentException("Unsupported variable.");
                copy.Add(item.Key, value);
            }
            Variables = new ReadOnlyDictionary<string, object>(copy);
        }
    }
}
#endif
