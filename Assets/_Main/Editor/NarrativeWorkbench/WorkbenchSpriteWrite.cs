using System;
using System.Collections.Generic;
using System.Linq;

namespace Goldfish.Narrative.Editor
{
    // Only adjacent dispatches in a run of resolved, immediate sprite commands.
    // A timed, opaque or unresolved operation ends the proof of ordering.
    internal sealed class WorkbenchSpriteWrite
    {
        private readonly Cue first, last;
        private readonly WorkbenchStage.Actor actor;
        internal int Earlier => first.Call.Ordinal;
        internal int Later => last.Call.Ordinal;

        private WorkbenchSpriteWrite(WorkbenchStage.Actor actor, Cue first, Cue last)
        {
            this.actor = actor;
            this.first = first;
            this.last = last;
        }

        private static string At(Cue cue)
        {
            var layer = cue.Value("layer")?.Source;
            string location = layer == null ? $"第 {cue.Call.Column} 列起，默认层" :
                $"第 {layer.Column} 列";
            return $"指令 {cue.Call.Ordinal}「{cue.Key}」({location})";
        }

        internal string Message => $"{actor.Name} · 图层 {last.Layer} 同行覆盖 · {At(last)} 会覆盖 {At(first)}。";

        // Compare effective writes, independent of indentation and spelling. Match
        // occurrences one-to-one so an additional repeated pair still needs review.
        private bool Same(WorkbenchSpriteWrite other) => actor == other.actor && first.Layer == other.first.Layer &&
            first.Key == other.first.Key && last.Key == other.last.Key;

        private static List<WorkbenchSpriteWrite> Find(WorkbenchStage stage, IEnumerable<Cue> cues)
        {
            var found = new List<WorkbenchSpriteWrite>();
            var writes = new Dictionary<(WorkbenchStage.Actor, int), Cue>();
            foreach (var cue in cues)
            {
                var actor = stage.Actors.Find(a => a.Name.Equals(cue.Receiver, StringComparison.OrdinalIgnoreCase));
                if (!cue.Supported || cue.Operation != "setsprite" || !cue.Immediate || cue.Blocking ||
                    cue.Value("speed")?.Supplied == true || cue.Call.UnusedFlags.Any() ||
                    actor?.Config?.sprites == null || !actor.Root || cue.Layer < 0 || cue.Layer >= actor.Layers.Count ||
                    !actor.Layers[cue.Layer].Image || string.IsNullOrEmpty(cue.Key) ||
                    !actor.Config.sprites.TryGetValue(cue.Key, out var sprite) || !sprite)
                {
                    writes.Clear();
                    continue;
                }
                var target = (actor, cue.Layer);
                if (writes.TryGetValue(target, out var earlier) && earlier.Key != cue.Key)
                    found.Add(new WorkbenchSpriteWrite(actor, earlier, cue));
                writes[target] = cue;
            }
            return found;
        }

        internal static List<WorkbenchSpriteWrite> Added(WorkbenchScript script, Beat beat, string text)
        {
            // No secondary tokenizer. Only bind the candidate and the relevant baselines.
            var result = new List<WorkbenchSpriteWrite>();
            if (text == beat.Row.original || text.IndexOf("setsprite", StringComparison.OrdinalIgnoreCase) < 0)
                return result;
            var catalog = script.Catalog;
            string path = script.Draft.SourcePath;
            List<Cue> Read(string row)
            {
                if (row == beat.Text) return beat.Cues;
                var calls = catalog.Commands.Project(WorkbenchCatalog.Key(path), beat.Index + 1, row);
                return calls.Select(call =>
                {
                    var cue = new Cue(call, row);
                    if (cue.Supported && cue.Operation == "setsprite") cue.Inspect(catalog, path, _ => { }, _ => { });
                    return cue;
                }).ToList();
            }
            var proposed = Read(text);
            if (proposed.Count(c => c.Operation == "setsprite") < 2) return result;
            var stage = new WorkbenchStage(script, beat.Index, 0);
            if (stage.SkippedBranches) return result;
            var next = Find(stage, proposed);
            if (next.Count == 0) return result;
            var original = Find(stage, Read(beat.Row.original));
            var current = beat.Row.Changed && text != beat.Text ? Find(stage, beat.Cues) : null;
            foreach (var item in next)
            {
                int oldIndex = original.FindIndex(item.Same);
                int existing = current?.FindIndex(item.Same) ?? -1;
                if (oldIndex >= 0) original.RemoveAt(oldIndex);
                if (existing >= 0) current.RemoveAt(existing);
                if (oldIndex < 0 && existing < 0) result.Add(item);
            }
            return result;
        }
    }
}
