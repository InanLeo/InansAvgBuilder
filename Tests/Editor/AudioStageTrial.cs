#if UNITY_EDITOR
// -stageVisuals -stageAudio, in the same isolated batch project as the two companion files.
using System;
using System.Collections;
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using Newtonsoft.Json;
using UnityEngine;
using VISUALNOVEL;
using Object = UnityEngine.Object;

public static partial class ActorStageTrial
{
    private static bool IncludeAudio => Environment.GetCommandLineArgs().Contains("-stageAudio");
    private static AudioManager Sound => AudioManager.instance;
    private static StageAudioPresenter audio;
    private static StageAudioPresenter.Operation abandoned;
    private static AudioManager persistentService;
    private static StageAudio completedAudio;
    private static AudioSource[] oldSources;
    private static AudioSource firstMusic;
    private static int starts;
    private static bool fresh, recreated, liveReuse, restoredReuse;
    private static readonly string[] frames = new string[7];
    private static string Song(bool end) => FilePaths.resources_music +
        (end ? "Asako_and_Yuri_maou_bgm_healing15" : "Honda_and_Asako_maou_bgm_healing12b");
    private static StageAudio Score(bool end) => new StageAudio(new StageTrack(1, Song(end)));
    private static AudioSource[] Sources => Sound.channels.Values
        .SelectMany(c => c.trackContainer.GetComponentsInChildren<AudioSource>(true)).ToArray();

    static partial void AudioBoundary(int pass, int index, StageState saved, ref IEnumerator work)
    {
        work = index == 3 ? AudioEdges(pass) : MusicSample(pass, index, saved);
    }

    private static void Cue(AudioSource source) => starts++;

    static partial void StartCueWatch()
    {
        if (!IncludeAudio) return;
        starts = 0;
        Sound.StageCueStarted += Cue;
    }

    static partial void BeforeHome(int pass)
    {
        if (!IncludeAudio || pass != 1) return;
        abandoned = audio.Present(Score(false));
        oldSources = Sources;
        Check(oldSources.Length == 2 && !audio.TryConfirm(abandoned, out _), "two distinct tracks in crossfade");
    }

    static partial void AfterHome(int pass)
    {
        if (!IncludeAudio || pass != 1) return;
        var menu = Sound.TryGetChannel(1).activeTrack;
        Check(audio == null && Sound == persistentService && Sound.StageOwner == null &&
            oldSources.All(s => s == null) && Sources.Length == 1 && menu.StageStarts == 1 &&
            menu.StageSource == Sources.Single() && menu.StageSource.clip == MainMenu.instance.menuMusic &&
            menu.loop, "menu alone owns the persistent service after Home");
        Debug.Log("P6c menu sources=1 starts=" + menu.StageStarts + " loop=" + menu.loop);
    }

    private static void InspectAudio(StageAudio expected)
    {
        Check(Sources.Length == expected.Tracks.Count &&
            Sound.channels.Values.Count(c => c.activeTrack != null) == expected.Tracks.Count, "exact active source count");
        foreach (var spec in expected.Tracks)
        {
            var channel = Sound.TryGetChannel(spec.Channel);
            var track = channel.activeTrack;
            var src = channel.trackContainer.GetComponentsInChildren<AudioSource>(true).Single();
            Check(track.StageSource == src && track.path == spec.Asset && src.clip == Resources.Load<AudioClip>(spec.Asset) &&
                src.outputAudioMixerGroup == Sound.musicMixer && src.gameObject.activeInHierarchy && src.enabled &&
                channel.TryGetTrack(src.clip.name, out var active) && active == track, "registered clip and mixer");
            Check(src.loop == spec.Loop && track.volumeCap == spec.Gain && Mathf.Approximately(src.volume, spec.Gain) &&
                Mathf.Approximately(src.pitch, spec.Pitch) && track.StageStarts == 1, "settled gain, pitch, loop and one start");
        }
        Debug.Log($"P6c {stage} sources={Sources.Length} " + string.Join("|", Sound.channels.Values
            .Where(c => c.activeTrack != null).OrderBy(c => c.channelIndex)
            .Select(c => $"{c.channelIndex}:{c.activeTrack.path}:{c.activeTrack.volume}:{c.activeTrack.pitch}:{c.activeTrack.loop}")));
    }

