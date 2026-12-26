#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && GOLDFISH_ROUTE_TRIAL)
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
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

#if UNITY_EDITOR
[InitializeOnLoad]
#endif
public static class YuriJourney
{
    private const string Timer = "Goldfish.YuriJourney.Deadline";
    private static readonly string[] Args = Environment.GetCommandLineArgs();
    private static bool OptIn => Args.Contains("-goldfishYuriRoute");
    private static bool FullDemo => Args.Contains("-p8FullDemo");
    private static bool ThroughTsumugi => FullDemo || Args.Contains("-p8ThroughTsumugi");
    private static int RequiredExits => FullDemo ? 3 : ThroughTsumugi ? 2 : 1;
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

#if UNITY_EDITOR
    static YuriJourney() => EditorApplication.update += Tick;
    private static double Now => EditorApplication.timeSinceStartup;
    private const string Product = "GoldfishP6a";
#else
    private static double Now => Time.realtimeSinceStartupAsDouble;
    private const string Product = "GoldfishP8Route";
    private static double playerDeadline;
#endif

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
            !Application.productName.StartsWith(Product, StringComparison.Ordinal) ||
            FilePaths.root != Profile + "gameData/" || FilePaths.runtimePath != Profile + "Appdata/" ||
            Directory.Exists(Profile)) throw new InvalidOperationException("Unsafe or reused test profile");
        Directory.CreateDirectory(FilePaths.root);
        Directory.CreateDirectory(FilePaths.gameSaves);
#if UNITY_EDITOR
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)Now + 420);
        EditorApplication.EnterPlaymode();
#else
        playerDeadline = Now + 420;
