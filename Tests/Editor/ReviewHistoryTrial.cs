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
using Direction = VISUALNOVEL.ReviewHistory.Direction;

// Import beside the P6 actor, visual and audio trials in the disposable Assets root.
// Reuse reviewed logical targets only. No scene presenter, legacy history loader or player I/O.
public static partial class ActorStageTrial
{
    public static void Review()
    {
        checks = 0;
        stage = "review";
        var root = Directory.GetParent(Application.dataPath).FullName;
        Check(Application.isBatchMode && !EditorApplication.isPlaying && Application.companyName == "P0Isolation" &&
            Application.productName == "GoldfishP6a608d004" && !Directory.Exists(Path.Combine(root, ".git")), "unsafe project");
        var session = VNManager.Session;
        var file = VNGameSave.activeFile;
        var scene = SceneManager.GetActiveScene();
        var db = session.Databases;
        string key = "Dialogue Files/Yuri event DEMO" + (English ? "_eng" : "");
        var asset = Resources.Load<TextAsset>(key);
        Check(DialogueSegmentMap.Version(asset) == Edition && Rows.Length == 3, "edition");
        Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
            Resources.Load<TextAsset>, out var map, out _), "segment map");
        var lines = new List<string>();
        using (var reader = new StringReader(asset.text))
            while (reader.ReadLine() is string line) lines.Add(line);

        var empty = Array.Empty<ResumeAddress>();
        var types = new Dictionary<string, Type> { ["code"] = typeof(string), ["flag"] = typeof(bool) };
        var values = new Dictionary<string, object> { ["code"] = "007", ["flag"] = false };
        var views = new Conversation[3];
        var stages = new StageState[3];
        var rules = new ResumeRule[3];
        var candidates = new ResumeCandidate[3];
        for (int i = 0; i < 3; i++)
        {
            var view = views[i] = new Conversation(new List<string>(lines));
            view.SetOrigin(new DialogueOrigin(key, Locale, Edition, view.GetLines()));
            view.SetProgress(Rows[i] - 1);
            source = view;
            bool end = i == 2;
            var layout = stages[i] = Target(i)
                .WithVisuals(Frame(!end, false, new[] { new StageLayer(0) }, end ? "Background07" : "Background09"))
                .WithAudio(Score(end));
            // Reuse the P7a first control. Later command IDs are test-only and never become review data.
            int next = Rows[i] + (i == 1 ? 2 : 1);
            var continuation = new ResumeAddress(view.Origin, Locale +
                (i == 0 ? ":yuri/honda/change-face@1" : ":tests/review/command-" + i + "@1"), next);
            rules[i] = new ResumeRule(map, view, StoryRunner.Wait.Confirm, layout.Speech.Part,
                continuation, empty, types, layout);
            candidates[i] = new ResumeCandidate(rules[i].Boundary, layout, values);
        }
        var catalog = new ResumeCatalog(Locale, rules);
        string[] encoded = candidates.Select(ResumeMemory.Encode).ToArray();
        if (!English) Check(encoded[0].StartsWith("36E5716C3B71FA44", StringComparison.Ordinal), "P7a capture control");
        for (int i = 0; i < 3; i++)
            Check(ResumeMemory.TryPrepare(encoded[i], catalog, out candidates[i], out _), "verified fixture");

        // Seed one known unit in a newly allocated, injected test root. Never use a default ledger.
        string scratch = Path.Combine(root, "ReviewFixture-" + Guid.NewGuid().ToString("N"));
        Check(!Directory.Exists(scratch), "fresh scratch");
        string profile = Directory.CreateDirectory(Path.Combine(scratch, "Profile")).FullName;
        string ledgerPath = Path.Combine(profile, "read-ledger.dat");
        string body = "goldfish-read|1\n" + candidates[1].Boundary.Current.Id + "\n";
        using var sha = SHA256.Create();
        string hash = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(body))).Replace("-", "");
        byte[] seed = Encoding.ASCII.GetBytes(body + "sha256|" + hash + "\n");
        using (var stream = File.Open(ledgerPath, FileMode.CreateNew)) stream.Write(seed, 0, seed.Length);

        void Unchanged()
        {
            var ledger = new ReadLedger(map, scratch);
            Check(ledger.Status == ReadLedger.State.Ready && Directory.GetFiles(profile).Length == 1 &&
                File.ReadAllBytes(ledgerPath).SequenceEqual(seed), "profile changed");
            for (int i = 0; i < 3; i++)
            {
                var v = views[i];
                Check(v.GetProgress() == Rows[i] - 1 && ledger.HasRead(v, v.SegmentSource(v.GetProgress(),
                    stages[i].Speech.Part)) == (i == 1), "unexpected read credit or cursor movement");
                Check(ResumeMemory.Encode(candidates[i]) == encoded[i], "candidate mutation");
            }
            Check(session == VNManager.Session && session.Databases == db && file == VNGameSave.activeFile &&
                scene == SceneManager.GetActiveScene() && !EditorApplication.isPlaying, "activation");
        }
        Unchanged();

        var past = candidates[0];
        var recent = candidates[1];
        var now = candidates[2];
        var list = new ReviewHistory(7, catalog);
        Check(!list.TryOpen(7, 30, now, out var missing, out var issue) &&
            missing == null && issue == "empty-history", "empty");
        Check(list.TryAppend(7, 10, past, out _) && list.TryAppend(7, 20, recent, out _) &&
            list.Count == 2, "append");
        Check(!list.TryAppend(7, 20, recent, out issue) && issue == "stale-presentation", "duplicate");
        Check(list.TryOpen(7, 30, now, out var first, out _) && list.Reviewing &&
            first.Presentation.Displayed.Row == Rows[1] && first.Presentation.Displayed.Part == 2 &&
            !first.IsLive, "newest");
        Check(!list.TryAppend(7, 30, now, out issue) && issue == "review-active" &&
            !list.TryOpen(7, 30, now, out _, out _), "nested review or append");
        Check(list.TryMove(7, 30, now, first, Direction.Back, out var older, out _) &&
            older.Presentation.Stage.Speech.ActorId == "HondaL" &&
            older.Presentation.Stage.Speech.Label == past.Stage.Speech.Label &&
            older.Presentation.Stage.Speech.Label == "Honda" &&
            !older.Presentation.Stage.Actors.Single(a => a.Id == "Yuri").Visible &&
            older.Presentation.Stage.Visuals.Memory, "alias, hidden actor and memory");
        Unchanged();

        void Block(long owner, long ordinal, ResumeCandidate active, ReviewHistory.View view, Direction move, string expected)
        {
            Check(!list.TryMove(owner, ordinal, active, view, move, out var value, out var why) &&
                value == null && why == expected && list.Reviewing, "expected " + expected + ", got " + why);
        }
        Block(7, 30, now, older, Direction.Back, "oldest-entry");
        Block(7, 30, now, first, Direction.Forward, "stale-view");
        Block(8, 30, now, older, Direction.Return, "stale-owner");
        Block(7, 31, now, older, Direction.Return, "stale-presentation");
        Block(7, 30, recent, older, Direction.Return, "stale-presentation");
        Check(ResumeMemory.TryPrepare(encoded[2], catalog, out var replaced, out _) &&
            replaced.Boundary == now.Boundary && replaced.Stage != now.Stage, "new stage at same address");
        Block(7, 30, replaced, older, Direction.Return, "stale-presentation");
        Block(7, 30, null, older, Direction.Return, "stale-presentation");
        Block(7, 30, now, older, (Direction)99, "invalid-direction");
        Check(list.TryMove(7, 30, now, older, Direction.Forward, out var again, out _) &&
            again != first && again.Presentation == first.Presentation, "revisited entry needs new token");
        Block(7, 30, now, first, Direction.Forward, "stale-view");
        Check(list.TryMove(7, 30, now, again, Direction.Forward, out var returned, out _) && returned.IsLive &&
            !list.Reviewing && returned.Presentation.Stage == now.Stage && returned.Presentation.Displayed == now.Boundary.Current &&
            returned.Presentation.Stage.Actors.Single(a => a.Id == "Yuri").Visible &&
            !returned.Presentation.Stage.Actors.Single(a => a.Id == "HondaL").Visible &&
            !returned.Presentation.Stage.Visuals.Memory && now.Variables["code"].Equals("007"), "exact return");
        Check(!list.TryMove(7, 30, now, again, Direction.Return, out _, out issue) && issue == "stale-view",
            "double close");
        Check(list.TryOpen(7, 30, now, out var reopened, out _) &&
            list.TryMove(7, 30, now, reopened, Direction.Return, out var closed, out _) &&
            closed.IsLive && closed.Presentation.Stage == now.Stage, "explicit close");
        Unchanged();

        void Refuse(ResumeCandidate bad, string reason)
        {
            Check(!list.TryAppend(7, 31, bad, out var why) && why == reason && list.Count == 2 &&
                !list.Reviewing, "rejected append " + reason + ", got " + why);
        }
        Refuse(null, "not-speech");
        foreach (var wait in new[] { StoryRunner.Wait.TextInput, StoryRunner.Wait.Choice })
        {
            var prompt = new ResumeAddress(views[0].Origin, Locale + ":tests/review/interactive@1", Rows[0]);
            bool choice = wait == StoryRunner.Wait.Choice;
            var boundary = new ResumeBoundary(prompt, wait, choice ? null : past.Boundary.Next, views[0].Origin,
                empty, "Pending", choice ? new[] { "A", "B" } : Array.Empty<string>());
            Refuse(new ResumeCandidate(boundary, past.Stage, values), "not-speech");
            Check(!list.TryOpen(7, 31, new ResumeCandidate(boundary, now.Stage, values), out var rejected,
                out issue) && rejected == null && issue == "not-speech" && !list.Reviewing, "interactive owner");
        }
        Check(!list.TryAppend(8, 31, past, out issue) && issue == "stale-owner" && list.Count == 2, "stale append");
        Check(!list.TryOpen(8, 31, now, out _, out issue) && issue == "stale-owner" && !list.Reviewing, "stale open");
        Refuse(new ResumeCandidate(past.Boundary, null, values), "missing-stage");
        Refuse(new ResumeCandidate(past.Boundary, recent.Stage, values), "bad-speech");
        var speech = past.Stage.Speech;
        var badLabel = new StageSpeech(views[0].SegmentSource(Rows[0] - 1, 1).Value, speech.ActorId,
            speech.Speaker, "HondaL", speech.Prefix, speech.Text, speech.Speed);
        Refuse(new ResumeCandidate(past.Boundary, new StageState(past.Stage.Actors, badLabel,
            past.Stage.Visuals, past.Stage.Audio), values), "bad-speech");
        Refuse(new ResumeCandidate(past.Boundary, new StageState(past.Stage.Actors, speech), values), "missing-stage");
        Refuse(new ResumeCandidate(past.Boundary, new StageState(past.Stage.Actors.Skip(1),
            past.Stage.Speech, past.Stage.Visuals, past.Stage.Audio), values), "missing-actor");
        Refuse(new ResumeCandidate(past.Boundary, past.Stage,
            new Dictionary<string, object>(values) { ["code"] = 7 }), "bad-type");
        var foreign = new ResumeRule(map, views[0], StoryRunner.Wait.Confirm, 1, past.Boundary.Next,
            empty, types, stages[0]);
        Refuse(new ResumeCandidate(foreign.Boundary, past.Stage, values), "stale-catalog");
        Check(!new ReviewHistory(7, new ResumeCatalog(Locale, rules[1])).TryAppend(7, 1, past,
            out issue) && issue == "unknown-id", "unmapped address");
        Check(!list.TryAppend(7, 25, past, out issue) && issue == "stale-presentation", "expired presentation");
        string damaged = encoded[0].Replace("\"visible\":false", "\"visible\":true");
        Check(!ResumeMemory.TryPrepare(damaged, catalog, out var corrupt, out _) && corrupt == null, "corrupt input");
        Refuse(corrupt, "not-speech");
        Unchanged();

        // Multiple legitimate visits to the same line remain distinct. The oldest visit expires.
        var bounded = new ReviewHistory(9, catalog);
        for (int i = 1; i <= 101; i++) Check(bounded.TryAppend(9, i, past, out _), "visit " + i);
        Check(bounded.Count == 100, "bounded list");
        Check(bounded.TryOpen(9, 102, now, out var cursor, out _), "long review");
        for (int i = 101; i > 2; i--)
        {
            Check(cursor.Presentation.Ordinal == i, "visit ordinal");
            Check(bounded.TryMove(9, 102, now, cursor, Direction.Back, out cursor, out _), "visit order");
        }
        Check(cursor.Presentation.Ordinal == 2 &&
            !bounded.TryMove(9, 102, now, cursor, Direction.Back, out _, out _) &&
            bounded.TryMove(9, 102, now, cursor, Direction.Return, out var exit, out _) && exit.IsLive, "trimmed oldest");
        Unchanged();
        Debug.Log($"P7 review locale={Locale} checks={checks} alias={older.Presentation.Stage.Speech.Label} " +
            $"history={older.Presentation.Displayed.Row} live={returned.Presentation.Displayed.Row} read=010");
    }
}
#endif