    private static IEnumerator MusicSample(int pass, int index, StageState saved)
    {
        var score = Score(index == 2);
        if (pass == 0)
        {
            if (index == 0) Reject(() => StageAudioPresenter.Bind(Sound), "active legacy audio scene");
            if (index != 1)
            {
                var command = Commands(Rows[index] - 1);
                while (command.MoveNext()) yield return null;
                float until = Time.time + 3;
                while (Time.time < until) yield return null;
            }
            InspectAudio(score);
            yield break;
        }
        if (index == 0)
        {
            while (Sound.channels.Values.Any(c => !c.StageIdle)) yield return null;
            if (pass == 1) persistentService = Sound;
            else
            {
                recreated = audio == null && persistentService == Sound && Sound.StageOwner == null &&
                    oldSources.All(s => s == null) && firstMusic == null;
                Check(recreated && !audio.TryConfirm(abandoned, out _) && !audio.Cancel(abandoned) &&
                    !audio.FastForward(abandoned), "Home retired owner and both old sources");
            }
            audio = StageAudioPresenter.Bind(Sound);
            Reject(() => StageAudioPresenter.Bind(Sound), "duplicate audio owner");
            Reject(() => Sound.StopTrack(1), "legacy channel writer");
        }
        bool restore = pass == 2 && index == 0;
        var op = restore ? audio.Restore(saved.Audio) : audio.Present(score);
        if (index == 1 || restore)
            Check(audio.TryConfirm(op, out completedAudio), "restore and unchanged targets settle synchronously");
        else
        {
            Check(!audio.TryConfirm(op, out _), "audio gain still interpolating");
            if (pass == 2) Check(audio.FastForward(op), "fast-forward channel replacement");
            while (!audio.TryConfirm(op, out completedAudio)) yield return null;
        }
        Check(!audio.Cancel(op) && !audio.TryConfirm(op, out _) && !audio.FastForward(op), "audio result consumed once");
        yield return null;
        InspectAudio(score);
        if (index == 0)
        {
            var src = Sources.Single();
            if (restore)
            {
                fresh = recreated && src != null && src != firstMusic;
                var repeat = audio.Restore(saved.Audio);
                Check(fresh && audio.TryConfirm(repeat, out _) && Sources.Single() == src, "fresh track and repeat restore");
                InspectAudio(score);
            }
            firstMusic = src;
        }
        else if (index == 1) Check(Sources.Single() == firstMusic, "same sustained track across speaker change");
        else Check(firstMusic == null, "replaced music retired");
    }

