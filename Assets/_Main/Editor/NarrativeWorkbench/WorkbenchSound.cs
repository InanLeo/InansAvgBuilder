using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // A source-time and gain display only. It never claims the shared AudioUtil player
    // or a mixer, starts a source, or requests the device. Prefix phase is unknowable.
    internal sealed class WorkbenchSound
    {
        internal readonly Cue Cue;
        internal readonly AudioClip Clip;
        internal readonly float Start, Pitch, From, Duration;
        internal float Stop { get; private set; } = float.PositiveInfinity;
        internal float Release { get; private set; }
        internal bool Track => Cue.Operation is "playsong" or "playambience";
        internal bool Prefix => Start < 0;
        internal float Ramp => Math.Abs(Cue.Amount - From) / AudioManager.TRACK_TRANSITION_SPEED;
        internal string Bus => Track ? "通道 " + Cue.Channel : Cue.Operation == "playvoice" ? "语音" : "音效";

        internal WorkbenchSound(Cue cue, AudioClip clip, float start)
        {
            Cue = cue;
            Clip = clip;
            Start = start;
            Pitch = cue.Get<float>("pitch");
            From = Track && start >= 0 ? cue.Get<float>("startVolume") : cue.Amount;
            Duration = clip.length / Pitch;
        }

        internal float Level(float seconds)
        {
            if (seconds < Start || (!Prefix && !Cue.Loop && seconds >= Start + Duration)) return 0;
            float gain = Mathf.MoveTowards(From, Cue.Amount,
                AudioManager.TRACK_TRANSITION_SPEED * (Mathf.Min(Stop, seconds) - Start));
            if (seconds < Stop) return gain;
            return Track ? Mathf.MoveTowards(gain, 0, AudioManager.TRACK_TRANSITION_SPEED * (seconds - Stop)) : 0;
        }

        internal float Position(float seconds) => Prefix ? -1 :
            Mathf.Max(0, (Cue.Loop ? (seconds - Start) % Duration : Mathf.Min(seconds - Start, Duration)) * Pitch);

        internal void FadeOut(float at)
        {
            Release = Track ? Level(at) / AudioManager.TRACK_TRANSITION_SPEED : 0;
            Stop = at;
        }

        // Read Unity's imported overview once. Do not load or decompress the source clip.
        private static readonly MethodInfo Peaks = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil")?
            .GetMethod("GetMinMaxData", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
                new[] { typeof(AudioImporter) }, null);
        private bool scanned;
        private float[] peaks;
        internal float[] Overview()
        {
            if (scanned) return peaks;
            scanned = true;
            try
            {
                var importer = AssetImporter.GetAtPath(Cue.AssetPath) as AudioImporter;
                if (Peaks == null || !importer || Peaks.Invoke(null, new object[] { importer }) is not float[] values ||
                    values.Length < 8) return null;
                int size = Mathf.Min(values.Length / 2, 256);
                peaks = new float[size];
                for (int i = 0; i < values.Length; ++i)
                {
                    int bin = (int)((long)i * size / values.Length);
                    peaks[bin] = Mathf.Max(peaks[bin], Mathf.Abs(values[i]));
                }
                return peaks;
            }
            catch (TargetInvocationException) { return null; }
        }
    }

    // The live, non-trial AudioChannel looks up tracks by clip name on one
    // channel. The separate P6 stage presenter has a different owner and update
    // contract. These links describe literal selectors, not audible playback.
    internal static class WorkbenchAudioTarget
    {
        internal static bool SameName(string a, string b) =>
            !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && a.ToLower() == b.ToLower();

        private static bool Sustained(Cue cue) => cue.Operation is "playsong" or "playambience";

        private static bool Matches(Cue start, Cue stop)
        {
            if (start.Asset is not AudioClip clip) return false;
            if (stop.Operation is "stopsfx" or "stopvoice")
                return !Sustained(start) && SameName(clip.name, stop.Get<string>("key"));
            if (!Sustained(start) || stop.Operation is not ("stopsong" or "stopambience")) return false;
            return stop.Value("track")?.Value is int channel ? start.Channel == channel :
                SameName(clip.name, stop.Get<string>("track"));
        }

        private static bool Competes(Cue prior, Cue next)
        {
            if (Sustained(prior) != Sustained(next)) return false;
            if (next.Asset is not AudioClip clip || prior.Asset is not AudioClip source) return true;
            return SameName(clip.name, source.name) || Sustained(prior) && prior.Channel == next.Channel;
        }

        internal static void Inspect(WorkbenchScript script, Beat start)
        {
            if (start.Arms.Count != 0 || start.Row.sourceLine <= 0 || !start.Cues.Any(c => c.Audio)) return;
            string path = script.Draft.SourcePath;
            var baseline = script.Catalog.Commands.Project(WorkbenchCatalog.Key(path), start.Row.sourceLine, start.Row.original);
            if (baseline.Count != start.Cues.Count) return;
            foreach (var cue in start.Cues.Where(c => c.Audio && c.Supported && c.Asset is AudioClip))
            {
                var call = baseline.FirstOrDefault(c => c.Ordinal == cue.Call.Ordinal);
                if (call == null) continue;
                var old = new Cue(call, start.Row.original);
                if (!old.Supported || old.Operation != cue.Operation) continue;
                old.Inspect(script.Catalog, path, _ => { }, _ => { });
                if (old.Asset is not AudioClip before || cue.Asset is not AudioClip after ||
                    old.Channel == cue.Channel && SameName(before.name, after.name)) continue;
                Follow(script, start, old, cue, baseline);
            }
        }

        private static void Follow(WorkbenchScript script, Beat start, Cue old, Cue edited,
            IReadOnlyList<COMMANDS.CommandProjection> baseline)
        {
            for (int i = start.Index; i < script.Beats.Count; ++i)
            {
                var beat = script.Beats[i];
                if (beat.Arms.Count > 0 || beat.Structural ||
                    beat.Kind is BeatKind.Input or BeatKind.Load or BeatKind.End or BeatKind.Raw) return;
                foreach (var cue in beat.Cues)
                {
                    if (i == start.Index && cue.Call.Ordinal <= edited.Call.Ordinal) continue;
                    if (cue.Call.Definition == null || cue.Operation is "load" or "mainsecene") return;
                    if (!cue.Sound) continue;
                    if (!cue.Supported) return;
                    if (cue.Audio)
                    {
                        if (Competes(old, cue) || Competes(edited, cue)) return;
                        continue;
                    }
                    if (Matches(edited, cue)) return;
                    if (!Matches(old, cue)) continue;
                    if (beat.Row.sourceLine == 0 || (beat != start && beat.Row.Changed)) return;
                    if (beat == start && baseline.FirstOrDefault(c => c.Ordinal == cue.Call.Ordinal)?.Raw != cue.Call.Raw)
                        return;
                    var target = cue.Value("track");
                    string reason = target?.Value is int channel
                        ? $"仍指向{(target.Supplied ? "" : "默认")}通道 {channel}，当前播放通道为 {edited.Channel}"
                        : $"仍按原片段名「{old.Asset.name}」查找，无法匹配「{edited.Asset.name}」";
                    script.Issues.Add(new WorkbenchScript.Issue(start.Index,
                        $"第 {i + 1} 行指令 {cue.Call.Ordinal}「{cue.Name}」{reason}。请核对停止目标。", false,
                        edited.Call.Ordinal, stopLine: i + 1, stopOrdinal: cue.Call.Ordinal));
                    return;
                }
            }
        }
    }

    internal sealed class WorkbenchMix
    {
        internal readonly List<WorkbenchSound> Sounds = new();

        internal WorkbenchMix(WorkbenchStage prefix)
        {
            foreach (var prior in prefix.Tracks.Values) Add(prior, -1, out _, out _);
        }

        internal string Add(Cue cue, float at, out WorkbenchSound sound, out float length)
        {
            sound = null;
            length = 0;
            var active = Sounds.Where(s => s.Stop > at);
            if (!cue.Audio)
            {
                if (cue.Operation is "stopsong" or "stopambience")
                {
                    object target = cue.Value("track")?.Value;
                    var matches = active.Where(s => s.Track && (target is int channel ? s.Cue.Channel == channel :
                        WorkbenchAudioTarget.SameName(s.Clip.name, target as string))).ToArray();
                    if (matches.Length != 1) return "没有唯一可确认的活动音轨。";
                    sound = matches[0];
                }
                else sound = active.FirstOrDefault(s => !s.Track &&
                    WorkbenchAudioTarget.SameName(s.Clip.name, cue.Get<string>("key")));
                if (sound == null) return "无法确认正在播放的片段。";
                sound.FadeOut(at);
                length = sound.Release;
                return null;
            }
            if (cue.Asset is not AudioClip clip || clip.length <= 0) return "音频文件或时长不可用。";
            float pitch = cue.Get<float>("pitch"), start = cue.Get<float>("startVolume");
            if (!float.IsFinite(pitch) || pitch <= 0 || pitch > 3 || !float.IsFinite(clip.length / pitch) ||
                !float.IsFinite(start) || start is < 0 or > 1 || !float.IsFinite(cue.Amount) || cue.Amount is < 0 or > 1)
                return "需要正向音高倍率（至多 3）及 0–1 音量。";
            var voice = new WorkbenchSound(cue, clip, at);
            if (voice.Track)
            {
                if (Sounds.Any(s => s.Track && s.Cue.Channel == cue.Channel &&
                    WorkbenchAudioTarget.SameName(s.Clip.name, clip.name) && s.Stop + s.Release > at))
                    return "同通道复用曲目，沿用原音量上限、音高和循环设置。播放位置未核验。";
                var outgoing = active.FirstOrDefault(s => s.Track && s.Cue.Channel == cue.Channel);
                outgoing?.FadeOut(at);
                length = Mathf.Max(outgoing?.Release ?? 0, voice.Ramp);
            }
            else length = voice.Duration;
            Sounds.Add(sound = voice);
            return null;
        }
    }
}
