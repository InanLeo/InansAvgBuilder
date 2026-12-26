#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using History;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;
using Probe = VISUALNOVEL.LegacyResumePreflight;
using Outcome = VISUALNOVEL.LegacyResumePreflight.Outcome;

// Copy into the isolated Assets root, never a live project. Use only generated decoded JSON.
public static class LegacyPreflightTrial
{
    private const string Key = "Dialogue Files/Yuri event DEMO";
    private const string Zh = "zh-Hans";
    private const string En = "en";
    private const string Chinese = "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B";
    private const string English = "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13";
    private static int checks, samples;
    private static Probe.Edition zh, en;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(label);
        checks++;
    }

    private static string Hash(string s)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s)));
    }

    private static HistoryState State() => new HistoryState
    {
        dialogue = new DialogueData { currentSpeaker = "Honda", currentDialogue = "Synthetic" },
        characters = new List<CharacterData>(), graphics = new List<GraphicData>(), audio = new List<AudioData>()
    };

    private static string Inline(int at, params string[] lines) => JsonUtility.ToJson(
        new VN_ConversationData { progress = at, conversation = lines.ToList() });

    private static string Range(int start = 215, int end = 216, int at = 1, string key = Key) =>
        JsonUtility.ToJson(new VN_ConversationdataCompressed
        {
            fileName = key, startIndex = start, endIndex = end, Compressedprogress = at
        });

    private static VNGameSave Save(params string[] queue) => new VNGameSave
    {
        newGame = false, slotNumber = 1, activeState = State(), activeConversations = queue,
        variables = Array.Empty<VN_VariableData>(), historyLogs = Array.Empty<HistoryState>()
    };

    private static Probe.Report Inspect(string json, Outcome expected, string issue, string locale = Zh,
        Probe.Edition[] editions = null, int slot = 1)
    {
        var session = VNManager.Session;
        var file = VNGameSave.activeFile;
        var queue = session.PendingQueue;
        var databases = session.Databases;
        string digest = Hash(json);
        var report = Probe.Inspect(json, slot, locale, editions ?? new[] { zh, en });
        string observed = report.Result + "/" + string.Join(",", report.Issues);
        Check(report.Result == expected && report.Issues.Contains(issue), "expected " + issue + ", got " + observed);
        Check(expected != Outcome.ReadFailure || report.Locations.Count == 0 && report.Issues.Count == 1,
            "partial evidence escaped a read failure");
        Check(Hash(json) == digest && session == VNManager.Session && file == VNGameSave.activeFile &&
            queue == session.PendingQueue && databases == session.Databases,
            "changed input, queue, file, variables or session");
        samples++;
        return report;
    }

    public static void Begin()
    {
        checks = samples = 0;
        Check(Application.isBatchMode && !EditorApplication.isPlaying && Application.companyName == "P0Isolation" &&
            Application.productName == "GoldfishP6a608d004" &&
            !Directory.Exists(Path.Combine(Directory.GetParent(Application.dataPath).FullName, ".git")), "unsafe project");
        var scene = SceneManager.GetActiveScene();
        zh = new Probe.Edition(Key, Zh, Chinese);
        en = new Probe.Edition(Key, En, English);
        try
        {
            new Probe.Edition(Key, Zh, English);
            throw new InvalidOperationException("wrong pinned hash accepted");
        }
        catch (InvalidDataException e) { Check(e.Message == "unverified-edition", "edition diagnostic"); }

        const Outcome reject = Outcome.ReadFailure, insufficient = Outcome.InsufficientData, choose = Outcome.PlayerChoiceRequired;
        string Json(params string[] queue) => JsonUtility.ToJson(Save(queue));
        string full = Inline(216, zh.Lines.ToArray());
        string slice = Inline(1, zh.Lines.Skip(215).Take(2).ToArray());
        string english = Inline(1, en.Lines.Skip(215).Take(2).ToArray());
        foreach (var item in new[] { full, slice, english })
        {
            bool translated = item == english;
            var report = Inspect(Json(item), insufficient, "missing-source-provenance", translated ? En : Zh);
            var loc = report.Locations.Single();
            Check(loc.Source.Version == (translated ? English : Chinese) && loc.Inline &&
                loc.CursorRow == 217 && loc.FirstRow == (item == full ? 1 : 216), "exact reviewed slice");
            var original = JsonUtility.FromJson<VN_ConversationData>(item);
            Check(loc.Source.Lines.Skip(loc.FirstRow - 1).Take(loc.LastRow - loc.FirstRow + 1)
                .SequenceEqual(original.conversation), "slice changed");
            Check(report.Issues.Contains("missing-segment-and-wait") && report.Issues.Contains("missing-branch-evidence") &&
                report.Issues.Contains("unverified-stage"), "unproved runtime");
        }
        string honda = Inline(1, en.Lines.Skip(213).Take(2).ToArray());
        var englishHonda = Inspect(Json(honda), insufficient, "empty-stage-records", En);
        Check(englishHonda.Locations.Single().CursorRow == 215 && en.Lines[214].StartsWith("HondaL ", StringComparison.Ordinal),
            "translated speaker location was guessed from the other locale");
        var reference = Json(Range());
        foreach (string language in new[] { Zh, En })
        {
            var report = Inspect(reference, choose, "divergent-cursor", language);
            var a = report.Locations.Single(m => m.Source.Locale == Zh);
            var b = report.Locations.Single(m => m.Source.Locale == En);
            Check(!a.Inline && !b.Inline && a.CursorRow == 217 && b.CursorRow == 217 &&
                a.Source.Lines[216].StartsWith("HondaL ", StringComparison.Ordinal) &&
                b.Source.Lines[216].StartsWith("Asako ", StringComparison.Ordinal) &&
                report.Issues.Contains("ambiguous-reference"), "QA 30a70e0 cursor drift");
        }
        Inspect(reference, insufficient, "reference-without-edition", Zh, new[] { zh });
        Inspect(Json(slice), choose, "wrong-locale", En);
        Inspect(Json(english), choose, "wrong-locale", Zh);
        Inspect(Json(Inline(0, "")), choose, "ambiguous-inline");
        Inspect(Json(Inline(1, "wrong prefix", zh.Lines[216])), insufficient, "unmatched-inline");
        Inspect(Json(Range(key: "../unknown")), insufficient, "unknown-reference");
        Inspect(Json(Range(end: 999999)), insufficient, "range-outside-edition");
        Inspect(Json(slice, english), insufficient, "no-common-locale");
        var tail = Inspect(Json(slice, Range(at: 2)), choose, "missing-branch-evidence");
        Check(tail.Locations.Where(l => l.QueueIndex == 1).All(l => !l.CursorRow.HasValue),
            "completed parent got a fabricated row");
        Inspect(Json(slice, Range(at: 3)), reject, "invalid-progress");
        Inspect(Json(Range(at: 2)), reject, "exhausted-head");
        Inspect(Json(Range(start: 217)), reject, "invalid-range");
        Inspect(Json(Range(end: int.MaxValue)), reject, "invalid-range");
        Inspect(Json(Range(at: -1)), reject, "invalid-progress");
        Inspect(Json(slice, "{"), reject, "malformed");
        Inspect(Json(Inline(0)), reject, "empty-inline");
        Inspect(Json(Inline(1, "one row")), reject, "exhausted-head");
        Inspect(Json(Inline(-1, "one row")), reject, "invalid-progress");
        Inspect(Json(), reject, "missing-queue");
        Inspect(Json(Enumerable.Repeat(slice, 129).ToArray()), reject, "oversized-queue");
        Inspect(reference, reject, "wrong-slot", Zh, null, 2);
        Inspect(reference, reject, "invalid-catalog", Zh, new[] { zh, zh });
        Inspect(reference, reject, "unknown-locale", "ja");
        Inspect(reference.Insert(1, "\"schemaVersion\":999,"), reject, "unsupported-version");
        Inspect(Json(slice, Range().Insert(1, "\"version\":2,")), reject, "unsupported-version");
        Inspect(reference.Insert(1, "\"slotNumber\":1,"), reject, "malformed");
        Inspect(reference.Insert(1, "\"extra\":true,"), reject, "unverified-layout");
        Inspect(reference.Substring(0, reference.Length - 1), reject, "malformed");
        Inspect(reference + "{}", reject, "malformed");
        Inspect(new string('x', 4194305), reject, "oversized");
        Inspect("{}", reject, "missing-dialogue");

        Inspect(reference.Replace("\"graphics\":[]", "\"graphics\":null"), reject, "missing-stage-records");
        Inspect(reference.Replace("\"variables\":[]", "\"variables\":null"), reject, "missing-variables");
        Inspect(reference.Replace("\"historyLogs\":[]", "\"historyLogs\":null"), reject, "missing-history");
        Inspect(Json(slice.Insert(1, "\"fileName\":\"dual\",")), reject, "unverified-layout");
        var invalid = Save(slice);
        invalid.slotNumber = 0;
        Inspect(JsonUtility.ToJson(invalid), reject, "wrong-slot", Zh, null, 0);
        invalid.slotNumber = 1;
        invalid.newGame = true;
        Inspect(JsonUtility.ToJson(invalid), reject, "new-game");

        var legacy = Save(slice);
        legacy.activeState.characters.Add(new CharacterData { characterName = "HondaL", displayName = "Honda",
            enabled = true, animationJSON = "opaque", dataJSON = "opaque" });
        legacy.activeState.graphics.Add(new GraphicData { panelName = "Cinematic", layers = new List<GraphicData.LayerData>() });
        Inspect(JsonUtility.ToJson(legacy), insufficient, "unsupported-stage-records");
        legacy.variables = new[] { new VN_VariableData { name = "QA.code", value = "007" } };
        legacy.historyLogs = new[] { State() };
        string decoded = JsonUtility.ToJson(legacy);
        var result = Inspect(decoded, insufficient, "ambiguous-scalar");
        Check(result.Issues.Contains("untyped-variables") && result.Issues.Contains("unverified-history") &&
            JsonUtility.FromJson<VNGameSave>(decoded).variables.Single().value == "007", "lost raw variable");
        foreach (var scalar in new[] { "true", "1.25", "-7" })
        {
            legacy.variables[0].value = scalar;
            Inspect(JsonUtility.ToJson(legacy), insufficient, "ambiguous-scalar");
        }
        legacy.variables[0].value = "plain";
        Inspect(JsonUtility.ToJson(legacy), insufficient, "untyped-variables");
        legacy.variables = new[] { legacy.variables[0], legacy.variables[0] };
        Inspect(JsonUtility.ToJson(legacy), reject, "duplicate-variable");
        legacy.variables = Array.Empty<VN_VariableData>();
        legacy.historyLogs = Enumerable.Repeat(State(), 101).ToArray();
        Inspect(JsonUtility.ToJson(legacy), reject, "oversized-history");
        Check(DIALOGUE.DialogueSegmentMap.Version(Resources.Load<TextAsset>(zh.Resource)) == Chinese &&
            DIALOGUE.DialogueSegmentMap.Version(Resources.Load<TextAsset>(en.Resource)) == English, "changed source assets");
        Check(scene == SceneManager.GetActiveScene() && !EditorApplication.isPlaying, "scene activation");
        Debug.Log($"P7 legacy preflight samples={samples} checks={checks} conversions=0");
    }
}
#endif
