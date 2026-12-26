#if UNITY_EDITOR
// Actual in-game capture and two-process menu restoration with a fresh private scratch root.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using CHARACTERS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEngine;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;

public static partial class ResumeCandidateTrial
{
    private static Guid scratchToken;
    private static string scratchRoot;
    private static bool cold;
    private static int cues;

    private static string Dependencies(ResumeCandidate candidate)
    {
        var site = candidate.Boundary.Current;
        var files = new SortedSet<string>(StringComparer.Ordinal);
        void Include(UnityEngine.Object asset)
        {
            if (asset == null) throw new InvalidDataException("missing asset");
            string path = AssetDatabase.GetAssetPath(asset);
            var hash = AssetDatabase.GetAssetDependencyHash(path);
            if (string.IsNullOrEmpty(path) || !hash.isValid) throw new InvalidDataException("missing dependency");
            files.Add(path + "|" + hash);
        }
        var source = Resources.Load<TextAsset>(site.Resource);
        Include(source);
        if (DialogueSegmentMap.Version(source) != site.Version) throw new InvalidDataException("changed edition");
        Include(Resources.Load<TextAsset>(DialogueSegmentMap.Resource));
        if (site.Resource != StoryRunner.FlowerKey)
        {
            foreach (var actor in candidate.Stage.Actors)
                Include(Resources.Load<GameObject>("Character Art/" + actor.Definition + "/Character - [" + actor.Definition + "]"));
            Include(Resources.Load<Texture>(FilePaths.resources_backgroundImages + "Shot19"));
            foreach (var layer in candidate.Stage.Visuals.Panels.SelectMany(p => p.Layers).Where(l => !l.Empty))
                Include(Resources.Load<Texture>(layer.Asset));
            foreach (var track in candidate.Stage.Audio.Tracks) Include(Resources.Load<AudioClip>(track.Asset));
        }
        return Hash(string.Join("\n", files));
    }

    private static void ObserveCue(AudioSource source) => cues++;

    private static ResumeScratchStore Store(ResumeCatalog catalog) =>
        new ResumeScratchStore(scratchRoot, scratchToken, catalog, Dependencies);

    private static void WriteAt(int slot, ResumeCatalog book, StoryRunner runner)
    {
        var store = Store(book);
        string revision = null;
        int calls = 0;
        var request = new ResumeSaveRequest(book, runner);
        bool Save(ResumeCapture captured)
        {
            calls++;
            Check(!request.Cancel() && request.Poll(Save) == ResumeSaveRequest.Status.Publishing,
                "writer cannot reenter or cancel an active publication");
            Check(store.TrySaveSession(slot, captured, null, out revision, out string why), "write " + why);
            return store.TryOpenSession(slot, false, out var reopened, out var id, out _) && id == revision &&
                reopened.Data == captured.Data && reopened.HistoryPayload == captured.HistoryPayload;
        }
        var result = request.Poll(Save);
        Check(result == ResumeSaveRequest.Status.Written &&
            request.Poll(Save) == result && calls == 1, "one verified publication " + request.Issue);
        Check(!store.TryPrepare(slot, false, out _, out _, out var issue) && issue == "history-required",
            "no silent history downgrade");
        var failed = new ResumeSaveRequest(book, runner);
        Check(failed.Poll(c => store.TrySaveSession(slot, c, null, out _, out _)) ==
            ResumeSaveRequest.Status.Failed && store.TryOpenSession(slot, false, out _, out var unchanged, out _)
            && unchanged == revision, "stale create retains previous snapshot");
    }

