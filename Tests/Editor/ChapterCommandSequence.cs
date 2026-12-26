// Shared by isolated Play Mode and offline replay of the emitted rows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using COMMANDS;
using DIALOGUE;
using UnityEngine;
#endif

public static class ChapterSequenceContract
{
    // Require a whole source coordinate. A diagnostic for row 20 cannot satisfy row 2.
    public static bool HasSource(string message, string site) =>
        !string.IsNullOrEmpty(site) && Regex.IsMatch(message, @"(?<![\w/])" + Regex.Escape(site) + @"(?!\w)");

    public static void Verify(string[] rows, bool legacy)
    {
        if (rows.Length == 0 || (rows[0] != "locale=zh-Hans" && rows[0] != "locale=en"))
            throw new InvalidDataException("Missing or invalid P5seq locale");
        string[] expected =
        {
            rows[0],
            "enqueue=Owner,Tail consumed=Tail depth=1",
            "cancel=Cancel waiting=True",
            "replace=A,Drop>B>C exits=A>B,B>C",
            "barrier=C stale=" + (legacy ? "XXBBAA" : "none") + " resumed=0",
            "resume=C first=4 next=5 effects=" + (legacy ? "2" : "1") + " resumed=1",
            "failed=Failure:2 target=Missing diagnostic=" + (legacy ? "target-only continued=1" : "source continued=0"),
            "exits=A>B,B>C forbidden=0"
        };
        if (rows.Length != expected.Length)
            throw new InvalidDataException($"Expected {expected.Length} sequence rows, got {rows.Length}");
        var errors = new List<string>();
        for (int i = 0; i < rows.Length; i++)
            if (rows[i] != expected[i]) errors.Add($"row {i + 1} [{rows[i]}] expected [{expected[i]}]");
        if (errors.Count > 0) throw new InvalidDataException(string.Join(" / ", errors));
    }
}

#if UNITY_EDITOR
public static partial class ChapterCommandLifetime
{
    private const string Prefix = "P5QA_";
    private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Instance;

    static partial void PrepareSequence(ref IEnumerator route) => route = new Sequence().Run();

    // A local Resources overlay exercises the real locale resolver without editing the scripts.
    private sealed class Sequence : ResourcesAPI
    {
        private readonly Dictionary<string, TextAsset> assets = new Dictionary<string, TextAsset>();
        private readonly Dictionary<string, CommandProcess> handles = new Dictionary<string, CommandProcess>();
        private readonly List<CommandProcess> loads = new List<CommandProcess>();
        private readonly List<string> exits = new List<string>();
        private readonly List<string> boundaries = new List<string>();
        private readonly List<string> rows = new List<string>();
        private readonly List<string> marks = new List<string>();
        private readonly CommandManager commands = CommandManager.instance;
        private List<CommandProcess> Active => (List<CommandProcess>)typeof(CommandManager)
            .GetField("activeProcess", Fields).GetValue(commands);
        private string late = "";
        private int completions;
        private bool releaseC;
        private string diagnostic = "none";
        private string failedAt, sourceSite;
        private int unexpectedErrors;

        private static string Resource(string name) => "Dialogue Files/" + Prefix + name;
        private static string LoadLine(string name) => $"Load(\"{Prefix}{name}\")";

        private void Add(string name, params string[] lines)
        {
            foreach (string suffix in new[] { "", "_eng" })
            {
                string body = string.Join("\n", lines).Replace("#locale", suffix == "" ? "zh-Hans" : "en");
                assets.Add(Resource(name) + suffix, new TextAsset(body) { name = Prefix + name + suffix });
            }
        }

        protected override UnityEngine.Object Load(string path, Type type)
        {
            if (type == typeof(TextAsset) && path.StartsWith(Resource(""), StringComparison.Ordinal))
                return assets.TryGetValue(path, out var asset) ? asset : null;
            return base.Load(path, type);
        }

