// Offline P4 contract fixture. Keep outside Assets. Run Tests/SegmentIdentity.ps1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DIALOGUE;
using VISUALNOVEL;

// Only the speaker's vector fields and the parser's command injection boundary need stand-ins.
// No runtime variable expansion, command dispatch or Unity serialization is exercised.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero => default;
    }
}

public static class TagManager
{
    public static string Inject(string command) => command;
}

public static class SegmentIdentity
{
    // Row and part are one-based source span locators within one reviewed edition only.
    // Part zero is a non-reading instruction. Read units include a semantic revision.
    private record Anchor(int Row, int Part, string Key, params string[] Units);
    private record Resume(string Edition, string Current, string Next, string[] Returns);
    private record Profile(int Schema, string[] Read);

    private sealed class Map
    {
        private readonly Dictionary<string, Anchor> entries = new();
        private readonly Dictionary<(int, int), Anchor> spans = new();
        private readonly string[] source;
        public readonly string Edition;

        public Map(string edition, string[] lines, params Anchor[] anchors)
        {
            Edition = edition;
            source = lines.ToArray();
            var units = new HashSet<string>();
            foreach (var a in anchors)
            {
                if (a.Row < 1 || a.Row > lines.Length || a.Part < 0 ||
                    string.IsNullOrWhiteSpace(lines[a.Row - 1]) || string.IsNullOrWhiteSpace(a.Key) ||
                    !spans.TryAdd((a.Row, a.Part), a) || !entries.TryAdd(a.Key, a) ||
                    a.Units.Any(u => string.IsNullOrWhiteSpace(u) || !units.Add(u)) ||
                    (a.Part == 0) != (a.Units.Length == 0))
                    throw new InvalidDataException("Invalid or ambiguous anchor " + a.Key);

                if (a.Part == 0) continue;
                var line = DialogueParser.Parse(lines[a.Row - 1]);
                if (!line.hasDialogue || a.Part > line.dialoguesData.segments.Count ||
                    string.IsNullOrWhiteSpace(line.dialoguesData.segments[a.Part - 1].dialogues))
                    throw new InvalidDataException("Missing segment " + a.Key);
            }
        }

        // Bind once against the full reviewed source, never against a restored child slice.
        public Func<int, int, Anchor> Bind(string edition, string[] live)
        {
            if (edition != Edition || live == null || !source.SequenceEqual(live)) return (_, _) => null;
            return (row, part) => spans.GetValueOrDefault((row, part));
        }

        public Anchor Resolve(string edition, string key) =>
            edition == Edition && key != null ? entries.GetValueOrDefault(key) : null;

        public bool Accepts(Resume saved, Resume expected) =>
            saved.Edition == Edition && expected.Edition == Edition && saved.Current == expected.Current && saved.Next == expected.Next &&
            saved.Returns != null && saved.Returns.SequenceEqual(expected.Returns) &&
            saved.Returns.Append(saved.Current).Append(saved.Next).All(k => k != null && entries.ContainsKey(k));
    }

    private static bool Read(Anchor anchor, HashSet<string> seen) =>
        anchor != null && anchor.Units.Length > 0 && anchor.Units.All(seen.Contains);

    private static int checks;

    private static void Check(bool pass, string description)
    {
        if (!pass) throw new InvalidDataException(description);
        Console.WriteLine("P4 identity PASS " + description);
        checks++;
    }

    private static void Reject(Action action, string description)
    {
        try { action(); }
        catch (InvalidDataException) { Check(true, description); return; }
        throw new InvalidDataException("Accepted " + description);
    }