#endif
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
            return $"{p.Key}/{track.root.GetComponent<AudioSource>().clip.name}/{track.loop}/{track.volume:F3}/{track.volumeCap:F3}";
        }));

    private static bool MemoryEnabled => (bool)typeof(MemoryController)
        .GetField("isOn", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(MemoryController.instance);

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
        Debug.Log($"P8 stage {row} segment={Story.CurrentSegment.Value.Segment} memory={MemoryEnabled} " +
            $"actors={string.Join("|", actors)} panels={string.Join("|", panels)} audio={Music()}");
    }

    private static HistoryState[] priorRecords;
    private static string priorLive;
    private static int expectedRow;
    private static int reviews;

    private static IEnumerator CheckSparse(int row, int depth, string image, int next)
    {
        var manager = HistoryManager.instance;
        var panel = GraphicPanelManager.instance.GetPanel("Cinematic");
        var view = Game.dialogueContainer.dialogueText;
        var token = Story.Presentation;
        var records = manager.history.ToArray();
        var record = records.Last();
        var previous = record.dialogue.currentDialogue;
        var text = view.text;
        var depths = record.graphics.Single(p => p.panelName == "Cinematic").layers;
        bool Matches() => panel.GetLayer(20) != null && panel.GetLayer(20).currentGraphic == null &&
            TextureName(panel.GetLayer(depth).currentGraphic) == image;
        Check(records.Length == HistoryManager.HISTORY_CACHE_LIMIT && previous != text &&
            depths.Any(d => d.depth == 20 && d.graphicPath == null && d.graphicName == null) &&
            depths.Any(d => d.depth == depth && d.graphicName == image) && Matches(), "sparse setup");
        manager.GoBack();
        yield return null;
        Check(manager.isViewHistory && !Story.CanAdvance && Story.Presentation == token &&
            view.text == previous && manager.history.SequenceEqual(records) && Matches(), "sparse review");
        manager.GoForward();
        yield return null;
        Check(!manager.isViewHistory && Story.CanAdvance && Game.prormpt.isShowing && Story.Presentation == token &&
            view.text == text && manager.history.SequenceEqual(records) && Matches(), "sparse return");
        priorRecords = records;
        priorLive = text;
        expectedRow = next;
        Debug.Log($"P8 review {row} {image} empty20 back return");
    }

    private static int n62;
    private static bool observedVideo;
    private static RenderTexture retainedVideo;
    private static GraphicObject retainedImage;

    public static void ObserveCue(AudioSource source)
    {
        if (!active || Game == null || Story.conversation?.Origin?.ResourceKey != Chapter("Natasha Dream DEMO")) return;
        int row = Story.conversationProgress + 1;
        Debug.Log($"P8 cue {row} {source.clip.name}");
        if (row == 62 && source.clip.name == "DemoNatashaVib3t") n62++;
    }

    private static IEnumerator ObserveNatasha(int row, int segment)
    {
        var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0);
        if (row == 12 || row == 13 || row == 15)
        {
            if (row == 12) retainedImage = layer.currentGraphic;
            Check(retainedImage == layer.currentGraphic && TextureName(retainedImage) == "Shot48", "Natasha entry");
            Debug.Log($"P8 boundary {row} Natasha Shot48");
        }
        if (row == 64 || row == 73)
        {
            string track = AudioManager.instance.channels.TryGetValue(1, out var channel) &&
                channel.activeTrack != null ? channel.activeTrack.root.GetComponent<AudioSource>().clip.name : "-";
            if (row == 64)
                Check((track == "-") == English && segment == (English ? 7 : 6) && n62 == 1, "Natasha song stop");
            else Check(track.Contains("Memory_of_Chiemi"), "Natasha next song");
            Debug.Log($"P8 audio {row}.{segment} {track}");
        }
        if (row == (English ? 288 : 291))
        {
            var graphic = layer.currentGraphic;
            var video = graphic.video;
            retainedVideo = video.targetTexture;
            int presentation = Story.Presentation;
            float until = Time.realtimeSinceStartup + 18;
            while ((!video.isPrepared || video.frame < 1) && Time.realtimeSinceStartup < until) yield return null;
            Check(Story.CanAdvance && Story.Presentation == presentation && graphic == layer.currentGraphic &&
                video.isPrepared && video.frame > 0 && video.clip.name == "ShotVedio01" &&
                retainedVideo != null && retainedVideo.IsCreated() && retainedVideo.width == video.clip.width &&
                retainedVideo.height == video.clip.height && graphic.audio.mute &&
                graphic.renderer.material.GetTexture("_MainTex") == retainedVideo, "video readback");
            observedVideo = true;
            Debug.Log($"P8 video {row} {video.clip.name} {retainedVideo.width}x{retainedVideo.height} muted");
        }
        if (row == (English ? 294 : 297))
        {
            var graphic = layer.currentGraphic;
            if (English) Check(TextureName(graphic) == "Shot74", "English replacement");
            else Check(graphic.isVideo && graphic.video.targetTexture == retainedVideo && retainedVideo.IsCreated() &&
                graphic.renderer.material.GetTexture("_MainTex") == retainedVideo, "Chinese retained video");
            Debug.Log($"P8 video {row} {graphic.graphicName}");
        }
        if (row == (English ? 304 : 307))
        {
            Check(TextureName(layer.currentGraphic) == "Shot77", "video successor");
            bool released = retainedVideo == null || !retainedVideo.IsCreated();
            Debug.Log($"P8 surface released={released}");
            Check(released, "retired video target");
            Debug.Log($"P8 video {row} Shot77");
        }
    }

    private static void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        if (type == LogType.Warning) warnings++;
    }

    internal static void Tick()
    {
#if UNITY_EDITOR
        float deadline = SessionState.GetFloat(Timer, 0);
        if (!EditorApplication.isPlaying && Now < deadline) return;
#else
        double deadline = playerDeadline;
#endif
        if (deadline == 0) return;
        int exit = 0;
        try
        {
            if (Now > deadline) throw new TimeoutException(stage);
            if (Time.frameCount < 10 || frame == Time.frameCount) return;
            frame = Time.frameCount;
            steps ??= Run();
            if (steps.MoveNext()) return;
        }
        catch (Exception ex) { Debug.LogException(ex); exit = 2; }
        active = false;
        Application.logMessageReceived -= Observe;
        if (Application.isPlaying) Time.timeScale = 1;
#if UNITY_EDITOR
        SessionState.EraseFloat(Timer);
#else
        playerDeadline = 0;
#endif
        Debug.Log($"P8 exit={exit} locale={Locale} opt={OptIn} checks={checks} commands={commands} " +
            $"segments={segments} prompts={prompts} errors={errors} warnings={warnings} frame={frame} stage={stage}");
#if UNITY_EDITOR
        EditorApplication.Exit(exit);
#else
        Application.Quit(exit);
#endif
    }