        private static string Name(Conversation item)
        {
            var origin = item?.Origin;
            if (origin == null) return "-";
            if (origin.Locale != Locale || !origin.ResourceKey.StartsWith(Resource(""), StringComparison.Ordinal))
                throw new InvalidDataException("Unexpected source " + origin.ResourceKey);
            var name = origin.ResourceKey.Substring(Resource("").Length);
            if (English && name.EndsWith("_eng", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 4);
            if (origin.ResourceKey != Key(Prefix + name)) throw new InvalidDataException("Wrong locale suffix");
            return name;
        }

        private static string Queue() => string.Join(",", Story.GetConversationQueue().Select(Name));

        private void Row(string row)
        {
            rows.Add(row);
            Debug.Log("P5seq " + row);
        }

        private static void StartFile(string name)
        {
            game.prormpt.Hide();
            game.Say(new List<string> { "wait(0.1)", LoadLine(name) });
        }

        private IEnumerator Hold(string id)
        {
            var owner = Story.conversation;
            var operation = Active.Last();
            if (operation.processName != "p5seq.hold" || handles.ContainsKey(id))
                throw new InvalidDataException("Unexpected hold " + id);
            handles.Add(id, operation);
            commands.AddTerminationActionToCurrentProcess(() =>
            {
                if (id == "C") completions++;
                if (Story.conversation != owner || id == "X") late += id;
            });
            while (id != "C" || !releaseC) yield return null;
        }

        private void ObserveFailure(string message, string stack, LogType type)
        {
            if ((type == LogType.Warning || type == LogType.Error) && message.Contains(Resource("Missing")))
            {
                diagnostic = ChapterSequenceContract.HasSource(message, sourceSite) ? "source" : "target-only";
                return;
            }
            if (type == LogType.Exception || type == LogType.Assert || type == LogType.Error) unexpectedErrors++;
        }

        private void RecordLoad(Action<string[]> original, string[] args)
        {
            var owner = Name(Story.conversation);
            var target = args[0];
            if (target == Prefix + "Missing")
            {
                if (failedAt != null) throw new InvalidDataException("Repeated failed Load");
                var source = Story.conversation.Origin;
                var row = source.SourceLine(Story.conversationProgress);
                failedAt = owner + ":" + row;
                sourceSite = source.ResourceKey + ":" + row;
            }
            if (target == Prefix + "B" || target == Prefix + "C")
            {
                var op = Active.Last();
                if (!string.Equals(op.processName, "load", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unexpected exit process");
                exits.Add(owner + ">" + target.Substring(Prefix.Length));
                boundaries.Add(Queue());
                loads.Add(op);
            }
            original(args);
        }

        internal IEnumerator Run()
        {
            stage = "sequence setup";
            Check(ResourcesAPI.overrideAPI == null, "unused resource override");
            var registry = (CommandDatabase)typeof(CommandManager).GetField("database", Fields).GetValue(commands);
            var table = (Dictionary<string, Delegate>)typeof(CommandDatabase).GetField("database", Fields).GetValue(registry);
            var original = (Action<string[]>)table["load"];
            var db = commands.CreateSubDataBase("p5seq");
            db.AddCommand("hold", new Func<string, IEnumerator>(Hold));
            db.AddCommand("mark", new Action<string>(marks.Add));
            Add("Owner", "wait(0.1)", "Load(\"P5QA_Tail\" -enqueue true)", "narrator \"owner-#locale\"");
            Add("Tail", "p5seq.mark(tail)", "narrator \"tail-#locale\"");
            Add("Cancel", "wait(0.1)", "[wait]p5seq.hold(X)", "p5seq.mark(forbidden)");
            Add("A", "wait(0.1)", "Load(\"P5QA_Drop\" -e true)", "p5seq.hold(A)", LoadLine("B"), "p5seq.mark(forbidden)");
            Add("Drop", "p5seq.mark(forbidden)");
            Add("B", "wait(0.1)", "p5seq.hold(B)", LoadLine("C"), "p5seq.mark(forbidden)");
            Add("C", "wait(0.1)", "[wait]p5seq.hold(C)", "p5seq.mark(resume)", "narrator \"one-#locale\"", "narrator \"two-#locale\"");
            Add("Failure", "wait(0.1)", "[wait]" + LoadLine("Missing"), "p5seq.mark(continued)", "narrator \"fallthrough\"");

            try
            {
                ResourcesAPI.overrideAPI = this;
                table["load"] = new Action<string[]>(args => RecordLoad(original, args));
                Application.logMessageReceived += ObserveFailure;
                Row("locale=" + Locale);

                stage = "enqueue";
                StartFile("Owner");
                while (!Waiting || Name(Story.conversation) != "Owner") yield return null;
                string queued = Queue();
                var tail = Story.GetConversationQueue().Last();
                Check(queued == "Owner,Tail" && Story.conversationProgress == 2 && tail.GetProgress() == 0 &&
                    Story.architect.currentText == "owner-" + Locale && marks.Count == 0, "tail has not started");
                game.OnSystemPrompt_next();
                while (!Waiting || Story.conversation != tail) yield return null;
                Observe(Prefix + "Tail", 2);
                Check(marks.SequenceEqual(new[] { "tail" }), "queued object entered once");
                Row($"enqueue={queued} consumed={Name(tail)} depth={Story.GetConversationQueue().Length}");

                stage = "cancel and replace";
                StartFile("Cancel");
                while (!handles.ContainsKey("X")) yield return null;
                Row($"cancel={Name(Story.conversation)} waiting={!handles["X"].runningProcess.isDone}");
                Check(Story.conversationProgress == 1, "wait suspended at cancellation");
                commands.Execute("Load", Prefix + "A");
                while (!handles.ContainsKey("C") || loads.Any(op => !op.runningProcess.isDone)) yield return null;
                var incoming = Story.conversation;
                var c = handles["C"];
                Check(handles.Count == 4 && loads.Count == 2 &&
                    handles.Values.Concat(loads).Select(op => op.ID).Distinct().Count() == 6, "distinct waits and exits");
                Row($"replace={string.Join(">", boundaries)}>{Queue()} exits={string.Join(",", exits)}");

                stage = "out-of-order delivery";
                foreach (string id in new[] { "X", "B", "A" })
                {
                    commands.KillProcess(handles[id]);
                    commands.KillProcess(handles[id]);
                }
                // Replay only terminal notifications. Never invoke the original Load delegate twice.
                foreach (var op in loads.AsEnumerable().Reverse()) commands.KillProcess(op);
                for (int i = 0; i < 4; i++) yield return null;
                Check(incoming == Story.conversation && Story.conversationProgress == 1 &&
                    !c.runningProcess.isDone && Active.Contains(c) && !Waiting, "only C may release the wait");
                Row($"barrier={Queue()} stale={(late == "" ? "none" : late)} resumed={marks.Count(m => m == "resume")}");

                stage = "resume once";
                releaseC = true;
                while (!Waiting) yield return null;
                Observe(Prefix + "C", 4);
                commands.KillProcess(c);
                for (int i = 0; i < 4; i++) yield return null;
                Observe(Prefix + "C", 4);
                game.OnSystemPrompt_next();
                while (!Waiting || Story.conversationProgress != 4) yield return null;
                Observe(Prefix + "C", 5);
                Check(incoming == Story.conversation && handles.Values.All(op => op.runningProcess.isDone), "retired handles");
                Row($"resume={Queue()} first=4 next=5 effects={completions} resumed={marks.Count(m => m == "resume")}");

                stage = "failed waited Load";
                StartFile("Failure");
                while (diagnostic == "none" || (diagnostic == "target-only" && !Waiting)) yield return null;
                for (int i = 0; i < 4; i++) yield return null;
                if (Waiting) Observe(Prefix + "Failure", 4);
                Check(Queue() == "Failure" && (Waiting ? marks.Contains("continued") : Story.conversationProgress == 1),
                    "failure remains in its source");
                Row($"failed={failedAt} target=Missing diagnostic={diagnostic} continued={marks.Count(m => m == "continued")}");
                stage = "verify sequence";
                Check(unexpectedErrors == 0, "no unrelated sequence errors");
                Row($"exits={string.Join(",", exits)} forbidden={marks.Count(m => m == "forbidden")}");
                ChapterSequenceContract.Verify(rows.ToArray(), Legacy);
            }
            finally
            {
                Application.logMessageReceived -= ObserveFailure;
                table["load"] = original;
                if (ResourcesAPI.overrideAPI == this) ResourcesAPI.overrideAPI = null;
                foreach (var asset in assets.Values) UnityEngine.Object.Destroy(asset);
            }
        }
    }
}
#endif
