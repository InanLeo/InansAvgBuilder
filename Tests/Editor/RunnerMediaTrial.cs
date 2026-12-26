#if UNITY_EDITOR
// Copy beside ActorStageTrial, VisualStageTrial and AudioStageTrial in a disposable project.
// Run with -stageVisuals -stageAudio -runnerMedia and D3D11. No production entry point.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using History;
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;
using Sample = DIALOGUE.StoryRunner.StageSample;
using Wait = DIALOGUE.StoryRunner.Wait;

public static partial class ActorStageTrial
{
    static partial void IntegratedRoute(string[] traces, ref IEnumerator work) => work = Integrated(traces);

    private static IEnumerator SelectLocale()
    {
        while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
    }

    private static IEnumerator ReturnHome()
    {
        Time.timeScale = 1;
        var old = Game;
        var service = Sound;
        var sources = Sources;
        VNMenuManager.instance.Home();
        while (Game != null || MainMenu.instance == null) yield return null;
        yield return null;
        Check(old == null && VNManager.Session.Trial == null && Sound == service && Sound.StageOwner == null &&
            sources.All(s => s == null) && Sources.Length == 1 && Sources.Single().clip == MainMenu.instance.menuMusic,
            "scene retired, persistent service back to menu");
    }

    private static void CheckLive(StoryRunner runner)
    {
        if (runner.Diagnostic != null || VNManager.Session.Trial != runner || runner.Current?.Terminal == true)
            throw new InvalidDataException(stage + " " + runner.Diagnostic + " " + runner.Current?.Reason);
    }