    private static IEnumerator AudioEdges(int pass)
    {
        if (pass == 0) yield break;
        stage = "audio" + pass;
        if (pass == 1)
        {
            starts = 0;
            Sound.StageCueStarted += Cue;
            var cue = Sound.PlaySoundEffect(FilePaths.resources_SFX + "DemoHonda_switch");
            Sound.StageCueStarted -= Cue;
            Check(cue != null && starts == 1 && !cue.loop && cue.outputAudioMixerGroup == Sound.sfxMixer,
                "one-shot event positive control");
            while (cue != null) yield return null;
            Check(Sound.transform.Find("SFX").childCount == 0, "one-shot cleaned up");
            yield break;
        }

        var music = Sources.Single();
        var changed = new StageTrack(1, Song(true), false, .25f, 1.25f);
        var rain = new StageTrack(0, FilePaths.resources_ambience + "RainyMood", true, 0, .8f);
        var proposals = new[] { changed, rain };
        var mix = new StageAudio(proposals);
        proposals[0] = null;
        var edit = audio.Restore(mix);
        Check(audio.TryConfirm(edit, out _) && music == Sound.channels[1].activeTrack.StageSource &&
            mix.Tracks[0] == rain, "in-place parameter edit, sorted independent channel set");
        InspectAudio(mix);
        var ambience = Sound.channels[0].activeTrack.StageSource;
        var losing = audio.Present(Score(false), .125f);
        var temporary = losing.Changes.Single(x => x.Target != null).After.StageSource;
        Check(temporary.volume == .125f, "starting gain on new source");
        Reject(() => audio.Restore(mix), "operation overlap");
        yield return null;
        Check(temporary.volume > .125f && !audio.TryConfirm(losing, out _) &&
            audio.Cancel(losing) && !audio.Cancel(losing), "cancel mid-transition");
        var next = audio.Present(Score(true));
        Check(!audio.TryConfirm(losing, out _) && !audio.Cancel(losing) && !audio.FastForward(losing),
            "late callback rejected");
        Check(music.volume == .25f && !music.loop && ambience != null, "rollback to last confirmed parameters");
        Check(audio.FastForward(next) && audio.TryConfirm(next, out _), "winner confirmed");
        yield return null;
        Check(temporary == null && ambience == null && Sources.Single() == music, "surplus and cancelled sources retired");
        InspectAudio(Score(true));

        Reject(() => new StageAudio(changed, changed), "duplicate channel");
        Reject(() => new StageTrack(0, FilePaths.resources_SFX + "DemoHonda_switch"), "one-shot in sustained state");
        Reject(() => new StageTrack(-1, Song(false)), "negative channel");
        Reject(() => new StageTrack(1, Song(false), gain: float.NaN), "non-finite gain");
        Reject(() => new StageTrack(1, Song(false), pitch: 0), "unsupported pitch");
        Reject(() => audio.Restore(new StageAudio(rain, new StageTrack(2, Song(true) + "_missing"))), "missing clip");
        InspectAudio(Score(true));
        var off = audio.Present(new StageAudio());
        while (!audio.TryConfirm(off, out _)) yield return null;
        yield return null;
        Check(music == null && Sound.TryGetChannel(0) == null, "silence retires owned channel and source");
        var silent = audio.Restore(new StageAudio());
        Check(audio.TryConfirm(silent, out _), "idempotent silence");
        InspectAudio(new StageAudio());
    }

    // Independent readback for QA's StageComparison. Buffer live samples because the confirmed
    // snapshot is produced by the second scene. This is an in-memory stage trial, with no save file.
    private static int Milli(float value) => Mathf.RoundToInt(value * 1000);
    private static string Mode(bool value) => value ? "on" : "off";
    private static int[] Pose(Vector2 position, Vector3 scale) =>
        new[] { Milli(position.x), Milli(position.y), Milli(scale.x), Milli(scale.y), Milli(scale.z) };

    private static string Snapshot(StageState state) => JsonConvert.SerializeObject(new
    {
        route = "snapshot", cursor = state.Speech.Line - 1, part = state.Speech.Part,
        speaker = state.Speech.ActorId, label = state.Speech.Label, text = Hash(state.Speech.Prefix + state.Speech.Text),
        memory = Mode(state.Visuals.Memory), crt = Mode(state.Visuals.Crt), overlay = -1, oldGraphics = -1, trackSources = -1,
        actors = state.Actors.Select(a => new
        {
            id = a.Id, definition = a.Definition, display = a.DisplayName, visible = a.Visible, left = a.FacingLeft,
            highlight = a.Highlighted, order = a.Priority, pose = Pose(a.Position.Value, a.Scale.Value), sprites = a.Sprites
        }),
        panels = state.Visuals.Panels.Select(p => p.Name),
        layers = state.Visuals.Panels.SelectMany(p => p.Layers.Select(l => new
        {
            panel = p.Name, asset = l.Asset, depth = l.Depth, video = l.Video, audio = l.Audio
        })),
        tracks = state.Audio.Tracks.Select(t => new
        {
            channel = t.Channel, asset = t.Asset, gain = Milli(t.Gain), pitch = Milli(t.Pitch), loop = t.Loop
        })
    });