#if UNITY_EDITOR
    // Capture via the live legacy writer and reload the identical inline queue twice.
    // Only the menu locale changes. Never infer a source identity for a restored line.
    private static IEnumerator LegacyLocale()
    {
        var save = VNGameSave.activeFile;
        string text = Story.architect.currentText;
        Check(!OptIn && English && FullDemo && VNManager.Session.Route == null &&
            Story.conversation.Origin.ResourceKey == Chapter("Honda event DEMO") &&
            Story.CurrentSegment.Value.Segment == 2 && HistoryManager.instance.history.Count == 100,
            "English H351.2 on legacy");
        active = false;
        save.slotNumber = 78;
        Check(!File.Exists(save.filePath) && !File.Exists(save.screenshotPath), "fresh slot");
        save.Save();
        byte[] bytes = File.ReadAllBytes(save.filePath);
        var data = JsonUtility.FromJson<VN_ConversationData>(save.activeConversations.Single());
        Check(data.progress == 350 && data.conversation.SequenceEqual(Story.conversation.GetLines()),
            "inline English queue");
        int expectedErrors = errors;
        Debug.Log($"P8 locale saved=351.2 history={save.historyLogs.Length} text={Hash(text)} errors={errors}");
        foreach (string locale in new[] { "zh-Hans", "en" })
        {
            stage = "legacy home " + locale;
            VNMenuManager.instance.Home();
            while (MainMenu.instance == null || Game != null) yield return null;
            yield return null;
            Check(LocalizationSettings.SelectedLocale.Identifier.Code == "zh-Hans", "menu default");
            if (locale == "en")
            {
                var selector = UnityEngine.Object.FindFirstObjectByType<LocalSelector>();
                Check(selector != null && selector.englishButton.isActiveAndEnabled, "language button");
                selector.englishButton.onClick.Invoke();
                yield return null;
            }
            Check(LocalizationSettings.SelectedLocale.Identifier.Code == locale, "menu selection");
            var loaded = VNGameSave.Read(save.filePath);
            Check(loaded != null && loaded.activeConversations.Single() == save.activeConversations.Single(),
                "same queue");
            MainMenu.instance.LoadGame(loaded);
            stage = "legacy load " + locale;
            while (Game == null) yield return null;
            Game.SendMessage("OnApplicationFocus", true);
            Time.timeScale = 8;
            while (!Story.CanAdvance || Story.architect.isBuilding || !Game.Inputs.CanRoute) yield return null;
            var source = Story.conversation;
            Check(VNManager.Session.File == loaded && VNManager.Session.Route == null &&
                VNManager.Session.Trial == null && !COMMANDS.CommandManager.instance.OwnsOperations &&
                source.Origin == null && source.GetProgress() == 350 && Story.architect.currentText == text &&
                source.GetLines().SequenceEqual(data.conversation), "English inline without provenance");
            Check(File.ReadAllBytes(save.filePath).SequenceEqual(bytes), "slot unchanged after load");
            Debug.Log($"P8 locale menu={locale} restored=351.2 origin=none text={Hash(text)} history={HistoryManager.instance.history.Count}");
            stage = "legacy H366 " + locale;
            Game.OnUserPrompt_next();
            while (Story.conversation == source || !Story.CanAdvance || Story.architect.isBuilding) yield return null;
            string key = "Dialogue Files/Natasha Dream DEMO" + (locale == "en" ? "_eng" : "");
            var incoming = Story.conversation;
            Check(incoming.Origin?.ResourceKey == key && incoming.Origin.Locale == locale &&
                Story.conversationProgress == 11 && Story.CurrentSegment.Value.Segment == 1 &&
                Story.architect.currentText == DialogueParser.Parse(incoming.GetLines()[11]).dialoguesData.segments.Single().dialogues &&
                TextureName(GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0).currentGraphic) == "Shot48",
                "Natasha 12 from selected language");
            Check(File.ReadAllBytes(save.filePath).SequenceEqual(bytes) && errors == expectedErrors, "preserve file and errors");
            Debug.Log($"P8 locale menu={locale} next=12.1 source={key} version={incoming.Origin.Version} text={Hash(Story.architect.currentText)} unchanged=True");
        }
        stage = "legacy locale complete";
    }

