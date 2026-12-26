// Offline only. SegmentIdentity.ps1 compiles this beside the production parser and resolver.
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

public static partial class ChapterCoverage
{
    private const string Key = "Dialogue Files/Yuri event DEMO";
    private const string Opening = "8|2|root|yuri/opening/salesman@1";
    private const string Seed = "7C757952F08F77EFBDDF3B5F6F4480C72CA2FA152BF15347E1F508CBFE78E97C";
    private static readonly Edition[] Yuri =
    {
        new("yuri", Key, "zh-Hans", "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B", 267, 168),
        new("yuri", Key + "_eng", "en", "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13", 223, 161)
    };

    // Replay the first allocation without touching later chapters.
    private static string ReplayYuri(string original, Func<string, TextAsset> load)
    {
        string manifest = string.Join("\n", original.Split('\n').Where(x => !x.Contains("|root|yuri/speech/")));
        Require(Hash(manifest) == Seed, "Proposal requires the original twelve-entry seed at 15d01dc.");
        string seed = manifest;
        foreach (var edition in Yuri)
        {
            int header = manifest.IndexOf(edition.Resource + "|" + edition.Locale + "|" + edition.Version,
                StringComparison.Ordinal);
            int end = manifest.IndexOf(Opening, header, StringComparison.Ordinal) + Opening.Length;
            manifest = manifest.Insert(end, Allocate(edition, load, 8));
        }
        Require(original == manifest || original == seed, "Changed Yuri assignments.");
        return manifest;
    }
}