    private static string Readback(StageState applied)
    {
        bool live = applied == null;
        var speaker = live ? DialogueParser.Parse(Story.conversation.CurrentLine()).speakerData.charName : applied.Speech.ActorId;
        Check(Cast.allCharacters.Single(c => c.highlighted).name == speaker, "speaker identity and actual highlight");
        return JsonConvert.SerializeObject(new
        {
            route = live ? "live" : "restored",
            cursor = live ? Story.conversationProgress : applied.Speech.Line - 1,
            part = live ? Story.CurrentSegment.Value.Segment : applied.Speech.Part, speaker,
            label = Game.dialogueContainer.nameContainer.nameText.text, text = Hash(Text.tmpro.text),
            memory = Mode(Overlay.StageEnabled), crt = Mode(Filters.StageCrt.isActive), overlay = Milli(Overlay.StageAlpha),
            oldGraphics = Panels.allPanels.SelectMany(p => p.layers).Sum(l => l.oldGraphics.Count),
            trackSources = Sources.Length,
            actors = Cast.allCharacters.Cast<Character_Sprite>().Select(c => new
            {
                id = c.name, definition = c.config.name, display = c.displayName, visible = c.isVisable, left = c.isFacingLeft,
                highlight = c.highlighted, order = c.priority, pose = Pose(c.targetPosition, c.root.localScale),
                sprites = c.layers.Select(l => l.renderer.sprite.name)
            }),
            panels = Panels.allPanels.Select(p => p.panelName),
            layers = Panels.allPanels.SelectMany(p => p.layers.Select(l => new
            {
                panel = p.panelName, asset = l.currentGraphic?.graphicPath ?? "", depth = l.layerDepth,
                video = l.currentGraphic?.isVideo ?? false, audio = l.currentGraphic?.useAudio ?? false
            })),
            tracks = Sound.channels.Values.Where(c => c.activeTrack != null).Select(c => new
            {
                channel = c.channelIndex, asset = c.activeTrack.path, gain = Milli(c.activeTrack.volumeCap),
                pitch = Milli(c.activeTrack.pitch), loop = c.activeTrack.loop
            })
        });
    }

    static partial void RecordMedia(int pass, int index, StageState applied, Character yuri, ref StageState saved)
    {
        if (!IncludeAudio) return;
        if (pass == 0)
        {
            frames[index == 0 ? 0 : index + 1] = Readback(null);
            if (index == 2) liveReuse = yuri == Cast.GetCharacter("Yuri") && yuri.isVisable;
        }
        else if (pass == 1 && index == 0)
        {
            saved = saved.WithAudio(completedAudio);
            frames[1] = Snapshot(saved);
            Check(saved.Visuals != null && saved.WithVisuals(saved.Visuals).Audio == completedAudio &&
                applied.Audio == null && applied.Visuals == null, "immutable composition in either order");
        }
        else if (pass == 2)
        {
            frames[4 + index] = Readback(applied);
            if (index == 0)
            {
                Sound.StageCueStarted -= Cue;
                Check(starts == 0, "no one-shot starts during restore");
            }
            if (index == 2) restoredReuse = yuri == Cast.GetCharacter("Yuri") && yuri.isVisable;
        }
    }

    static partial void EmitEvidence()
    {
        if (!IncludeAudio) return;
        Check(frames.All(f => f != null) && liveReuse && restoredReuse && fresh && recreated, "complete stage evidence");
        foreach (var frame in frames) Debug.Log("P6sample " + frame);
        Debug.Log("P6evidence " + JsonConvert.SerializeObject(new
        {
            edition = source.Origin.Version, locale = source.Origin.Locale, recreated, liveYuriReused = liveReuse,
            restoredYuriReused = restoredReuse, freshTracks = fresh, cues = "events", restoreOneShots = starts
        }));
        Debug.Log($"P6 exit=0 stage=restored{Rows[2] - 1}");
    }
}
#endif
