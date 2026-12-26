#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;

// Edit mode only. Import beside the P7a and P6 trial sources in the disposable P0 project.
public static class ResumeFileStageTrial
{
    private const string Key = "Dialogue Files/Yuri event DEMO";
    private const string Locale = "zh-Hans";
    private static int checks;

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(label);
        checks++;
    }

    private static string DependencyStamp(bool substitute)
    {
        var assets = new UnityEngine.Object[]
        {
            Resources.Load<TextAsset>(Key), Resources.Load<TextAsset>(DialogueSegmentMap.Resource),
            Resources.Load<GameObject>("Character Art/Yuri/Character - [Yuri]"),
            Resources.Load<GameObject>("Character Art/Asako/Character - [Asako]"),
            Resources.Load<GameObject>("Character Art/HondaL/Character - [HondaL]"),
            Resources.Load<Texture>(FilePaths.resources_backgroundImages + (substitute ? "Background05" : "Background09")),
            Resources.Load<AudioClip>(FilePaths.resources_music + "Honda_and_Asako_maou_bgm_healing12b")
        };
        var hashes = assets.Select(asset =>
        {
            if (asset == null) throw new InvalidDataException("missing-dependency");
            string path = AssetDatabase.GetAssetPath(asset);
            var hash = AssetDatabase.GetAssetDependencyHash(path);
            if (!hash.isValid) throw new InvalidDataException("unresolved-dependency");
            return path + "|" + hash;
        });
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", hashes)))).Replace("-", "");
    }

    public static void Begin()
    {
        checks = 0;
        var project = Directory.GetParent(Application.dataPath).FullName;
        Check(Application.isBatchMode && !EditorApplication.isPlaying && Application.companyName == "P0Isolation" &&
            Application.productName == "GoldfishP6a608d004" && !Directory.Exists(Path.Combine(project, ".git")), "unsafe project");
        var args = Environment.GetCommandLineArgs();
        bool read = args.Contains("-coldRead");
        int index = Array.IndexOf(args, "-scratchToken");
        Check(index >= 0, "missing token");
        var token = Guid.ParseExact(args[index + 1], "N");
        var root = Path.Combine(project, "P7Scratch-" + token.ToString("N"));
        if (!read)
        {
            Check(!Directory.Exists(root), "expected a fresh root");
            Directory.CreateDirectory(root);
            using var marker = new FileStream(Path.Combine(root, "owner-" + token.ToString("N") + ".lock"),
                FileMode.CreateNew, FileAccess.Write);
        }

        var scene = SceneManager.GetActiveScene();
        var session = VNManager.Session;
        var asset = Resources.Load<TextAsset>(Key);
        var rows = new List<string>();
        using (var reader = new StringReader(asset.text))
            while (reader.ReadLine() is string line) rows.Add(line);
        var view = new Conversation(rows);
        view.SetOrigin(new DialogueOrigin(Key, Locale, DialogueSegmentMap.Version(asset), rows));
        view.SetProgress(216);
        Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
            Resources.Load<TextAsset>, out var map, out _), "unverified map");
        var next = new ResumeAddress(view.Origin, Locale + ":yuri/honda/change-face@1", 218);
        var visuals = new StageVisuals(true, false, new StagePanel("Background",
            new StageLayer(0, FilePaths.resources_backgroundImages + "Background09")),
            new StagePanel("Cinematic", new StageLayer(0)), new StagePanel("ForeGround"));
        var audio = new StageAudio(new StageTrack(1, FilePaths.resources_music + "Honda_and_Asako_maou_bgm_healing12b"));
        var layout = ActorStageTrial.ReviewedYuri(view).WithVisuals(visuals).WithAudio(audio);
        var values = new Dictionary<string, object> { ["flag"] = false, ["code"] = "007" };
        var rule = new ResumeRule(map, view, StoryRunner.Wait.Confirm, 1, next, Array.Empty<ResumeAddress>(),
            values.ToDictionary(p => p.Key, p => p.Value.GetType()), layout);
        var book = new ResumeCatalog(Locale, rule);
        var candidate = new ResumeCandidate(rule.Boundary, layout, values);
        string memory = ResumeMemory.Encode(candidate);
        string digest = memory.Substring(0, 16);
        Check(digest == "36E5716C3B71FA44", "P7a Play Mode capture digest differs: " + digest);
        var store = new ResumeScratchStore(root, token, book, _ => DependencyStamp(false));
        if (!read) Check(store.TryWrite(217, candidate, null, out _, out var error), "write " + error);
        Check(store.TryPrepare(217, false, out var prepared, out var revision, out var issue), "prepare " + issue);
        Check(ResumeMemory.Encode(prepared) == memory && prepared.Stage != layout, "detached exact memory");
        Check(prepared.Boundary.Next.Row == 218 && prepared.Stage.Speech.Label == "Honda" &&
            !prepared.Stage.Actors.Single(a => a.Id == "Yuri").Visible, "dialogue and actors");
        Check(prepared.Stage.Visuals.Memory && prepared.Stage.Visuals.Panels[1].Layers.Single().Empty &&
            prepared.Stage.Audio.Tracks.Single().Channel == 1, "visuals and audio");
        var stale = new ResumeScratchStore(root, token, book, _ => DependencyStamp(true));
        Check(!stale.TryPrepare(217, false, out var invalid, out var id, out issue) &&
            invalid == null && id == null && issue == "stale-dependencies", "substituted texture accepted");
        Check(!stale.TryWrite(217, candidate, revision, out _, out issue) && issue == "stale-dependencies", "stale write");
        Check(store.TryPrepare(217, false, out _, out id, out _) && revision == id, "unchanged revision");
        Check(scene == SceneManager.GetActiveScene() && session == VNManager.Session && !EditorApplication.isPlaying,
            "unexpected activation");
        Debug.Log($"P7 file cold={read} checks={checks} digest={digest} revision={revision} pid={System.Diagnostics.Process.GetCurrentProcess().Id}");
    }
}
#endif
