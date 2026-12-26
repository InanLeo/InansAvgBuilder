#if UNITY_EDITOR
// Optional companion to ActorStageTrial. Copy both files to the isolated project's Assets.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Video;
using VISUALNOVEL;
using Object = UnityEngine.Object;

public static partial class ActorStageTrial
{
    private static GraphicPanelManager Panels => GraphicPanelManager.instance;
    private static GraphicPanel Cinema => Panels.GetPanel("Cinematic");
    private static MemoryController Overlay => MemoryController.instance;
    private static MaterialSwitchController Filters => MaterialSwitchController.instance;
    private static StageVisualPresenter visual;
    private static StageVisuals savedVideo, completed;
    private static Object[] retiredVideo;
    private static readonly string[] liveVisuals = new string[3];

    static partial void VisualBoundary(int pass, int index, StageState saved, ref IEnumerator work)
    {
        work = index == 3 ? VideoBoundary(pass) : VisualSample(pass, index, saved);
    }

    private static string ImageKey(string name) => FilePaths.resources_backgroundImages + name;
    private static StageVisuals Frame(bool memory, bool crt, StageLayer[] layers, string background = "Background07") =>
        new StageVisuals(memory, crt,
            new StagePanel("Background", new StageLayer(0, ImageKey(background))),
            new StagePanel("Cinematic", layers), new StagePanel("ForeGround"));

    private static string Inspect(StageVisuals expected)
    {
        bool crt = Filters.StageCrt.isActive;
        var trace = new List<string> { $"memory={Overlay.StageEnabled}/{Overlay.StageAlpha} crt={crt}" };
        Check(Overlay.StageReady && Overlay.StageEnabled == expected.Memory &&
            Overlay.StageAlpha == (expected.Memory ? 1 : 0) && crt == expected.Crt, trace[0]);
        Check(Panels.allPanels.Select(p => p.panelName).SequenceEqual(expected.Panels.Select(p => p.Name)),
            "panel inventory");
        foreach (var plan in expected.Panels)
        {
            var panel = Panels.GetPanel(plan.Name);
            Check(panel.layers.Count == plan.Layers.Count, plan.Name + " layer count " + panel.layers.Count);
            int order = -1;
            trace.Add(plan.Name);
            for (int j = 0; j < plan.Layers.Count; j++)
            {
                var layer = panel.layers[j];
                var spec = plan.Layers[j];
                var graphic = layer.currentGraphic;
                string asset = graphic?.graphicPath ?? "";
                Check(layer.layerDepth == spec.Depth && layer.panel.GetSiblingIndex() > order &&
                    layer.oldGraphics.Count == 0, "layer order and ownership");
                order = layer.panel.GetSiblingIndex();
                Check(asset == spec.Asset && (graphic == null) == spec.Empty &&
                    (graphic?.isVideo ?? false) == spec.Video && (graphic?.useAudio ?? false) == spec.Audio,
                    $"media {asset} at {plan.Name}/{spec.Depth}");
                if (!spec.Empty)
                {
                    Texture texture = graphic.renderer.texture ?? graphic.renderer.material.GetTexture("_MainTex");
                    Check(graphic.renderer.isActiveAndEnabled &&
                        texture == (spec.Video ? graphic.video.targetTexture : Resources.Load<Texture>(asset)),
                        "bound texture " + asset);
                }
                trace.Add($"{layer.layerDepth}:{asset}:{graphic?.isVideo}:{graphic?.useAudio}");
            }
        }
        string result = string.Join("|", trace);
        Debug.Log($"P6b {stage} {result}");
        return result;
    }

    private static IEnumerator FinishVisual(StageVisualPresenter.Operation op)
    {
        StageVisuals result;
        double deadline = Time.realtimeSinceStartupAsDouble + 20;
        while (!visual.TryConfirm(op, out result))
        {
            if (op.Error != null || Time.realtimeSinceStartupAsDouble > deadline)
            {
                visual.Cancel(op);
                throw new InvalidOperationException(stage + " " + (op.Error ?? "visual timeout"));
            }
            yield return null;
        }
        completed = result;
        Check(result == op.Target && !visual.TryConfirm(op, out _) && !visual.FastForward(op) &&
            !visual.Cancel(op), "visual confirmation consumed once");
        yield return null;
    }

