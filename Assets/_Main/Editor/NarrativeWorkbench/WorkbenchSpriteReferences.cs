using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // One ephemeral query over mapped source and an optional draft. There is
    // no persisted index, translation pairing or matching by Sprite name.
    internal sealed class WorkbenchSpriteReferences
    {
        internal sealed class Hit
        {
            public readonly string Path, Actor, Key, Raw, Proof, Reason;
            public readonly int Line, Order, Column, Layer, Declaration;
            public bool Added, Removed;
            public bool Known => string.IsNullOrEmpty(Reason);
            public string Language => WorkbenchCatalog.Locale(Path) == "en" ? "英文" : "中文";

            internal Hit(string path, Cue cue, int declaration, string proof, string reason)
            {
                Path = path;
                Line = cue.Call.Line;
                Order = cue.Call.Ordinal;
                Column = cue.Value("sprite")?.Source?.Column ?? cue.Call.Column;
                Actor = cue.Receiver;
                Layer = cue.Get<int>("layer");
                Key = cue.Get<string>("sprite");
                Raw = cue.Source.Text;
                Declaration = declaration;
                Proof = proof;
                Reason = reason;
            }

            public bool Matches(Hit other) => Path == other.Path && Line == other.Line && Order == other.Order &&
                Actor == other.Actor && Key == other.Key && Layer == other.Layer && Declaration == other.Declaration &&
                Reason == other.Reason && Proof == other.Proof;
        }

        internal readonly string Id, Name;
        internal readonly Hit[] Hits;
        internal readonly int Count, Removed, Added, Unknown;
        private readonly string inventory, draftPath, draftDigest;
        private readonly ulong revision;
        private readonly int draftRevision;
        private readonly Sprite target;

        private static void Require(bool valid, string reason)
        {
            if (!valid) throw new InvalidDataException(reason);
        }

        // A matching key alone only nominates a possible site. Resolve the
        // receiver and object before counting it. Keep uncertainty explicit.
        internal static List<Hit> Collect(string path, IReadOnlyList<Beat> beats, ISet<string> keys, string targetId,
            Func<Beat, Cue, (string id, int creation, string proof)> resolve)
        {
            var hits = new List<Hit>();
            foreach (var beat in beats)
            foreach (var cue in beat.Cues)
            {
                if (cue.Operation != "setsprite") continue;
                string key = cue.Get<string>("sprite");
                if (!string.IsNullOrEmpty(key) && !keys.Contains(key)) continue;
                try
                {
                    Require(beat.Arms.Count == 0 && beat.Row.sourceLine == beat.Index + 1 && cue.Supported &&
                        !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(cue.Receiver),
                        "指令、分支或原稿位置无法确认。");
                    var match = resolve(beat, cue);
                    Require(match.creation > 0 && match.creation < cue.Call.Line && !string.IsNullOrEmpty(match.proof) &&
                        !string.IsNullOrEmpty(match.id), "角色或资源依据不全。");
                    if (match.id == targetId) hits.Add(new Hit(path, cue, match.creation, match.proof, null));
                }
                catch (InvalidDataException e) { hits.Add(new Hit(path, cue, 0, null, e.Message)); }
            }
            return hits;
        }

        internal static List<Hit> Changes(List<Hit> original, List<Hit> current)
        {
            foreach (var hit in current) hit.Added = hit.Known && !original.Any(hit.Matches);
            foreach (var old in original)
            {
                if (!old.Known || current.Any(old.Matches)) continue;
                old.Removed = true;
                current.Add(old);
            }
            return current.OrderBy(h => h.Line).ThenBy(h => h.Order).ToList();
        }

        private static (string, int, string) Resolve(WorkbenchScript script, Beat beat, Cue cue,
            Dictionary<string, string> dependencies)
        {
            int creation = WorkbenchSpriteReview.Declaration(script.Beats, beat.Index + 1, cue.Receiver);
            var stage = new WorkbenchStage(script, beat.Index, cue.Call.Ordinal);
            var actor = stage.Actors.FirstOrDefault(a => a.Name == cue.Receiver);
            int layer = cue.Get<int>("layer");
            Require(!stage.SkippedBranches && actor?.Config?.sprites != null && actor.Root &&
                actor.Config.characterType == CHARACTERS.Character.CharacterType.sprite &&
                script.Catalog.UniqueResource(actor.Root.gameObject) && layer >= 0 && layer < actor.Layers.Count &&
                actor.Layers[layer].Image, "未确认直接声明、角色预制体或图层。");
            if (!actor.Config.sprites.TryGetValue(cue.Get<string>("sprite"), out var sprite) || !sprite)
                throw new InvalidDataException("角色缺少该键对应的立绘。");
            string id = WorkbenchSpriteReview.Id(sprite);
            string key = actor.Name + "\n" + id;
            if (!dependencies.TryGetValue(key, out var proof))
                dependencies[key] = proof = WorkbenchRouteEvidence.SpriteBinding(actor, new[] { sprite });
            return (id, creation, proof);
        }

        private static void Idle()
        {
            Require(!EditorApplication.isCompiling && !EditorApplication.isUpdating &&
                !EditorApplication.isPlayingOrWillChangePlaymode, "请等待导入完成并退出运行模式。");
        }

        internal WorkbenchSpriteReferences(WorkbenchScript selected, Sprite sprite)
        {
            Idle();
            var draft = selected.Draft;
            Require(draft.Current && selected.Revision == draft.Revision &&
                draft.Rows.Select((r, i) => r.sourceLine == i + 1).All(same => same),
                "原稿版本或行号已变化。引用对比暂不支持插入、删除和拆行。");
            revision = WorkbenchImports.Revision;
            var catalog = new WorkbenchCatalog();
            target = sprite;
            Id = WorkbenchSpriteReview.Id(target);
            Name = sprite.name;
            var keys = catalog.SpriteKeys(target);
            Require(keys.Count > 0, "角色配置已变化，无法确认所选立绘。");
            var source = WorkbenchImportedEdition.ReadInventory(out inventory);
            string active = WorkbenchCatalog.Key(draft.SourcePath);
            Require(source.TryGetValue(active, out var current) && draft.Matches(current) &&
                AssetDatabase.GetAssetPath(WorkbenchPair.Imported(active)) == draft.SourcePath,
                "仅可从九份已核验原稿中查找引用。");
            if (draft.Changed)
            {
                draftPath = draft.SourcePath;
                draftRevision = draft.Revision;
                draftDigest = WorkbenchExchange.Hash(draft.Encode());
            }
            var dependencies = new Dictionary<string, string>(StringComparer.Ordinal);
            List<Hit> Scan(WorkbenchScript script) => Collect(script.Draft.SourcePath, script.Beats, keys, Id,
                (beat, cue) => Resolve(script, beat, cue, dependencies));
            var results = new List<Hit>();
            foreach (var entry in source)
            {
                if (entry.Key == DialogueSegmentMap.Resource) continue;
                string path = AssetDatabase.GetAssetPath(WorkbenchPair.Imported(entry.Key));
                var baseline = WorkbenchDraft.Open(path);
                try
                {
                    Require(baseline.Matches(entry.Value), "查找期间原稿已变化 · " + entry.Key);
                    var original = Scan(new WorkbenchScript(baseline, catalog));
                    if (path == draftPath)
                    {
                        Require(baseline.Rows.Count == draft.Rows.Count, "草稿行数发生变化。");
                        results.AddRange(Changes(original, Scan(new WorkbenchScript(draft, catalog))));
                    }
                    else results.AddRange(original);
                }
                finally { Object.DestroyImmediate(baseline); }
            }
            Require(WorkbenchImports.Revision == revision, "导入版本已变化，请重新查找。");
            Hits = results.ToArray();
            Count = Hits.Count(h => h.Known && !h.Removed);
            Added = Hits.Count(h => h.Added);
            Removed = Hits.Count(h => h.Removed);
            Unknown = Hits.Count(h => !h.Known);
        }

        internal bool Current(WorkbenchDraft draft) => target && revision == WorkbenchImports.Revision &&
            (draftPath == null ? !draft.Changed : draft.Changed && draft.SourcePath == draftPath && draft.Revision == draftRevision);

        internal static void CheckJump(bool reviewed, bool pending, bool changed, string path, Hit hit)
        {
            Require(reviewed && !pending, "原稿、资源或输入已变化，请应用或重置输入并重新查找。");
            Require(hit.Known && !hit.Removed, "此处未确认引用或已从草稿移除。");
            Require(!changed || path == hit.Path, "已保留当前草稿。跨剧本定位需先自行处理草稿。");
        }

        // No document switch until the exact target has been rebound.
        internal WorkbenchScript Bind(WorkbenchScript selected, Hit hit, bool pending)
        {
            Idle();
            var draft = selected.Draft;
            CheckJump(Current(draft) && Hits.Contains(hit) && draft.Current && selected.Revision == draft.Revision,
                pending, draft.Changed, draft.SourcePath, hit);
            Require(WorkbenchImportedEdition.InventoryVersion() == inventory && WorkbenchSpriteReview.Id(target) == Id &&
                (draftDigest == null || WorkbenchExchange.Hash(draft.Encode()) == draftDigest),
                "剧本、草稿或资源已变化，请重新查找。");
            var destination = draft.SourcePath == hit.Path ? draft : WorkbenchDraft.Open(hit.Path);
            try
            {
                var script = new WorkbenchScript(destination, new WorkbenchCatalog());
                var beat = script.Beats.ElementAtOrDefault(hit.Line - 1);
                var cue = beat?.Cues.ElementAtOrDefault(hit.Order - 1);
                Require(cue != null && cue.Supported && cue.Operation == "setsprite" && cue.Source.Text == hit.Raw &&
                    beat.Arms.Count == 0 && beat.Row.sourceLine == hit.Line, "原稿指令或分支已变化。");
                var (id, creation, proof) = Resolve(script, beat, cue, new Dictionary<string, string>());
                Require(Id == id && hit.Matches(new Hit(hit.Path, cue, creation, proof, null)) &&
                    revision == WorkbenchImports.Revision && destination.Current, "引用位置或目标已变化，请重新查找。");
                return script;
            }
            catch
            {
                if (destination != draft) Object.DestroyImmediate(destination);
                throw;
            }
        }
    }
}