    private static IEnumerator ReadAt(int slot, ResumeCatalog book)
    {
        var previous = VNManager.Session;
        var store = Store(book);
        var invalid = new ResumeScratchStore(scratchRoot, scratchToken, book, c => Hash(Dependencies(c) + "stale"));
        Check(!invalid.TryOpenSession(slot, false, out _, out _, out var reason) && reason == "stale-dependencies" &&
            previous == VNManager.Session && previous.File == null, "dependencies checked before activation");
        Check(store.TryOpenSession(slot, false, out var capture, out _, out var issue), "cold data " + issue);
        Check(VNManager.Session == previous && !VNManager.StagingResume, "opening a file does not replace a session");
        Check(ResumeMemory.TryPrepare(capture.Data, book, out var candidate, out _), "cold decode");
        if (slot == 1)
        {
            var log = JArray.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(capture.HistoryPayload)));
            string Corrupt(string field, string replacement)
            {
                var data = JObject.Parse((string)log.Single());
                data.SelectToken(field).Replace(replacement);
                var mutated = new JArray(data.ToString(Newtonsoft.Json.Formatting.None));
                return Convert.ToBase64String(Encoding.UTF8.GetBytes(mutated.ToString(Newtonsoft.Json.Formatting.None)));
            }

            InvalidCapture(() => ResumeCapture.FromScratch(candidate, "W10=")); // Empty list
            InvalidCapture(() => ResumeCapture.FromScratch(candidate, Corrupt("dialogue.currentDialogue", "substitute")));
            InvalidCapture(() => ResumeCapture.FromScratch(candidate, Corrupt("graphics[0].layers[0].graphicPath", "../")));
            InvalidCapture(() => ResumeCapture.FromScratch(candidate, Corrupt("dialogue.speakerFont", "Fonts/../test")));
        }
        else InvalidCapture(() => ResumeCapture.FromScratch(candidate, "WyJ4Il0=")); // Unexpected record
        Check(previous == VNManager.Session && !VNManager.StagingResume, "damaged history did not activate");
        int count = cues;
        var install = Restore(capture, book, null);
        while (install.MoveNext()) yield return null;
        Check(cues == count && capture.SameLog(), "no transient cue or log playback");
    }

    private static void Report(int slot, ResumeCatalog book, StoryRunner owner, string next)
    {
        var store = Store(book);
        Check(store.TryOpenSession(slot, false, out var complete, out string revision, out var error),
            "recheck " + error);
        Check(ResumeMemory.TryPrepare(complete.Data, book, out var frozen, out _), "complete data");
        Debug.Log($"P7 session slot={slot} revision={revision} row={frozen.Boundary.Current.Row} " +
            $"next={frozen.Boundary.Next?.Row} at={owner.Current.Instruction + 1} part={owner.Current.SegmentOffset + 1} " +
            $"subsequent={Hash(next)} history={HistoryDigest()}");
    }

    private static StoryRunner SwapAt(ResumeCatalog catalog, ResumeCapture file, StoryRunner live)
    {
        var old = VNManager.Session;
        var step = live.Current;
        var stageBefore = live.ConfirmedStage;
        var body = ((Character_Sprite)CharacterManager.instance.GetCharacter("Asako")).layers[0].renderer;
        var clip = AudioManager.instance.channels[1].activeTrack;
        var view = HistoryManager.instance.history.Single();
        int count = cues;
        Check(VariableStore.TrySetValue("code", "keep-current"), "diverge current session");
        body.enabled = false;
        try
        {
            Check(!VNManager.TrySwapVisible(file, catalog, old, step, out var error) && error == "unsettled-actor" &&
                VNManager.Session == old && live.Current == step && live.ConfirmedStage == stageBefore &&
                HistoryManager.instance.history.Single() == view, "failed live validation retained session");
            Value("code", "keep-current");
        }
        finally { body.enabled = true; }
        Check(VNManager.TrySwapVisible(file, catalog, old, step, out var why), "same-presentation adoption " + why);
        var active = VNManager.Session.Trial;
        var wait = active.Current;
        Check(active != live && VNManager.Session != old && live.Current.Reason == Wait.Cancelled &&
            active.ConfirmedStage != stageBefore && wait != step && wait.Reason == Wait.Confirm &&
            !VNManager.TrySwapVisible(file, catalog, old, step, out _) && !active.Reject(step, "retired") &&
            live.Confirm(step, Time.frameCount) == StoryRunner.Input.Rejected &&
            active.Confirm(step, Time.frameCount) == StoryRunner.Input.Rejected &&
            HistoryManager.instance.history.Single() == view && clip == AudioManager.instance.channels[1].activeTrack &&
            cues == count && file.SameLog() && ResumeCapture.Take(catalog, active, wait).Data == file.Data,
            "fresh progress owner, retained scene and media");
        Game.OnUserPrompt_next();
        Check(active.Current == wait, "swap frame input fence");
        Value("code", "007");
        return active;
    }

    private static void ConfirmWithCredit(ResumeCatalog book, StoryRunner runner)
    {
        var snapshot = ResumeCapture.Take(book, runner, runner.Current);
        Check(ResumeMemory.TryPrepare(snapshot.Data, book, out var candidate, out _), "read identity");
        readRoot = Path.Combine(scratchRoot, Guid.NewGuid().ToString("N"));
        BindCredit(runner, candidate);
        AdvanceOnce(runner);
        Check(new ReadLedger(map, readRoot).HasRead(readView, readUnit), "fresh input earned read credit");
    }

    private static IEnumerator FileSessions()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-resumeFiles");
        scratchToken = Guid.ParseExact(args[index + 1], "N");
        cold = args.Contains("-coldRead");
        Check(!English && scratchToken != Guid.Empty, "Chinese disposable file trial");
        scratchRoot = Path.GetFullPath(Path.Combine(Directory.GetParent(Application.dataPath).FullName,
            "P7Scratch-" + scratchToken.ToString("N")));
        Check(Directory.Exists(scratchRoot) == cold, "fresh writer or previous separate process");
        if (!cold)
        {
            Directory.CreateDirectory(scratchRoot);
            using var marker = new FileStream(Path.Combine(scratchRoot, "owner-" + scratchToken.ToString("N") + ".lock"),
                FileMode.CreateNew, FileAccess.Write);
        }
        var locale = SelectMenuLocale();
        while (locale.MoveNext()) yield return null;
        AudioManager.instance.StageCueStarted += ObserveCue;
        var book = ActorBook();
        var flowers = FlowerBook();
        for (int slot = 1; slot <= 5; slot++)
        {
            stage = (cold ? "cold-" : "writer-") + slot;
            var currentBook = slot == 1 ? book : flowers;
            if (cold)
            {
                var read = ReadAt(slot, currentBook);
                while (read.MoveNext()) yield return null;
            }
            else
            {
                var live = StartLive(slot == 1 ? StoryRunner.StageSample.ActorsWithPrelude : StoryRunner.StageSample.FullFlowers);
                while (Game == null || live.Current == null) yield return null;
                Game.SendMessage("OnApplicationFocus", true);
                Time.timeScale = 4;
                yield return null;
                if (slot == 1)
                {
                    while (Awaiting(live, 3)) yield return null;
                    AdvanceOnce(live);
                    var pending = new ResumeSaveRequest(book, live);
                    Check(pending.Poll(_ => throw new InvalidOperationException()) == ResumeSaveRequest.Status.Pending &&
                        pending.Cancel() && !Directory.EnumerateFiles(scratchRoot, "*.p7").Any(),
                        "transition never wrote or paused playback");
                    while (Awaiting(live, 217)) yield return null;
                    Check(pending.Poll(_ => throw new InvalidOperationException()) == ResumeSaveRequest.Status.Cancelled,
                        "cancellation retained after settle");
                }
                else
                {
                    while (ChoicePanel.instance == null || !ChoicePanel.instance.isWaitingOnUserChoice ||
                           !Game.Inputs.CanSubmitPanel) yield return null;
                    if (slot > 3)
                    {
                        Buttons()[slot - 4].onClick.Invoke();
                        while (Awaiting(live, slot == 4 ? 20 : 24)) yield return null;
                    }
                }
                WriteAt(slot, currentBook, live);
            }

            var runner = VNManager.Session.Trial;
            var sample = ResumeCapture.Take(currentBook, runner, runner.Current);
            Check(Store(currentBook).TryOpenSession(slot, false, out var onDisk, out _, out _) &&
                sample.Data == onDisk.Data && onDisk.SameLog(), "real presentation matches reopened bytes");
            Value("code", "007");
            Value("flag", false);
            if (slot == 1)
            {
                WaitAt(runner, 217);
                var hidden = CharacterManager.instance.GetCharacter("Yuri");
                Check(!hidden.isVisable && runner.Current.NextInstruction == 217 && HistoryManager.instance.history.Count == 1,
                    "visible and next instruction, real opening history");
                ConfirmWithCredit(book, runner);
                while (Awaiting(runner, 219)) yield return null;
                WaitAt(runner, 219);
                var reply = runner.ConfirmedStage;
                Check(reply.Speech.Part == 2 && reply.Speech.ActorId == "Asako" && runner.Current.NextInstruction == 220 &&
                    reply.Actors.Single(a => a.Id == "HondaL").Sprites[2] == "Honda30_face_02", "fresh continuation");
                var answer = Story.architect.currentText;
                AdvanceOnce(runner);
                while (Awaiting(runner, 365)) yield return null;
                Check(hidden == CharacterManager.instance.GetCharacter("Yuri") && hidden.isVisable &&
                    !MemoryController.instance.StageEnabled, "same hidden actor returns");
                Report(slot, book, runner, answer + "|" + Story.architect.currentText);
            }
            else
            {
                bool first = slot == 2 || slot == 4;
                int indexOfAnswer = first ? 0 : 1;
                if (slot <= 3)
                {
                    while (!Game.Inputs.CanSubmitPanel) yield return null;
                    var choice = runner.Current;
                    Check(choice.Reason == Wait.Choice && choice.NextInstruction == -1, "unanswered");
                    var buttons = Buttons();
                    buttons[indexOfAnswer].onClick.Invoke();
                    buttons[indexOfAnswer].onClick.Invoke();
                    buttons[1 - indexOfAnswer].onClick.Invoke();
                    while (Awaiting(runner, first ? 20 : 24)) yield return null;
                    Check(!runner.Choose(choice, 1 - indexOfAnswer), "old answer rejected");
                }
                else if (cold) Check(runner.RewardOrigin == null, "child does not replay reward");
                WaitAt(runner, first ? 20 : 24);
                Check(runner.Origin.ReturnLine == 26 && runner.Current.NextInstruction == 27 &&
                    HistoryManager.instance.history.Count == 0, "real branch continuation");
                var line = Story.architect.currentText;
                ConfirmWithCredit(flowers, runner);
                while (Awaiting(runner, 28)) yield return null;
                WaitAt(runner, 28);
                Value("Raelin.love", first ? (object)42d : 32);
                Value("Stella.love", first ? (object)27 : 37d);
                Check(runner.Origin.Parent == null && HistoryManager.instance.history.Count == 1, "single heading");
                Report(slot, flowers, runner, line + "|" + Story.architect.currentText);
                AdvanceOnce(runner);
                Check(runner.Current.Reason == Wait.Finished && runner.Current.NextInstruction == 28, "leave 29");
            }
            var home = Home();
            while (home.MoveNext()) yield return null;
        }
        if (!cold)
        {
            stage = "same-wait";
            var live = StartLive(StoryRunner.StageSample.ActorsWithPrelude);
            while (Game == null || live.Current == null) yield return null;
            Game.SendMessage("OnApplicationFocus", true);
            Time.timeScale = 4;
            while (Awaiting(live, 3)) yield return null;
            AdvanceOnce(live);
            Check(Store(book).TryOpenSession(1, false, out var prior, out _, out _), "open previous session");
            var previous = VNManager.Session;
            Check(!VNManager.TrySwapVisible(prior, book, previous, live.Current, out _) &&
                VNManager.Session == previous, "no activation during a transition");
            while (Awaiting(live, 217)) yield return null;
            yield return null;
            var successor = SwapAt(book, prior, live);
            yield return null;
            ConfirmWithCredit(book, successor);
            while (Awaiting(successor, 219)) yield return null;
            WaitAt(successor, 219);
            Check(successor.Current.NextInstruction == 220 && successor.Current.SegmentOffset == 1,
                "fresh confirmation after live swap");
            var home = Home();
            while (home.MoveNext()) yield return null;
        }
        AudioManager.instance.StageCueStarted -= ObserveCue;
        Check(errors == 0 && !Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any(), "unchanged slots");
        stage = "files-complete";
        Debug.Log($"P7 session cold={cold} pid={System.Diagnostics.Process.GetCurrentProcess().Id} checks={checks} token={scratchToken:N}");
    }
}
#endif