    private static IEnumerator VisualSample(int pass, int index, StageState saved)
    {
        var target = Frame(index != 2, false, new[] { new StageLayer(0) }, index == 2 ? "Background07" : "Background09");
        if (index == 0)
        {
            AudioListener.volume = 0;
            var opening = Cinema.GetLayer(0);
            Check(opening?.currentGraphic?.graphicName == "Shot19" && opening.oldGraphics.Count == 0,
                "settled opening");
            var graphic = opening.currentGraphic;
            var material = graphic.renderer.material;
            bool custom = material != graphic.renderer.defaultMaterial;
            opening.Clear(immediate: true);
            if (custom) Object.Destroy(material);
            if (pass != 0)
            {
                Cinema.layers.Remove(opening);
                Object.Destroy(opening.panel.gameObject);
                yield return null;
                if (pass == 2) Check(visual == null && retiredVideo.All(o => o == null), "retired scene resources");
                visual = StageVisualPresenter.Bind(Panels, Overlay, Filters);
                Reject(() => StageVisualPresenter.Bind(Panels, Overlay, Filters), "second visual writer");
            }
        }

        if (pass == 0)
        {
            if (index != 1)
            {
                var work = index == 0 ? Commands(English ? 198 : 200, English ? 210 : 212) :
                    Commands(English ? 356 : 354, English ? 365 : 363);
                while (work.MoveNext()) yield return null;
                float until = Time.time + 2;
                while (Time.time < until) yield return null;
            }
            liveVisuals[index] = Inspect(target);
            yield break;
        }
        bool restore = pass == 2 && index == 0;
        var op = restore ? visual.Restore(saved.Visuals) : visual.Present(target);
        if (!restore && index != 1) Check(!visual.TryConfirm(op, out _), "no early visual result");
        if (index == 1) Check(op.Progress == 1 && op.Created.Count == 0, "unchanged image needs no fade");
        var finish = FinishVisual(op);
        while (finish.MoveNext()) yield return null;
        if (pass == 1 && index == 0) confirmedVisuals = completed;
        if (restore)
        {
            var first = Panels.GetPanel("Background").GetLayer(0).currentGraphic;
            var repeat = visual.Restore(saved.Visuals);
            Check(visual.TryConfirm(repeat, out _) && first == Panels.GetPanel("Background").GetLayer(0).currentGraphic,
                "absolute memory and idempotent image");
        }
        Check(Inspect(target) == liveVisuals[index], "matches uninterrupted visual state");
    }

    private static StageVisuals Movie(bool audio) => Frame(true, true, new[] {
        new StageLayer(7), new StageLayer(1, ImageKey("Shot74")),
        new StageLayer(0, FilePaths.resources_backgroundVideos + "ShotVedio01", true, audio) });

    private static Object[] Handles(GraphicObject graphic) => new Object[]
    {
        graphic.video.targetTexture, graphic.audio, graphic.video, graphic.renderer.material, graphic.renderer
    };

    private static IEnumerator VideoBoundary(int pass)
    {
        if (pass == 0) yield break;
        stage = "video" + pass;
        var op = pass == 1 ? visual.Present(Movie(false)) : visual.Restore(savedVideo);
        Check(!visual.TryConfirm(op, out _), "decoder gate");
        var finish = FinishVisual(op);
        while (finish.MoveNext()) yield return null;
        Inspect(Movie(false));
        var movie = Cinema.GetLayer(0).currentGraphic;
        var player = movie.video;
        while (player.frame < 2) yield return null;
        Check(player.isPlaying && player.isPrepared && player.targetTexture.IsCreated() &&
            player.GetTargetAudioSource(0) == movie.audio && movie.audio.mute && movie.audio.volume == 1,
            "active muted decoder, render texture and routed audio");
        Debug.Log($"P6b {stage} decoded={player.frame} size={player.width}x{player.height} tracks={player.audioTrackCount}");
        if (pass == 1)
        {
            savedVideo = completed;
            retiredVideo = Handles(movie);
            yield break;
        }
        var enabled = visual.Restore(Movie(true));
        Check(visual.TryConfirm(enabled, out _) && movie.useAudio && movie == Cinema.GetLayer(0).currentGraphic,
            "same video enables audio");
        var muted = visual.Restore(savedVideo);
        Check(visual.TryConfirm(muted, out _) && !movie.useAudio && movie.video == player, "restore muted target");
        var interruption = Transitions(movie);
        while (interruption.MoveNext()) yield return null;
    }

