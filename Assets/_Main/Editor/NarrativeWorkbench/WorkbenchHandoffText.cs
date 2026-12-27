using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DIALOGUE;

namespace Goldfish.Narrative.Editor
{
    // Only the existing reviewed opening is eligible. The snapshot is taken
    // from the actual isolated TextAsset after import, never from a line cursor.
    internal sealed class WorkbenchHandoffText
    {
        private readonly string[] lines;
        private readonly Dictionary<(int line, int part), string> prompts = new();
        private readonly Dictionary<(int line, int part), (int line, int part)> preceding = new();

        internal WorkbenchHandoffText(DialogueSourceEdition edition, string version)
        {
            bool approved = edition != null && edition.ResourceKey == WorkbenchGameRoute.Key &&
                edition.Locale == WorkbenchGameRoute.Locale && edition.Policy == DialogueSourceEdition.Legacy;
#if GOLDFISH_DIRECTOR_ENGLISH
            approved |= edition != null && edition.ResourceKey == WorkbenchYuriExcerpt.English &&
                edition.Locale == "en" && edition.Policy == DialogueSourceEdition.Rehearsal936;
#if GOLDFISH_DIRECTOR_CHAPTER
            approved |= edition != null && edition.ResourceKey == WorkbenchYuriExcerpt.English &&
                edition.Locale == "en" && edition.Policy == DialogueSourceEdition.ChapterRehearsal936;
#endif
#endif
            if (!approved || edition.RawVersion != version)
                throw new InvalidDataException("试演正文的来源、语言或导入版本不符。");
            lines = WorkbenchTextEvidence.Lines(edition.Text);
            // Verify() has already reconstructed every permitted change to the
            // pinned opening. Only this prefix has a reviewed, linear route.
            // Reject substitutions before Parse can inject a command argument.
            if (lines.Length < 94) throw new InvalidDataException("试演开场缺少可核对的后续停顿。");
            var prior = (0, 0);
            for (int line = 1; line <= 94; ++line)
            {
                string raw = lines[line - 1];
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (!Literal(raw)) throw new InvalidDataException($"第 {line} 行有无法核对的动态内容。");
                var data = DialogueParser.Parse(raw).dialoguesData;
                if (data == null) continue;
                int part = data.segments.Count;
                string text = Terminal(data, part);
                if (text == null) throw new InvalidDataException($"无法核对第 {line} 行的完整对白。");
                prompts.Add((line, part), text);
                // next() on 29 owns 30. The empty speed resets on 16 and
                // 26 still end in real manual waits without a mapped unit.
                if (line == 30) continue;
                preceding.Add((line, part), prior);
                prior = (line, part);
            }
        }

        // Conversation.GetLines exposes the mutable list. An unmapped trial
        // key by itself cannot distinguish valid isolation from a changed body.
        internal bool SameLines(IReadOnlyList<string> live)
        {
            if (live == null || live.Count != lines.Length) return false;
            for (int i = 0; i < lines.Length; ++i)
                if (live[i] != lines[i]) return false;
            return true;
        }

        private static bool Literal(string value) =>
            value != null && !value.Contains('$') && !value.Replace("<b>", "").Contains('<');

        // ConversationManager uses the parser's appendText to choose Build
        // or Append. Keep TMP's literal bold marker at Yuri 31. Never resolve
        // variables, time or player input while inspecting an authoring draft.
        internal static string Terminal(DL_DIALOGUE_DATA data, int part)
        {
            if (part < 1 || data?.segments?.Count != part) return null;
            var text = new StringBuilder();
            foreach (var segment in data.segments)
            {
                string value = segment.dialogues;
                if (!Literal(value)) return null;
                if (!segment.appendText) text.Clear();
                text.Append(value);
            }
            string expected = text.ToString();
            return string.IsNullOrWhiteSpace(expected) ? null : expected;
        }

        internal bool Matches(int line, int part, string actual) =>
            prompts.TryGetValue((line, part), out var expected) && actual == expected;

        internal bool Follows(int lastLine, int lastPart, int line, int part, string actual) =>
            preceding.TryGetValue((line, part), out var prior) && prior == (lastLine, lastPart) &&
            Matches(line, part, actual);

        internal static bool Complete(int count, int visible) => count > 0 && visible >= count;

        // A repeated line of identical text cannot stand in for a different
        // physical stop. The request fingerprint already includes the GUID,
        // selected target, edition, locale, dependency proof and execution code.
        internal static string Stamp(string fingerprint, int line, int part, string text)
        {
            if (fingerprint?.Length != 64 || line <= 0 || part <= 0 || string.IsNullOrWhiteSpace(text))
                throw new InvalidDataException("试演回执缺少已显示的对白或来源。");
            return WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(
                FormattableString.Invariant($"presentation/v1\n{fingerprint}\n{line}.{part}\n{text}")));
        }
    }
}
