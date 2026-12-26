#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using DIALOGUE;

namespace VISUALNOVEL
{
    // Session-local view of committed speech. Only core can certify that a presentation actually
    // settled. The caller supplies its owner generation and monotonically increasing wait ordinal.
    internal sealed class ReviewHistory
    {
        internal enum Direction { Back, Forward, Return }

        // No continuation, variables, profile, callbacks or executable cues. The immutable stage
        // includes logical media targets only. Displaying a record never dispatches a command.
        internal sealed class Entry
        {
            internal ResumeAddress Displayed { get; }
            internal StageState Stage { get; }
            internal long Ordinal { get; }

            internal Entry(ResumeCandidate confirmed, long ordinal)
            {
                Displayed = confirmed.Boundary.Current;
                Stage = confirmed.Stage;
                Ordinal = ordinal;
            }
        }

        // Each issued view is single-use, even when navigating back to the same entry.
        internal sealed class View
        {
            internal Entry Presentation { get; }
            internal bool IsLive { get; }

            internal View(Entry presentation, bool live)
            {
                Presentation = presentation;
                IsLive = live;
            }
        }

        private readonly long owner;
        private readonly ResumeCatalog catalog;
        private readonly List<Entry> entries = new List<Entry>();
        private Entry live;
        private View issued;
        private int index;
        private long latestOrdinal;

        internal int Count => entries.Count;
        internal bool Reviewing => live != null;

        internal ReviewHistory(long sessionGeneration, ResumeCatalog reviewed)
        {
            if (sessionGeneration < 1) throw new ArgumentOutOfRangeException(nameof(sessionGeneration));
            owner = sessionGeneration;
            catalog = reviewed ?? throw new ArgumentNullException(nameof(reviewed));
        }

        private static bool Fail(string reason, out string issue)
        {
            issue = reason;
            return false;
        }

        // Accept only the catalog's own checked boundary. A matching row or display string does
        // not establish identity. The existing rule also verifies type, speech, cast and media.
        private bool Project(long generation, long ordinal, ResumeCandidate confirmed, out Entry result, out string issue)
        {
            result = null;
            issue = null;
            if (generation != owner) return Fail("stale-owner", out issue);
            if (Reviewing) return Fail("review-active", out issue);
            if (ordinal < 1 || ordinal < latestOrdinal || entries.Count != 0 && ordinal <= entries[entries.Count - 1].Ordinal)
                return Fail("stale-presentation", out issue);
            if (confirmed?.Boundary?.Reason != StoryRunner.Wait.Confirm) return Fail("not-speech", out issue);
            var address = confirmed.Boundary.Current;
            try
            {
                var rule = catalog.Resolve(address.Resource, address.Version, address.Locale, address.Id);
                if (rule.Boundary != confirmed.Boundary) return Fail("stale-catalog", out issue);
                rule.Validate(confirmed);
                result = new Entry(confirmed, ordinal);
                return true;
            }
            catch (InvalidDataException e) { return Fail(e.Message, out issue); }
        }

        internal bool TryAppend(long generation, long ordinal, ResumeCandidate confirmed, out string issue)
        {
            if (!Project(generation, ordinal, confirmed, out var entry, out issue)) return false;
            entries.Add(entry);
            if (entries.Count > History.HistoryManager.HISTORY_CACHE_LIMIT) entries.RemoveAt(0);
            return true;
        }

        internal bool TryOpen(long generation, long ordinal, ResumeCandidate current, out View view, out string issue)
        {
            view = null;
            if (entries.Count == 0) return Fail("empty-history", out issue);
            if (!Project(generation, ordinal, current, out var saved, out issue)) return false;
            latestOrdinal = ordinal;
            live = saved;
            index = entries.Count - 1;
            view = issued = new View(entries[index], false);
            return true;
        }

        // Pass the owner's current immutable capture, never the presentation being inspected.
        // The caller discards this entire review object with its session. No input is forwarded.
        internal bool TryMove(long generation, long ordinal, ResumeCandidate current, View expected,
            Direction direction, out View view, out string issue)
        {
            view = null;
            issue = null;
            if (generation != owner) return Fail("stale-owner", out issue);
            if (!Reviewing || expected != issued) return Fail("stale-view", out issue);
            if (ordinal != live.Ordinal || current?.Boundary?.Current != live.Displayed || current.Stage != live.Stage)
                return Fail("stale-presentation", out issue);

            switch (direction)
            {
                case Direction.Back:
                    if (index == 0) return Fail("oldest-entry", out issue);
                    index--;
                    break;
                case Direction.Forward when index < entries.Count - 1:
                    index++;
                    break;
                case Direction.Forward:
                case Direction.Return:
                    view = new View(live, true);
                    live = null;
                    issued = null;
                    index = 0;
                    return true;
                default:
                    return Fail("invalid-direction", out issue);
            }
            view = issued = new View(entries[index], false);
            return true;
        }
    }
}
#endif