#endif
    private static IEnumerator Run()
    {
        stage = "menu";
        while (!LocalizationSettings.InitializationOperation.IsDone || MainMenu.instance == null) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        yield return null;
        Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
            Resources.Load<TextAsset>, out _, out _), "edition");
        if (FullDemo)
        {
            var image = COMMANDS.CDM_DatabaseExtension_GraphicPanels.ResolveLayerMedia("Shot19", out var path);
            Check(image is Texture && path == FilePaths.resources_backgroundImages + "Shot19", "image resource");
            var clip = COMMANDS.CDM_DatabaseExtension_GraphicPanels.ResolveLayerMedia("ShotVedio01", out path);
            Check(clip is UnityEngine.Video.VideoClip && path == FilePaths.resources_backgroundVideos + "ShotVedio01",
                "video resource");
            Check(COMMANDS.CDM_DatabaseExtension_GraphicPanels.ResolveLayerMedia("P8_MISSING_813F", out _) == null,
                "missing resource");
        }
        Application.logMessageReceived += Observe;
        active = true;
        MainMenu.instance.ClickStartNewGame();
        while (Game == null) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        Time.timeScale = 8;
        owner = (StoryRunner)typeof(GameSession).GetField("Route", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.GetValue(VNManager.Session);
        Check((owner != null) == OptIn, "entry");
#if UNITY_EDITOR
        Check(VNManager.Session.Trial == null, "no Editor candidate session");
#else
        Debug.Log($"P8 player owner={(owner != null ? "runner" : "legacy")} locale={Locale} profile={Path.GetFileName(Profile.TrimEnd('/'))}");
#endif
        string first = Chapter("Yuri event DEMO");
        string key = first;
        string next = Chapter("Tsumugi Dream DEMO");
        string honda = Chapter("Honda event DEMO");
        string natasha = Chapter("Natasha Dream DEMO");
        string end = FullDemo ? natasha : ThroughTsumugi ? honda : next;
#if UNITY_EDITOR
        if (FullDemo) AudioManager.instance.StageCueStarted += ObserveCue;
#endif
        int last = -1, lastTime = -1, exits = 0;
        bool auto = false, skip = false, history = false, fast = false, quick = false;
        double changed = Now;
        while (Game != null)
        {
            if (owner?.Diagnostic != null) throw new InvalidDataException(owner.Diagnostic);
            if (Now - changed > 32) throw new TimeoutException(stage);
            if (FullDemo && UIConfirmationMenu.instance != null && UIConfirmationMenu.instance.IsOpen)
            {
                if (owner != null && owner.Current.Reason != StoryRunner.Wait.Finished)
                {
                    yield return null;
                    continue;
                }
                Check(!Game.Inputs.CanRoute && key == natasha && exits == 3 && observedVideo,
                    "ending modal and input fence");
                Check(owner == null || owner.Current.Instruction + 1 == (English ? 486 : 490), "authored final row");
                Debug.Log("P8 end confirmation");
                break;
            }
            var source = Story.conversation;
            if (source == null) { yield return null; continue; }
            string id = source.Origin?.ResourceKey;
            int row = Story.conversationProgress + 1;
            if (last != row || id != key)
            {
                changed = Now;
                stage = id + ":" + row;
                if (id == next && key != next && exits < RequiredExits)
                {
                    key = next;
                    exits++;
                    next = exits == 1 && ThroughTsumugi ? honda : end;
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
#if UNITY_EDITOR
            if (id == honda && row == 351 && Args.Contains("-p8LegacyLocale"))
            {
                var test = LegacyLocale();
                while (test.MoveNext()) yield return null;
                yield break;
            }
#endif
            if (priorRecords != null)
            {
                var records = HistoryManager.instance.history;
                Check(row == expectedRow && records.Count == priorRecords.Length &&
                    records.Take(records.Count - 1).SequenceEqual(priorRecords.Skip(1)) &&
                    records.Last().dialogue.currentDialogue == priorLive, "sparse single advance");
                priorRecords = null;
                reviews++;
                Debug.Log($"P8 review next={row} retained=99");
            }
            bool sparse = FullDemo && Args.Contains("-p8ReviewGaps") &&
                ((!English && id == honda && row == 163) || (English && id == natasha && row == 13));
            if (sparse)
            {
                var check = CheckSparse(row, English ? 0 : 1, English ? "Shot48" : "Shot43", English ? 15 : 164);
                while (check.MoveNext()) yield return null;
            }
            if (FullDemo && id == natasha)
            {
                var test = ObserveNatasha(row, visible.Segment);
                while (test.MoveNext()) yield return null;
            }
            else if (FullDemo && id == honda && row > 5)
            {
                Check(exits == 2, "Honda entry");
            }
            else if (id == end || id == honda)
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
                if (row == 5 && !FullDemo) break;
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
            if (!sparse) Game.OnUserPrompt_next();
            yield return null;
        }
        Check(Game != null && exits == RequiredExits && history && fast && skip && auto && quick, "route controls");
        Check(FullDemo ? segments == (English ? 792 : 790) && prompts == (English ? 561 : 560) &&
            commands == (English ? 711 : 712) && n62 == 1 :
            ThroughTsumugi ? segments == 400 && prompts == 270 && commands == 354 :
            segments == 281 && prompts == 174 && commands == (English ? 203 : 202), "chapter totals");
        Check(!OptIn || errors == 0, "runner logged errors");
        string ledger = File.ReadAllText(Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat"));
        Debug.Log($"P8 ledger {Hash(ledger)}");
        if (owner != null) Check(owner.ChapterExits == exits && owner.Current.NextInstruction == (FullDemo ? English ? 486 : 490 : 5), "chapter exits");
        Check(!Directory.EnumerateFiles(FilePaths.gameSaves).Any(), "no slots");
        var retired = owner?.Current;
        if (FullDemo)
        {
            if (Args.Contains("-p8ReviewGaps")) Check(reviews == 1, "sparse review not reached");
#if UNITY_EDITOR
            AudioManager.instance.StageCueStarted -= ObserveCue;
#endif
            var modal = UIConfirmationMenu.instance;
            var yes = (UnityEngine.UI.Button)typeof(UIConfirmationMenu)
                .GetField("yesButton", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(modal);
            Check(yes.isActiveAndEnabled && yes.interactable, "end choice");
            yes.onClick.Invoke();
            while (MainMenu.instance == null || Game != null) yield return null;
            yield return null;
            Check(owner == null || (!owner.Complete(retired) && !owner.Reject(retired, "late") &&
                owner.Confirm(retired, Time.frameCount) == StoryRunner.Input.Rejected), "end retirement");
            Debug.Log("P8 end home");
            if (Args.Contains("-p8Restart"))
            {
                // End the original trace before checking another game. Menu selection can
                // reset on scene load, so report the new locale from the actual resource.
                active = false;
                stage = "restart";
                Check(VNManager.Session.Route == null, "retired menu session");
                MainMenu.instance.ClickStartNewGame();
                while (Game == null) yield return null;
                Game.SendMessage("OnApplicationFocus", true);
                Time.timeScale = 8;
                while (!Story.CanAdvance || Story.architect.isBuilding || !Game.Inputs.CanRoute) yield return null;
                var fresh = VNManager.Session.Route;
                var site = Story.CurrentSegment.Value;
                string actual = LocalizationSettings.SelectedLocale.Identifier.Code;
                Check((fresh != null) == OptIn && (fresh == null || fresh != owner) &&
                    COMMANDS.CommandManager.instance.OwnsOperations == OptIn &&
                    site.Origin.Locale == actual && site.Origin.ResourceKey ==
                        "Dialogue Files/Yuri event DEMO" + (actual == "en" ? "_eng" : "") &&
                    site.Line == 3 && site.Segment == 1 && HistoryManager.instance.history.Count == 0 &&
                    TextureName(GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0).currentGraphic) == "Shot19",
                    "fresh opening");
                Game.OnUserPrompt_next();
                while (Story.conversationProgress == 2 || !Story.CanAdvance || Story.architect.isBuilding) yield return null;
                Check(Story.CurrentSegment.Value.Line == 7 && HistoryManager.instance.history.Count == 1 &&
                    TextureName(GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0).currentGraphic) == "Shot20",
                    "first fresh confirmation");
                Debug.Log($"P8 restart locale={actual} owner={(fresh == null ? "legacy" : "runner")} row=3>7 history=0>1");
            }
        }
        else if (owner != null)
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
