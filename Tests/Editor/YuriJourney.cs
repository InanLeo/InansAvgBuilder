#if UNITY_EDITOR
// Run from a source-checked P0Isolation copy with the temporary -YuriRoute probes.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CHARACTERS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

[InitializeOnLoad]
public static class YuriJourney
{
    private const string Timer = "Goldfish.YuriJourney.Deadline";
    private static readonly string[] Args = Environment.GetCommandLineArgs();
    private static bool OptIn => Args.Contains("-goldfishYuriRoute");
    private static bool ThroughTsumugi => Args.Contains("-p8ThroughTsumugi");
    private static bool English => Args.Contains("-p8English");
    private static string Locale => English ? "en" : "zh-Hans";
    private static string Chapter(string name) => "Dialogue Files/" + name + (English ? "_eng" : "");
    private static DialogueSystem Game => DialogueSystem.instance;
    private static ConversationManager Story => Game.conversationManager;
    private static IEnumerator steps;
    private static bool active;
    private static int frame = -1, errors, warnings, commands, segments, prompts, checks;
    private static string stage;
    private static StoryRunner owner;

    static YuriJourney() => EditorApplication.update += Tick;

    public static string Profile
    {
        get
        {
            int index = Array.IndexOf(Args, "-p8Profile");
            if (index < 0 || !Application.isBatchMode || Application.companyName != "P0Isolation")
                throw new InvalidOperationException("Disposable profile required");
            var key = Guid.ParseExact(Args[index + 1], "N");
            return Directory.GetParent(Application.dataPath).FullName.Replace('\\','/') + "/Journey-" + key.ToString("N") + "/";
        }
    }

