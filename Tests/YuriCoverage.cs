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

public static class YuriCoverage
{
    private const string Key = "Dialogue Files/Yuri event DEMO";
    private const string Opening = "8|2|root|yuri/opening/salesman@1";
    private const string Seed = "7C757952F08F77EFBDDF3B5F6F4480C72CA2FA152BF15347E1F508CBFE78E97C";
    private record Edition(string Resource, string Locale, string Version, int Speech, int Eligible);
    private static readonly Edition[] Editions =
    {
        new(Key, "zh-Hans", "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B", 267, 168),
        new(Key + "_eng", "en", "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13", 223, 161)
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

            var line = DialogueParser.Parse(raw);
            // Only these pinned, linear documents are supported. Never flatten a new branch into root.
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
    private static string Propose(string manifest, Func<string, TextAsset> load)
    {
        Require(Hash(manifest) == Seed, "Proposal requires the original twelve-entry seed at 15d01dc.");
        foreach (var edition in Editions)
        {
            var parts = Inspect(edition, load(edition.Resource));
            int header = manifest.IndexOf(edition.Resource + "|" + edition.Locale + "|" + edition.Version,
                StringComparison.Ordinal);
            int end = manifest.IndexOf(Opening, header, StringComparison.Ordinal) + Opening.Length;
            var additions = new StringBuilder();
            int serial = 0;
            foreach (var p in parts.Where(p => p.Status == "eligible" && p.Row > 8))
            {
                string token = Hash(FormattableString.Invariant($"allocation-1|{edition.Resource}|{edition.Locale}|{++serial}"))
                    .Substring(0, 16).ToLowerInvariant();
                additions.Append(FormattableString.Invariant($"\n{p.Row}|{p.Number}|root|yuri/speech/u{token}@1"));
            }
            manifest = manifest.Insert(end, additions.ToString());
        }
        return manifest;
    }

    public static void Run(string root, bool inventory, bool propose)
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
        if (propose)
        {
            string seed = string.Join("\n", manifest.Split('\n').Where(x => !x.Contains("|root|yuri/speech/")));
            string replay = Propose(seed, Load);
            Require(manifest == seed || manifest == replay, "Refusing to change existing allocations.");
            manifest = replay;
        }
        Require(DialogueSegmentMap.TryCreate(manifest, Load, out var map, out int error) && map.Count >= 335,
            "Invalid coverage manifest at row " + error);
        var bindings = manifest.Split('\n').SkipWhile(x => !x.StartsWith(Key, StringComparison.Ordinal))
            .TakeWhile(x => !x.StartsWith("Dialogue Files/", StringComparison.Ordinal) ||
                x.StartsWith(Key, StringComparison.Ordinal));
        Require(Hash(string.Join("\n", bindings)) ==
            "CADA095680B5EF0DFEA4CEBAE9D12EB64D3F9605DC3A60D4E92F6B0A338A3164",
            "Review changed Yuri assignments.");
        if (inventory) Console.WriteLine("locale,row,part,start,wait,status,unit");
        foreach (var edition in Editions)
        {
            var asset = Load(edition.Resource);
            var inspected = Inspect(edition, asset);
            var lines = asset.text.Replace("\r\n", "\n").Split('\n').ToList();
            var current = new Conversation(lines);
            current.SetOrigin(new DialogueOrigin(edition.Resource, edition.Locale, edition.Version, lines));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in inspected)
            {
                current.SetProgress(p.Row - 1);
                var resolved = map.Resolve(current, current.SegmentSource(current.GetProgress(), p.Number));
                string id = resolved?.Single();
                if (p.Status == "eligible")
                    Require(id != null && id.StartsWith(edition.Locale + ":", StringComparison.Ordinal) &&
                        ids.Add(id), $"Missing or reused unit at {edition.Locale} {p.Row}.{p.Number}");
                else
                    Require(id == null, $"Unexpected credit at {edition.Locale} {p.Row}.{p.Number}");
                if (inventory)
                    Console.WriteLine($"{edition.Locale},{p.Row},{p.Number},{p.Start},{p.Wait},{p.Status},{id}");
            }

            foreach (string altered in new[] { "narrator \"insert\"\n" + asset.text,
                asset.text.Replace(lines[8], "narrator \"A{a}B\"") })
            {
                var changed = new TextAsset { bytes = Encoding.UTF8.GetBytes(altered) };
                Require(!DialogueSegmentMap.TryCreate(manifest, k => k == edition.Resource ? changed : Load(k),
                    out var rejected, out _) && rejected == null, "Edited source accepted");
                var body = altered.Split('\n').ToList();
                var other = new Conversation(body, 8);
                other.SetOrigin(new DialogueOrigin(edition.Resource, edition.Locale, DialogueSegmentMap.Version(changed), body));
                Require(map.Resolve(other, other.SegmentSource(8, 1)) == null, "Stale resolver accepted edit");
            }
            if (!inventory && !propose)
                Console.WriteLine($"Yuri {edition.Locale} mapped={ids.Count}/{edition.Speech} " +
                    string.Join(" ", inspected.GroupBy(p => p.Status).Select(g => $"{g.Key}={g.Count()}")));
        }
        if (propose) Console.Write(manifest);
    }
}
