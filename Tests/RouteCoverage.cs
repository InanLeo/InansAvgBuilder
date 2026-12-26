// Offline checks for the pinned final chapter and the separate Chinese branch fixture.
using System;
using System.Collections.Generic;
using System.Linq;
using DIALOGUE;
using UnityEngine;

public static partial class ChapterCoverage
{
    private const string Natasha = "Dialogue Files/Natasha Dream DEMO";
    private const string Flowers = "Dialogue Files/testing/Load2";
    private static readonly Edition[] Remaining =
    {
        new("natasha", Natasha, "zh-Hans", "3D40C88511DBAB50FEBEA24A519C326121BFCFB8148F2F9BABD6FC5459227111", 194, 161),
        new("natasha", Natasha + "_eng", "en", "96FE5D454C269D8834BEA1154EB58DC58FA1164A44858323679689A2B65C3B98", 194, 160),
        new("flowers", Flowers, "zh-Hans", "A777E4319527473D7804C3452336F155C3CCBB113850F99BEC004177ACCA87BE", 35, 28)
    };

    // Each of these reviewed blocks has exactly one speech in each arm and a return at header + 8.
    // Keep these checks local to this edition. They do not describe general conditional syntax.
    private static readonly int[] Conditions = { 18, 29, 38, 47, 56, 65, 74, 84, 93, 116, 126, 135 };

    private static string Control(string text)
    {
        if (text.StartsWith("$")) return "assignment";
        if (text.StartsWith("choice ")) return "choice";
        if (text.StartsWith("-")) return "option";
        if (text.StartsWith("if ")) return "condition";
        if (text is "{" or "}" or "else") return "structure";
        return null;
    }

    private static string Route(Edition edition, int row)
    {
        if (edition.Resource == Flowers)
            foreach (var h in Conditions)
                if (row == h + 2 || row == h + 6)
                    return FormattableString.Invariant($"{(row == h + 2 ? "If" : "Else")}@{h}>{h + 8}");
        return "root";
    }

    private static IReadOnlyList<string> Resolve(DialogueSegmentMap map, Conversation root, Edition edition, Part part)
    {
        int index = part.Row - 1;
        root.SetProgress(index);
        var top = map.Resolve(root, root.SegmentSource(index, part.Number));
        if (Route(edition, part.Row) == "root") return top;

        Require(top == null, "A conditional observation resolved at root");
        int header = Conditions.Single(h => part.Row == h + 2 || part.Row == h + 6);
        bool positive = part.Row == header + 2;
        var lines = new List<string> { root.CurrentLine() };
        var child = new Conversation(lines);
        IReadOnlyList<string> Observe(bool yes, int resume)
        {
            child.SetOrigin(root.Origin.Child(yes ? DialogueOrigin.Route.If : DialogueOrigin.Route.Else,
                null, header - 1, resume - 1, lines, new List<int> { index }));
            Require(child.Origin != null, "Missing conditional provenance");
            return map.Resolve(child, child.SegmentSource(0, part.Number));
        }
        Require(Observe(!positive, header + 8) == null && Observe(positive, header + 9) == null,
            "A wrong arm or return resolved");
        return Observe(positive, header + 8);
    }

    private static void RejectReplay(string manifest, Func<string, TextAsset> load, string reason)
    {
        try { Expand(manifest, load, false); }
        catch (System.IO.InvalidDataException) { return; }
        throw new System.IO.InvalidDataException("Replayed " + reason);
    }

    private static void CheckReplay(string manifest, Func<string, TextAsset> load)
    {
        Require(Expand(manifest, load, false) == manifest, "Non-reproducible chapter allocation");
        var rows = manifest.Split('\n');
        string entry = rows.First(x => x.Contains("|natasha/speech/"));
        RejectReplay(manifest.Replace(entry, entry + "0"), load, "a changed local key");
        RejectReplay(manifest.Replace(entry + "\n", ""), load, "a missing local key");
        RejectReplay(manifest.Replace("room/seat@1", "room/seat@2"), load, "changed reviewed keys");
        foreach (var edition in Remaining)
        {
            var edited = new TextAsset { bytes = load(edition.Resource).bytes.Concat(new byte[] { 10 }).ToArray() };
            RejectReplay(manifest, key => key == edition.Resource ? edited : load(key), "a changed edition");
        }
        Console.WriteLine("P4 chapter replay exact, rejected three assignment edits and three source changes");
    }

    // Strip only this batch's allocation pools, then verify every earlier assignment before replay.
    private static string Expand(string manifest, Func<string, TextAsset> load, bool yuriOnly)
    {
        string seed = string.Join("\n", manifest.Split('\n').Where(x =>
            !x.Contains("|natasha/speech/") && !x.Contains("|flowers/speech/")));
        if (yuriOnly)
        {
            string yuri = Replay(seed, load, true);
            if (manifest == seed) return yuri;
            Require(yuri == seed, "Changed Yuri prefix");
            return manifest;
        }
        string prior = Replay(seed, load, false);
        Require(Hash(prior) == Approved, "Changed prior assignments");
        string result = prior;
        foreach (var edition in Remaining)
        {
            string header = edition.Resource + "|" + edition.Locale + "|" + edition.Version;
            int position = result.IndexOf(header, StringComparison.Ordinal);
            Require(position >= 0, "Missing pinned edition " + header);
            result = result.Insert(position + header.Length, Allocate(edition, load));
        }
        Require(manifest == seed || manifest == result, "Changed final chapter or sample assignments");
        return result;
    }
}