    public static void Begin()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(root, ".git")) ||
            File.Exists(Path.Combine(root, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.productName.StartsWith("GoldfishP6a", StringComparison.Ordinal) ||
            FilePaths.root != Profile + "gameData/" || FilePaths.runtimePath != Profile + "Appdata/" ||
            Directory.Exists(Profile)) throw new InvalidOperationException("Unsafe or reused test profile");
        Directory.CreateDirectory(FilePaths.root);
        Directory.CreateDirectory(FilePaths.gameSaves);
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 420);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidDataException(stage + " " + message);
        checks++;
    }

    private static string Hash(string text)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
    }

    private static int speakers;

    // Observe only scheduled delays. A parent waiting on a superseded highlight
    // coroutine can stay suspended after its child is stopped.
    public static void SpeakerDelay(int delta) => speakers += delta;

    public static void Command(string name, string[] args)
    {
        if (!active || Game == null || Story.conversation?.Origin == null) return;
        commands++;
        Debug.Log($"P8 cmd {Story.conversationProgress + 1} {name} {Hash(string.Join("\n", args))}");
    }

    public static void Segment()
    {
        if (!active) return;
        var site = Story.CurrentSegment.Value;
        segments++;
        Debug.Log($"P8 text {site.Line}.{site.Segment} {Hash(Story.architect.currentText)}");
    }

    public static void Prompt()
    {
        if (!active) return;
        var site = Story.CurrentSegment.Value;
        prompts++;
        var name = Game.dialogueContainer.nameContainer.nameText;
        Debug.Log($"P8 wait {site.Line}.{site.Segment} {Hash(Story.architect.currentText)} " +
            $"{Hash(Game.ischaracter ? name.text : "")} {HistoryManager.instance.history.Count}");
    }

    private static string TextureName(GraphicObject graphic)
    {
        if (graphic == null) return "-";
        var view = graphic.renderer;
        Check(view != null && view.isActiveAndEnabled, "inactive layer");
        var bound = view.texture != null ? view.texture : view.material.GetTexture("_MainTex");
        Check(bound != null && bound == Resources.Load<Texture>(graphic.graphicPath), "wrong image " + graphic.graphicPath);
        return bound.name;
    }

    private static IEnumerator ObserveStage(int row)
    {
        // Observe natural convergence while the test user stays on the prompt. Never
        // finish an animation in the driver or insert waits in the actual story.
        bool returning = row == (English ? 367 : 365);
        var cast = CharacterManager.instance.allCharacters.OrderBy(c => c.name, StringComparer.Ordinal).ToArray();
        var alpha = cast.Select(c => c.root.GetComponent<CanvasGroup>()).ToArray();
        var start = alpha.Select(c => c.alpha).ToArray();
        var previous = start.ToArray();
        var targets = cast.Select(c => c.targetPosition).ToArray();
        var current = Story.CurrentSegment.Value;
        int presentation = Story.Presentation;
        string initial = string.Join("|", cast.Select(c => $"{c.name}/{c.isRevealing}/{Transitioning(c)}/{c.highlighted}"));
        string initialMusic = Music();
        float begin = Time.time;
        int frames = 0, stable = 0;
        while (stable < 4)
        {
            if (Time.time > begin + 8) throw new InvalidDataException($"Unsettled {row} timers={speakers} " +
                string.Join("|", cast.Select(c => $"{c.name}/{c.isMoving}/{c.isRevealing}/{Transitioning(c)}")));
            if (Story.Presentation != presentation || !Story.CanAdvance || Story.CurrentSegment?.Line != row)
                throw new InvalidDataException("Prompt advanced during observation " + row);
            bool done = speakers == 0;
            foreach (var channel in AudioManager.instance.channels.Values)
            {
                var track = channel.activeTrack;
                if (channel.trackContainer.childCount != (track == null ? 0 : 1) ||
                    track != null && track.volume != track.volumeCap) done = false;
            }
            for (int i = 0; i < cast.Length; i++)
            {
                float value = alpha[i].alpha;
                if (returning && (cast[i].name == "Asako" || cast[i].name == "Yuri") && value < previous[i] - .0001f)
                    throw new InvalidDataException("Reversed fade " + cast[i].name);
                if (cast[i].targetPosition != targets[i]) throw new InvalidDataException("Retargeted " + cast[i].name);
                previous[i] = value;
                if (cast[i].isMoving || cast[i].isRevealing || cast[i].isHiding || Transitioning(cast[i]) ||
                    (value != 0f && value != 1f)) done = false;
            }
            foreach (var layer in GraphicPanelManager.instance.allPanels.SelectMany(p => p.layers))
            {
                if (layer.oldGraphics.Count != 0 || layer.panel.childCount != (layer.currentGraphic == null ? 0 : 1))
                    done = false;
                var view = layer.currentGraphic?.renderer;
                if (view == null) continue;
                var material = view.material;
                if (material.HasProperty("_Alpha") && (material.GetFloat("_Alpha") != 1f ||
                    material.GetFloat("_Blend") != 1f)) done = false;
            }
            stable = done ? stable + 1 : 0;
            frames++;
            yield return null;
        }
        Debug.Log($"P8 motion {row}.{current.Segment} frames={frames} elapsed={Time.time - begin:F3} " +
            $"revealing/transitioning/highlighted={initial} music={initialMusic} " +
            string.Join("|", cast.Select((c, i) => $"{c.name}:{start[i]:F3}->{previous[i]:F3}@{targets[i]}")));
        Check(Story.CanAdvance && Story.Presentation == presentation && speakers == 0, "stable prompt");
        Stage(row);
    }

    private static bool Transitioning(Character actor) => actor is Character_Sprite sprite &&
        (actor.isHighlighting || actor.isUnHighlighting ||
            sprite.layers.Any(l => l.isTransitioningLayer || l.isChangingColor));

    private static string Music() => string.Join("|", AudioManager.instance.channels.OrderBy(p => p.Key)
        .Where(p => p.Value.activeTrack != null).Select(p =>
        {
            var track = p.Value.activeTrack;
            return $"{p.Key}/{track.StageSource.clip.name}/{track.loop}/{track.volume:F3}/{track.volumeCap:F3}";
        }));

    private static void Stage(int row)
    {
        var actors = CharacterManager.instance.allCharacters.OrderBy(c => c.name, StringComparer.Ordinal)
            .Select(c => c.name + "/" + c.root.GetComponent<CanvasGroup>().alpha.ToString("F2") + "/" +
                c.root.anchorMin.x.ToString("F3") + "/" + c.root.anchorMin.y.ToString("F3") + "/" +
                c.highlighted + "/" + (c is Character_Sprite sprite ? string.Join(",", sprite.layers.Select(l =>
                    l.renderer.overrideSprite == null ? "-" : l.renderer.overrideSprite.name)) : "-"));
        var panels = GraphicPanelManager.instance.allPanels.SelectMany(panel => panel.layers.Select(layer =>
            panel.panelName + ":" + layer.layerDepth + "/" + TextureName(layer.currentGraphic)));
        if (row == (English ? 440 : 438) && OptIn)
            Check(CharacterManager.instance.GetCharacter("Asako").highlighted &&
                !CharacterManager.instance.GetCharacter("Yuri").highlighted, "Asako speaker");
        if (row == (English ? 443 : 441) && OptIn)
            Check(CharacterManager.instance.GetCharacter("Yuri").highlighted &&
                !CharacterManager.instance.GetCharacter("Asako").highlighted, "Shot25 speaker");
        Debug.Log($"P8 stage {row} segment={Story.CurrentSegment.Value.Segment} memory={MemoryController.instance.StageEnabled} " +
            $"actors={string.Join("|", actors)} panels={string.Join("|", panels)} audio={Music()}");
    }

    private static void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        if (type == LogType.Warning) warnings++;
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0) return;
        int exit = 0;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(stage);
            if (!EditorApplication.isPlaying || Time.frameCount < 10 || frame == Time.frameCount) return;
            frame = Time.frameCount;
            steps ??= Run();
            if (steps.MoveNext()) return;
        }
        catch (Exception ex) { Debug.LogException(ex); exit = 2; }
        active = false;
        Application.logMessageReceived -= Observe;
        if (EditorApplication.isPlaying) Time.timeScale = 1;
        SessionState.EraseFloat(Timer);
        Debug.Log($"P8 exit={exit} locale={Locale} opt={OptIn} checks={checks} commands={commands} " +
            $"segments={segments} prompts={prompts} errors={errors} warnings={warnings} frame={frame} stage={stage}");
        EditorApplication.Exit(exit);
    }

    private static IEnumerator Run()
    {
        stage = "menu";
        while (!LocalizationSettings.InitializationOperation.IsDone || MainMenu.instance == null) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        yield return null;
        Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
            Resources.Load<TextAsset>, out _, out _), "edition");
        Application.logMessageReceived += Observe;
        active = true;
        MainMenu.instance.ClickStartNewGame();
        while (Game == null) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        Time.timeScale = 8;
        owner = (StoryRunner)typeof(GameSession).GetField("Route", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.GetValue(VNManager.Session);
        Check((owner != null) == OptIn && VNManager.Session.Trial == null, "entry");
        string first = Chapter("Yuri event DEMO");
        string key = first;
        string next = Chapter("Tsumugi Dream DEMO");
        string end = ThroughTsumugi ? Chapter("Honda event DEMO") : next;
        int last = -1, lastTime = -1, exits = 0;
        bool auto = false, skip = false, history = false, fast = false, quick = false;
        double changed = EditorApplication.timeSinceStartup;
        while (Game != null)
        {
            if (owner?.Diagnostic != null) throw new InvalidDataException(owner.Diagnostic);
            if (EditorApplication.timeSinceStartup - changed > 32) throw new TimeoutException(stage);
            var source = Story.conversation;
            if (source == null) { yield return null; continue; }
            string id = source.Origin?.ResourceKey;
            int row = Story.conversationProgress + 1;
            if (last != row || id != key)
            {
                changed = EditorApplication.timeSinceStartup;
                stage = id + ":" + row;
                if (id == next && key != next && exits < (ThroughTsumugi ? 2 : 1))
                {
                    key = next;
                    next = end;
                    exits++;
                    Debug.Log($"P8 entered {id} commands={commands} segments={segments} prompts={prompts}");
                }
                Check(id == key && source.Origin.Locale == Locale && (owner == null ||
                    owner.Chapter == source && owner.Current.Instruction == row - 1), "progress");
                last = row;
            }
            if (id == first && row == 4 && Story.WaitingForCommand && !fast && Game.Inputs.CanRoute)
            {
                Game.OnUserPrompt_next();
                fast = true;
            }
            if (id == first && (row == 10 || row == 12) && Game.autoReader.isOn) Game.autoReader.Disable();
            bool normalReveal = id == first && row >= (English ? 429 : 427) && row <= (English ? 443 : 441) &&
                !Args.Contains("-p8Rapid");
            if (Story.architect.isBuilding && row != 30 && !normalReveal && !Game.autoReader.isOn)
                Story.architect.ForceComplete();
            if (!Story.CanAdvance || Story.Presentation == lastTime || !Game.Inputs.CanRoute)
            {
                yield return null;
                continue;
            }
            var visible = Story.CurrentSegment.Value;
            Check(visible.Line == row && visible.Origin == source.Origin && (row == 30 || Game.prormpt.isShowing) &&
                  (owner == null || owner.Current.Reason == StoryRunner.Wait.Confirm &&
                   owner.Current.SegmentOffset + 1 == visible.Segment), "current prompt");
            lastTime = Story.Presentation;
            if (id == end)
            {
                Check(row == 3 || row == 5, "next chapter");
                if (ThroughTsumugi)
                {
                    var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0);
                    Check(TextureName(layer.currentGraphic) == "Shot923", "Honda image");
                    var actors = CharacterManager.instance;
                    Check(!actors.HasCharacter("Honda Mon") &&
                        actors.GetCharacter("Honda Yuuichiro").root.GetComponent<CanvasGroup>().alpha == 0 &&
                        actors.GetCharacter("Honda Mom").root.GetComponent<CanvasGroup>().alpha == 0, "Tsumugi cleanup");
                    Debug.Log($"P8 boundary {row} Honda Shot923 Yuuichiro=hidden Mom=hidden Mon=absent");
                }
                if (row == 5) break;
            }
            else if (id != first)
            {
                Check(exits == 1 && ThroughTsumugi, "unexpected intermediate chapter");
                if (row == 3 || row == 5)
                {
                    var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0);
                    if (owner != null && row == 5)
                        Check(owner.Current.NextInstruction == 7, "skip only Tsumugi blank rows 6 and 7");
                    var texture = TextureName(layer.currentGraphic);
                    Check(texture == (row == 3 ? "Shot00" : "Shot01"), "Tsumugi image");
                    Debug.Log($"P8 boundary {row} Tsumugi {texture}");
                }
            }
            else if (row == 7)
            {
                var old = Story.architect.currentText;
                HistoryManager.instance.GoBack();
                yield return null;
                Check(HistoryManager.instance.isViewHistory && source.GetProgress() == row - 1, "history entry");
                HistoryManager.instance.GoForward();
                yield return null;
                Check(!HistoryManager.instance.isViewHistory && Story.architect.currentText == old, "history return");
                history = true;
            }
            else if (row == 9 && !auto)
            {
                Game.autoReader.Toggle_Auto();
                auto = true;
                yield return null;
                continue;
            }
            else if (row == 11 && !skip)
            {
                VN_Configuration.activeConfig.skipUnreadText = true;
                Game.autoReader.Toggle_Skip();
                skip = true;
                yield return null;
                continue;
            }
            else if (row == 30)
            {
                quick = true;
                yield return null;
                continue;
            }
            else if (row == 3 || row == (English ? 215 : 217) || row == (English ? 217 : 219) ||
                     row == (English ? 367 : 365) || row == (English ? 440 : 438) ||
                     row == (English ? 443 : 441))
            {
                var observe = ObserveStage(row);
                while (observe.MoveNext()) yield return null;
                if (owner != null && Args.Contains("-p8Rapid") && row == (English ? 443 : 441))
                {
                    // The settled Yuri prompt still has both actors registered here.
                    var highlighter = CharacterHighlighter.Instance;
                    var token = owner.Current;
                    Check(highlighter.isHighlightingEnabled &&
                        highlighter.characters.Any(c => c.name == "Yuri") &&
                        highlighter.characters.Any(c => c.name == "Asako"), "registered speakers");
                    highlighter.DetectSpeakerAndHighlight("Asako");
                    highlighter.DetectSpeakerAndHighlight("Yuri");
                    float until = Time.time + .4f;
                    while (Time.time < until) yield return null;
                    Check(CharacterManager.instance.GetCharacter("Yuri").highlighted &&
                        !CharacterManager.instance.GetCharacter("Asako").highlighted && owner.Current == token,
                        "latest speaker wins");
                    Debug.Log("P8 burst Yuri-Asako-Yuri retained at " + row);
                }
            }
            if (Game.autoReader.isOn) Game.autoReader.Disable();
            Game.OnUserPrompt_next();
            Game.OnUserPrompt_next();
            yield return null;
        }
        Check(Game != null && exits == (ThroughTsumugi ? 2 : 1) && history && fast && skip && auto && quick, "route controls");
        Check(ThroughTsumugi ? segments == 400 && prompts == 270 && commands == 354 :
            segments == 281 && prompts == 174 && commands == (English ? 203 : 202), "chapter totals");
        Check(!OptIn || errors == 0, "runner logged errors");
        string ledger = File.ReadAllText(Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat"));
        Debug.Log($"P8 ledger {Hash(ledger)}");
        if (owner != null) Check(owner.ChapterExits == exits && owner.Current.NextInstruction == 5, "single chapter exit");
        Check(!Directory.EnumerateFiles(FilePaths.gameSaves).Any(), "no slots");
        var retired = owner?.Current;
        if (owner != null)
        {
            Check(!CharacterHighlighter.Instance.characters.Any(c => c.name == "Yuri" || c.name == "Asako"),
                "Yuri speakers released");
            var newFile = new VNGameSave();
            Check(COMMANDS.CommandManager.instance.OwnsOperations, "operation owner");
            VNManager.BeginSession(newFile);
            Check(VNManager.Session.File == newFile && VNManager.Session.Route == null &&
                !COMMANDS.CommandManager.instance.OwnsOperations, "return to normal scheduler");
            Game.OnUserPrompt_next();
            yield return null;
            Check(owner.Current.Reason == StoryRunner.Wait.Cancelled && !Story.isRunning &&
                  !owner.Complete(retired) && !owner.Reject(retired, "late") &&
                  owner.Confirm(retired, Time.frameCount) == StoryRunner.Input.Rejected, "cancel");
        }
        stage = "complete";
    }
}
#endif