    private static IEnumerator Integrated(string[] traces)
    {
        Check(IncludeAudio && liveVisuals.All(t => t != null), "legacy control evidence");
        StoryRunner replay = null;
        StoryRunner previous = null;
        StoryRunner.Step oldStep = null;
        StoryRunner.MediaGroup stale = null;
        StagePresenter.Operation retired = null;
        StageState saved = null;
        Character original = null;
        DialogueSystem oldGame = null;
        for (int pass = 0; pass < 3; pass++)
        {
            bool restore = pass == 2;
            stage = new[] { "cancel all", "continuous", "restore" }[pass];
            var locale = SelectLocale();
            while (locale.MoveNext()) yield return null;
            if (restore) StartCueWatch();
            var runner = restore ? VNManager.BeginStageReplay(replay) : VNManager.BeginStageTrial(Sample.FullActors);
            MainMenu.instance.ContinueGame();
            while (runner.PendingStage == null && runner.ConfirmedStage == null)
            {
                CheckLive(runner);
                yield return null;
            }
            Game.SendMessage("OnApplicationFocus", true);
            Check(Story.conversation == null && !Story.isRunning && Story.GetConversationQueue().Length == 0 &&
                Sound.StageOwner != null && runner.Origin.Version == Edition, "single writer");
            var group = runner.PendingMedia;
            var step = runner.Current;
            var text = runner.PendingStage;
            if (previous != null)
            {
                Check(!previous.FastForwardMedia(oldStep, stale) && !previous.TryConfirmStage(oldStep, retired) &&
                    !runner.FastForwardMedia(step, stale) && !runner.TryConfirmStage(step, retired) &&
                    !runner.Reject(oldStep, "late") && !runner.Cancel(oldStep), "stale operations rejected");
            }

            if (!restore)
            {
                Check(group != null && group.Owner == step && step.Reason == Wait.Reveal && !runner.MediaReady &&
                    runner.ConfirmedStage == null && !runner.Complete(step) && !runner.TryConfirmStage(step, text),
                    "all three operations pending");
                Check(!runner.FinishMediaCommand(step, group) && runner.PrepareStageReplay() == null,
                    "no command completion or capture at reveal");
                Text.ForceComplete();
                Check(!runner.TryConfirmStage(step, text) && runner.Current == step &&
                    runner.ConfirmedStage == null && !Game.prormpt.isShowing, "text alone cannot release the wait");
                previous = runner;
                oldStep = step;
                stale = group;
                retired = text;
            }
            if (pass == 0)
            {
                var surfaces = group.Visual.Created.Select(s => s.Material).ToArray();
                var sources = Sources;
                Check(sources.Length == 1 && surfaces.Length == 1 && group.Sound.Changes.Count == 1,
                    "provisional resources");
                Story.StopConversation();
                yield return null;
                Check(runner.Current.Reason == Wait.Cancelled && runner.PendingStage == null && runner.PendingMedia == null &&
                    runner.ConfirmedStage == null && !runner.FastForwardMedia(step, group) &&
                    sources.All(s => s == null) && surfaces.All(s => s == null) &&
                    Panels.allPanels.All(p => p.layers.Count == 0) && !Overlay.StageEnabled, "cancel and release all media");
            }
            else
            {
                Time.timeScale = 3;
                Character yuri = null;
                for (int i = 0; i < 3; i++)
                {
                    stage = (restore ? "restored" : "continuous") + Rows[i];
                    while (runner.Current.Reason != Wait.Confirm || !Game.prormpt.isShowing)
                    {
                        CheckLive(runner);
                        yield return null;
                    }
                    yield return null; // Destroy retires the replaced track at end of frame.
                    var prompt = runner.Current;
                    var confirmed = runner.ConfirmedStage;
                    var target = Target(i);
                    int next = i == 1 ? (English ? 219 : 221) : Rows[i] + 1;
                    Check(confirmed.Speech.Line == Rows[i] && confirmed.Speech.Part == target.Speech.Part &&
                        prompt.Instruction == Rows[i] - 1 && prompt.NextInstruction == next - 1 &&
                        runner.PendingStage == null && runner.PendingMedia == null && !runner.Complete(prompt) &&
                        confirmed.Audio != null && confirmed.Visuals != null, "atomic state and next instruction");
                    Check(ObserveStage(target) == traces[i] && Inspect(confirmed.Visuals) == liveVisuals[i],
                        "matches independently observed stage");
                    InspectAudio(Score(i == 2));
                    Check(confirmed.Audio.Tracks.Single().Asset == Song(i == 2) &&
                        confirmed.Visuals.Memory == (i != 2) && confirmed.Visuals.Panels[1].Layers.Single().Empty,
                        "logical track, memory and empty layer");
                    if (i == 0)
                    {
                        yuri = Cast.GetCharacter("Yuri");
                        if (!restore)
                        {
                            firstMusic = Sources.Single();
                            persistentService = Sound;
                            original = yuri;
                            oldGame = Game;
                            saved = confirmed;
                            frames[1] = Snapshot(saved);
                            replay = runner.PrepareStageReplay();
                            Check(replay != null && !replay.Started, "detached first wait");
                        }
                        else
                        {
                            recreated = oldGame == null && original.root == null && yuri != original && Sound == persistentService;
                            fresh = firstMusic == null && Sources.Single() != firstMusic;
                            Check(recreated && fresh && confirmed.Speech == saved.Speech &&
                                confirmed.Visuals == saved.Visuals && confirmed.Audio == saved.Audio &&
                                HistoryManager.instance.history.Count == 0, "reapply retained state, no prior prompt or history");
                        }
                    }
                    Check(yuri == Cast.GetCharacter("Yuri") && yuri.isVisable == (i == 2) &&
                        !saved.Actors[0].Visible && saved.Visuals.Memory && saved.Audio.Tracks.Single().Asset == Song(false),
                        "same Yuri returns without mutating retained snapshot");
                    var current = Sources.Single();
                    var image = Panels.GetPanel("Background").GetLayer(0).currentGraphic;
                    if (restore && i == 0)
                    {
                        var substitute = Resources.Load<Texture>(ImageKey("Background07"));
                        Check(substitute != null && substitute != image.renderer.texture, "independent still mismatch");
                        image.renderer.texture = substitute;
                        image.renderer.material.SetTexture("_MainTex", substitute);
                    }
                    int history = HistoryManager.instance.history.Count;
                    Check(runner.RestoreStage(prompt) && runner.RestoreStage(prompt) &&
                        runner.Current == prompt && runner.ConfirmedStage == confirmed &&
                        HistoryManager.instance.history.Count == history && Sources.Single() == current &&
                        current == Sound.TryGetChannel(1).activeTrack.StageSource &&
                        image == Panels.GetPanel("Background").GetLayer(0).currentGraphic, "idempotent live redraw");
                    Check(image.renderer.texture == Resources.Load<Texture>(image.graphicPath) &&
                        image.renderer.material.GetTexture("_MainTex") == image.renderer.texture, "actual still binding");
                    InspectAudio(confirmed.Audio);
                    if (restore) RecordMedia(2, i, confirmed, yuri, ref saved);
                    Game.OnUserPrompt_next();
                    Game.OnUserPrompt_next();
                    Check(prompt != runner.Current && !runner.RestoreStage(prompt) &&
                        !runner.FastForwardMedia(prompt, group), "prompt consumed once");
                    if (i == 2) break;
                    if (i == 1 && restore)
                    {
                        while (runner.PendingMedia == null)
                        {
                            CheckLive(runner);
                            yield return null;
                        }
                        var pending = runner.PendingMedia;
                        Check(pending != group && !runner.FastForwardMedia(runner.Current, group) &&
                            runner.FastForwardMedia(runner.Current, pending) && runner.MediaReady &&
                            runner.ConfirmedStage == confirmed, "fast-forward does not publish or accept stale handles");
                    }
                }
                Check(runner.Current.Reason == Wait.Finished && runner.Current.NextInstruction == Rows[2] &&
                    !Story.isRunning && Story.conversation == null, "media route terminates before the next row");
            }
            var home = ReturnHome();
            while (home.MoveNext()) yield return null;
        }

        var video = IntegratedVideo();
        while (video.MoveNext()) yield return null;
        Check(errors == 0 && !Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any(),
            "no runtime errors or slots");
        EmitEvidence();
        stage = "complete";
    }