    private static IEnumerator Transitions(GraphicObject movie)
    {
        stage = "mask";
        var replacement = Frame(false, false, new[] { new StageLayer(0, ImageKey("Shot47")) });
        var fading = visual.Present(replacement, .1f, "diagonal");
        var material = fading.Created.Single().Material;
        Reject(() => visual.Restore(replacement), "overlapping visual operation");
        yield return null;
        Check(material.GetTexture("_BlendTex") == Resources.Load<Texture>(FilePaths.resources_blendTextures + "diagonal") &&
            material.GetFloat("_Blend") > 0 && material.GetFloat("_Blend") < 1 && material.GetFloat("_Alpha") == 1 &&
            Overlay.StageAlpha < 1 && !visual.TryConfirm(fading, out _), "masked transition in flight");
        Check(visual.Cancel(fading), "cancel fade");
        yield return null;
        Check(material == null && movie.video.isPlaying, "candidate retired and original alive");
        Inspect(savedVideo);
        var released = Handles(movie);
        var fast = visual.Present(replacement, .1f, "diagonal");
        Check(visual.FastForward(fast) && visual.TryConfirm(fast, out _), "settle mask and remove surplus depths");
        yield return null;
        Check(released.All(o => o == null), "video, audio, texture, renderer and material destroyed");
        Inspect(replacement);

        stage = "retire";
        var losing = visual.Restore(savedVideo);
        var decoder = losing.Created.Single(s => s.Graphic.isVideo);
        var stale = decoder.OnError;
        var handles = Handles(decoder.Graphic);
        Check(visual.Cancel(losing) && decoder.OnError == null, "cancel preparing video");
        var final = Frame(false, false, new[] { new StageLayer(0, ImageKey("Shot77")) });
        var winner = visual.Present(final);
        stale(decoder.Graphic.video, "late callback");
        Check(!visual.FastForward(losing) && !visual.Cancel(losing) && !visual.TryConfirm(losing, out _) &&
            losing.Error == null && winner.Error == null, "stale decoder rejected");
        var finish = FinishVisual(winner);
        while (finish.MoveNext()) yield return null;
        Check(handles.All(o => o == null), "preparing decoder released");
        var failed = visual.Restore(savedVideo);
        var fault = failed.Created.Single(s => s.Graphic.isVideo);
        fault.OnError(fault.Graphic.video, "injected failure");
        Check(failed.Error.Contains("ShotVedio01") && !visual.TryConfirm(failed, out _) &&
            !visual.FastForward(failed) && visual.Cancel(failed), "decoder error blocks publication");
        yield return null;
        Reject(() => new StageLayer(0, ImageKey("Shot74"), false, true), "audio on still");
        Reject(() => new StageLayer(-1), "negative depth");
        Reject(() => Frame(false, false, new[] { new StageLayer(1), new StageLayer(1) }), "duplicate depth");
        Reject(() => visual.Restore(Frame(false, false, new[] { new StageLayer(1, ImageKey("MissingStageImage")) })), "missing media");
        Reject(() => visual.Present(final, 1, "MissingStageMask"), "missing mask");
        Reject(() => visual.Restore(new StageVisuals(true, true, new StagePanel("Background"))), "incomplete inventory");
        var blocked = visual.Present(replacement, .1f);
        var foreign = Cinema.GetLayer(9, true);
        Check(!visual.FastForward(blocked) && !visual.TryConfirm(blocked, out _) &&
            visual.Cancel(blocked) && Cinema.GetLayer(9) == foreign, "foreign layer blocks publication and survives cancel");
        Cinema.layers.Remove(foreign);
        Object.Destroy(foreign.panel.gameObject);
        yield return null;
        Inspect(final);
    }
}
#endif
