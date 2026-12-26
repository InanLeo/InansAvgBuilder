#if UNITY_EDITOR
// Optional observation adapter for QA bafb326. Install ResumeProbes.ps1 only in a disposable copy.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CHARACTERS;
using DIALOGUE;
using History;
using Newtonsoft.Json.Linq;
using UnityEngine;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;

public static partial class ResumeCandidateTrial
{
    private static string evidenceRoot;
    private static readonly JObject cases = new(), rejections = new();
    private static readonly List<string> actions = new();
    private static readonly List<int> visits = new();
    private static readonly List<int> delays = new();
    private static JObject cancelled, before;
    private static VNManager.ResumeRequest restoring;
    private static int oldCallbacks, memoryChanges;
    private static string readRoot;
    private static Conversation readView;
    private static DialogueSegmentSource? readUnit;
    private static int accepted, repeated;

    private static string Hash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }

    private static string Hash(string s) => Hash(Encoding.UTF8.GetBytes(s));
    private static int Milli(float value) => Mathf.RoundToInt(value * 1000);

    // These methods are called at observed production statements in the disposable copy only.
    public static void Trace(string name)
    {
        if (evidenceRoot != null) actions.Add(name);
    }

    public static void MemoryChange(bool from, bool to)
    {
        if (evidenceRoot != null && from != to) memoryChanges++;
    }

    public static void SpriteChange(string id, int layer, Sprite next)
    {
        if (evidenceRoot == null || id != "HondaL" || layer != 2) return;
        var actor = (Character_Sprite)CharacterManager.instance.GetCharacter(id);
        if (actor.layers[layer].renderer.sprite != next) Trace(id + ".SetSprite");
    }

    public static void Pause(float seconds)
    {
        if (evidenceRoot != null) delays.Add(Milli(seconds));
    }

    public static void Confirmed(int row)
    {
        if (evidenceRoot != null) visits.Add(row);
    }

    private static void Cue(AudioSource source) => Trace("one-shot");

    private static void InitializeEvidence()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-resumeEvidence");
        if (index < 0) return;
        var token = Guid.ParseExact(args[index + 1], "N");
        evidenceRoot = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "P7Evidence-" + token.ToString("N"));
        Check(!English && !Directory.Exists(evidenceRoot), "new Chinese evidence directory");
        Directory.CreateDirectory(evidenceRoot);
        AudioManager.instance.StageCueStarted += Cue;
    }

    private static void CompleteEvidence()
    {
        if (evidenceRoot == null) return;
        AudioManager.instance.StageCueStarted -= Cue;
        Check(rejections.Count == 11 && cases.Count == 5 && cancelled != null, "complete observation set");
        var report = new JObject
        {
            ["format"] = "P7-observations-1", ["kind"] = "adapter", ["schema"] = ResumeCandidate.Schema,
            ["cases"] = cases, ["rejected"] = rejections, ["cancelledSave"] = cancelled
        };
        File.WriteAllText(Path.Combine(evidenceRoot, "evidence.json"), report.ToString(), new UTF8Encoding(false));
        Debug.Log("P7 observations " + evidenceRoot);
    }

    private static object Typed(object value)
    {
        string type = value switch
        {
            double _ => "double", int _ => "int", bool _ => "bool", string _ => "string",
            _ => throw new InvalidDataException("unobserved type")
        };
        return new { type, value };
    }

    private static JObject Values(IEnumerable<KeyValuePair<string, object>> values)
    {
        var result = new JObject();
        foreach (var pair in values.OrderBy(v => v.Key, StringComparer.Ordinal))
            result.Add(pair.Key.Replace(".love", "").ToLowerInvariant(), JObject.FromObject(Typed(pair.Value)));
        return result;
    }

    private static JObject LiveValues() => Values(ResumeCapture.ReadValues(VNManager.Session));

    private static JObject StageView(StageState state) => JObject.FromObject(new
    {
        speaker = state.Speech.Speaker, label = state.Speech.Label, text = Hash(state.Speech.Prefix + state.Speech.Text),
        memory = state.Visuals.Memory ? "on" : "off", crt = state.Visuals.Crt ? "on" : "off",
        actors = state.Actors.Select(a => new
        {
            id = a.Id, definition = a.Definition, display = a.DisplayName, visible = a.Visible, left = a.FacingLeft,
            highlight = a.Highlighted, order = a.Priority, pose = new[] { a.Position.Value.x, a.Position.Value.y,
                a.Scale.Value.x, a.Scale.Value.y, a.Scale.Value.z }.Select(Milli), sprites = a.Sprites
        }),
        panels = state.Visuals.Panels.Select(p => p.Name),
        layers = state.Visuals.Panels.SelectMany(p => p.Layers.Select(l =>
            new { panel = p.Name, asset = l.Asset, depth = l.Depth, video = l.Video, audio = l.Audio })),
        tracks = state.Audio.Tracks.Select(t => new
        {
            channel = t.Channel, gain = Milli(t.Gain), pitch = Milli(t.Pitch), asset = t.Asset, loop = t.Loop
        })
    });

    private static JObject Point(ResumeCandidate candidate, StoryRunner live = null)
    {
        var b = candidate.Boundary;
        var site = b.Current;
        var wait = live?.Current.Reason ?? b.Reason;
        var stack = live == null ? b.Stack : ResumeFrame.Read(live.Origin);
        bool choice = wait == Wait.Choice;
        var point = JObject.FromObject(new
        {
            resource = live?.Origin.ResourceKey ?? site.Resource, edition = live?.Origin.Version ?? site.Version,
            locale = live?.Origin.Locale ?? site.Locale,
            row = live?.Current.Instruction + 1 ?? site.Row, part = live?.Current.SegmentOffset + 1 ?? site.Part,
            unit = choice ? null : site.Id.Substring(site.Id.IndexOf(':') + 1), wait = wait.ToString().ToLowerInvariant(),
            next = choice ? null : live?.Current.NextInstruction + 1 ?? b.Next?.Row,
            stack = stack.Select(s => new { header = s.Header, arm = s.Arm.ToString(), returnRow = s.ReturnRow }),
            options = live != null && choice ? ChoicePanel.instance.lastDecision.choices : b.Options,
            variables = live != null ? LiveValues() : Values(candidate.Variables)
        });
        var state = live?.ConfirmedStage ?? candidate.Stage;
        if (live != null && state != null) Check(ResumeReadback.Matches(state, out var reason), "real bindings " + reason);
        if (site.Resource == StoryRunner.FlowerKey)
            point["text"] = choice ? (live == null ? b.Prompt : live.Line.dialoguesData.segments[0].dialogues)
                : live == null ? state.Speech.Text : Story.architect.currentText;
        else point["stage"] = StageView(state);
        return point;
    }

    private static string Files(string root)
    {
        if (!Directory.Exists(root)) return Hash("absent");
        var entries = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".meta", StringComparison.Ordinal)).OrderBy(f => f, StringComparer.Ordinal);
        return Hash(string.Join("\n", entries.Select(f => f.Substring(root.Length) + "|" + Hash(File.ReadAllBytes(f)))));
    }

    private static string HistoryDigest() =>
        Hash(string.Join("\n", HistoryManager.instance.history.Select(item => JsonUtility.ToJson(item))));

    private static JObject Scopes() => JObject.FromObject(new
    {
        profile = Hash(JsonUtility.ToJson(GalleryConfig.activeConfig) + "|" + Files(Path.Combine(FilePaths.runtimePath, "Profile"))
            + "|" + Files(readRoot)),
        settings = Hash(JsonUtility.ToJson(VN_Configuration.activeConfig)),
        files = Hash(Files(FilePaths.root) + "|" + Files(FilePaths.runtimePath))
    });

    private static void ResetActions()
    {
        actions.Clear();
        visits.Clear();
        delays.Clear();
        memoryChanges = 0;
        accepted = repeated = oldCallbacks = 0;
    }

    private static void BeginScope(bool recovery)
    {
        if (evidenceRoot == null) return;
        restoring = null;
        readRoot = Path.Combine(evidenceRoot, Guid.NewGuid().ToString("N"));
        if (recovery)
        {
            // The disposable project's two preference files are outside the slot. Give each
            // restored scene a different profile and settings baseline from the original capture.
            GalleryConfig.activeConfig ??= new GalleryConfig();
            GalleryConfig.activeConfig.unlockedImages.Add("test-" + Guid.NewGuid().ToString("N"));
            GalleryConfig.Save();
            VN_Configuration.activeConfig.skipUnreadText = !VN_Configuration.activeConfig.skipUnreadText;
            VN_Configuration.activeConfig.Save();
        }
        ResetActions();
        before = Scopes();
    }

    private static IEnumerable<string> Effects(IEnumerable<string> events) =>
        events.Where(a => a == "one-shot" || a == "setter" || a == "gallery" || a == "read" || a == "toggle");
    private static IEnumerable<string> Writes(IEnumerable<string> events) =>
        events.Where(a => a == "file" || a == "scratch-write" || a == "gallery" || a == "read" || a == "setter");

    private static void ObserveCancel(StoryRunner runner, ResumeCatalog book)
    {
        if (evidenceRoot == null) return;
        var request = new ResumeSaveRequest(book, runner);
        int calls = 0;
        bool Publish(ResumeCapture ignored) { calls++; return true; }
        var start = request.Poll(Publish);
        bool stopped = request.Cancel();
        var status = request.Poll(Publish);
        cancelled = JObject.FromObject(new
        {
            state = start.ToString().ToLowerInvariant(),
            cancelled = stopped && status == ResumeSaveRequest.Status.Cancelled,
            writes = calls, reported = status == ResumeSaveRequest.Status.Written
        });
        Check(!request.Cancel() && calls == 0 && runner.Current.Reason == Wait.Reveal, "pending cancellation");
    }

    private static JObject ObservePoint(string name, StoryRunner runner, ResumeCapture snapshot, ResumeCatalog catalog,
        bool control)
    {
        if (evidenceRoot == null) return null;
        if (control) BeginScope(false);
        Check(ResumeMemory.TryPrepare(snapshot.Data, catalog, out var candidate, out var error), "observation " + error);
        var history = HistoryManager.instance.history;
        var sample = new JObject
        {
            ["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id, ["history"] = HistoryDigest(),
            ["historyCount"] = history.Count, ["before"] = before, ["after"] = Scopes(),
            ["effects"] = Effects(actions).Count(), ["oldCallbacks"] = oldCallbacks,
            ["replayed"] = new JArray(Effects(actions)), ["current"] = Point(candidate, runner)
        };
        if (!control)
        {
            var decoded = restoring.Candidate;
            var json = JObject.Parse(snapshot.Data.Substring(74));
            var banned = new[] { "callback", "timer", "held", "tween", "delegate", "coroutine", "scene", "inputAction" };
            sample["transients"] = new JArray(json.Descendants().OfType<JProperty>()
                .Where(p => banned.Any(word => p.Name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0))
                .Select(p => p.Path));
            sample["decoded"] = Point(decoded);
            sample["schema"] = (int)json["schema"];
            sample["events"] = new JArray(actions.Where(a => a == "validated" || a == "committed" || a == "ready"));
            sample["mode"] = Game.autoReader.isOn ? "Auto" : "Manual";
            sample["commits"] = actions.Count(a => a == "committed" || a == "other-session");
            sample["earlyWrites"] = Writes(actions.TakeWhile(a => a != "validated")).Count();
            sample["fileWrites"] = Writes(actions).Count();
            sample["detached"] = decoded != candidate && decoded.Variables != candidate.Variables &&
                (decoded.Stage == null || decoded.Stage != runner.ConfirmedStage) && ResumeMemory.Encode(decoded) == snapshot.Data;
            sample["callbacksRetired"] = restoring.Published && restoring.Previous != VNManager.Session &&
                restoring.Detached == VNManager.Session && oldCallbacks == 0;
            Check(actions.Contains("ready"), "missing source probes");
        }
        var pair = (JObject)(cases[name] ??= new JObject());
        pair[control ? "control" : "memory"] = sample;
        if (runner.Current.Reason == Wait.Confirm)
        {
            BindCredit(runner, candidate);
        }
        ResetActions();
        return sample;
    }

    private static void BindCredit(StoryRunner runner, ResumeCandidate candidate)
    {
        var root = Read(runner.FlowerTrial ? StoryRunner.FlowerKey : Yuri);
        int index = runner.Current.Instruction;
        if (runner.Origin.Parent != null)
        {
            readView = new Conversation(root.GetLines().GetRange(index, 1));
            index = 0;
        }
        else readView = root;
        readView.SetOrigin(runner.Origin);
        readView.SetProgress(index);
        readUnit = readView.SegmentSource(index, runner.Current.SegmentOffset + 1);
        var ledger = new ReadLedger(map, readRoot);
        Check(!ledger.HasRead(readView, readUnit) && map.Resolve(readView, readUnit)?.Single() ==
            candidate.Boundary.Current.Id, "history and restored waits confer no read credit");
        runner.BindTrialReads(ledger);
    }

    private static void VerifyCredit(JObject sample)
    {
        if (sample == null) return;
        Check(actions.Count(a => a == "read") == 1 && new ReadLedger(map, readRoot).HasRead(readView, readUnit),
            "one read credit after fresh confirmation in disposable ledger");
    }

    private static void Rejected(ResumeCatalog book, ResumeCapture snapshot, bool actor)
    {
        if (evidenceRoot == null) return;
        var session = VNManager.Session;
        var runner = session.Trial;
        var step = runner.Current;
        var side = snapshot.Data;
        string Mutate(Action<JObject> change)
        {
            var doc = JObject.Parse(side.Substring(74));
            change(doc);
            return Seal(doc.ToString(Newtonsoft.Json.Formatting.None));
        }
        JObject Status()
        {
            var status = Scopes();
            status["session"] = Hash(ResumeCapture.Take(book, runner, step).Data);
            status["history"] = HistoryDigest();
            return status;
        }
        void RejectCase(string name, string payload, ResumeCatalog alternate = null)
        {
            var start = Status();
            int offset = actions.Count;
            bool ok = ResumeMemory.TryPrepare(payload, alternate ?? book, out var result, out var issue);
            var recorded = actions.Skip(offset).ToArray();
            Check(!ok && result == null && issue == name, "rejection " + name + " actual=" + issue);
            var entry = JObject.FromObject(new
            {
                reason = issue, before = start, after = Status(), sameOwner = VNManager.Session == session &&
                    runner.Current == step && session.Trial == runner,
                commits = recorded.Count(a => a == "committed" || a == "other-session"),
                effects = Effects(recorded).Count(), writes = Writes(recorded)
            });
            if (name == "future-schema") entry["candidateSchema"] = JObject.Parse(payload.Substring(74))["schema"];
            if (name == "locale-mismatch")
            {
                entry["sourceLocale"] = JObject.Parse(payload.Substring(74))["boundary"]["current"]["locale"];
                entry["requestedLocale"] = "en";
            }
            rejections.Add(name, entry);
        }
        if (!actor)
        {
            RejectCase("bad-return", Mutate(d => d["boundary"]["stack"][0]["resume"] = 28));
            return;
        }
        var path = JObject.Parse(side.Substring(74))["boundary"]["current"];
        var rule = book.Resolve((string)path["resource"], (string)path["version"], (string)path["locale"], (string)path["id"]);
        RejectCase("truncated", side.Substring(0, 64));
        RejectCase("corrupt", side.Replace("Background09", "Background07"));
        RejectCase("future-schema", Mutate(d => d["schema"] = ResumeCandidate.Schema + 1));
        RejectCase("unmapped-edition", Mutate(d => d["boundary"]["current"]["version"] = "unknown"));
        RejectCase("locale-mismatch", side, new ResumeCatalog("en", rule));
        RejectCase("ambiguous-id", side, new ResumeCatalog(Locale, rule, rule));
        RejectCase("bad-type", Mutate(d => d["variables"][0]["type"] = "int"));
        RejectCase("unknown-sprite", Mutate(d => d["stage"]["actors"][0]["sprites"][2] = "missing"));
        RejectCase("missing-actor", Mutate(d => d["stage"]["actors"].Single(a => (string)a["id"] == "Yuri").Remove()));
        var view = Read(Yuri);
        view.SetProgress(step.Instruction);
        var tail = new[] { rule.Boundary.Next, new ResumeAddress(view.Origin, Locale + ":yuri/asako/reply@1", 219, 2) };
        var queued = new ResumeCatalog(Locale, new ResumeRule(map, view, Wait.Confirm, 1, tail[0], tail, Types(), runner.ConfirmedStage));
        side = ResumeMemory.Encode(queued.Capture(runner, step, runner.ConfirmedStage, Seeds(), tail));
        RejectCase("invalid-tail", Mutate(d => d["boundary"]["queue"][1]["id"] = "unknown"), queued);
    }
}
#endif
