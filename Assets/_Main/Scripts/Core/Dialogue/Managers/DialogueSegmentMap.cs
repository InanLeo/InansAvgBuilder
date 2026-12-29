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
#if UNITY_EDITOR
            public string ExecutionVersion;
#endif
            public readonly Dictionary<(int row, int part), (string route, IReadOnlyList<string> units)> Entries = new();
        }

        private DialogueSegmentMap() { }
        public int Count { get; private set; }

        // Keep parsing independent of a live session. The caller supplies the same imported assets
        // as playback. A validation failure never exposes a partially populated map.
        public static bool TryCreate(string text, Func<string, TextAsset> load, out DialogueSegmentMap map,
            out int errorLine)
        {
            (string body, string version) Read(string key)
            {
                var asset = load(key);
                return asset == null ? default : (asset.text, Version(asset));
            }
            return TryParse(text, load == null ? null : Read, out map, out errorLine);
        }

#if UNITY_EDITOR
        // Exact map file editions. The checked-in LF and private CRLF inventories
        // contain the same entries. Receipts and drafts retain the actual byte hash.
        public const string ProjectMap = "BBED03461D303B480A5B6A48C504ABD5332A369A9484AFA77B09F8C7E1041D6E";
        public const string TrialMap = "A0E0E9D59AA89264189188EEF4415672AD5B12744643810759B16E8F1AC95970";

        // Local production receipts supplement authoring only. The isolated runner
        // and its hard-pinned source reader never consume an authoring receipt.
        public static bool AuthoringVersion(string digest, string key = null, string version = null)
        {
            var seen = new HashSet<string>();
            bool matched = key == null;
            while (digest != ProjectMap && digest != TrialMap)
            {
                if (digest == null || !Regex.IsMatch(digest, @"\A[A-F0-9]{64}\z") || !seen.Add(digest)) return false;
                string file = "GoldfishDirector/Publications/" + digest + "/receipt";
                if (!File.Exists(file) || new FileInfo(file).Length > 1024) return false;
                var record = File.ReadAllLines(file);
                if (record.Length != 5 || record[4] != digest) return false;
                if (!matched && record[0] == key)
                {
                    if (record[3] != version) return false;
                    matched = true;
                }
                digest = record[2];
            }
            return matched;
        }
        public static DialogueSegmentMap CreateReviewed(byte[] manifest, Func<string, byte[]> load)
        {
            string digest = manifest == null ? null : DialogueSourceEdition.Digest(manifest);
            if (load == null || !AuthoringVersion(digest))
                throw new InvalidDataException("unreviewed-segment-map");
            (string, string, string) Read(string key, string locale)
            {
                var source = DialogueSourceEdition.ReadAuthoring(key, locale, load(key), digest);
                return (source.Text, source.RawVersion, source.ExecutionVersion);
            }
            string text = new System.Text.UTF8Encoding(false, true).GetString(manifest);
            if (!Parse(text, Read, out var map, out int line) || map.documents.Count != 9 || map.Count != 1117)
                throw new InvalidDataException("invalid-reviewed-map: " + line);
            return map;
        }
