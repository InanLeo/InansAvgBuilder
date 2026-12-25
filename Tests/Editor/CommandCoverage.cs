// Copy to Assets/Editor only in the isolated project. Run -batchmode -executeMethod CommandCoverage.Begin.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using COMMANDS;
using DIALOGUE;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class CommandCoverage
{
    private const string Timer = "Goldfish.CommandCoverage.Deadline";
    private static bool started;
    private static int checks, failures;
    private static IEnumerator steps;
    private static int frame = -1;
    private static readonly string[] Chapters = { "Yuri event DEMO", "Tsumugi Dream DEMO", "Honda event DEMO", "Natasha Dream DEMO" };

    static CommandCoverage()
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
        Debug.Log($"P4f {(result ? "PASS" : "FAIL")} {description}");
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0)
            return;

        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("Command coverage");
            if (!EditorApplication.isPlaying || Time.frameCount < 10)
                return;
            if (!started)
            {
                started = true;
                MainMenu.instance.ClickStartNewGame();
                return;
            }
            var game = DialogueSystem.instance;
            if (frame == Time.frameCount || (steps == null && (game == null || !game.prormpt.isShowing)))
                return;
            frame = Time.frameCount;
            if (steps == null)
            {
                Application.logMessageReceived += Observe;
                steps = Run(game);
            }
            if (steps.MoveNext()) return;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            failures++;
        }
        Application.logMessageReceived -= Observe;
        SessionState.EraseFloat(Timer);
        Debug.Log($"P4f exit checks={checks} failures={failures}");
        EditorApplication.Exit(failures == 0 ? 0 : 2);
    }

    private static int unknown, unexpected;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly MethodInfo RunLine = typeof(ConversationManager).GetMethod("Line_RunCommands", Private);
    private static readonly FieldInfo Prompt = typeof(ConversationManager).GetField("userPrompt", Private);
    private static CommandManager manager;
    private static CommandDatabase global;
    private static IList active;

    private static void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Error && message.Contains("'stop' does not exist in the database"))
            unknown++;
        else if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
            unexpected++;
    }

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, Private).GetValue(owner);

    private static void Registry()
    {
        global = Field<CommandDatabase>(manager, "database");
        var scopes = Field<Dictionary<string, CommandDatabase>>(manager, "subDatabase");
        var occurrences = new Dictionary<string, int>();
        int events = 0;
        foreach (string chapter in Chapters)
        foreach (string suffix in new[] { "", "_eng" })
        {
            var asset = Resources.Load<TextAsset>("Dialogue Files/" + chapter + suffix);
            using (var lines = new StringReader(asset.text))
            {
                string raw;
                while ((raw = lines.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var line = DialogueParser.Parse(raw);
                    if (!line.hasComands) continue;
                    foreach (var command in line.commandData.commands)
                    {
                        int dot = command.name.LastIndexOf('.');
                        string method = command.name.Substring(dot + 1).ToLowerInvariant();
                        string scope = dot < 0 ? "global" : scopes["characters"].HasCommand(method)
                            ? "characters" : "character_sprite";
                        string id = scope + "." + method;
                        occurrences.TryGetValue(id, out int count);
                        occurrences[id] = count + 1;
                        events++;
                    }
                }
            }
        }

        void Compare(string scope, CommandDatabase db, string used, string unused)
        {
            var entries = Field<Dictionary<string, Delegate>>(db, "database");
            var seen = new List<string>();
            var idle = new List<string>();
            foreach (var pair in entries.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                string id = scope + "." + pair.Key;
                occurrences.TryGetValue(id, out int count);
                occurrences.Remove(id);
                (count == 0 ? idle : seen).Add(pair.Key);
                var method = pair.Value.Method;
                string parameters = string.Join(",", method.GetParameters().Select(p => p.ParameterType.Name));
                Debug.Log($"P4f registry {id} {method.Name}({parameters}) -> {method.ReturnType.Name} count={count}");
            }
            Check(string.Join(" ", seen) == used && string.Join(" ", idle) == unused,
                $"{scope} used={seen.Count} unused={idle.Count}");
        }

        Compare("global", global,
            "autohighlight chapter clearlayermedia createcharacter highlight highlist killdotween load mainsecene next playsfx playsong setlayermedia stopsfx stopsong togglememory unhighlight unhighlist wait",
            "hide hidedb hidememory hideui lambda lambda_1p lambda_mp movecharacter playambience playvoice print print_1p print_mp process process_1p process_mp setalignment setfontstyle setplayername setspacingoptions show showdb showmemory showui sort stopambience stopvoice togglecrt");
        Compare("characters", scopes["characters"],
            "hide highlight move setleft setposition setpriority setright setscale show unhighlight", "facedarken setcolor");
        Compare("character_sprite", scopes["character_sprite"], "setsprite", "");
        Check(scopes.Count == 2 && events == 1423 && occurrences.Count == 2 &&
            occurrences["global.stop"] == 1 && occurrences["global.honda yuuichiro"] == 2, "only known unmatched occurrences");
        Check(global.GetCommand("hide").Equals(global.GetCommand("SHOW")) &&
            global.GetCommand("stopvoice").Equals(global.GetCommand("stopsfx")) &&
            global.GetCommand("movecharacter").Equals(scopes["characters"].GetCommand("move")),
            "shared legacy delegates by scope");
    }

    // Inspect objects yielded by the handlers. Never schedule a malformed or nonpositive delay.
    private static string Delays(IEnumerator routine)
    {
        var times = new List<string>();
        while (routine.MoveNext())
        {
            if (!(routine.Current is WaitForSeconds) || times.Count >= 10)
                throw new InvalidOperationException("Unexpected example yield");
            times.Add(Field<float>(routine.Current, "m_Seconds").ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }
        return string.Join(",", times);
    }

    private static void Durations()
    {
        var wait = (Func<string, IEnumerator>)global.GetCommand("wait");
        Check(Delays(wait("0.25")) == "0.25" && Delays(wait("0")) == "0" && Delays(wait("-1")) == "-1",
            "wait forwards scaled seconds including zero and negative");
        Check(Delays(wait("")) == "" && Delays(wait("bad")) == "", "unparseable wait yields nothing");
        var process = (Func<IEnumerator>)global.GetCommand("process");
        var one = (Func<string, IEnumerator>)global.GetCommand("process_1p");
        var many = (Func<string[], IEnumerator>)global.GetCommand("process_mp");
        Check(Delays(process()) == "1,1,1,1,1,1", "process inclusive loop");
        Check(Delays(one("2")) == "1,1,1" && Delays(one("-1")) == "" && Delays(one("bad")) == "",
            "process_1p inclusive integer and invalid cases");
        Check(Delays(many(new[] { "a", "b" })) == "2,2", "process_mp seconds per argument");
    }

    private static IEnumerator Line(ConversationManager story, string raw) =>
        (IEnumerator)RunLine.Invoke(story, new object[] { DialogueParser.Parse(raw) });

    private static void WaitRules(ConversationManager story)
    {
        foreach (string name in new[] { "wait", "Wait", "[wait]Wait", "[wait]process_1p", "process_1p" })
        {
            bool blocks = name == "wait" || name.StartsWith("[wait]", StringComparison.Ordinal);
            var line = Line(story, name + "(60),wait(60)");
            Check(line.MoveNext() && active.Count == (blocks ? 1 : 2), name + " first dispatch count=" + active.Count);
            manager.StopAllprocess();
            if (blocks)
            {
                Check(line.MoveNext() && active.Count == 1, name + " continues to second command after stop");
                manager.StopAllprocess();
            }
            Check(line.MoveNext() && !line.MoveNext(), name + " final frame");
        }

        var missing = Line(story, "stop()");
        Check(missing.MoveNext() && !missing.MoveNext(), "unregistered non-waited command falls through");
        bool dereference = false;
        try { Line(story, "[wait]stop()").MoveNext(); }
        catch (NullReferenceException) { dereference = true; }
        Check(dereference && unknown == 2, "unregistered waited command dereferences missing wrapper");

        // Reproduce the legacy waiter with a newer, independent process on top.
        var waiting = Line(story, "wait(60)");
        var original = Prompt.GetValue(story);
        try
        {
            Check(waiting.MoveNext() && active.Count == 1, "waiter starts");
            var newer = manager.Execute("wait", "60");
            Prompt.SetValue(story, true);
            Check(waiting.MoveNext() && newer.isDone && active.Count == 1 && !(bool)Prompt.GetValue(story),
                "prompt stops newer process, leaving waiter pending");
            Prompt.SetValue(story, true);
            Check(waiting.MoveNext() && active.Count == 0 && waiting.MoveNext() && !waiting.MoveNext(),
                "second prompt stops original waiter");
        }
        finally
        {
            Prompt.SetValue(story, original);
            manager.StopAllprocess();
        }
    }

    private static IEnumerator Run(DialogueSystem game)
    {
        manager = CommandManager.instance;
        active = Field<IList>(manager, "activeProcess");
        if (active.Count != 0) throw new InvalidOperationException("Expected idle opening");
        Registry();
        Durations();
        WaitRules(game.conversationManager);
        int first = 0, second = 0;
        var natural = manager.Execute("wait", "0.02");
        manager.AddTerminationActionToCurrentProcess(() => first++);
        manager.AddTerminationActionToCurrentProcess(() => second++);
        while (!natural.isDone) yield return null;
        Check(active.Count == 0 && first == 0 && second == 1, "natural completion invokes only the last attachment");

        var earlier = manager.Execute("wait", "60");
        manager.AddTerminationActionToCurrentProcess(() => first++);
        var later = manager.Execute("wait", "60");
        manager.AddTerminationActionToCurrentProcess(() => second++);
        manager.StopCurrentProcess();
        Check(!earlier.isDone && later.isDone && first == 0 && second == 2 && active.Count == 1,
            "stop current removes last and invokes its action once");
        manager.StopAllprocess();
        manager.StopAllprocess();
        Check(earlier.isDone && first == 1 && second == 2 && active.Count == 0, "stop all then repeat");
        bool empty = false;
        try { manager.StopCurrentProcess(); }
        catch (InvalidOperationException) { empty = true; }
        Check(empty, "empty stop current throws on Last");

        string order = "";
        var a = manager.Execute("wait", "60");
        manager.AddTerminationActionToCurrentProcess(() => order += "a");
        var b = manager.Execute("wait", "60");
        manager.AddTerminationActionToCurrentProcess(() => order += "b");
        manager.StopAllprocess();
        Check(order == "ab" && a.isDone && b.isDone, "stop all follows insertion order");
        Check(game.conversationManager.conversationProgress == 2, "opening cursor unchanged");

        var unloading = manager.Execute("wait", "60");
        manager.AddTerminationActionToCurrentProcess(() => order += "x");
        yield return null;
        Check(!unloading.isDone, "pending at unload");
        SceneManager.LoadScene(MainMenu.MAIN_MENU_SCENE);
        while (SceneManager.GetActiveScene().name != MainMenu.MAIN_MENU_SCENE || MainMenu.instance == null)
            yield return null;
        Check(manager == null && unloading.isDone && order == "ab" && active.Count == 0,
            "scene destruction marks done without invoking termination");
        Check(unexpected == 0 && unknown == 2, $"expected unknown={unknown} unexpected={unexpected}");
    }
}