    private static IEnumerator IntegratedVideo()
    {
        UnityEngine.Video.VideoPlayer.ErrorEventHandler late = null;
        UnityEngine.Video.VideoPlayer oldPlayer = null;
        for (int i = 0; i < 4; i++)
        {
            stage = new[] { "decoder failure", "authored video", "explicit wait probe", "pending binding drift" }[i];
            var locale = SelectLocale();
            while (locale.MoveNext()) yield return null;
            bool wait = i != 1;
            var runner = VNManager.BeginStageTrial(wait ? Sample.WaitVideo : Sample.Video);
            MainMenu.instance.ContinueGame();
            while (runner.PendingMedia == null)
            {
                CheckLive(runner);
                yield return null;
            }
            var step = runner.Current;
            var group = runner.PendingMedia;
            int row = English ? 287 : 290;
            var pending = group.Visual.Created.Single(s => s.Graphic.isVideo);
            Check(step == group.Owner && runner.ConfirmedStage == null && !runner.MediaReady &&
                !runner.Complete(step) && !runner.FinishMediaCommand(step, group) &&
                step.Instruction == (wait ? row - 1 : row) && step.Reason == (wait ? Wait.Commands : Wait.Reveal),
                "wait holds command, non-wait binds next reveal");
            Check(runner.FastForwardMedia(step, group) && !runner.MediaReady && runner.Current == step &&
                runner.ConfirmedStage == null, "fast-forward cannot manufacture a decoded frame");
            if (i == 0)
            {
                late = pending.OnError;
                oldPlayer = pending.Graphic.video;
                late(oldPlayer, "injected video failure");
                while (!runner.Current.Terminal) yield return null;
                yield return null;
                Check(runner.Current.Reason == Wait.Unsupported && runner.Diagnostic.Contains(":" + row + ":") &&
                    runner.Diagnostic.Contains("injected video failure") && runner.ConfirmedStage == null &&
                    runner.PendingStage == null && runner.PendingMedia == null && pending.OnError == null &&
                    !runner.FastForwardMedia(step, group) && pending.Material == null && pending.Target == null,
                    "failure records source and retires decoder");
            }
            else if (i == 3)
            {
                pending.Graphic.renderer.texture = Resources.Load<Texture>(ImageKey("Shot74"));
                Check(!pending.BoundTexture && !runner.FastForwardMedia(step, group) &&
                    !runner.FinishMediaCommand(step, group) && runner.Current.Reason == Wait.Unsupported &&
                    runner.PendingMedia == null && runner.ConfirmedStage == null, "pending texture drift blocks publication");
                yield return null;
            }
            else
            {
                late(oldPlayer, "late");
                Check(group.Visual.Error == null && !runner.FinishMediaCommand(step, group),
                    "late decoder cannot complete the new operation");
                while (runner.Current.Reason != Wait.Confirm)
                {
                    CheckLive(runner);
                    if (runner.PendingMedia == group && runner.Current != step && wait && !group.Visual.Created[0].Ready)
                        throw new InvalidDataException("Speech preceded prepared video.");
                    if (Text.isBuilding) Text.ForceComplete();
                    yield return null;
                }
                var movie = Cinema.GetLayer(0).currentGraphic;
                var player = movie.video;
                while (player.frame < 2) yield return null;
                var state = runner.ConfirmedStage;
                var layer = state.Visuals.Panels[1].Layers.Single();
                movie.renderer.texture = Resources.Load<Texture>(ImageKey("Shot74"));
                Check(movie.renderer.texture != player.targetTexture, "independent video mismatch");
                Check(layer.Video && !layer.Audio && movie.audio.mute && movie.video.isPrepared && movie.video.isPlaying &&
                    movie.video.GetTargetAudioSource(0) == movie.audio && movie.video.targetTexture.IsCreated() &&
                    movie.video.targetTexture.width == movie.video.width && movie.video.targetTexture.height == movie.video.height &&
                    state.Audio.Tracks.Count == 0 && Sources.Length == 0 &&
                    state.Speech.Line == row + 1 && runner.Current.NextInstruction == row + 1 &&
                    runner.RestoreStage(runner.Current) && movie == Cinema.GetLayer(0).currentGraphic &&
                    player == movie.video && movie.audio.mute && movie.renderer.texture == player.targetTexture &&
                    movie.renderer.material.GetTexture("_MainTex") == player.targetTexture &&
                    !runner.FastForwardMedia(step, group),
                    "decoder gate, muted surface, next unexecuted row and same decoder on redraw");
                Debug.Log($"P6 integrated wait={wait} decoded={player.frame} size={player.width}x{player.height} muted={movie.audio.mute}");
            }
            var home = ReturnHome();
            while (home.MoveNext()) yield return null;
            Check(pending.Target == null && pending.Material == null && pending.Graphic.video == null,
                "retired native resources");
        }
    }
}
#endif
