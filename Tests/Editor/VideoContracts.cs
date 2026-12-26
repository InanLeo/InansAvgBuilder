// Copy to Assets/Editor only in the isolated project. Run -batchmode -force-d3d11 -noaudio -executeMethod VideoContracts.Begin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine.Video;
using UnityEngine.SceneManagement;
using History;
using COMMANDS;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class VideoContracts
{
    private const string Timer = "Goldfish.VideoContracts.Deadline";
    private static bool started;
    private static bool Owned => Environment.GetCommandLineArgs().Contains("-p8OwnedVideo");
    private static int checks, failures;
    private static IEnumerator steps;
    private static int frame = -1;

    static VideoContracts()
    {
        EditorApplication.update += Tick;
    }

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || !Environment.GetCommandLineArgs().Contains("-noaudio") ||
            Directory.Exists(Path.Combine(project, ".git")) ||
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
        Debug.Log($"P4e {(result ? "PASS" : "FAIL")} {description}");
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0)
            return;

        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("Video probe");
            if (!EditorApplication.isPlaying) return;
            AudioListener.volume = 0;
            if (Time.frameCount < 10) return;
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
                steps = Run();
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
        Debug.Log($"P4e exit checks={checks} failures={failures}");
        EditorApplication.Exit(failures == 0 ? 0 : 2);
    }

    private const string Clip = "ShotVedio01";
    private static readonly HashSet<int> targets = new HashSet<int>();
    private static readonly HashSet<int> players = new HashSet<int>();
    private static readonly HashSet<int> sources = new HashSet<int>();
    private static readonly Dictionary<int, string> labels = new Dictionary<int, string>();
    private static int duplicates, stale, unexpected, decodeErrors, confirmed;
    private static GraphicPanel Panel => GraphicPanelManager.instance.GetPanel("Cinematic");
    private static GraphicLayer Layer => Panel.GetLayer(0, true);
    private static GraphicObject Current => Layer.currentGraphic;
    private static int Id(UnityEngine.Object value) => value.GetInstanceID();

    private static void Observe(string message, string stack, LogType type)
    {
        if (type == LogType.Exception && stack.Contains("CommandParameters") && message.Contains("-l"))
            duplicates++;
        else if (type == LogType.Exception && message.Contains("RawImage") && stack.Contains("GraphicObject") && stack.Contains("Fading"))
            stale++;
        else if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            unexpected++;
    }

    // Retain numeric identities only. The probe must not keep native resources alive across scene unload.
    private static int Count<T>(HashSet<int> ids) where T : UnityEngine.Object =>
        Resources.FindObjectsOfTypeAll<T>().Count(o => ids.Contains(Id(o)));

    private static void Inventory(string label)
    {
        var found = Resources.FindObjectsOfTypeAll<RenderTexture>().Where(t => targets.Contains(Id(t))).ToArray();
        Debug.Log($"VideoEvidence {label} created={found.Count(t => t.IsCreated())} retained=" + string.Join(",", found.Select(t => labels[Id(t)]).OrderBy(n => n, StringComparer.Ordinal)));
        Debug.Log($"P4e trace {label} players={Count<VideoPlayer>(players)} audio={Count<AudioSource>(sources)} targets={found.Length}/{targets.Count}");
    }

    private static int Track(string label, bool audio)
    {
        var g = Current;
        var player = g.video;
        var rt = player.targetTexture;
        Check(g.graphicName == Clip && player.clip.name == Clip && player.isLooping &&
            player.audioOutputMode == VideoAudioOutputMode.AudioSource && player.GetTargetAudioSource(0) == g.audio &&
            rt.width == player.clip.width && rt.height == player.clip.height, label + " target and routing");
        Check(g.useAudio == audio && g.audio.mute == !audio && AudioListener.volume == 0,
            $"{label} useAudio={g.useAudio} muted={g.audio.mute}");
        Check(players.Add(Id(player)) && sources.Add(Id(g.audio)) && targets.Add(Id(rt)), label + " fresh native identities");
        labels[Id(rt)] = label;
        player.errorReceived += OnDecoderError;
        return Id(player);
    }

    private static void OnDecoderError(VideoPlayer player, string reason)
    {
        decodeErrors++;
        Debug.Log("VideoEvidence decoder error " + reason);
    }

    private static bool Advanced() => Current.video.isPrepared && Current.video.isPlaying &&
        Current.video.frame >= 2 && Current.video.targetTexture.IsCreated();

    private static IEnumerator Ready(string label, bool audio)
    {
        float deadline = Time.realtimeSinceStartup + 4;
        while (!Advanced() && Time.realtimeSinceStartup < deadline) yield return null;
        var v = Current.video;
        Debug.Log($"VideoEvidence {label} prepared={v.isPrepared} playing={v.isPlaying} frame={v.frame} target={v.targetTexture.IsCreated()} size={v.width}x{v.height} tracks={v.clip.audioTrackCount} mute={Current.audio.mute} volume={Current.audio.volume}");
        if (Advanced()) confirmed++;
        Debug.Log($"P4e observed {label} advanced={Advanced()} useAudio={Current.useAudio}");
        Check(Advanced() && v.clip.audioTrackCount == 1 && Current.useAudio == audio && AudioListener.volume == 0,
            label + " decoded with expected flag");
    }

    private static void Dispatch(string suffix, int number)
    {
        var file = Resources.Load<TextAsset>("Dialogue Files/Natasha Dream DEMO" + suffix);
        string line = file.text.Split('\n')[number - 1].Trim();
        var cmd = DialogueParser.Parse(line).commandData.commands.Single();
        if (cmd.name != "SetLayerMedia" && cmd.name != "ClearLayerMedia")
            throw new InvalidOperationException("Expected layer command at " + number);
        CommandManager.instance.Execute(cmd.name, cmd.arguments);
    }

    private static IEnumerator Routes()
    {
        foreach (bool english in new[] { false, true })
        {
            string suffix = english ? "_eng" : "";
            string label = english ? "en" : "zh";
            int offset = english ? -3 : 0;
            Dispatch(suffix, 284 + offset);
            float until = Time.time + 0.8f;
            while (Time.time < until) yield return null;
            Check(Panel.GetLayer(1).currentGraphic.graphicName == "Shot74", label + " layer 1 control");
            Dispatch(suffix, 290 + offset);
            for (int i = 0; i < 5; i++) yield return null;
            int id = Track(label, false);
            var ready = Ready(label, false);
            while (ready.MoveNext()) yield return null;
            Dispatch(suffix, 292 + offset);
            yield return null;
            yield return null;
            Check(english ? Current.graphicName == "Shot74" && Layer.oldGraphics.Count == 1 :
                Current.isVideo && Layer.oldGraphics.Count == 0, label + " Shot74 replacement boundary");
            until = Time.time + 1;
            while (Time.time < until) yield return null;
            Dispatch(suffix, 296 + offset);
            for (int i = 0; i < 5; i++) yield return null;
            Check(Panel.GetLayer(1).currentGraphic == null && Layer.oldGraphics.Count == 0 &&
                (english ? Current.graphicName == "Shot74" : Current.isVideo && Id(Current.video) == id),
                label + " depth zero after clearing depth one");
            Inventory(label + " after clear");
            Dispatch(suffix, 306 + offset);
            for (int i = 0; i < 5; i++) yield return null;
            Check(Current.graphicName == "Shot77" && Count<VideoPlayer>(players) == 0 &&
                Count<AudioSource>(sources) == 0, label + " replacement retires player and audio");
            Inventory(label + " Shot77");
        }
    }

    private static void Explicit(bool audio, bool immediate, string speed = "0.5")
    {
        CommandManager.instance.Execute("SetLayerMedia", "Cinematic", Clip, "-l", "0",
            "-i", immediate.ToString(), "-aud", audio.ToString(), "-spd", speed);
    }

    private static GraphicData Capture()
    {
        var record = GraphicData.Capture().Single(p => p.panelName == "Cinematic");
        record.layers.RemoveAll(l => l.depth != 0);
        return JsonUtility.FromJson<GraphicData>(JsonUtility.ToJson(record));
    }

    private static IEnumerator HistoryChecks()
    {
        Dispatch("", 290);
        for (int i = 0; i < 5; i++) yield return null;
        Track("history default", false);
        var ready = Ready("history default", false);
        while (ready.MoveNext()) yield return null;
        var muted = Capture();
        Check(muted.layers.Single().isVideo && !muted.layers.Single().useAudio, "captured default false");
        Explicit(true, true);
        for (int i = 0; i < 5; i++) yield return null;
        int id = Track("history explicit true", true);
        ready = Ready("history explicit true", true);
        while (ready.MoveNext()) yield return null;
        var enabled = Capture();
        Check(enabled.layers.Single().useAudio, "captured explicit true");
        GraphicData.Apply(new List<GraphicData> { muted });
        Check(Id(Current.video) == id && Current.useAudio, "same-name apply ignores saved false");
        foreach (var state in new[] { muted, enabled })
        {
            Layer.Clear(immediate: true);
            for (int i = 0; i < 4; i++) yield return null;
            Check(Current == null && Count<VideoPlayer>(players) == 0 && Count<AudioSource>(sources) == 0,
                "immediate clear releases components");
            GraphicData.Apply(new List<GraphicData> { state });
            for (int i = 0; i < 4; i++) yield return null;
            string label = "recreate saved " + state.layers.Single().useAudio;
            Track(label, true);
            ready = Ready(label, true);
            while (ready.MoveNext()) yield return null;
        }
        Explicit(false, true);
        for (int i = 0; i < 4; i++) yield return null;
        int silent = Track("history explicit false", false);
        ready = Ready("history explicit false", false);
        while (ready.MoveNext()) yield return null;
        GraphicData.Apply(new List<GraphicData> { enabled });
        Check(Id(Current.video) == silent && !Current.useAudio, "same-name apply ignores saved true");
        Inventory("history");
    }

    private static IEnumerator Interruptions()
    {
        foreach (string label in new[] { "natural", "early stop", "playing stop" })
        {
            bool late = label == "playing stop";
            int previousErrors = stale;
            int previous = Id(Current.video);
            Explicit(false, false, late ? "0.1" : "0.5");
            for (int i = 0; i < 8 && Id(Current.video) == previous; i++) yield return null;
            int pending = Track(label + " pending", false);
            Check(Layer.oldGraphics.Count == 1, label + " has predecessor");
            if (late)
            {
                var playing = Ready("before interrupt", false);
                while (playing.MoveNext()) yield return null;
                if (Id(Current.video) != pending || Layer.oldGraphics.Count != 1)
                    throw new InvalidOperationException("Missed fade window");
            }
            if (label != "natural") CommandManager.instance.StopCurrentProcess();
            float until = Time.time + (late ? 3.8f : 1.1f);
            while (Time.time < until) yield return null;
            int replacement = Track(label + " settled", true);
            Check(pending != replacement && Layer.oldGraphics.Count == 0 &&
                Count<VideoPlayer>(players) == 1 && Count<AudioSource>(sources) == 1,
                label + " reissued target is sole survivor");
            var ready = Ready(label, true);
            while (ready.MoveNext()) yield return null;
            Check(stale - previousErrors == (Owned || label == "natural" ? 0 : 1), label + " stale renderer exceptions");
            if (Owned) Check(Count<RenderTexture>(targets) == 1, label + " only current target remains");
            Inventory(label);
            Debug.Log($"P4e observed {label} stale={stale} prepared={Current.video.isPrepared} playing={Current.video.isPlaying}");
        }
    }

    private static IEnumerator Run()
    {
        Debug.Log($"P4e trace device={SystemInfo.graphicsDeviceType}");
        Check(DialogueSystem.instance.conversationManager.conversationProgress == 2, "opening cursor");
        var step = Routes();
        while (step.MoveNext()) yield return null;
        step = HistoryChecks();
        while (step.MoveNext()) yield return null;
        step = Interruptions();
        while (step.MoveNext()) yield return null;
        step = null;
        Check(Count<RenderTexture>(targets) == (Owned ? 1 : 13) && targets.Count == 13, "tracked targets before menu");
        Check(DialogueSystem.instance.conversationManager.conversationProgress == 2, "cursor unchanged");
        step = Menu(Owned ? null : "playing stop settled");
        while (step.MoveNext()) yield return null;
        Debug.Log($"P4e observed menu manager destroyed={GraphicPanelManager.instance == null} staticReference={!ReferenceEquals(GraphicPanelManager.instance, null)} clipCached={HistoryCache.loadedAssets.ContainsKey(FilePaths.resources_backgroundVideos + Clip)}");

        foreach (bool clear in new[] { false, true })
        {
            MainMenu.instance.ClickStartNewGame();
            while (DialogueSystem.instance == null || !DialogueSystem.instance.prormpt.isShowing) yield return null;
            Check(Count<RenderTexture>(targets) == 0, "no prior targets at fresh opening");
            string label = clear ? "clear control" : "active control";
            Dispatch("", 290);
            for (int i = 0; i < 5; i++) yield return null;
            Track(label, false);
            step = Ready(label, false);
            while (step.MoveNext()) yield return null;
            if (clear) Layer.Clear(immediate: true);
            for (int i = 0; i < 5; i++) yield return null;
            Inventory(label);
            int live = clear ? 0 : 1;
            Check(Count<VideoPlayer>(players) == live && Count<AudioSource>(sources) == live &&
                Count<RenderTexture>(targets) == (Owned ? live : 1), label + " before menu");
            step = Menu(Owned || clear ? null : label);
            while (step.MoveNext()) yield return null;
        }
        Check(duplicates == 1 && stale == (Owned ? 0 : 2) && unexpected == 0 && decodeErrors == 0 && confirmed == 13,
            $"confirmed={confirmed} decoderErrors={decodeErrors} duplicates={duplicates} stale={stale} unexpected={unexpected}");
    }

    private static bool MatchesMenu(string expected)
    {
        var found = Resources.FindObjectsOfTypeAll<RenderTexture>().Where(t => targets.Contains(Id(t))).ToArray();
        return expected == null ? found.Length == 0 :
            found.Length == 1 && labels[Id(found[0])] == expected && found[0].IsCreated();
    }

    private static IEnumerator Menu(string expected)
    {
        // Use the same scene load as Home without writing preferences.
        SceneManager.LoadScene(MainMenu.MAIN_MENU_SCENE);
        while (SceneManager.GetActiveScene().name != MainMenu.MAIN_MENU_SCENE || MainMenu.instance == null)
            yield return null;
        float end = Time.realtimeSinceStartup + 1;
        while (Time.realtimeSinceStartup < end) yield return null;
        Inventory("menu");
        Check(Count<VideoPlayer>(players) == 0 && Count<AudioSource>(sources) == 0, "menu releases video and audio");
        Check(MatchesMenu(expected), "menu retained target " + (expected ?? "none"));
        var cleanup = Resources.UnloadUnusedAssets();
        while (!cleanup.isDone) yield return null;
        Inventory("explicit unload");
        Check(MatchesMenu(expected), "explicit unload retained target " + (expected ?? "none"));
    }
}
