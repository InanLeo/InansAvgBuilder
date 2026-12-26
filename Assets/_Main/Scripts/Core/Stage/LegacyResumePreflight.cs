#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace VISUALNOVEL
{
    // Input starts after the legacy storage decoder. No path, activation, fallback or candidate API.
    internal static class LegacyResumePreflight
    {
        internal enum Outcome { ReadFailure, InsufficientData, PlayerChoiceRequired }

        // Only the caller can supply reviewed editions. Never load a key found in the JSON.
        internal sealed class Edition
        {
            internal readonly string LegacyKey, Resource, Locale, Version;
            internal readonly IReadOnlyList<string> Lines;

            internal Edition(string key, string locale, string pinnedVersion)
            {
                const string prefix = "Dialogue Files/";
                if (key == null || !key.StartsWith(prefix, StringComparison.Ordinal) ||
                    key.Length == prefix.Length || key.Substring(prefix.Length).IndexOfAny(new[] { '/', '\\', ':' }) >= 0 ||
                    key.Contains("..") || key.EndsWith("_eng", StringComparison.Ordinal) ||
                    (locale != "zh-Hans" && locale != "en")) throw new ArgumentException("unsupported-edition");
                LegacyKey = key;
                Locale = locale;
                Resource = locale == "en" ? key + "_eng" : key;
                var asset = Resources.Load<TextAsset>(Resource);
                if (asset == null || DialogueSegmentMap.Version(asset) != pinnedVersion)
                    throw new InvalidDataException("unverified-edition");
                Version = pinnedVersion;
                var lines = new List<string>();
                using var reader = new StringReader(asset.text);
                while (reader.ReadLine() is string line) lines.Add(line);
                Lines = lines.AsReadOnly();
            }
        }

        // A match describes a possible physical location, never an instruction or segment ID.
        internal sealed class Location
        {
            internal readonly int QueueIndex, FirstRow, LastRow;
            internal readonly int? CursorRow;
            internal readonly Edition Source;
            internal readonly bool Inline;

            internal Location(int index, Edition source, bool inline, int start, int count, int progress)
            {
                QueueIndex = index;
                Source = source;
                Inline = inline;
                FirstRow = start + 1;
                LastRow = start + count;
                CursorRow = progress == count ? (int?)null : FirstRow + progress;
            }
        }

        internal sealed class Report
        {
            internal readonly Outcome Result;
            internal readonly IReadOnlyList<string> Issues;
            internal readonly IReadOnlyList<Location> Locations;

            internal Report(Outcome result, List<string> issues, List<Location> locations)
            {
                Result = result;
                Issues = issues.AsReadOnly();
                Locations = locations.AsReadOnly();
            }
        }

        private static Report Failed(string reason) =>
            new Report(Outcome.ReadFailure, new List<string> { reason }, new List<Location>());

        // Accept only the compact writer shape this build can reproduce, including every nested
        // conversation string. Check version markers before calling the permissive Unity decoder.
        private static T Decode<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("empty-json");
            using var reader = new JsonTextReader(new StringReader(json)) { MaxDepth = 32, DateParseHandling = DateParseHandling.None };
            var obj = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new InvalidDataException("trailing-json");
            foreach (var field in obj.Descendants().OfType<JProperty>())
            {
                if (field.Name == "schemaVersion" || field.Name == "schema" || field.Name == "version")
                    throw new InvalidDataException("unsupported-version");
                if (field.Value.Type == JTokenType.Float &&
                    (double.IsNaN((double)field.Value) || double.IsInfinity((double)field.Value)))
                    throw new InvalidDataException("nonfinite");
            }
            if (typeof(T) == typeof(VNGameSave))
            {
                if (obj["activeState"] is not JObject state || state["dialogue"] is not JObject)
                    throw new InvalidDataException("missing-dialogue");
                if (state["characters"] is not JArray || state["graphics"] is not JArray || state["audio"] is not JArray)
                    throw new InvalidDataException("missing-stage-records");
                if (obj["activeConversations"] is not JArray queue || queue.Count == 0)
                    throw new InvalidDataException("missing-queue");
                if (obj["variables"] is not JArray) throw new InvalidDataException("missing-variables");
                if (obj["historyLogs"] is not JArray) throw new InvalidDataException("missing-history");
            }
            var value = JsonUtility.FromJson<T>(json);
            if (value == null || JsonUtility.ToJson(value) != json)
                throw new InvalidDataException("unverified-layout");
            return value;
        }

        private static void CheckProgress(int index, int progress, int count)
        {
            if (progress < 0 || progress > count) throw new InvalidDataException("invalid-progress");
            if (progress == count && index == 0) throw new InvalidDataException("exhausted-head");
        }

        private static List<Location> Locate(string json, int index, Edition[] editions, List<string> issues)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("empty-conversation");
            var matches = new List<Location>();
            if (json.StartsWith("{\"conversation\":", StringComparison.Ordinal))
            {
                var data = Decode<VN_ConversationData>(json);
                var lines = data.conversation;
                if (lines == null || lines.Count == 0) throw new InvalidDataException("empty-inline");
                CheckProgress(index, data.progress, lines.Count);
                foreach (var edition in editions)
                {
                    // Require the entire contiguous slice. Never align by the current text alone.
                    for (int i = 0; i <= edition.Lines.Count - lines.Count; i++)
                    {
                        if (edition.Lines[i] != lines[0]) continue;
                        int n = 1;
                        while (n < lines.Count && lines[n] == edition.Lines[i + n]) n++;
                        if (n == lines.Count) matches.Add(new Location(index, edition, true, i, n, data.progress));
                        if (matches.Count > 256) throw new InvalidDataException("too-many-matches");
                    }
                }
                if (matches.Count == 0) issues.Add("unmatched-inline");
                else if (matches.Count > 1) issues.Add("ambiguous-inline");
            }
            else
            {
                var data = Decode<VN_ConversationdataCompressed>(json);
                if (string.IsNullOrWhiteSpace(data.fileName)) throw new InvalidDataException("missing-reference");
                if (data.startIndex < 0 || data.endIndex < data.startIndex || data.endIndex == int.MaxValue)
                    throw new InvalidDataException("invalid-range");
                int count = data.endIndex - data.startIndex + 1;
                CheckProgress(index, data.Compressedprogress, count);
                var sources = editions.Where(e => e.LegacyKey == data.fileName).ToList();
                if (sources.Count == 0) issues.Add("unknown-reference");
                foreach (var source in sources)
                {
                    if (data.endIndex >= source.Lines.Count)
                    {
                        issues.Add("range-outside-edition");
                        continue;
                    }
                    matches.Add(new Location(index, source, false, data.startIndex, count, data.Compressedprogress));
                }
                issues.Add("reference-without-edition");
                if (matches.Count > 1)
                {
                    issues.Add("ambiguous-reference");
                    if (matches.Where(m => m.CursorRow.HasValue)
                        .Select(m => m.Source.Lines[m.CursorRow.Value - 1]).Distinct(StringComparer.Ordinal).Count() > 1)
                        issues.Add("divergent-cursor");
                }
            }
            return matches;
        }

        internal static Report Inspect(string decoded, int expectedSlot, string locale, params Edition[] reviewed)
        {
            if (locale != "zh-Hans" && locale != "en") return Failed("unknown-locale");
            if (reviewed == null || reviewed.Length == 0 || reviewed.Any(e => e == null) ||
                reviewed.GroupBy(e => (e.Resource, e.Locale)).Any(g => g.Count() != 1))
                return Failed("invalid-catalog");
            try
            {
                if (decoded == null) return Failed("empty-json");
                if (decoded.Length > 4194304 || new UTF8Encoding(false, true).GetByteCount(decoded) > 4194304)
                    return Failed("oversized");
                var save = Decode<VNGameSave>(decoded);
                if (save.newGame) return Failed("new-game");
                if (expectedSlot < 1 || save.slotNumber != expectedSlot) return Failed("wrong-slot");
                if (save.activeConversations.Length > 128) return Failed("oversized-queue");
                if (save.historyLogs.Length > History.HistoryManager.HISTORY_CACHE_LIMIT) return Failed("oversized-history");
                if (save.historyLogs.Any(h => h?.dialogue == null)) return Failed("invalid-history");

                var issues = new List<string>();
                var locations = new List<Location>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in save.variables)
                {
                    if (string.IsNullOrWhiteSpace(item?.name) || item.value == null) return Failed("invalid-variable");
                    if (!names.Add(item.name)) return Failed("duplicate-variable");
                    // Diagnostic only. Never use the parsed scalar to recover an original type.
                    if (bool.TryParse(item.value, out _) ||
                        double.TryParse(item.value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                        issues.Add("ambiguous-scalar");
                }
                if (names.Count > 0) issues.Add("untyped-variables");

                bool choice = false;
                bool unknown = false;
                for (int i = 0; i < save.activeConversations.Length; i++)
                {
                    var found = Locate(save.activeConversations[i], i, reviewed, issues);
                    locations.AddRange(found);
                    if (found.Count == 0) unknown = true;
                    if (found.Count > 1) choice = true;
                    if (found.Count > 0 && found.All(m => m.Source.Locale != locale))
                    {
                        issues.Add("wrong-locale");
                        choice = true;
                    }
                }
                if (!unknown && save.activeConversations.Length > 1 &&
                    !reviewed.Any(e => Enumerable.Range(0, save.activeConversations.Length)
                        .All(i => locations.Any(m => m.QueueIndex == i && m.Source.Locale == e.Locale))))
                {
                    issues.Add("no-common-locale");
                    unknown = true;
                }
                issues.Add("missing-source-provenance");
                issues.Add("missing-segment-and-wait");
                issues.Add("missing-branch-evidence");
                issues.Add("unverified-stage");
                var stage = save.activeState;
                issues.Add(stage.characters.Count + stage.graphics.Count + stage.audio.Count == 0
                    ? "empty-stage-records" : "unsupported-stage-records");
                if (save.historyLogs.Length != 0) issues.Add("unverified-history");
                return new Report(choice && !unknown ? Outcome.PlayerChoiceRequired : Outcome.InsufficientData,
                    issues.Distinct(StringComparer.Ordinal).ToList(), locations);
            }
            catch (InvalidDataException e) { return Failed(e.Message); }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is InvalidOperationException ||
                e is UnityException || e is OverflowException || e is FormatException)
            {
                return Failed("malformed");
            }
        }
    }
}
#endif
