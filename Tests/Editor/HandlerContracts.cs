// Copy to Assets/Editor only in the isolated project. Run -batchmode -executeMethod HandlerContracts.Begin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Globalization;
using CHARACTERS;
using COMMANDS;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class HandlerContracts
{
    private const string Timer = "Goldfish.HandlerContracts.Deadline";
    private static bool started;
    private static int checks, failures;
    private static CommandDatabase global;
    private static Dictionary<string, CommandDatabase> scopes;
    private static readonly string[] Chapters = { "Yuri event DEMO", "Tsumugi Dream DEMO", "Honda event DEMO", "Natasha Dream DEMO" };

    static HandlerContracts()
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
        Debug.Log($"P4b {(result ? "PASS" : "FAIL")} {description}");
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
            global = Field<CommandDatabase>(CommandManager.instance, "database");
            scopes = Field<Dictionary<string, CommandDatabase>>(CommandManager.instance, "subDatabase");
            config = game.config.characterConfigurationAsset;
            foreach (string suffix in new[] { "", "_eng" })
            {
                actors.Clear();
                foreach (string chapter in Chapters)
                    Trace(chapter + suffix);
            }
            Check(before == 2 && game.conversationManager.conversationProgress == before, "opening unchanged");
            Check(comparisons == 4837 && differences == 0, $"typed comparisons={comparisons} differences={differences}");
            Check(total == 1423 && projected == 1419 && unknown == 3 && duplicates == 1, $"commands={total} projected={projected} unknown={unknown} duplicate={duplicates}");
            Check(missingActors == 2 && repeated == 2 && declarations == 30, "declaration order and repeat baseline");
            Check(sprites == 486 && actorErrors == 0, "actor configs, prefab paths and sprite references");
            Check(panelErrors == 0 && missingBlend == 22 && missingSfx == 3 && otherMissing == 0,
                $"panel errors={panelErrors} blend misses={missingBlend} SFX misses={missingSfx} other misses={otherMissing}");
            Check(terminators == 12 && noTargets == 8, "malformed endings and targetless highlights");
            foreach (var pair in counts.OrderBy(k => k.Key, StringComparer.Ordinal))
                Debug.Log($"P4b count {pair.Key} {pair.Value}");
        }
        catch (Exception e)
        {
            SessionState.EraseFloat(Timer);
            Debug.LogException(e);
            failures++;
        }
        Debug.Log($"P4b exit checks={checks} failures={failures}");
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

    private static CharacterConfigSO config;
    private static readonly Dictionary<string, string> actors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    private static int missingActors, repeated, declarations, sprites, actorErrors, terminators, noTargets;
    private static int missingBlend, missingSfx, otherMissing, panelErrors;
    private static int total, projected, comparisons, differences, unknown, duplicates;
    private static readonly StringBuilder trace = new StringBuilder();
    private static string at;

    private static void Note(string reason) => trace.AppendLine($"P4b issue {at} {reason}");

    private static CharacterConfigData Definition(string name) =>
        config.characters.FirstOrDefault(c => string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(c.alias, name, StringComparison.OrdinalIgnoreCase));

    private static void Trace(string file)
    {
        trace.Clear();
        var asset = Resources.Load<TextAsset>("Dialogue Files/" + file);
        int first = total, line = 0, waits = 0;
        using (var input = new StringReader(asset.text))
        {
            string raw;
            while ((raw = input.ReadLine()) != null)
            {
                line++;
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                var parsed = DialogueParser.Parse(raw);
                at = $"{file}:{line}";
                if (parsed.hasSpeaker)
                {
                    string name = parsed.speakerData.charName;
                    if (Definition(name) == null)
                        Note("speaker without explicit config " + name);
                }
                if (!parsed.hasComands)
                    continue;
                int search = 0;
                foreach (var command in parsed.commandData.commands)
                {
                    string key = command.name + "(";
                    int begin = raw.IndexOf(key, search, StringComparison.Ordinal);
                    if (begin < 0)
                        throw new FormatException($"{file}:{line} missing command span {key}");
                    int open = begin + key.Length;
                    // DL_COMMAND_DATA strips the final code unit, even for an unterminated command.
                    int comma = raw.IndexOf(',', open);
                    int close = (comma < 0 ? raw.TrimEnd().Length : comma) - 1;
                    search = close + 1;
                    at = $"{file}:{line}:{begin + 1}-{close + 1}";
                    var tokens = Tokens(raw, open, close);
                    if (raw[close] != ')')
                    {
                        terminators++;
                        Note($"discarded terminator '{raw[close]}'");
                    }
                    if (!tokens.Select(t => t.Text).SequenceEqual(command.arguments))
                        throw new FormatException(at + " token span mismatch");

                    bool wait = command.waitForCompletionm || command.name == "wait";
                    if (wait) waits++;
                    total++;
                    Inspect(command.name, tokens, wait);
                }
            }
        }
        string rows = trace.ToString();
        Debug.Log(rows);
        if (file.StartsWith("Yuri ", StringComparison.Ordinal))
            Check(rows.Contains("Yuri.SetSprite(yuri_body_00@16+12|-l@29+2|0@32+1)") &&
                rows.Contains("-b:String=Shot23-i@pos@27+8"), file + " sprite and blend sources");
        if (file.StartsWith("Tsumugi ", StringComparison.Ordinal))
            Check(rows.Contains("no prior declaration Honda Mon") && rows.Contains("unregistered Honda Yuuichiro"),
                file + " missing receiver and unknown global");
        if (file.StartsWith("Honda ", StringComparison.Ordinal))
            Check(rows.Contains("-y:Single=-0.6@pos@24+4 -spd:Single=1@default -sm:Boolean=True@-sm@42+4") &&
                rows.Contains("unused -spe=0.5@34+3"), file + " positional negative and ignored spelling");
        if (file.StartsWith("Natasha ", StringComparison.Ordinal))
            Check(rows.Contains("-m:String=Background15@pos@26+12 -i:Boolean=False@default") &&
                rows.Contains("unused -i=tru@47+3"), file + " truncated immediate flag");
        int chapter = Array.FindIndex(Chapters, c => file == c || file == c + "_eng");
        int[] expected = file.EndsWith("_eng", StringComparison.Ordinal)
            ? new[] { 200, 151, 141, 219 } : new[] { 199, 152, 141, 220 };
        Check(total - first == expected[chapter] && waits == new[] { 11, 5, 4, 10 }[chapter] &&
            actors.Count == new[] { 3, 9, 10, 14 }[chapter], $"{file} events={total - first} wait={waits} declared={actors.Count}");
    }

    private sealed class Token
    {
        internal string Text, Span;
        internal bool Used;
    }

    // The supported production subset has no quoted commas or parentheses in arguments.
    private static List<Token> Tokens(string raw, int open, int close)
    {
        var result = new List<Token>();
        bool quoted = false;
        int start = open;
        for (int i = open; i <= close; i++)
        {
            if (raw[i] == '"') quoted = !quoted;
            if (i < close && (quoted || raw[i] != ' ')) continue;
            string text = raw.Substring(start, i - start).Replace("\"", "");
            if (i < close || text.Length > 0)
                result.Add(new Token { Text = text, Span = $"{start + 1}+{i - start}" });
            start = i + 1;
        }
        return result;
    }

    private sealed class Arguments
    {
        private readonly Dictionary<string, Token> named = new Dictionary<string, Token>();
        private readonly List<Token> plain = new List<Token>();
        private readonly CommandParameters actual;
        internal readonly StringBuilder Values = new StringBuilder();

        internal Arguments(List<Token> tokens, int start)
        {
            var data = tokens.Select(t => t.Text).ToArray();
            for (int i = start; i < tokens.Count; i++)
            {
                Token token = tokens[i];
                if (!token.Text.StartsWith("-") || float.TryParse(token.Text, out _))
                {
                    plain.Add(token);
                    continue;
                }
                if (named.ContainsKey(token.Text))
                {
                    try { new CommandParameters(data, start); }
                    catch (ArgumentException)
                    {
                        duplicates++;
                        Note($"duplicate {token.Text}@{token.Span} rejected");
                        return;
                    }
                    throw new InvalidOperationException(at + " duplicate accepted");
                }
                var value = new Token { Text = "", Span = token.Span };
                if (i + 1 < tokens.Count && !tokens[i + 1].Text.StartsWith("-"))
                    value = tokens[++i];
                named.Add(token.Text, value);
            }
            actual = new CommandParameters(data, start);
        }

        internal bool Rejected => actual == null;

        private static bool ConvertToken<T>(Token token, out T value)
        {
            object parsed = null;
            if (typeof(T) == typeof(string)) parsed = token.Text;
            if (typeof(T) == typeof(int) && int.TryParse(token.Text, out int n)) parsed = n;
            if (typeof(T) == typeof(bool) && bool.TryParse(token.Text, out bool b)) parsed = b;
            if (typeof(T) == typeof(float) && float.TryParse(token.Text, out float f)) parsed = f;
            value = parsed == null ? default : (T)parsed;
            return parsed != null;
        }

        internal T Read<T>(string flags, T fallback) => Read(flags, fallback, out _);

        internal T Read<T>(string flags, T fallback, out bool found)
        {
            string[] aliases = flags.Split('/');
            T value = fallback;
            string source = "default";
            found = false;
            foreach (string alias in aliases)
            {
                if (!named.TryGetValue(alias, out var t) || !ConvertToken(t, out T v)) continue;
                t.Used = true;
                value = v;
                source = alias + "@" + t.Span;
                found = true;
                break;
            }
            if (!found)
                foreach (var t in plain)
                {
                    if (t.Used || !ConvertToken(t, out T v)) continue;
                    t.Used = true;
                    value = v;
                    source = "pos@" + t.Span;
                    found = true;
                    break;
                }
            bool ok = actual.TryGetValue(aliases, out T legacy, fallback);
            comparisons++;
            if (ok != found || !EqualityComparer<T>.Default.Equals(value, legacy))
            {
                differences++;
                Note($"mismatch {flags} predicted={value}/{found} actual={legacy}/{ok}");
            }
            string formatted = value is null ? "<null>" : Convert.ToString(value, CultureInfo.InvariantCulture);
            Values.Append($" {aliases[0]}:{typeof(T).Name}={formatted}@{source}");
            return value;
        }

        internal void Unused()
        {
            foreach (var p in named.OrderBy(v => v.Key, StringComparer.Ordinal))
                if (!p.Value.Used)
                    Note($"unused {p.Key}={p.Value.Text}@{p.Value.Span}");
        }
    }

    private static void RequireActor(string name)
    {
        if (!actors.ContainsKey(name))
        {
            missingActors++;
            Note("no prior declaration " + name);
        }
    }

    private static void Resource(string path, string alternative = null)
    {
        if (!Keys.Contains(path) && (alternative == null || !Keys.Contains(alternative)))
        {
            if (path.StartsWith(FilePaths.resources_blendTextures, StringComparison.Ordinal)) missingBlend++;
            else if (path.StartsWith(FilePaths.resources_SFX, StringComparison.Ordinal)) missingSfx++;
            else otherMissing++;
            Note("resource missing " + path + (alternative == null ? "" : " or " + alternative));
        }
    }

    private static void Inspect(string name, List<Token> tokens, bool wait)
    {
        int dot = name.LastIndexOf('.');
        string actor = dot < 0 ? null : name.Substring(0, dot);
        string method = name.Substring(dot + 1).ToLowerInvariant();
        var db = actor == null ? global :
            scopes["characters"].HasCommand(method) ? scopes["characters"] : scopes["character_sprite"];
        string id = actor == null ? method : "actor." + method;
        counts.TryGetValue(id, out int count);
        counts[id] = count + 1;
        string raw = string.Join("|", tokens.Select(t => $"{t.Text}@{t.Span}"));
        trace.AppendLine($"P4b source {at} {name}({raw}) wait={wait}");
        if (!db.HasCommand(method))
        {
            unknown++;
            Note("unregistered " + name);
            return;
        }

        string first = tokens.Count == 0 ? "" : tokens[0].Text;
        if (actor != null)
        {
            RequireActor(actor);
            tokens.Insert(0, new Token { Text = actor, Span = "receiver" });
        }
        var target = db.GetCommand(method).Method;
        string label = $"P4b typed {at} {id} {target.Name}/{target.ReturnType.Name}";
        string direct = "";
        switch (id)
        {
            case "wait":
                if (!float.TryParse(first, out float seconds)) throw new FormatException(at);
                direct = " seconds=" + seconds.ToString(CultureInfo.InvariantCulture);
                break;
            case "stopsong":
                direct = " track=" + (first == "" ? "1(default)" : first);
                break;
            case "stopsfx": direct = " key=" + first; break;
            case "highlist": case "unhighlist":
                RequireActor(first);
                direct = " actor=" + first;
                break;
            case "actor.setpriority":
                int.TryParse(first, out int priority);
                direct = " priority=" + priority;
                break;
            case "actor.setleft": case "actor.setright": case "autohighlight":
            case "chapter": case "killdotween": case "mainsecene": case "next": case "togglememory":
                break;
            default:
                if (!Bind(id, actor, first, tokens, label)) return;
                projected++;
                return;
        }
        trace.AppendLine(label + direct);
        projected++;
    }

    // Mirror lookup order only. No handler is dispatched and declaration order is not a live scene.
    private static bool Bind(string id, string actor, string first, List<Token> tokens, string label)
    {
        var p = new Arguments(tokens, id == "actor.setsprite" || id == "actor.setposition" ? 1 : 0);
        if (p.Rejected) return false;
        const string Immediate = "-i/-immediate", Speed = "-spd/-speed";
        switch (id)
        {
            case "createcharacter":
                p.Read("-e/-enabled", false);
                p.Read(Immediate, false);
                var names = first.Split(new[] { " as " }, StringSplitOptions.None);
                string cast = names.Last();
                declarations++;
                if (actors.ContainsKey(names[0]))
                {
                    repeated++;
                    Note("repeat declaration " + names[0]);
                }
                else actors.Add(names[0], cast);
                var definition = Definition(cast);
                if (definition == null) Note("no explicit config " + cast);
                var manager = CharacterManager.instance;
                string prefab = manager.FormatCharacterPath(manager.characterPrefabPathFormat, cast);
                if (definition == null || !Keys.Contains(prefab)) actorErrors++;
                label += $" {first} type={definition?.characterType} prefab={Keys.Contains(prefab)}";
                break;
            case "actor.setsprite":
                string sprite = p.Read<string>("-s/-sprite", null);
                p.Read("-l/-layer", 0);
                p.Read(Speed, 0.1f, out bool specified);
                if (!specified) p.Read(Immediate, true);
                else label += " immediate=False(speed)";
                if (!actors.TryGetValue(actor, out var casting)) casting = actor;
                var data = Definition(casting);
                sprites++;
                if (data == null || (data.characterType != Character.CharacterType.sprite &&
                    data.characterType != Character.CharacterType.spriteSheet) || sprite == null || !data.sprites.TryGetValue(sprite, out var reference) || reference == null)
                {
                    actorErrors++;
                    Note($"sprite unresolved {casting}/{sprite}");
                }
                break;
            case "actor.setposition": case "actor.move":
                p.Read("-x", 0f);
                p.Read("-y", 0f);
                if (id == "actor.move")
                {
                    p.Read(Speed, 1f);
                    p.Read("-sm/-smooth", false);
                    p.Read(Immediate, false);
                }
                break;
            case "actor.setscale":
                p.Read("-sc/-scale", 0f);
                p.Read(Immediate, true);
                break;
            case "actor.show": case "actor.hide": case "actor.highlight": case "actor.unhighlight":
                p.Read(Immediate, id == "actor.hide");
                break;
            case "highlight": case "unhighlight":
                if (tokens.Count == 0)
                {
                    noTargets++;
                    trace.AppendLine(label + " no targets, yield break");
                    return true;
                }
                if (!tokens.Any(t => actors.ContainsKey(t.Text))) Note("no declared highlight target");
                p.Read(Immediate, false);
                p.Read("-o/-only", false);
                break;
            case "setlayermedia": case "clearlayermedia":
                bool set = id == "setlayermedia";
                string panel = p.Read<string>("-p/-panel", null);
                if (GraphicPanelManager.instance.GetPanel(panel) == null)
                {
                    panelErrors++;
                    Note("unknown panel " + panel);
                }
                p.Read("-l/-layer", set ? 0 : -1);
                if (set)
                {
                    string media = p.Read<string>("-m/-media", null);
                    Resource(FilePaths.GetPathToResources(FilePaths.resources_backgroundImages, media),
                        FilePaths.GetPathToResources(FilePaths.resources_backgroundVideos, media));
                }
                bool immediate = p.Read(Immediate, false);
                p.Read(Speed, 1f);
                string blend = p.Read<string>("-b/-blend", null);
                if (!immediate && !string.IsNullOrEmpty(blend)) Resource(FilePaths.resources_blendTextures + blend);
                if (set) p.Read("-aud/-audio", false);
                break;
            case "playsong": case "playsfx":
                bool song = id == "playsong";
                string key = p.Read<string>(song ? "-s/-song" : "-s/-SFX", null);
                Resource(FilePaths.GetPathToResources(song ? FilePaths.resources_music : FilePaths.resources_SFX, key));
                if (song) p.Read("-c/-channel", 1);
                p.Read("-v/-volume", 1f);
                if (song) p.Read("-sv/-startvol", 0f);
                p.Read("-p/-pitch", 1f);
                p.Read("-l/-loop", song);
                if (song) p.Read(Immediate, false);
                break;
            case "load":
                string file = p.Read<string>("-f/-filepath", null);
                p.Read("-e/-enqueue", false);
                Resource(FilePaths.resources_dialogueFiles + file);
                Resource(FilePaths.resources_dialogueFiles + file + "_eng");
                break;
            default: throw new NotSupportedException(at + " " + id);
        }
        p.Unused();
        trace.AppendLine(label + p.Values);
        return true;
    }
}
