// Offline adapter for the read-only TextAsset properties used by the production resolver.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEngine;

namespace UnityEngine
{
    public sealed class TextAsset
    {
        public byte[] bytes;
        public string text => Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
    }
}

public static class SegmentMapContracts
{
    private static int checks;
    private static void Check(bool result, string name)
    {
        if (!result) throw new InvalidDataException(name);
        Console.WriteLine("P4 map PASS " + name);
        checks++;
    }

    public static void Run(string root)
    {
        checks = 0;
        var manifest = File.ReadAllText(Path.Combine(root, "DialogueSegmentMap.txt"));
        var assets = new Dictionary<string, TextAsset>();
        foreach (string key in new[] { "Yuri event DEMO", "Yuri event DEMO_eng", "Tsumugi Dream DEMO",
            "Tsumugi Dream DEMO_eng", "Honda event DEMO", "Honda event DEMO_eng", "Natasha Dream DEMO",
            "Natasha Dream DEMO_eng", "testing/Load2" })
            assets["Dialogue Files/" + key] = new TextAsset {
                bytes = File.ReadAllBytes(Path.Combine(root, "Dialogue Files", key + ".txt"))
            };
        TextAsset Load(string key) => assets.GetValueOrDefault(key);
        Check(DialogueSegmentMap.TryCreate(manifest, Load, out var map, out var line) && map.Count >= 774,
            "checked-in subset, error row " + line);

        const string resource = "Dialogue Files/test";
        const string prefix = "goldfish-segments|1|dialogue-1\n" + resource + "|zh-Hans|";
        const string a = "demo/main/first@1", b = "demo/main/second@1";
        const string same = "narrator \"same\"";
        var sample = new TextAsset { bytes = Encoding.UTF8.GetBytes(same + "\n" + same) };
        assets[resource] = sample;
        var header = prefix + DialogueSegmentMap.Version(sample) + "\n";
        var body = "1|1|root|" + a + "\n2|1|root|" + b;
        var valid = header + body;

        void Reject(string input, string name)
        {
            Check(!DialogueSegmentMap.TryCreate(input, Load, out var broken, out int row) &&
                broken == null && row > 0, name);
        }

        Reject("", "empty map");
        Reject(valid.Replace("dialogue-1", "dialogue-2"), "wrong parser revision");
        Reject(valid.Replace("|1|dialogue", "|2|dialogue"), "future schema");
        Reject(valid.Replace("zh-Hans", "missing"), "unsupported locale");
        Reject(valid.Replace("Files/test", "Files/Test"), "wrong resource case");
        Reject(valid.Replace(b, a), "duplicate unit on repeated text");
        Reject(valid.Replace("2|1", "1|1"), "ambiguous span");
        Reject(valid.Replace("2|1", "2|2"), "missing part");
        Reject(valid.Replace("2|1", "3|1"), "missing line");
        Reject(valid.Replace("root", "If@1>"), "missing return");
        Reject(valid.Replace("@1", "@0"), "invalid semantic revision");
        Reject(valid + "\n" + valid.Substring(valid.IndexOf('\n') + 1), "duplicate document");

        Conversation Active(string locale, TextAsset asset)
        {
            var lines = asset.text.Split('\n').ToList();
            var result = new Conversation(lines);
            result.SetOrigin(new DialogueOrigin(resource, locale, DialogueSegmentMap.Version(asset), lines));
            return result;
        }
        Check(DialogueSegmentMap.TryCreate(valid, Load, out map, out _), "repeated text with separate identities");
        var active = Active("zh-Hans", sample);
        var first = active.SegmentSource(active.GetProgress(), 1);
        Check(map.Resolve(active, first).Single() == "zh-Hans:" + a, "first explicit key");
        active.SetProgress(1);
        Check(map.Resolve(active, active.SegmentSource(active.GetProgress(), 1)).Single() == "zh-Hans:" + b &&
            map.Resolve(active, first) == null, "second key and stale observation");
        var en = Active("en", sample);
        Check(map.Resolve(en, en.SegmentSource(en.GetProgress(), 1)) == null, "no locale fallback");
        Check(map.Resolve(active, null) == null && map.Resolve(null, first) == null, "missing provenance");
        var previous = active.SegmentSource(active.GetProgress(), 1);
        active.GetLines()[0] = same + " ";
        Check(map.Resolve(active, previous) == null, "mutated live context");

        var edited = new TextAsset { bytes = Encoding.UTF8.GetBytes("narrator \"new\"\n" + sample.text) };
        assets[resource] = edited;
        Reject(valid, "old manifest against inserted source");
        var moved = Active("zh-Hans", edited);
        moved.SetProgress(1);
        Check(map.Resolve(moved, moved.SegmentSource(moved.GetProgress(), 1)) == null, "already loaded map rejects new edition");
        string rebound = prefix + DialogueSegmentMap.Version(edited) + "\n2|1|root|" + a + "\n3|1|root|" + b;
        Check(DialogueSegmentMap.TryCreate(rebound, Load, out map, out _) &&
            map.Resolve(moved, moved.SegmentSource(moved.GetProgress(), 1)).Single() == "zh-Hans:" + a, "reviewed move preserves key");
        moved.SetProgress(0);
        Check(map.Resolve(moved, moved.SegmentSource(moved.GetProgress(), 1)) == null, "inserted speech stays unknown");

        var branch = new TextAsset { bytes = Encoding.UTF8.GetBytes("choice \"pick\"\n{\n-a\n" + same +
            "\n-b\n" + same + "\n}\nreturn") };
        assets[resource] = branch;
        var routeMap = prefix + DialogueSegmentMap.Version(branch) +
            "\n4|1|Choice0@1>8|" + a + "\n6|1|Choice1@1>8|" + b;
        Check(DialogueSegmentMap.TryCreate(routeMap, Load, out map, out _), "reviewed choice arms");
        var parent = Active("zh-Hans", branch);
        string Resolve(int index, int option, int resume)
        {
            var lines = new List<string> { same };
            var child = new Conversation(lines);
            child.SetOrigin(parent.Origin.Child(DialogueOrigin.Route.Choice, option, 0, resume, lines,
                new List<int> { index }));
            return map.Resolve(child, child.SegmentSource(child.GetProgress(), 1))?.Single();
        }
        Check(Resolve(3, 0, 7) == "zh-Hans:" + a && Resolve(5, 1, 7) == "zh-Hans:" + b,
            "identical arm speech remains separate");
        Check(Resolve(3, 1, 7) == null && Resolve(3, 0, 6) == null && Resolve(3, 0, 99) == null,
            "wrong arm, wrong return and missing return");
        string[] nested = { "choice \"outer\"", "{", "-left", "if ($test > 0)", "{", same, "}",
            "resumeInner", "-right", "other", "}", "resumeOuter" };
        var deep = new TextAsset { bytes = Encoding.UTF8.GetBytes(string.Join("\n", nested)) };
        assets[resource] = deep;
        var deepMap = prefix + DialogueSegmentMap.Version(deep) + "\n6|1|Choice0@1>12/If@4>8|" + a;
        Check(DialogueSegmentMap.TryCreate(deepMap, Load, out map, out _), "nested manifest");
        var rootOrigin = Active("zh-Hans", deep).Origin;
        string Nested(int outerOption, int outerReturn, int innerReturn)
        {
            var outer = rootOrigin.Child(DialogueOrigin.Route.Choice, outerOption, 0, outerReturn,
                nested.Skip(3).Take(5).ToList(), new List<int> { 3, 4, 5, 6, 7 });
            var lines = new List<string> { same };
            var leaf = new Conversation(lines);
            leaf.SetOrigin(outer.Child(DialogueOrigin.Route.If, null, 0, innerReturn, lines, new List<int> { 2 }));
            return map.Resolve(leaf, leaf.SegmentSource(0, 1))?.Single();
        }
        Check(Nested(0, 11, 4) == "zh-Hans:" + a, "complete nested path");
        Check(Nested(1, 11, 4) == null && Nested(0, 10, 4) == null && Nested(0, 11, 5) == null,
            "different ancestor, outer return or inner overrun");
        Reject(deepMap.Replace("If@4>8", "If@4>9"), "invalid resume boundary");
        Console.WriteLine($"P4 map exit checks={checks} failures=0");
    }
}
