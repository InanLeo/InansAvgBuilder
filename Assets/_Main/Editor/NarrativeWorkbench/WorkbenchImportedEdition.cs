using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // The existing publication fixture can opt into real, isolated Unity imports.
    // The ten resource keys below belong to this edition only. Player lookups and
    // the original authoring keys are never redirected.
    internal sealed class WorkbenchImportedEdition
    {
        private const string Opening = WorkbenchGameRoute.Key;
        private const string Manifest = DialogueSegmentMap.Resource;
        private readonly SortedDictionary<string, byte[]> originals = new(StringComparer.Ordinal);
        private readonly WorkbenchPair.Edition candidate;
        internal readonly string Proof;

        private static void Require(bool value, string why)
        {
            if (!value) throw new InvalidDataException(why);
        }

        private static void Unlinked(string path)
        {
            Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "试提交路径含有链接 · " + path);
        }

        internal static void Guard()
        {
            string root = Path.GetFullPath(".").TrimEnd('/', '\\').Replace('\\', '/');
            Require(Application.isBatchMode && Application.companyName == "GoldfishWorkbenchIsolation" &&
                Application.productName == "WorkbenchChecksB92C" && root.EndsWith("/Logs/G5/Source", StringComparison.Ordinal) &&
                !Directory.Exists(".git") && !File.Exists(".git") && !Directory.Exists("Assets/Appdata") &&
                !Directory.Exists("Assets/gameData") && !EditorApplication.isPlayingOrWillChangePlaymode,
                "整版试提交仅支持独立的批处理核验工程。");
            for (var dir = new DirectoryInfo(Path.GetFullPath("Assets")); dir != null; dir = dir.Parent)
                Unlinked(dir.FullName);
        }

        private static string Describe(string key, TextAsset asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            Unlinked(path);
            Unlinked(path + ".meta");
            if (EditorUtility.IsDirty(asset) ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long local))
                throw new InvalidDataException("无法核验导入资源 · " + key);
            return $"{key}|{path}|{guid}|{local}|{DialogueSegmentMap.Version(asset)}|{AssetDatabase.GetAssetDependencyHash(path)}\n";
        }

        internal static WorkbenchImportedEdition Freeze(WorkbenchReview review, WorkbenchDraft draft)
        {
            Guard();
            return Inspect(review, draft);
        }

        // Read-only evidence for a review archive. Importing an edition or
        // changing a fixture pointer still requires the private batch guard.
        internal static WorkbenchImportedEdition Inspect(WorkbenchReview review, WorkbenchDraft draft)
        {
            review.Verify(review.Original);
            Require(review.Original.Key == Opening && review.Original.SourceVersion == WorkbenchGameRoute.Version &&
                review.Original.ManifestVersion == WorkbenchGameRoute.Manifest && review.Moved == 0 &&
                review.Candidate.Map.Count == 1117 && draft.Rows.Count > 75 && draft.Rows[75].Changed &&
                draft.Rows.Count(r => r.Changed) == 1, "仅可整版核验中文开场第 76 行的横坐标，不会省略其他改动。");
            return new WorkbenchImportedEdition(review, draft);
        }

        private WorkbenchImportedEdition(WorkbenchReview review, WorkbenchDraft draft)
        {
            var script = new WorkbenchScript(draft, new WorkbenchCatalog());
            string reason = WorkbenchDraftPlay.Check(script, 70);
            Require(reason == null, reason);
            var move = script.Beats[75];
            var position = move.Cues.Single().Position;
            Require(position.x >= 0 && position.x <= 1 && position.x != .73f && position.y == -.6f &&
                move.Text.EndsWith(" -y -0.6)", StringComparison.Ordinal), "请仅调整第 76 行横坐标（0 至 1）。");
            candidate = review.Candidate;
            var evidence = new StringBuilder(move.Text).Append('\n').Append(WorkbenchExchange.Revision()).Append('\n');
            Inventory(evidence, originals);
            // The only accepted change leaves all assigned lines, ordinals, routes
            // and units intact. Structural validation alone accepts swapped IDs.
            Require(WorkbenchExchange.Hash(candidate.Script) == candidate.SourceVersion &&
                WorkbenchExchange.Hash(candidate.Manifest) == candidate.ManifestVersion &&
                Encoding.UTF8.GetString(originals[Manifest]).Replace(WorkbenchGameRoute.Version, candidate.SourceVersion) ==
                Encoding.UTF8.GetString(candidate.Manifest), "候选映射改变了已核验的片段归属。");
            var baseline = WorkbenchDraft.Open(draft.SourcePath);
            try
            {
                var prior = new WorkbenchRouteEvidence(new WorkbenchScript(baseline, script.Catalog));
                if (WorkbenchOpeningReview.Check(prior) is string mismatch) throw new InvalidDataException(mismatch);
                evidence.Append(prior.Version).Append('\n');
            }
            finally { Object.DestroyImmediate(baseline); }
            var route = new WorkbenchRouteEvidence(script);
            evidence.Append(candidate.SourceVersion).Append('|').Append(candidate.ManifestVersion).Append('\n')
                .Append(route.ContentProof()).Append(route.Proof);
            Proof = evidence.ToString();
        }

        private static void Inventory(StringBuilder evidence, SortedDictionary<string, byte[]> inputs,
            WorkbenchTextEvidence text = null)
        {
            string document = Manifest;
            TextAsset Capture(string key)
            {
                document = key;
                var asset = WorkbenchPair.Imported(key);
                var bytes = asset.bytes;
                inputs.Add(key, bytes);
                if (key != Manifest)
                {
                    string locale = WorkbenchCatalog.Locale(AssetDatabase.GetAssetPath(asset));
                    var reading = new WorkbenchSourceReading(key, locale, bytes, asset.text);
                    evidence.Append(reading.Proof).Append('\n');
                    text?.Capture(reading);
                }
                evidence.Append(Describe(key, asset));
                string meta = AssetDatabase.GetAssetPath(asset) + ".meta";
                evidence.Append(WorkbenchExchange.Hash(File.ReadAllBytes(meta))).Append('\n');
                return asset;
            }
            var registry = Capture(Manifest);
            Require(DialogueSegmentMap.Version(registry) == WorkbenchCatalog.AuthoringManifest,
                "整版核验要求已核对的映射字节。请检查来源版本及换行，原文件不会被转换。");
            Require(DialogueSegmentMap.TryCreate(registry.text, Capture, out var complete, out int row),
                $"剧本版本或片段归属不符 · 映射第 {row} 行 · {document}");
            Require(inputs.Count == 10 && complete.Count == 1117, "须核验全部九份剧本与映射。");
        }

        internal static SortedDictionary<string, byte[]> ReadInventory(out string version,
            WorkbenchTextEvidence text = null)
        {
            var evidence = new StringBuilder();
            var originals = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            Inventory(evidence, originals, text);
            version = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(evidence.ToString()));
            return originals;
        }

        internal static string InventoryVersion()
        {
            ReadInventory(out string version);
            return version;
        }

        // This remains legacy playback. The all-partner receipt includes the
        // reviewed originals for comparison, never as authority for a changed draft.
        internal static string PlaybackVersion(TextAsset candidate) =>
            WorkbenchSourceReading.LegacyTrial(InventoryVersion(), Opening, WorkbenchGameRoute.Locale,
                candidate.bytes, candidate.text);

        // A rehearsal eligible for whole-edition review must bind bytes before
        // the first Play session, including disk changes waiting for reimport.
        internal static string TrialVersion(WorkbenchScript script, int selected)
        {
            var route = new WorkbenchRouteEvidence(script, includeArrivalExit: selected == 91);
            if (selected != 91 && (selected != 76 || !script.Beats[75].Row.Changed || script.Draft.Rows.Count(r => r.Changed) != 1))
                return route.Version;
            var evidence = new StringBuilder(route.Version).Append('\n').Append(route.ContentProof());
            Inventory(evidence, new SortedDictionary<string, byte[]>(StringComparer.Ordinal));
            return WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(evidence.ToString()));
        }

        internal Dictionary<string, byte[]> ReviewDocuments() =>
            Contents(candidate.Key, candidate.Script, candidate.Manifest);

        // Re-resolve all nine scripts only from these ten frozen byte arrays.
        // Do not fall back to a live Resources lookup for a missing chapter.
        internal string CheckFrozenDocuments() => CheckDocuments(ReviewDocuments(), candidate, Proof);

        internal static string CheckProposedDocuments(SortedDictionary<string, byte[]> sources, string inventory,
            WorkbenchPair.Edition proposal)
        {
            Require(sources.Count == 10 && sources.ContainsKey(proposal.Key) && sources.ContainsKey(Manifest),
                "缺少候选剧本对应的原版输入。");
            var documents = new Dictionary<string, byte[]>(sources, StringComparer.Ordinal)
            {
                [proposal.Key] = proposal.Script, [Manifest] = proposal.Manifest
            };
            return CheckDocuments(documents, proposal, inventory + "\n" + proposal.SourceVersion + "\n" + proposal.ManifestVersion);
        }

        private static string CheckDocuments(Dictionary<string, byte[]> documents, WorkbenchPair.Edition candidate, string proof)
        {
            var temporary = new Dictionary<string, WorkbenchPair.Asset>(StringComparer.Ordinal);
            try
            {
                foreach (var pair in documents)
                    temporary.Add(pair.Key, new WorkbenchPair.Asset(pair.Value));
                var bundle = new Bundle(temporary.ToDictionary(p => p.Key, p => p.Value.Value, StringComparer.Ordinal), proof);
                var edition = new WorkbenchPair.Edition(candidate.Key, candidate.Script, candidate.Manifest, bundle);
                Require(temporary.Count == 10 && edition.SourceVersion == candidate.SourceVersion &&
                    edition.ManifestVersion == candidate.ManifestVersion, "候选整版的剧本或映射不完整。");
                return bundle.Version;
            }
            finally
            {
                foreach (var asset in temporary.Values) asset.Dispose();
            }
        }

        internal static WorkbenchImportedEdition Reopen(string proof)
        {
            Guard();
            int end = proof.IndexOf('\n');
            Require(end > 0 && end < 256, "整版核验记录不完整。");
            var draft = WorkbenchDraft.Open(AssetDatabase.GetAssetPath(WorkbenchPair.Imported(Opening)));
            try
            {
                draft.Edit(75, proof.Substring(0, end));
                var current = Freeze(new WorkbenchReview(draft), draft);
                Require(current.Proof == proof, "整版核验依据已变化，请重新核对源码、资源和剧本。");
                return current;
            }
            finally { Object.DestroyImmediate(draft); }
        }

        internal sealed class Bundle
        {
            private readonly Dictionary<string, TextAsset> documents;
            internal readonly DialogueSegmentMap Map;
            internal readonly string Proof, Version;
            internal TextAsset Table => documents[Manifest];
            internal TextAsset Resolve(string key) => documents.TryGetValue(key, out var asset) ? asset : null;

            internal Bundle(Dictionary<string, TextAsset> assets, string proof)
            {
                documents = assets;
                Proof = proof;
                Version = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(proof));
                Require(DialogueSegmentMap.TryCreate(Table.text, Resolve, out Map, out int line) &&
                    Map.Count == 1117, $"试提交版映射第 {line} 行与导入资源不符。");
            }
        }

        private Dictionary<string, byte[]> Contents(string key, byte[] script, byte[] map)
        {
            bool edited = script.SequenceEqual(candidate.Script);
            Require(key == Opening && (edited || script.SequenceEqual(originals[Opening])) &&
                map.SequenceEqual(edited ? candidate.Manifest : originals[Manifest]), "副本不属于已核验的原版或候选版。");
            return new Dictionary<string, byte[]>(originals, StringComparer.Ordinal)
            {
                [Opening] = script, [Manifest] = map
            };
        }

        // Generate physical names from the closed, pinned inventory, never from
        // a manifest field. The map continues to resolve logical resource keys.
        private static string Resource(string id, int index) => "Edition_" + id + "/Text_" + index;
        private static string FileName(string id, int index) =>
            WorkbenchDraftPlay.Folder(id) + "/Resources/" + Resource(id, index) + ".txt";

        internal Bundle Stage(string id, WorkbenchPair.Edition edition)
        {
            Guard();
            string root = WorkbenchDraftPlay.Folder(id);
            Require(!Directory.Exists(root) && !File.Exists(root + ".meta"), "资源副本目录冲突。");
            var contents = Contents(edition.Key, edition.Script, edition.Manifest);
            Directory.CreateDirectory(Path.GetDirectoryName(FileName(id, 0)));
            int index = 0;
            foreach (string key in originals.Keys)
            {
                using var file = new FileStream(FileName(id, index++), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                byte[] data = contents[key];
                file.Write(data, 0, data.Length);
                file.Flush(true);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return Load(id, edition.Key, edition.Script, edition.Manifest);
        }

        internal Bundle Load(string id, string key, byte[] script, byte[] map)
        {
            Guard();
            string root = WorkbenchDraftPlay.Folder(id);
            Unlinked(root);
            Unlinked(root + "/Resources");
            Unlinked(Path.GetDirectoryName(FileName(id, 0)));
            var contents = Contents(key, script, map);
            var evidence = new StringBuilder(WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(Proof))).Append('\n');
            var assets = new Dictionary<string, TextAsset>(StringComparer.Ordinal);
            int index = 0;
            foreach (string logical in originals.Keys)
            {
                var asset = WorkbenchPair.Imported(Resource(id, index));
                Require(AssetDatabase.GetAssetPath(asset) == FileName(id, index++) && contents[logical].SequenceEqual(asset.bytes),
                    "整版导入字节或路径不符 · " + logical);
                assets.Add(logical, asset);
                evidence.Append(Describe(logical, asset));
            }
            return new Bundle(assets, evidence.ToString());
        }
    }
}
