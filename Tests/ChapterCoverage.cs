// Offline only. SegmentIdentity.ps1 compiles this beside the production parser and resolver.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DIALOGUE;
using UnityEngine;
using Signal = DIALOGUE.DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal;

public static partial class ChapterCoverage
{
    private const string BaseHash = "841A7C3EBAF90EB20674DB89399473687F57FD74B16EFFF142107FA0EAFCA2C4";
    private const string Approved = "37467E852B5587D85849221B9F1FB1E466B93D2D03B0B4DBACAC37D7804F2B0A";
    private const string Complete = "BBED03461D303B480A5B6A48C504ABD5332A369A9484AFA77B09F8C7E1041D6E";
    private const string Tsumugi = "Dialogue Files/Tsumugi Dream DEMO";
    private const string Honda = "Dialogue Files/Honda event DEMO";
    private record Edition(string Chapter, string Resource, string Locale, string Version, int Speech, int Eligible);
    private static readonly Edition[] Pair =
    {
        new("tsumugi", Tsumugi, "zh-Hans", "1948C1B71EC8D04CAD91618B0987B3E9620DB5E839B89ED1BE64BD28C13F547A", 102, 89),
        new("tsumugi", Tsumugi + "_eng", "en", "37F92DD797DE7A3B05807E4390A8B234B6CD3FEE5E4D4F2A7C7C8E549D42A7FF", 100, 89),
        new("honda", Honda, "zh-Hans", "6614094C90AF41AF5476D7D4D9CB94D925F7034CE991B43C8C8132269615DCFA", 142, 131),
        new("honda", Honda + "_eng", "en", "793AE7C39CAB2F7F10A6C086FDD8E0353D136E8F78178A4F62A0C9B9075F20B2", 139, 130)
    };

