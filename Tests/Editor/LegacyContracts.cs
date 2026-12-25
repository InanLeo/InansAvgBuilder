// Copy to Assets/Editor only in the isolated project. Run -batchmode -executeMethod LegacyContracts.Begin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using COMMANDS;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class LegacyContracts
{
    private const string Timer = "Goldfish.LegacyContracts.Deadline";
    private static bool started;
    private static int checks, failures;
    private static CommandDatabase global;
    private static Dictionary<string, CommandDatabase> scopes;
    private static readonly string[] Chapters = { "Yuri event DEMO", "Tsumugi Dream DEMO", "Honda event DEMO", "Natasha Dream DEMO" };
    private static readonly string[] Speed = { "-spd", "-speed" };

    static LegacyContracts()
    {
        EditorApplication.update += Tick;
    }

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.persistentDataPath.EndsWith("/P0Isolation/" + Application.productName) ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/" ||
            FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use an isolated Editor copy with a disposable product identity.");

        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 100);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool result, string description)
    {
        checks++;
        if (!result)
            failures++;
        Debug.Log($"P4 {(result ? "PASS" : "FAIL")} {description}");
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0)
            return;

        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("Opening prompt");
            if (!EditorApplication.isPlaying || Time.frameCount < 10)
                return;
            if (!started)
            {
                started = true;
                MainMenu.instance.ClickStartNewGame();
                return;
            }
            var game = DialogueSystem.instance;
            if (game == null || !game.prormpt.isShowing)
                return;
            SessionState.EraseFloat(Timer);
            int before = game.conversationManager.conversationProgress;
            BuildIndex();
            Inventory();
            Examples();
            foreach (string chapter in Chapters)
            {
                var zh = Trace(chapter);
                var en = Trace(chapter + "_eng");
                Compare(chapter, zh, en);
            }
            Trace("testing/Load2");
            Check(before == 2 && game.conversationManager.conversationProgress == before, "opening cursor unchanged");
        }
        catch (Exception e)
        {
            SessionState.EraseFloat(Timer);
            Debug.LogException(e);
            failures++;
        }
        Debug.Log($"P4 exit checks={checks} failures={failures}");
        EditorApplication.Exit(failures == 0 ? 0 : 2);
    }

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);

    // Check paths only. No media is loaded and no command delegate is invoked.
    private static readonly HashSet<string> Keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static void BuildIndex()
    {
        foreach (string path in AssetDatabase.GetAllAssetPaths())
        {
            int start = path.LastIndexOf("/Resources/", StringComparison.Ordinal);
            int end = path.LastIndexOf('.');
            if (start >= 0 && end > start + 11)
                Keys.Add(path.Substring(start + 11, end - start - 11));
        }
    }

    private static void Inventory()
    {
        global = Field<CommandDatabase>(CommandManager.instance, "database");
        scopes = Field<Dictionary<string, CommandDatabase>>(CommandManager.instance, "subDatabase");
        Describe("global", global);
        foreach (var scope in scopes.OrderBy(p => p.Key, StringComparer.Ordinal))
            Describe(scope.Key, scope.Value);
        Check(global.GetCommand("hide").Method.Name == "ShowAll" &&
            scopes["characters"].GetCommand("Hide").Method.Name == "Hide", "legacy hide dispatch differs by scope");
        Check(!global.HasCommand("stop") && global.HasCommand("stopsong"), "distinct stop spellings");
        Check(new[] { "Load", "Mainsecene", "next", "chapter", "togglememory" }.All(global.HasCommand),
            "legacy flow registrations");
    }

    private static void Describe(string scope, CommandDatabase db)
    {
        var entries = Field<Dictionary<string, Delegate>>(db, "database");
        Debug.Log($"P4 registry {scope} {entries.Count} " + string.Join(" ", entries.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => p.Key + "=" + p.Value.Method.Name)));
    }

    private static void Examples()
    {
        var p = new CommandParameters(new[] { "-s", "0.3" });
        Check(!p.TryGetValue(Speed, out float speed, 1f) && speed == 1f, "unsupported layer alias falls back");
        p = new CommandParameters(new[] { "-spd" });
        Check(!p.TryGetValue(Speed, out speed, 1f) && speed == 1f, "missing float value");
        p = new CommandParameters(new[] { "-spd", "-2" });
        Check(p.TryGetValue("-other", out int n) && n == -2 && !p.TryGetValue(Speed, out speed, 1f),
            "negative token consumed positionally by earlier lookup");
        p = new CommandParameters(new[] { "-speed", "2", "-spd", "3" });
        Check(p.TryGetValue(Speed, out speed) && speed == 3f, "alias declaration order wins");
        p = new CommandParameters(new[] { "-spd", "x", "4" });
        Check(p.TryGetValue(Speed, out speed) && speed == 4 && !p.TryGetValue(Speed, out speed),
            "invalid float consumes first convertible positional once");
        var cmds = new DL_COMMAND_DATA("[wait]Load(\"A B\"),next()").commands;
        Check(cmds.Count == 2 && cmds[0].arguments.Single() == "A B" && cmds[0].waitForCompletionm,
            "quoted space and wait marker");
        try
        {
            new DL_COMMAND_DATA("Load(\"A,B\")");
            Check(false, "quoted comma behavior changed");
        }
        catch (ArgumentOutOfRangeException)
        {
            Check(true, "quoted comma splits before argument parsing");
        }
    }

    private sealed class Scan
    {
        internal readonly List<string> Events = new List<string>();
        internal readonly List<int> Lines = new List<int>();
        internal readonly List<string> Signals = new List<string>();
        internal readonly List<string> Speakers = new List<string>();
        internal int Bare, Numeric, ActorHide, GlobalHide, Missing, Defaults, Segments, ShortFlags, Duplicates, Unknown, Errors;
    }

    private static Scan Trace(string file)
    {
        string path = Path.Combine(Application.dataPath, "_Main/Resources/Dialogue Files", file + ".txt");
        var bytes = File.ReadAllBytes(path);
        var asset = Resources.Load<TextAsset>("Dialogue Files/" + file);
        Check(asset != null && asset.name == Path.GetFileName(file), file + " exact resource");
        // Match the runtime TextAsset line reader without changing locale or appending a second suffix.
        var rows = new List<string>();
        using (var input = new StringReader(asset.text))
            while (input.Peek() >= 0)
                rows.Add(input.ReadLine());
        var lines = rows.ToArray();
        Debug.Log($"P4 decode {file} replacementCharacters={asset.text.Count(c => c == '\uFFFD')}");
        bool branch = file == "testing/Load2";
        var scan = new Scan();
        var trace = new StringBuilder();
        var quotes = new List<int>();
        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            if (!branch && Regex.Matches(raw, "(?<!\\\\)\"").Count % 2 != 0)
                quotes.Add(i + 1);
            if (raw.IndexOf('\uFFFD') >= 0)
                trace.AppendLine($"P4 replacement {file}:{i + 1}");
            string location = $"{file}:{i + 1}";
            // Branch expressions need runtime variable injection and logical-line dispatch.
            if (branch && Regex.IsMatch(raw, @"^\s*(\$|if\s*\(|else|#|[{}-])"))
            {
                trace.AppendLine($"P4 block {location} {raw.Trim()}");
                continue;
            }
            try
            {
                var parsed = DialogueParser.Parse(raw);
                if (parsed.hasDialogue)
                {
                    string speaker = parsed.speakerData?.rawData ?? "";
                    scan.Speakers.Add(speaker);
                    int segment = 0;
                    foreach (var part in parsed.dialoguesData.segments)
                    {
                        string signal = FormattableString.Invariant($"{part.startSignal}/{part.signalDelay:R}/{part.speechSpeed:R}");
                        scan.Signals.Add(signal);
                        trace.AppendLine($"P4 segment {location}:{++segment} {signal}");
                    }
                    scan.Segments += segment;
                    trace.AppendLine($"P4 speech {location} {speaker} segments={parsed.dialoguesData.segments.Count}");
                }
                if (!parsed.hasComands)
                    continue;
                foreach (var command in parsed.commandData.commands)
                    Inspect(scan, trace, location, raw, i + 1, command);
            }
            catch (Exception e)
            {
                scan.Errors++;
                Debug.Log($"P4 parse {location} {e.GetType().Name}");
            }
        }
        Debug.Log(trace.ToString());
        Debug.Log($"P4 detail {file} numeric={scan.Numeric} bare={scan.Bare} actorHide={scan.ActorHide} globalHide={scan.GlobalHide} missingKeys={scan.Missing} oddQuotes={string.Join(",", quotes)}");
        if (!branch)
        {
            string chapter = file.Replace("_eng", "");
            int chapterIndex = Array.IndexOf(Chapters, chapter);
            string exit = chapterIndex == Chapters.Length - 1 ? "Mainsecene()" : "Load(" + Chapters[chapterIndex + 1] + ")";
            Check(scan.Events.Last() == exit, file + " exit " + exit);
            Check(scan.ShortFlags == scan.Defaults, file + " layer shorthand falls back");
        }
        Debug.Log($"P4 summary {file} lines={lines.Length} speech={scan.Speakers.Count} segments={scan.Segments} commands={scan.Events.Count} short={scan.ShortFlags} defaults={scan.Defaults} duplicates={scan.Duplicates} unknown={scan.Unknown} errors={scan.Errors}");
        Check(scan.Errors == 0 && bytes.SequenceEqual(File.ReadAllBytes(path)), file + " parsed and unchanged");
        return scan;
    }

    private static void Inspect(Scan scan, StringBuilder trace, string location, string raw, int number,
        DL_COMMAND_DATA.Command command)
    {
        string name = command.name;
        string[] args = command.arguments;
        string signature = (command.waitForCompletionm ? "[wait]" : "") + name + "(" + string.Join("|", args) + ")";
        scan.Events.Add(signature);
        scan.Lines.Add(number);
        trace.AppendLine($"P4 event {location} {signature}");
        int dot = name.LastIndexOf('.');
        if (name.Substring(dot + 1).Equals("hide", StringComparison.OrdinalIgnoreCase))
        {
            if (dot < 0) scan.GlobalHide++;
            else scan.ActorHide++;
        }
        bool known = dot < 0 ? global.HasCommand(name) : scopes.Values.Any(db => db.HasCommand(name.Substring(dot + 1)));
        if (!known)
        {
            scan.Unknown++;
            Debug.Log($"P4 unknown {location} {signature}");
        }
        bool layer = name.Equals("setlayermedia", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("clearlayermedia", StringComparison.OrdinalIgnoreCase);
        if (layer && args.Contains("-s"))
        {
            scan.ShortFlags++;
            int flag = Array.IndexOf(args, "-s");
            if (args.ElementAtOrDefault(flag + 1) == "0.3") scan.Numeric++;
            else if (flag + 1 == args.Length || args[flag + 1].StartsWith("-")) scan.Bare++;
        }
        CommandParameters parameters;
        try
        {
            parameters = new CommandParameters(args);
        }
        catch (ArgumentException)
        {
            scan.Duplicates++;
            string columns = string.Join(",", Regex.Matches(raw, @"(?<!\S)-l(?=\s)").Cast<Match>().Select(m => m.Index + 1));
            Debug.Log($"P4 duplicate {location} columns={columns} {signature}");
            return;
        }

        if (name.Equals("playsfx", StringComparison.OrdinalIgnoreCase))
        {
            parameters.TryGetValue(new[] { "-s", "-SFX" }, out string sound);
            string key = FilePaths.GetPathToResources(FilePaths.resources_SFX, sound);
            if (!Keys.Contains(key))
            {
                scan.Missing++;
                Debug.Log($"P4 missing {location} {key}");
            }
        }
        if (layer)
        {
            bool clear = name.StartsWith("clear", StringComparison.OrdinalIgnoreCase);
            parameters.TryGetValue(Aliases("PANEL"), out string panel);
            parameters.TryGetValue(Aliases("LAYER"), out int index, clear ? -1 : 0);
            string media = "";
            if (!clear)
                parameters.TryGetValue(Aliases("MEDIA"), out media);
            if (!clear && !Keys.Contains(FilePaths.GetPathToResources(FilePaths.resources_backgroundImages, media))
                && !Keys.Contains(FilePaths.GetPathToResources(FilePaths.resources_backgroundVideos, media)))
            {
                scan.Missing++;
                Debug.Log($"P4 missing {location} image/video {media}");
            }
            parameters.TryGetValue(Aliases("IMMEDIATE"), out bool immediate, false);
            bool found = parameters.TryGetValue(Aliases("SPEED"), out float speed, 1f);
            trace.AppendLine($"P4 layer {location} panel={panel} layer={index} media={media} immediate={immediate} speed={speed} found={found}");
            if (args.Contains("-s") && !found && speed == 1f)
                scan.Defaults++;
        }
    }

    private static string[] Aliases(string key) => (string[])typeof(CDM_DatabaseExtension_GraphicPanels)
        .GetProperty("PARAM_" + key, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

    private static void Compare(string chapter, Scan zh, Scan en)
    {
        // Align command signatures for review only. Repeated cues are not stable story IDs.
        int a = zh.Events.Count, b = en.Events.Count;
        var common = new int[a + 1, b + 1];
        for (int i = a - 1; i >= 0; --i)
            for (int j = b - 1; j >= 0; --j)
                common[i, j] = zh.Events[i] == en.Events[j] ? 1 + common[i + 1, j + 1] :
                    Math.Max(common[i + 1, j], common[i, j + 1]);

        Check(zh.Numeric == en.Numeric && zh.Bare == en.Bare, chapter + " shorthand counts");
        Debug.Log($"P4 pair {chapter} matched={common[0,0]} speakers={zh.Speakers.SequenceEqual(en.Speakers)} signals={zh.Signals.SequenceEqual(en.Signals)}");
        if (chapter == "Natasha Dream DEMO")
        {
            // Review hypothesis only. Do not assign speaker names or merge any source rows.
            var candidate = en.Speakers.ToList();
            int split = candidate.IndexOf("");
            if (split >= 0 && split + 1 < candidate.Count && candidate[split + 1] == "")
            {
                candidate[split] = "narrator";
                candidate.RemoveAt(split + 1);
                Debug.Log($"P4 Natasha split hypothesis speakers={zh.Speakers.SequenceEqual(candidate)}");
            }
        }
        int x = 0, y = 0;
        while (x < a || y < b)
        {
            if (x < a && y < b && zh.Events[x] == en.Events[y])
            {
                x++;
                y++;
            }
            else if (y == b || (x < a && common[x + 1, y] >= common[x, y + 1]))
            {
                Debug.Log($"P4 delta {chapter}:{zh.Lines[x]} {zh.Events[x]}");
                x++;
            }
            else
            {
                Debug.Log($"P4 delta {chapter}_eng:{en.Lines[y]} {en.Events[y]}");
                y++;
            }
        }
    }
}
