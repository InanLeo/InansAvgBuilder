#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DIALOGUE;
using VISUALNOVEL;

// Run without a scene or a VM session. Compile beside the Editor sources with Unity's C# references.
// An explicit text-input site permits testing the candidate codec without speech, assets or native APIs.
public static class ResumeMemoryContracts
{
    private static int checks;
    private static void Require(bool value, string label)
    {
        if (!value) throw new InvalidDataException(label);
        checks++;
    }

    private static string Seal(string text)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "") + "\n" +
            text.Length.ToString("D8", CultureInfo.InvariantCulture) + "\n" + text;
    }

    public static int Run()
    {
        checks = 0;
        const string locale = "zh-Hans";
        var rows = new List<string> { "input \"Name\"", "SetPlayerName(<input>)" };
        var source = new Conversation(rows);
        source.SetOrigin(new DialogueOrigin("Tests/Memory", locale, "unit-test", rows));
        var assign = new ResumeAddress(source.Origin, "zh-Hans:test/input/assign@1", 2);
        var values = new Dictionary<string, object>
        {
            ["name"] = "007", ["date"] = "2026-12-26T12:00:00.000Z", ["flag"] = false, ["min"] = int.MinValue,
            ["max"] = int.MaxValue, ["pi"] = Math.PI, ["tiny"] = float.Epsilon, ["huge"] = double.MaxValue,
            ["escaped"] = "台词\n\t\\\"\u0000\U0001F41F", ["empty"] = ""
        };
        var types = new Dictionary<string, Type>();
        foreach (var item in values) types.Add(item.Key, item.Value.GetType());
        var rule = new ResumeRule(null, source, StoryRunner.Wait.TextInput, 0, assign, Array.Empty<ResumeAddress>(),
            types, null, "zh-Hans:test/input/name@1", "Name");
        var catalog = new ResumeCatalog(locale, rule);
        var original = new ResumeCandidate(rule.Boundary, null, values);
        string encoded = ResumeMemory.Encode(original);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "fr-FR", "zh-CN", "en-US" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                Require(ResumeMemory.TryPrepare(encoded, catalog, out var result, out var issue), issue);
                Require(ResumeMemory.Encode(result) == encoded, "culture changed encoding");
                foreach (var item in values)
                    Require(result.Variables[item.Key].Equals(item.Value), "variable changed: " + item.Key);
            }
        }
        finally { CultureInfo.CurrentCulture = culture; }

        void Reject(string envelope)
        {
            Require(!ResumeMemory.TryPrepare(envelope, catalog, out var result, out var issue) && result == null &&
                !string.IsNullOrWhiteSpace(issue), "accepted malformed candidate");
        }
        Reject(null);
        for (int i = 0; i < encoded.Length; i++)
        {
            Reject(encoded.Substring(0, i));
            var edit = encoded.ToCharArray();
            edit[i] = (char)(edit[i] ^ 1);
            Reject(new string(edit));
        }
        string body = encoded.Substring(74);
        foreach (string token in new[] { "null", "{}", "[]", "0", "true", "1e400", "\"text\"", "{\"$type\":\"unknown\"}" })
        {
            Reject(Seal(token));
            Reject(Seal(body.Replace("\"stage\":null", "\"stage\":" + token) + (token == "null" ? " " : "")));
            string replaced = Seal(body.Replace("\"007\"", token));
            if (token == "\"text\"")
                Require(ResumeMemory.TryPrepare(replaced, catalog, out var changed, out _) &&
                    changed.Variables["name"].Equals("text"), "different well-typed string");
            else Reject(replaced);
        }
        Reject(Seal(body.Replace("\"007\"", "\"unpaired\\uD800\"")));
        Reject(Seal(new string('[', 200) + new string(']', 200)));
        Reject(Seal(body + "{}"));
        Reject(Seal(body + new string(' ', 1024 * 1024)));
        return checks;
    }

    public static void Main() => Console.WriteLine("P7 codec checks=" + Run());
}
#endif