    // Compare original bytes before lossy decoding. Only Git checkout line endings may vary.
    private static string[] Snapshot(string root, string name, string expected)
    {
        var bytes = File.ReadAllBytes(Path.Combine(root, name + ".txt"));
        var normalized = Encoding.Latin1.GetString(bytes).Replace("\r\n", "\n");
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(normalized)));
        Check(digest == expected, name + " reviewed source snapshot");
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8);
        var rows = new List<string>();
        while (reader.ReadLine() is string row) rows.Add(row);
        return rows.ToArray();
    }

    private static void Natasha(string root)
    {
        var zh = Snapshot(root, "Natasha Dream DEMO", "CAAE011BD2EF9B03A4A7FF4478FD5C851FE1FD09457E555807C07F3C826B3F8E");
        var en = Snapshot(root, "Natasha Dream DEMO_eng", "5CA8171EB16EDD54D5044E23361C612925265413D9C3507369007F34FF1D6A68");
        Check(zh.Length == 490 && en.Length == 486 && en.Sum(s => s.Count(c => c == '\uFFFD')) == 22,
            "source shape matches prior import diagnostics");
        Check(zh[357].Contains("Background15") && zh[358].StartsWith("ClearLayerMedia") &&
            zh.Skip(357).Take(2).SequenceEqual(en.Skip(353).Take(2)) &&
            en.Skip(357).Take(2).All(string.IsNullOrWhiteSpace), "358-359 vs 354-355 and silent range drift");
        const string action = "natasha/main/room/background";
        const string clear = "natasha/main/room/clear";
        const string seat = "natasha/main/room/seat";
        const string draft = "natasha/main/room/draft";
        const string sweat = "natasha/main/room/sweat";
        Map Room(string edition, string[] lines, int first, string locale) => new Map(edition, lines,
            new Anchor(first, 0, action), new Anchor(first + 1, 0, clear),
            new Anchor(first + 2, 1, seat, locale + "/" + seat + "@1"),
            new Anchor(first + 3, 1, draft, locale + "/" + draft + "@1"),
            new Anchor(first + 6, 1, sweat, locale + "/" + sweat + "@1"));
        var cn = Room("zh-v1", zh, 358, "zh");
        var english = Room("en-v1", en, 354, "en");
        var seen = new HashSet<string>(cn.Resolve("zh-v1", seat).Units);
        Check(cn.Resolve("zh-v1", seat).Row == 360 && english.Resolve("en-v1", seat).Row == 356 &&
            en[355].Contains("Natasha sat") && en[359].Contains("forehead"), "following speech has separate source spans");
        Check(Read(cn.Resolve("zh-v1", seat), seen) && !Read(english.Resolve("en-v1", seat), seen) &&
            !Read(cn.Resolve("zh-v1", draft), seen), "no implicit locale or adjacent read credit");
        Check(!Read(cn.Resolve("zh-v1", action), seen) && !Read(english.Resolve("zh-v1", seat), seen),
            "command and wrong edition fail closed");

        var one = DialogueParser.Parse(zh[26]);
        var split = en.Skip(26).Take(2).Select(DialogueParser.Parse).ToArray();
        Check(one.hasSpeaker && one.dialoguesData.segments.Count == 1 &&
            split.All(s => !s.hasSpeaker && s.dialoguesData.segments.Count == 1),
            "27 vs 27-28 split loses speaker");
        Check(DialogueParser.Parse(zh[63]).dialoguesData.segments.Count == 6 &&
            DialogueParser.Parse(en[63]).dialoguesData.segments.Count == 7,
            "64 has unequal timed segments");
        foreach (var (map, source, first) in new[] { (cn, zh, 360), (english, en, 356) })
        {
            var lookup = map.Bind(map.Edition, source);
            var profile = Reload(new Profile(1, lookup(first, 1).Units.Concat(lookup(first + 4, 1).Units).ToArray()));
            var credit = RestoreProfile(profile);
            Check(Read(lookup(first, 1), credit) && !Read(lookup(first + 1, 1), credit) &&
                Read(lookup(first + 4, 1), credit), map.Edition + " read-unread-read after reload");
            Check(lookup(27, 1) == null && lookup(28, 1) == null && lookup(64, 7) == null,
                map.Edition + " split and extra signal unmapped");
        }
        Check(cn.Bind("zh-v1", en)(360, 1) == null, "locale substitution cannot reuse a reviewed edition");
    }

    private static void Flowers(string root)
    {
        var lines = Snapshot(root, "testing/Load2", "931273B94C4A042CFAFB5D00A84712F3D4738FE0EFF5D22B2F71F1A2AB6D895A");
        const string raelin = "flowers/higher-raelin/result/answer@1";
        const string stella = "flowers/higher-stella/result/answer@1";
        var map = new Map("flowers-zh", lines,
            new Anchor(13, 0, "flowers/raelin/reward"), new Anchor(15, 0, "flowers/stella/reward"),
            new Anchor(18, 0, "flowers/root/compare"),
            new Anchor(20, 1, raelin, raelin), new Anchor(24, 1, stella, stella));
        Check(lines[12].Trim() == "$Raelin.love += 10" && lines[14].Trim() == "$Stella.love += 10" &&
            lines[17].StartsWith("if ") && lines[19].Contains("with Raelin") && lines[23].Contains("with Stella"),
            "Load2 reward arms and subsequent condition are distinct");
        var lookup = map.Bind("flowers-zh", lines);
        var seen = RestoreProfile(Reload(new Profile(1, lookup(20, 1).Units)));
        Check(Read(lookup(20, 1), seen) && !Read(lookup(13, 0), seen) && !Read(lookup(24, 1), seen),
            "Load2 reload credits one narration only");
        Check(!Read(map.Resolve("flowers-zh", stella), seen) && !Read(map.Resolve("flowers-en", raelin), seen),
            "no sibling or invented English flower credit");
    }

    private static T Reload<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value));

    private static void Nested()
    {
        // Same arm text and return markers as BranchContracts. Test the desired links only.
        const string same = "narrator \"same $p4Number\"";
        string[] lines = {
            "choice \"outer\"", "{", "-path", "choice \"nested\"", "{", "-inside",
            "if ($p4Number > 0)", "{", same, "}", "else", "{", same, "}", "innerReturn",
            "-alternate", "other", "}", "outerReturn", "-outside", "outside", "}", "rootReturn"
        };
        const string yes = "nested/path/inside/positive/speech@1";
        const string no = "nested/path/inside/negative/speech@1";
        const string inner = "nested/path/inside/return";
        const string outer = "nested/path/return";
        const string root = "nested/root/return";
        var anchors = new[] {
            new Anchor(9, 1, yes, yes), new Anchor(13, 1, no, no),
            new Anchor(15, 0, inner), new Anchor(19, 0, outer), new Anchor(23, 0, root)
        };
        var original = new Map("nested-v1", lines, anchors);
        var expected = new Resume("nested-v1", yes, inner, new[] { outer, root });
        var restored = Reload(expected);
        Check(original.Accepts(restored, expected) &&
            restored.Returns.Prepend(restored.Next).Select(k => lines[original.Resolve(restored.Edition, k).Row - 1])
                .SequenceEqual(new[] { "innerReturn", "outerReturn", "rootReturn" }),
            "current, next and ordered returns round-trip");
        Check(!original.Accepts(restored with { Current = no }, expected) &&
            !original.Accepts(restored with { Next = outer }, expected) &&
            !original.Accepts(restored with { Returns = new[] { root, outer } }, expected) &&
            !original.Accepts(restored with { Returns = new[] { outer } }, expected),
            "reject substituted arm, skipped and reordered returns");

        var inserted = lines.Prepend("narrator \"inserted\"").ToArray();
        Check(original.Bind("nested-v1", inserted)(9, 1) == null &&
            original.Bind("nested-v1", new[] { same })(1, 1) == null, "reject inserted and partial sources under old label");
        var rebound = new Map("nested-v2", inserted, anchors.Select(a => a with { Row = a.Row + 1 }).ToArray());
        var seen = RestoreProfile(Reload(new Profile(1, new[] { yes })));
        Check(inserted[8] == "{" && !rebound.Accepts(restored, expected) &&
            !Read(rebound.Resolve(restored.Edition, yes), seen), "stale edition blocked after insertion");
        Check(Read(rebound.Resolve("nested-v2", yes), seen) && !Read(rebound.Resolve("nested-v2", no), seen) &&
            inserted[rebound.Resolve("nested-v2", yes).Row - 1] == same &&
            inserted[rebound.Resolve("nested-v2", no).Row - 1] == same,
            "explicit new spans retain one arm only despite identical source");
        var updated = expected with { Edition = "nested-v2" };
        Check(rebound.Accepts(Reload(updated), updated) &&
            inserted[rebound.Resolve(updated.Edition, updated.Next).Row - 1] == "innerReturn",
            "explicitly rebound resume resolves after insertion");

        var revised = (string[])lines.Clone();
        revised[8] = "narrator \"changed meaning\"";
        Check(original.Bind("nested-v1", revised)(9, 1) == null, "same-size edit invalidates previous manifest");
        var edited = new Map("nested-v3", revised,
            anchors[0] with { Units = new[] { "nested/path/inside/positive/speech@2" } });
        Check(!Read(edited.Resolve("nested-v3", yes), seen), "semantic edit needs fresh credit");
        Reject(() => new Map("bad", lines, anchors[0], anchors[1] with { Key = yes }), "duplicate identity");
        Reject(() => new Map("bad", lines, anchors[0], anchors[1] with { Row = 9 }), "conflicting span");
        Reject(() => new Map("bad", lines, anchors[0], anchors[1] with { Units = new[] { yes } }), "reused unit");
        Reject(() => new Map("bad", lines, anchors[0] with { Part = 2 }), "invalid segment");

        var inline = new Conversation(new List<string> { same });
        var legacy = new VN_ConversationData { conversation = inline.GetLines(), progress = inline.GetProgress() };
        var range = new VN_ConversationdataCompressed { fileName = "nested", startIndex = 8, endIndex = 8 };
        Check(legacy.conversation[legacy.progress] == lines[12] && inserted[range.startIndex] != same &&
            new[] { legacy.GetType(), range.GetType() }.All(t => t.GetFields().All(f =>
                new[] { "conversation", "progress", "fileName", "startIndex", "endIndex", "Compressedprogress" }.Contains(f.Name))),
            "legacy DTOs lack branch, edition and segment evidence");
    }

    private static HashSet<string> RestoreProfile(Profile profile) =>
        profile?.Schema == 1 && profile.Read != null && !profile.Read.Any(string.IsNullOrWhiteSpace)
            ? new HashSet<string>(profile.Read) : new HashSet<string>();

    private static void Split()
    {
        // Synthetic author-approved equivalence. Real Natasha translations remain unresolved.
        const string start = "demo/main/call/greeting@1";
        const string end = "demo/main/call/request@1";
        const string whole = "demo/main/call/whole";
        const string last = "demo/main/exit/goodbye@1";
        var split = new Map("split", new[] { "narrator \"Hello{a}Please wait\"", "narrator \"Bye\"" },
            new Anchor(1, 1, start, start), new Anchor(1, 2, end, end), new Anchor(2, 1, last, last));
        var merged = new Map("merged", new[] { "narrator \"Hello. Please wait.\"" },
            new Anchor(1, 1, whole, start, end));
        var saved = Reload(new Profile(1, new[] { start, last }.Concat(
            Enumerable.Range(1, 101).Select(i => "test/other/" + i)).ToArray()));
        var seen = RestoreProfile(saved);
        Check(seen.Count == 103 && seen.Contains(start), "read evidence survives more than 100 later entries");
        Check(RestoreProfile(null).Count == 0 && RestoreProfile(saved with { Schema = 2 }).Count == 0 &&
            RestoreProfile(saved with { Read = null }).Count == 0, "absent, future and incomplete profiles provide no credit");
        var order = new[] { start, end, last }.Select(k => split.Resolve("split", k)).ToArray();
        Check(order.Select(a => Read(a, seen)).SequenceEqual(new[] { true, false, true }),
            "read-unread-read survives JSON round-trip within and across rows");
        var combined = merged.Resolve("merged", whole);
        Check(!Read(combined, seen), "partial split cannot skip merged speech");
        seen.UnionWith(order[1].Units);
        Check(Read(combined, seen), "complete split covers merged speech");
        var reverse = RestoreProfile(Reload(new Profile(1, combined.Units)));
        Check(order.Take(2).All(a => Read(a, reverse)) && !Read(order[2], reverse),
            "merged speech covers only explicitly linked parts");
    }

    public static void Run(string root)
    {
        checks = 0;
        Natasha(root);
        Flowers(root);
        Nested();
        Split();
        Console.WriteLine($"P4 identity exit checks={checks} failures=0");
    }
}