    private record Part(int Row, int Number, string Start, string Wait, string Status);
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidDataException(message);
    }

    private static List<Part> Inspect(Edition edition, TextAsset asset)
    {
        Require(DialogueSegmentMap.Version(asset) == edition.Version, "Unreviewed edition " + edition.Resource);
        var result = new List<Part>();
        bool quick = false;
        using var reader = new StringReader(asset.text);
        string raw;
        int row = 0;
        while ((raw = reader.ReadLine()) != null)
        {
            row++;
            var text = raw.Trim();
            if (text.Length == 0)
            {
                result.Add(new(row, 0, "-", "-", "blank"));
                continue;
            }

            if (edition.Resource == Flowers && Control(text) is string control)
            {
                result.Add(new(row, 0, "-", "-", control));
                continue;
            }

            var line = DialogueParser.Parse(raw);
            // Reject unreviewed control flow. Never flatten a new branch into root.
            string speaker = line.speakerData?.charName.ToLowerInvariant();
            Require(speaker != "choice" && speaker != "input" && !text.StartsWith("if", StringComparison.Ordinal) &&
                !text.StartsWith("$") && text != "{" && text != "}", "Logical line requires route review " + row);
            if (!line.hasDialogue)
            {
                bool next = line.commandData.commands.Any(c => c.name.Equals("next", StringComparison.OrdinalIgnoreCase));
                quick |= next;
                result.Add(new(row, 0, "-", "-", next ? "next" : "command"));
                continue;
            }

            var parts = line.dialoguesData.segments;
            for (int i = 0; i < parts.Count; i++)
            {
                bool last = i + 1 == parts.Count;
                var following = last ? Signal.NONE : parts[i + 1].startSignal;
                // WaitForDialogueSegmentSignalToBeTriggered runs before installing the following part.
                string wait = last ? "line" : following == Signal.A ? "append" :
                    following == Signal.C ? "clear" : "-";
                string status;
                if (string.IsNullOrWhiteSpace(parts[i].dialogues)) status = "empty";
                else if (quick) status = "authored-quick";
                else if (line.hasComands) status = "mixed-command";
                else if (edition.Resource == Flowers && text.StartsWith("#")) status = "raw-heading";
                else if (edition.Resource == Flowers && row == 71) status = "unverified-self-comparison";
                else if (text.Count(c => c == '"') != 2 || !text.EndsWith("\"")) status = "unsupported-quotes";
                else if (wait == "-") status = "before-" + following;
                else status = "eligible";
                result.Add(new(row, i + 1, parts[i].startSignal.ToString(), wait, status));
            }
            quick = false;
        }
        Require(!quick && result.Count(x => x.Number > 0 && x.Status != "empty") == edition.Speech &&
            result.Count(x => x.Status == "eligible") == edition.Eligible, "Review boundary changes " + edition.Locale);
        return result;
    }

    // One-time allocation against the exact pre-expansion manifest. No file writes, no runtime derivation.
    // Resource and locale have separate allocation pools. Only the stored keys survive editorial revisions.
    private static string Allocate(Edition edition, Func<string, TextAsset> load, int through = 0)
    {
        var parts = Inspect(edition, load(edition.Resource));
        var additions = new StringBuilder();
        int serial = 0;
        foreach (var p in parts.Where(p => p.Status == "eligible" && p.Row > through))
        {
            if (edition.Chapter == "natasha" && (edition.Locale == "en" ? p.Row is 356 or 357 : p.Row is 360 or 361))
                continue; // Reviewed room units.
            if (edition.Resource == Flowers && p.Row is 20 or 24) continue; // Reviewed outcomes.
            string token = Hash(FormattableString.Invariant($"allocation-1|{edition.Resource}|{edition.Locale}|{++serial}"))
                .Substring(0, 16).ToLowerInvariant();
            additions.Append(FormattableString.Invariant($"\n{p.Row}|{p.Number}|{Route(edition, p.Row)}|{edition.Chapter}/speech/u{token}@1"));
        }
        return additions.ToString();
    }

    private static string Replay(string manifest, Func<string, TextAsset> load, bool yuriOnly)
    {
        int start = manifest.IndexOf(Tsumugi + "|", StringComparison.Ordinal);
        string seed = start < 0 ? manifest : manifest.Substring(0, start);
        if (yuriOnly)
        {
            string yuri = ReplayYuri(seed, load);
            Require(Hash(yuri) == BaseHash, "Changed original bindings.");
            return start < 0 ? yuri : yuri + manifest.Substring(start);
        }

        Require(Hash(seed) == BaseHash, "Expected all 335 original bindings at a24c5e4.");
        var proposal = new StringBuilder(seed);
        foreach (var edition in Pair)
            proposal.Append(edition.Resource).Append('|').Append(edition.Locale).Append('|')
                .Append(edition.Version).Append(Allocate(edition, load)).Append('\n');
        string result = proposal.ToString();
        Require(manifest == seed || manifest == result, "Refusing to replace existing assignments.");
        return result;
    }

    public static void Run(string root, bool inventory, bool propose, bool yuriOnly)
    {
        string ReadFile(string key) => Path.Combine(root, key + ".txt");
        var cache = new Dictionary<string, TextAsset>(StringComparer.Ordinal);
        TextAsset Load(string key)
        {
            if (!cache.TryGetValue(key, out var file))
                cache.Add(key, file = new TextAsset { bytes = File.ReadAllBytes(ReadFile(key)) });
            return file;
        }

        string manifest = File.ReadAllText(ReadFile("DialogueSegmentMap")).Replace("\r\n", "\n");
        if (propose) manifest = Expand(manifest, Load, yuriOnly);
        bool original = yuriOnly && Hash(manifest) == BaseHash;
        bool prior = yuriOnly && Hash(manifest) == Approved;
        Require(original || prior || Hash(manifest) == Complete, "Review changed assignments, SHA-256 " + Hash(manifest));
        Require(DialogueSegmentMap.TryCreate(manifest, Load, out var map, out int error) &&
            map.Count == (original ? 335 : prior ? 774 : 1117), "Invalid coverage manifest at row " + error);

        if (!inventory && !propose) CheckReplay(manifest, Load);
        if (inventory) Console.WriteLine((yuriOnly ? "" : "chapter,route,") + "locale,row,part,start,wait,status,unit");
        foreach (var edition in yuriOnly ? Yuri : Yuri.Concat(Pair).Concat(Remaining))
        {
            var asset = Load(edition.Resource);
            var inspected = Inspect(edition, asset);
            var lines = asset.text.Replace("\r\n", "\n").Split('\n').ToList();
            var current = new Conversation(lines);
            current.SetOrigin(new DialogueOrigin(edition.Resource, edition.Locale, edition.Version, lines));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in inspected)
            {
                var resolved = Resolve(map, current, edition, p);
                string id = resolved?.Single();
                if (p.Status == "eligible")
                    Require(id != null && id.StartsWith(edition.Locale + ":", StringComparison.Ordinal) &&
                        ids.Add(id), $"Missing or reused unit at {edition.Locale} {p.Row}.{p.Number}");
                else
                    Require(id == null, $"Unexpected credit at {edition.Locale} {p.Row}.{p.Number}");
                if (inventory)
                    Console.WriteLine((yuriOnly ? "" : edition.Chapter + "," + (p.Number == 0 ? "-" : Route(edition, p.Row)) + ",") +
                        $"{edition.Locale},{p.Row},{p.Number},{p.Start},{p.Wait},{p.Status},{id}");
            }

            var target = inspected.First(p => p.Status == "eligible");
            int index = target.Row - 1;
            var split = lines.ToArray();
            split[index] = "narrator \"A{a}B\"";
            foreach (string altered in new[] { "narrator \"insert\"\n" + asset.text,
                string.Join("\n", split) })
            {
                var changed = new TextAsset { bytes = Encoding.UTF8.GetBytes(altered) };
                Require(!DialogueSegmentMap.TryCreate(manifest, k => k == edition.Resource ? changed : Load(k),
                    out var rejected, out _) && rejected == null, "Edited source accepted");
                var body = altered.Split('\n').ToList();
                var other = new Conversation(body, index);
                other.SetOrigin(new DialogueOrigin(edition.Resource, edition.Locale, DialogueSegmentMap.Version(changed), body));
                Require(map.Resolve(other, other.SegmentSource(index, target.Number)) == null, "Stale resolver accepted edit");
            }
            if (!inventory && !propose)
                Console.WriteLine($"{edition.Chapter} {edition.Locale} mapped={ids.Count}/{edition.Speech} " +
                    string.Join(" ", inspected.GroupBy(p => p.Status).Select(g => $"{g.Key}={g.Count()}")));
        }
        if (propose) Console.Write(manifest);
    }
}
