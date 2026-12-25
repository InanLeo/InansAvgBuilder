// Copy to Assets/Editor only in the isolated project. Run -batchmode -executeMethod PresentationContracts.Begin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using DIALOGUE.LogicalLines;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;
using CHARACTERS;
using COMMANDS;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class PresentationContracts
{
    private const string Timer = "Goldfish.PresentationContracts.Deadline";
    private static bool started;
    private static int checks, failures;
    private static IEnumerator steps;
    private static int frame = -1;
    private static readonly string[] Chapters = { "Yuri event DEMO", "Tsumugi Dream DEMO", "Honda event DEMO", "Natasha Dream DEMO" };

    static PresentationContracts()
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
        Debug.Log($"P4c {(result ? "PASS" : "FAIL")} {description}");
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0)
            return;

        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("Presentation probe");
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
        Debug.Log($"P4c exit checks={checks} failures={failures}");
        EditorApplication.Exit(failures == 0 ? 0 : 2);
    }

    private static int missingReceiver, staleFade, unexpected;

    private static void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Error && message.Contains("No sub database call'Honda Mon'"))
            missingReceiver++;
        else if (type == LogType.Exception && message.Contains("RawImage") && stack.Contains("GraphicObject") && stack.Contains("Fading"))
            staleFade++;
        else if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            unexpected++;
    }

    private static void VerifyRoster(CharacterManager manager)
    {
        int creates = 0, sprites = 0, duplicates = 0;
        var seen = new HashSet<string>();
        foreach (string suffix in new[] { "", "_eng" })
        {
            seen.Clear();
            foreach (string chapter in Chapters)
            {
                string file = chapter + suffix;
                var asset = Resources.Load<TextAsset>("Dialogue Files/" + file);
                using (var input = new StringReader(asset.text))
                {
                    int line = 0;
                    string raw;
                    while ((raw = input.ReadLine()) != null)
                    {
                        line++;
                        if (string.IsNullOrWhiteSpace(raw)) continue;
                        var parsed = DialogueParser.Parse(raw);
                        if (!parsed.hasComands) continue;
                        foreach (var cmd in parsed.commandData.commands)
                        {
                            string location = $"{file}:{line}";
                            if (cmd.name.Equals("createcharacter", StringComparison.OrdinalIgnoreCase))
                            {
                                string name = cmd.arguments[0];
                                bool first = seen.Add(name);
                                if (suffix != "") continue;
                                var prior = manager.GetCharacter(name);
                                var created = manager.CreateCharacter(name) as Character_Sprite;
                                if (!first)
                                {
                                    duplicates++;
                                    Check(created == null && prior != null && manager.GetCharacter(name) == prior,
                                        $"{location} repeated {name} keeps original");
                                    continue;
                                }
                                creates++;
                                Check(prior == null && created != null && created.root != null &&
                                    created.layers.Count > 0, $"{location} {name} layers={created?.layers.Count}");
                            }
                            if (!cmd.name.EndsWith(".setsprite", StringComparison.OrdinalIgnoreCase)) continue;
                            string receiver = cmd.name.Substring(0, cmd.name.LastIndexOf('.'));
                            var character = manager.GetCharacter(receiver) as Character_Sprite;
                            var args = new CommandParameters(cmd.arguments);
                            args.TryGetValue(new[] { "-s", "-sprite" }, out string key);
                            args.TryGetValue(new[] { "-l", "-layer" }, out int layer, 0);
                            if (!seen.Contains(receiver) || character == null || layer < 0 || layer >= character.layers.Count ||
                                character.layers[layer].renderer == null || character.GetSprite(key) == null)
                                throw new InvalidOperationException($"{location} {receiver} {layer} {key}");
                            sprites++;
                        }
                    }
                }
            }
            Check(seen.Count == 14, $"declarations{suffix}={seen.Count}");
        }
        Check(creates == 14 && duplicates == 1 && sprites == 486, $"live layer and sprite lookups={sprites}");
    }

    private static IEnumerator Honda(GraphicPanel panel, CommandManager commands)
    {
        // Same two imported commands in both languages, with the intervening speech omitted.
        var fade = typeof(GraphicObject).GetField("co_fadingIn", BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (string suffix in new[] { "", "_eng" })
        {
            string file = "Honda event DEMO" + suffix;
            string[] lines = Resources.Load<TextAsset>("Dialogue Files/" + file).text.Split('\n');
            var set = DialogueParser.Parse(lines[261].Trim()).commandData.commands.Single();
            var clear = DialogueParser.Parse(lines[266].Trim()).commandData.commands.Single();
            Check(set.name == "SetLayerMedia" && clear.name == "ClearLayerMedia" &&
                set.arguments.SequenceEqual(new[] { "Cinematic", "Shot47", "-l", "1", "-s", "0.3" }) &&
                clear.arguments.SequenceEqual(set.arguments), $"{file} 262/267 Shot47 input");
            foreach (bool interrupt in new[] { false, true })
            {
                string id = $"{file} interrupt={interrupt}";
                var layer = panel.GetLayer(1, true);
                if (layer.currentGraphic != null || layer.oldGraphics.Count != 0)
                    throw new InvalidOperationException("Expected empty Cinematic depth 1");
                int baseline = staleFade;
                commands.Execute(set.name, set.arguments);
                for (int i = 0; i < 10 && layer.currentGraphic == null; i++) yield return null;
                var original = layer.currentGraphic;
                Check(original.graphicName == "Shot47" && fade.GetValue(original) != null,
                    id + " in flight");
                if (interrupt) commands.StopCurrentProcess();
                float deadline = Time.time + 0.85f;
                while (Time.time < deadline) yield return null;
                var settled = layer.currentGraphic;
                Debug.Log($"P4c observed {id} replaced={settled != original} gone={original.renderer == null} stale={staleFade - baseline}");
                Check(settled != original && original.renderer == null && staleFade - baseline == (interrupt ? 1 : 0),
                    id + " termination replacement and destroyed image baseline");
                Check(settled.graphicName == "Shot47" && settled.renderer != null &&
                    layer.oldGraphics.Count == 0, id + " settled");
                commands.Execute(clear.name, clear.arguments);
                deadline = Time.time + 0.8f;
                while (Time.time < deadline) yield return null;
                Check(layer.currentGraphic == null && settled.renderer == null && layer.oldGraphics.Count == 0,
                    id + " cleared");
            }
        }
    }

    private static IEnumerator Run(DialogueSystem game)
    {
        var manager = CharacterManager.instance;
        var commands = CommandManager.instance;
        var opening = game.conversationManager.conversation;
        Check(opening.GetProgress() == 2 && !manager.HasCharacter("Yuri"), "opening before Yuri");
        VerifyRoster(manager);
        var absent = DialogueParser.Parse(Resources.Load<TextAsset>("Dialogue Files/Tsumugi Dream DEMO").text
            .Split('\n')[330].Trim()).commandData.commands.Single();
        Check(manager.HasCharacter("Honda Mom") && !manager.HasCharacter("Honda Mon") && absent.name == "Honda Mon.Hide" &&
            commands.Execute(absent.name, absent.arguments) == null && missingReceiver == 1, "Tsumugi 331 absent receiver rejected");

        var yuri = (Character_Sprite)manager.GetCharacter("Yuri");
        Check(!yuri.isVisable, "created Yuri hidden");
        var art = yuri.layers[2];
        var face = yuri.GetSprite("yuri_face_02");
        var next = yuri.GetSprite("yuri_face_04");
        var setup = DialogueParser.Parse(Resources.Load<TextAsset>("Dialogue Files/Yuri event DEMO").text.Split('\n')[72].Trim());
        foreach (var cmd in setup.commandData.commands)
            commands.Execute(cmd.name, cmd.arguments);
        for (int i = 0; i < 5; i++) yield return null;
        Check(!yuri.isVisable && art.renderer.sprite == face && face != next, "Yuri 73 writes hidden face layer");
        commands.Execute("Yuri.Show", "-i", "true");
        for (int i = 0; i < 4; i++) yield return null;
        Check(yuri.isVisable && art.renderer.sprite == face, "immediate show retains face");
        commands.Execute("Yuri.Hide");
        for (int i = 0; i < 4; i++) yield return null;
        Check(!yuri.isVisable && manager.GetCharacter("Yuri") == yuri, "default hide retains receiver");

        var oldImage = art.renderer;
        yuri.TransitionSpreite(next, 2, 0.5f);
        var middle = art.renderer;
        Check(middle != oldImage && art.isTransitioningLayer, "face transition starts");
        yuri.TransitionSpreite(face, 2, 5f);
        for (int i = 0; i < 300 && (art.isLevelingAlphas || art.isTransitioningLayer); i++) yield return null;
        yield return null;
        Check(art.renderer.sprite == face && art.rendererCG.alpha == 1 && oldImage == null && middle == null &&
            !art.isLevelingAlphas && !art.isTransitioningLayer, "replacement settles on latest hidden face");
        manager.DestroyAllCharacters();
        Check(!manager.HasCharacter("Yuri") && manager.allCharacters.Length == 0, "logical removal in same frame");
        var fresh = manager.CreateCharacter("Yuri") as Character_Sprite;
        Check(fresh != yuri && fresh.root != yuri.root && !fresh.isVisable, "new receiver before deferred destruction");
        yield return null;
        yield return null;
        Check(yuri.root == null && art.renderer == null && fresh.root != null && manager.GetCharacter("Yuri") == fresh,
            "old Unity objects gone and replacement intact");

        var panel = GraphicPanelManager.instance.GetPanel("Cinematic");
        var honda = Honda(panel, commands);
        while (honda.MoveNext()) yield return null;
        int before = staleFade;
        const int depth = 91;
        if (panel.GetLayer(depth) != null) throw new InvalidOperationException("Expected unused test depth");
        var layer = panel.GetLayer(depth, true);
        var a = FilePaths.resources_backgroundImages + "Shot00";
        var b = FilePaths.resources_backgroundImages + "Shot20";
        layer.SetTexture(a, immediate: true);
        var first = layer.currentGraphic;
        layer.SetTexture(b, immediate: true);
        yield return null;
        yield return null;
        Check(first.renderer == null && layer.currentGraphic.renderer != null && layer.oldGraphics.Count == 0,
            "immediate graphic replacement retires previous renderer");
        layer.Clear(immediate: true);
        Check(layer.currentGraphic == null && panel.GetLayer(depth) == layer, "clear retains empty depth");
        layer.SetTexture(a, immediate: true);
        commands.Execute("SetLayerMedia", "Cinematic", "Shot20", "-l", "91", "-spd", "0.4");
        for (int i = 0; i < 10 && layer.oldGraphics.Count == 0; i++) yield return null;
        var fading = layer.currentGraphic;
        Check(layer.oldGraphics.Count == 1 && fading.renderer != null, "pending fade owns predecessor");
        commands.StopCurrentProcess();
        var final = layer.currentGraphic;
        Check(final != fading && layer.oldGraphics.Count == 0, "termination reissues immediate target");
        for (int i = 0; i < 5; i++) yield return null;
        Check(fading.renderer == null && final.renderer != null && layer.currentGraphic == final,
            "replacement survives interrupted fade");
        Check(final.graphicName == "Shot20" && final.graphicPath == b, "stopped command resolves intended texture");
        var fadeField = typeof(GraphicObject).GetField("co_fadingIn", BindingFlags.NonPublic | BindingFlags.Instance);
        bool Active(GraphicObject value) => fadeField.GetValue(value) != null;
        layer.SetTexture(a, transitionSpeed: 0.05f);
        var later = layer.currentGraphic;
        Check(Active(later) && layer.oldGraphics.Contains(final), "later fade starts over settled Shot20");
        float until = Time.time + 1.2f;
        while (Time.time < until) yield return null;
        Check(!Active(fading) && Active(later) && layer.oldGraphics.Count == 0 && final.renderer == null &&
            staleFade == before + 1, "stale fade retires successor backdrop and accesses destroyed renderer");

        var clearing = panel.GetLayer(depth + 1, true);
        clearing.SetTexture(a, immediate: true);
        clearing.SetTexture(b, transitionSpeed: 0.05f);
        clearing.SetTexture(a, transitionSpeed: 0.05f);
        var pending = clearing.currentGraphic;
        Check(clearing.oldGraphics.Count == 2, "interrupted clear starts with two predecessors");
        bool mutated = false;
        try { clearing.Clear(immediate: true); }
        catch (InvalidOperationException) { mutated = true; }
        for (int i = 0; i < 5; i++) yield return null;
        Check(mutated && clearing.currentGraphic == null && pending.renderer == null && clearing.oldGraphics.Count == 1 &&
            clearing.oldGraphics[0].renderer != null && clearing.oldGraphics[0].graphicName == "Shot20",
            "legacy immediate clear invalidates enumeration and leaves Shot20");
        bool invalidStop = false;
        try { layer.Clear(immediate: false); }
        catch (NullReferenceException) { invalidStop = true; }
        Check(invalidStop && layer.currentGraphic == later, "legacy fade-out during fade-in throws and retains current");
        VerifySources(game.conversationManager);
        Check(staleFade == 3 && missingReceiver == 1 && unexpected == 0,
            $"expected destroyed-image exceptions={staleFade} absent receivers={missingReceiver} unexpected errors={unexpected}");
        Check(game.conversationManager.conversation == opening && opening.GetProgress() == 2, "opening queue and cursor restored");
    }

    private static Conversation Choice(Conversation source, int index, int branch)
    {
        var data = RipEncapsulationData(source, index, true, source.fileStartIndex);
        var parser = typeof(LL_Choice).GetMethod("GetChoiceFromData", BindingFlags.Instance | BindingFlags.NonPublic);
        var choices = (IList)parser.Invoke(new LL_Choice(), new object[] { data });
        object selected = choices[branch];
        object Read(string name) => selected.GetType().GetField(name).GetValue(selected);
        return new Conversation((List<string>)Read("resultLines"), file: source.file,
            fileStartIndex: (int)Read("startIndex"), fileEndIndex: (int)Read("endIndex"));
    }

    private static void VerifySources(ConversationManager manager)
    {
        var lines = Resources.Load<TextAsset>("Dialogue Files/testing/Load2").text.Replace("\r\n", "\n").Split('\n').ToList();
        var sample = new Conversation(lines, file: "testing/Load2");
        // Exercise the assignment and dialogue from the sample, without advancing the live opening.
        if (VariableStore.TryGetValue("myVar", out _)) throw new InvalidOperationException("Load2 variable collision");
        try
        {
            var op = new LL_Operator();
            var assignment = DialogueParser.Parse(lines[2]);
            if (!op.Matches(assignment) || assignment.rawData != "$myVar = 50 + 10")
                throw new InvalidOperationException("Unexpected Load2 line 3");
            var operation = op.Execute(assignment);
            while (operation.MoveNext()) { }
            var sampleLine = DialogueParser.Parse(lines[4]);
            string unresolved = sampleLine.dialoguesData.segments.Single().dialogues;
            Check(unresolved == "myVar = $myVar" && TagManager.Inject(unresolved) == "myVar = 60" &&
                sampleLine.rawData == lines[4], "Load2 line 3 assignment and line 5 segment 1 substitution");
        }
        finally
        {
            VariableStore.RemoveVariable("myVar");
        }
        int header = lines.FindIndex(s => s.StartsWith("choice ", StringComparison.Ordinal));
        for (int branch = 0; branch < 2; branch++)
        {
            var child = Choice(sample, header, branch);
            int expected = header + 3 + 2 * branch;
            Check(child.fileStartIndex == expected && child.fileEndIndex == expected && child.Count == 1 &&
                child.CurrentLine() == lines[expected], $"Load2 choice {branch} physical line {expected + 1}");
        }

        var field = typeof(ConversationManager).GetField("conversationQueue", BindingFlags.NonPublic | BindingFlags.Instance);
        var original = field.GetValue(manager);
        if (!VariableStore.CreateVariable("p4Probe", 42)) throw new InvalidOperationException("Probe variable collision");
        try
        {
            const string text = "narrator \"value=$p4Probe.\"";
            var speech = DialogueParser.Parse(text);
            string segment = speech.dialoguesData.segments[0].dialogues;
            Check(segment == "value=$p4Probe." && TagManager.Inject(segment) == "value=42.",
                "speech retains variable until build and keeps punctuation");
            const string command = "wait($p4Probe),wait(1)";
            var parsed = DialogueParser.Parse(command);
            string expanded = TagManager.Inject(command);
            Check(parsed.rawData == command && parsed.commandData.commands[0].arguments[0] == "42" &&
                parsed.commandData.commands[1].arguments[0] == "1" &&
                expanded == "wait(42),wait(1)" && command.LastIndexOf("wait", StringComparison.Ordinal) == 15 &&
                expanded.LastIndexOf("wait", StringComparison.Ordinal) == 9, "command expands before binding and second start moves 16 to 10");

            var outer = new Conversation(new List<string>
            {
                "choice \"fixture\"", "{", "-first", "if ($p4Probe > 50)", "{", "wait(1)", "}",
                "else", "{", "wait(2)", "}", "-second", "wait(3)", "}"
            }, file: "nested fixture");
            var nested = Choice(outer, 0, 0);
            Check(nested.fileStartIndex == 3 && nested.fileEndIndex == 10 && nested.Count == 8 &&
                nested.GetLines()[4] == "else", "choice child lines 4-11 preserve else at local index 4");
            // Swap only the in-memory queue for this synchronous check. No fixture command is played.
            foreach (var parent in new[] { new Conversation(nested.GetLines()), nested })
            {
                var queue = new ConversationQueue();
                queue.Enqueue(parent);
                field.SetValue(manager, queue);
                var condition = new LL_Condition().Execute(DialogueParser.Parse(parent.CurrentLine()));
                while (condition.MoveNext()) { }
                Debug.Log($"P4c observed offset={parent.fileStartIndex} parent={parent.GetProgress()} top={queue.top.CurrentLine()} start={queue.top.fileStartIndex}");
                if (parent == nested)
                {
                    Check(queue.top == nested && nested.GetProgress() == 6, "nested false arm misses else and leaves absolute close in child cursor");
                    var advance = typeof(ConversationManager).GetMethod("TryAdanceConversation", BindingFlags.NonPublic | BindingFlags.Instance);
                    advance.Invoke(manager, new object[] { nested });
                    Check(nested.GetProgress() == 7 && queue.top.CurrentLine().Trim() == "}", "next step lands on closing brace without entering else");
                }
                else
                    Check(queue.top != parent && queue.top.CurrentLine() == "wait(2)" && queue.top.fileStartIndex == 6 &&
                        parent.GetProgress() == 7, "same false arm at offset zero enters else");
            }
        }
        finally
        {
            field.SetValue(manager, original);
            VariableStore.RemoveVariable("p4Probe");
        }
    }
}