#endif

        // The offline reader supplies the same text and exact byte digest as the imported asset.
        internal static bool TryParse(string text, Func<string, (string body, string version)> read,
            out DialogueSegmentMap map, out int errorLine)
        {
            (string, string, string) Read(string key, string locale)
            {
                var value = read(key);
                return (value.body, value.version, null);
            }
            return Parse(text, read == null ? null : Read, out map, out errorLine);
        }

        private static bool Parse(string text, Func<string, string, (string, string, string)> read,
            out DialogueSegmentMap map, out int errorLine)
        {
            map = null;
            errorLine = 1;
            if (text == null || read == null) return false;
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
                    var (body, version, execution) = read(key, locale);
                    if (body == null || version != fields[2]) return false;
                    lines = body.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    document = new Document { Version = fields[2] };
#if UNITY_EDITOR
                    document.ExecutionVersion = execution;
#endif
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

#if UNITY_EDITOR
        // Read-only Director association. Resolve the two independent parent
        // identities. Line numbers are results of this proof, never inputs.
        public bool TryBind(DialogueSourceEdition source, DialogueSourceEdition parent,
            DialogueSourceEdition.FieldId origin, out DialogueSourceEdition.Field from,
            out DialogueSourceEdition.Field target, out string reason)
        {
            from = target = default;
            reason = "field-edition";
            bool Reviewed(DialogueSourceEdition edition, out Document record)
            {
                record = null;
                return edition != null && documents.TryGetValue((edition.ResourceKey, edition.Locale), out record) &&
                    record.Version == edition.RawVersion && record.ExecutionVersion == edition.ExecutionVersion;
            }
            if (!origin.Edition.Matches(source) || !Reviewed(source, out var left) || !Reviewed(parent, out var right) ||
                source.Locale != "zh-Hans" || parent.Locale != "en" || source.ResourceKey + "_eng" != parent.ResourceKey ||
                source.Policy != DialogueSourceEdition.ReviewedUtf8 || parent.Policy != DialogueSourceEdition.Reviewed936)
                return false;
            reason = "field-role";
            if (origin.Role != "speech.body" || origin.Ordinal != 0) return false;
            reason = "field-owner";
            const string language = "zh-Hans:";
            if (origin.Owner == null || !origin.Owner.StartsWith(language, StringComparison.Ordinal)) return false;
            // These two translated units were explicitly paired by the reviewed
            // pilot. Other units require the same canonical owner on both sides.
            string owner = origin.Owner.Substring(language.Length) switch
            {
                "yuri/speech/ud5d796bcdfe90ed5@1" => "yuri/speech/u8c869c64bdb88f79@1",
                "yuri/speech/u9f307b2d91b06cc0@1" => "yuri/speech/ubd9065297c7cc27f@1",
                var canonical => canonical
            };
            var destination = new DialogueSourceEdition.FieldId(new DialogueSourceEdition.EditionId(parent),
                "en:" + owner, origin.Role, origin.Ordinal);
            if (!LiteralField(left, source, origin, out var a) || !LiteralField(right, parent, destination, out var b))
            {
                reason = "field-unpaired-or-protected";
                return false;
            }
            reason = "field-context";
            if (a.Protection != b.Protection || a.Route != b.Route) return false;
            from = a;
            target = b;
            reason = null;
            return true;
        }

        private bool LiteralField(Document document, DialogueSourceEdition edition,
            DialogueSourceEdition.FieldId id, out DialogueSourceEdition.Field field)
        {
            field = default;
            foreach (var entry in document.Entries)
            {
                var (route, units) = entry.Value;
                if (units.Count != 1 || units[0] != id.Owner) continue;
                if (route != "root" || entry.Key.part != 1 || field.Line != 0) return false;
                var lines = edition.Text.Split(new[] { "\r\n" }, StringSplitOptions.None);
                int line = entry.Key.row;
                if (line < 1 || line > lines.Length) return false;
                string text = lines[line - 1];
                var (who, body, commands) = DialogueParser.RipConent(text);
                if (string.IsNullOrWhiteSpace(who) || string.IsNullOrWhiteSpace(body) ||
                    !string.IsNullOrWhiteSpace(commands) || text != who + " \"" + body + "\"" ||
                    body.IndexOfAny(new[] { '<', '>', '{', '}', '$', '\\', '"', '\r', '\n' }) >= 0 ||
                    new DL_DIALOGUE_DATA(body).segments.Count != 1) return false;
                int start = text.IndexOf('"') + 1;
                field = new DialogueSourceEdition.Field(this, id, line, 1, start, body, route, text.Substring(0, start));
            }
            return field.Line != 0;
        }
#endif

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
