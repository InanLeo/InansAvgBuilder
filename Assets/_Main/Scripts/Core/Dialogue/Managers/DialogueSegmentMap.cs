using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DIALOGUE
{
    // Optional, immutable after validation. Only an explicit, complete binding can return read units.
    public sealed class DialogueSegmentMap
    {
        public const string Resource = "DialogueSegmentMap";
        private const string Header = "goldfish-segments|1|dialogue-1";
        private readonly Dictionary<(string key, string locale), Document> documents = new();

        private sealed class Document
        {
            public string Version;
            public readonly Dictionary<(int row, int part), (string route, IReadOnlyList<string> units)> Entries = new();
        }

        private DialogueSegmentMap() { }
        public int Count { get; private set; }

        // Keep parsing independent of a live session. The caller supplies the same imported assets
        // as playback. A validation failure never exposes a partially populated map.
        public static bool TryCreate(string text, Func<string, TextAsset> load, out DialogueSegmentMap map,
            out int errorLine)
        {
            map = null;
            errorLine = 1;
            if (text == null || load == null) return false;
            using var reader = new StringReader(text);
            if (reader.ReadLine() != Header) return false;

            var candidate = new DialogueSegmentMap();
            var used = new HashSet<string>(StringComparer.Ordinal);
            Document document = null;
            string locale = null;
            string[] lines = null;
            string raw;
            while ((raw = reader.ReadLine()) != null)
            {
                errorLine++;
                if (raw.Length == 0 || raw.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] fields = raw.Split('|');
                if (fields.Length == 3)
                {
                    if (document != null && document.Entries.Count == 0) return false;
                    string key = fields[0];
                    locale = fields[1];
                    if (!key.StartsWith("Dialogue Files/", StringComparison.Ordinal) ||
                        (locale != "zh-Hans" && locale != "en") || candidate.documents.ContainsKey((key, locale)))
                        return false;
                    var asset = load(key);
                    if (asset == null || Version(asset) != fields[2]) return false;
                    lines = asset.text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    document = new Document { Version = fields[2] };
                    candidate.documents.Add((key, locale), document);
                    continue;
                }

                if (document == null || fields.Length != 4 ||
                    !Positive(fields[0], out int row) || !Positive(fields[1], out int part) ||
                    row > lines.Length || !Speech(lines[row - 1], part) ||
                    !ValidRoute(fields[2], lines, row) || document.Entries.ContainsKey((row, part))) return false;

                var units = fields[3].Split(',');
                for (int i = 0; i < units.Length; i++)
                {
                    if (!Regex.IsMatch(units[i], @"\A[a-z][a-z0-9-]*(/[a-z][a-z0-9-]*){2,}@[1-9][0-9]*\z"))
                        return false;
                    // Never merge two languages just because an author used the same local spelling.
                    units[i] = locale + ":" + units[i];
                    if (!used.Add(units[i])) return false;
                }
                document.Entries.Add((row, part), (fields[2], Array.AsReadOnly(units)));
                candidate.Count++;
            }
            if (document == null || document.Entries.Count == 0) return false;
            errorLine = 0;
            map = candidate;
            return true;
        }

        public static string Version(TextAsset asset)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(asset.bytes)).Replace("-", "");
        }

        private static bool Positive(string text, out int value) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) &&
            value > 0 && text[0] != '0';

        // Limit the first schema to standalone quoted speech. Avoid command parsing and injection.
        private static bool Speech(string raw, int part)
        {
            string line = raw.Trim();
            int first = line.IndexOf('"');
            if (first < 0 || line.IndexOf('"', first + 1) != line.Length - 1) return false;
            string speaker = line.Substring(0, first).Trim();
            if (speaker.Equals("choice", StringComparison.OrdinalIgnoreCase) ||
                speaker.Equals("input", StringComparison.OrdinalIgnoreCase) ||
                speaker.StartsWith("if", StringComparison.Ordinal) || speaker.Contains("(") ||
                speaker.StartsWith("$", StringComparison.Ordinal)) return false;
            var speech = new DL_DIALOGUE_DATA(line.Substring(first + 1, line.Length - first - 2));
            return part <= speech.segments.Count && !string.IsNullOrWhiteSpace(speech.segments[part - 1].dialogues);
        }

        private static bool ValidRoute(string route, string[] lines, int row)
        {
            if (route == "root") return true;
            int lastHeader = 0;
            int lastReturn = int.MaxValue;
            foreach (var frame in route.Split('/'))
            {
                var match = Regex.Match(frame, @"\A(If|Else|Choice(?:0|[1-9][0-9]*))@([0-9]+)>([0-9]+)\z");
                if (!match.Success || !Positive(match.Groups[2].Value, out int header) ||
                    !Positive(match.Groups[3].Value, out int resume) ||
                    header <= lastHeader || header >= row || resume <= row || resume > lines.Length || resume >= lastReturn ||
                    lines[resume - 2].Trim() != "}") return false;
                string keyword = frame.StartsWith("Choice", StringComparison.Ordinal) ? "choice" : "if";
                if (!lines[header - 1].TrimStart().StartsWith(keyword, StringComparison.OrdinalIgnoreCase)) return false;
                lastHeader = header;
                lastReturn = resume;
            }
            return true;
        }

        // Null means unknown. Never consult text similarity, history, another locale or the nearest row.
        public IReadOnlyList<string> Resolve(Conversation active, DialogueSegmentSource? observed)
        {
            if (active == null || !observed.HasValue) return null;
            var source = observed.Value;
            var origin = source.Origin;
            if (origin == null || origin != active.Origin || origin.SourceLine(active.GetProgress()) != source.Line ||
                !documents.TryGetValue((origin.ResourceKey, origin.Locale), out var document) ||
                document.Version != origin.Version ||
                !document.Entries.TryGetValue((source.Line, source.Segment), out var entry)) return null;
            return Route(origin) == entry.route ? entry.units : null;
        }

        private static string Route(DialogueOrigin origin)
        {
            if (origin.Parent == null) return "root";
            var frames = new Stack<string>();
            for (var p = origin; p.Parent != null; p = p.Parent)
            {
                if (!p.BranchLine.HasValue || !p.ReturnLine.HasValue ||
                    (p.Branch == DialogueOrigin.Route.Choice) != p.ChoiceIndex.HasValue) return null;
                frames.Push(FormattableString.Invariant($"{p.Branch}{p.ChoiceIndex}@{p.BranchLine}>{p.ReturnLine}"));
            }
            return string.Join("/", frames);
        }
    }
}
