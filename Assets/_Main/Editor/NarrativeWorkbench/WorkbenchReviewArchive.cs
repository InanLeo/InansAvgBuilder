using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using JsonUtility = UnityEngine.JsonUtility;
using Ticket = Goldfish.Narrative.Editor.WorkbenchExchange.Ticket;
using Receipt = Goldfish.Narrative.Editor.WorkbenchExchange.Receipt;

namespace Goldfish.Narrative.Editor
{
    // One local review artifact. No asset import, slot, publication pointer or
    // execution path consumes a ZIP. Verify entries in place, never extract.
    internal sealed class WorkbenchReviewArchive
    {
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private readonly SortedDictionary<string, byte[]> files = new(StringComparer.Ordinal);
        private readonly string request;
        internal readonly string Summary;

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException(reason);
        }

        internal static bool Eligible(Ticket ticket) => ticket is { selected: 76, handoff: 71, part: 1 } &&
            ticket.edits is { Length: 1 } && ticket.edits[0]?.line == 76;

        // Read-only inspection. Never return a pair, trial ticket, approval or export path.
        internal static string DryRun(WorkbenchScript script, bool pending) => InspectChanges(script, pending).Report;

        internal static WorkbenchDifference InspectChanges(WorkbenchScript script, bool pending, string scope = "") =>
            InspectChanges(script, pending, scope, false, out _);

        internal static WorkbenchDifference InspectChanges(WorkbenchScript script, bool pending, string scope,
            bool trial, out WorkbenchApplyTrial plan, string trialNotice = null)
        {
            plan = null;
            Require(!WorkbenchExchange.IsReceiver && !EditorApplication.isPlayingOrWillChangePlaymode &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating, "请在创作工程停止运行并等待导入或编译完成。");
            Require(!pending && script != null && script.Draft && script.Draft.Current &&
                script.Revision == script.Draft.Revision, "请先核对原稿冲突、草稿版本或未应用的输入。");
            var draft = script.Draft;
            Require(draft.Changed, "草稿与原稿一致，无需预检。");
            Require(draft.CanEdit && !script.Blocked, script.Temporary?.Reason ?? "请先在问题页修复编码或草稿错误。");
            string key = WorkbenchCatalog.Key(draft.SourcePath), locale = WorkbenchCatalog.Locale(draft.SourcePath);
            var catalog = new WorkbenchCatalog();
            var text = new WorkbenchTextEvidence(catalog.Commands);
            var inputs = WorkbenchImportedEdition.ReadInventory(out string inventory, text);
            Require(!trial || key != WorkbenchBranchReview.Resource,
                "分支改动只能逐项核对、保存或导出草稿，不能试应用。");
            if (key == WorkbenchBranchReview.Resource)
                return WorkbenchBranchReview.Inspect(script, catalog, inputs, inventory, text, scope);
            var other = catalog.Alternate(draft.SourcePath);
            Require(other != null && WorkbenchCatalog.Locale(other) != locale && catalog.MapIssue == null &&
                catalog.BindingCount == 1117, "需使用已核验的双语剧本和完整片段映射。");
            string partner = WorkbenchCatalog.Key(other);
            Require(inputs.ContainsKey(key) && inputs.ContainsKey(partner) && draft.Matches(inputs[key]) &&
                AssetDatabase.GetAssetPath(WorkbenchPair.Imported(key)) == draft.SourcePath &&
                AssetDatabase.GetAssetPath(WorkbenchPair.Imported(partner)) == other, "剧本路径、语言或导入版本与草稿来源不符。");
            byte[] registry = inputs[DIALOGUE.DialogueSegmentMap.Resource];
            string source = WorkbenchExchange.Hash(inputs[key]), alternate = WorkbenchExchange.Hash(inputs[partner]);
            string manifest = WorkbenchExchange.Hash(registry);
            WorkbenchDifference.CheckEdition(key, locale, source, manifest, registry, script.Version, WorkbenchCatalog.AuthoringManifest);
            WorkbenchDifference.CheckEdition(partner, WorkbenchCatalog.Locale(other), alternate, manifest, registry,
                alternate, WorkbenchCatalog.AuthoringManifest);
            var baseline = WorkbenchDraft.Open(draft.SourcePath);
            try
            {
                Require(baseline.Matches(inputs[key]) && draft.EncodingLabel == baseline.EncodingLabel &&
                    !string.IsNullOrEmpty(draft.ReviewedSource) && draft.ReviewedSource == baseline.ReviewedSource,
                    "原稿或编码已改变，请重新核对差异。");
                var original = new WorkbenchScript(baseline, catalog);
                var current = new WorkbenchScript(draft, catalog);
                Require(!current.Blocked && current.Version == source && original.Version == source,
                    "重新解析时发现草稿错误或版本冲突。");
                var entries = WorkbenchDifference.Compare(key, locale, original.Beats, current.Beats,
                    index => catalog.SingleUnit(baseline, index), index =>
                    {
                        WorkbenchReview.CheckStage(original, original.Beats[index]);
                        WorkbenchReview.CheckStage(current, current.Beats[index]);
                    }, index => WorkbenchSpriteReview.Inspect(original, current, index),
                    (index, part) => source == WorkbenchGameRoute.Version ? catalog.TerminalUnit(baseline, index, part) : null);
                byte[] encoded = draft.Encode();
                string candidate = WorkbenchExchange.Hash(encoded);
                using var temporary = new WorkbenchPair.Asset(encoded);
                var fidelity = text.Review(key, source, draft.Rows, encoded, temporary.Value.text);
                Require(candidate != source, "草稿没有有效字节差异。");
                int speech = entries.Count(e => e.Unit != null);
                Require(!trial || speech == 0, "试应用仅限已核对的角色坐标与立绘。草稿含对白，不能省略或沿用原片段归属。");
                var sprites = entries.Where(e => e.SpriteProof != null).ToArray();
                string map = "改写对白的归属待人工确认。未生成新映射，未转移已读记录。";
                string evidence = "";
                if (speech == 0)
                {
                    var review = new WorkbenchReview(draft);
                    Require(review.Moved == 0 && review.Original.SourceVersion == source &&
                        review.Original.ManifestVersion == manifest && review.Candidate.SourceVersion == candidate,
                        "候选剧本与原稿归属不一致。");
                    WorkbenchDifference.CheckPositions(key, locale, source, candidate, registry, review.Candidate.Manifest);
                    evidence = WorkbenchImportedEdition.CheckProposedDocuments(inputs, inventory, review.Candidate);
                    map = "候选映射 " + review.Candidate.ManifestVersion.Substring(0, 12) + " · 1117 项片段归属不变。";
                    if (WorkbenchExchange.PairedProject && key == WorkbenchGameRoute.Key && entries.Length == 1 &&
                        entries[0].Line == 76 && entries[0].Axes == "x")
                    {
                        // The isolated pair additionally verifies its Game View dependencies.
                        // Local drafts never receive that evidence or a publication receipt.
                        evidence = WorkbenchImportedEdition.Inspect(review, draft).CheckFrozenDocuments();
                        map += "\n已复核中文入场演出依赖。";
                    }
                    review.Verify(review.Original);
                    if (trial) plan = new WorkbenchApplyTrial(review, inputs, inventory);
                }
                Require(draft.Current && script.Revision == draft.Revision &&
                    WorkbenchImportedEdition.InventoryVersion() == inventory, "预检期间原稿、草稿或映射发生了变化。");
                string proof = string.Join("\n", draft.SourcePath, locale, source, candidate, manifest, alternate, inventory,
                    evidence, fidelity.proof, string.Join("\n", sprites.Select(e => e.SpriteProof)), WorkbenchExchange.Revision());
                string identity = (evidence.Length == 0 ? inventory : evidence).Substring(0, 12);
                string summary = scope + $"{key} · {locale} · {draft.EncodingLabel}\n" +
                    $"剧本 {source.Substring(0, 12)} → {candidate.Substring(0, 12)} · 对白 {speech} 行 · 坐标 {entries.Length - speech - sprites.Length} 行" +
                    (sprites.Length == 0 ? "\n" : $" · 立绘 {sprites.Length} 行（已核对角色和资源，未试演）\n") +
                    $"另一语言 {WorkbenchCatalog.Locale(other)} · {alternate.Substring(0, 12)} 未改动，不按行对齐。\n" +
                    $"原映射 {manifest.Substring(0, 12)} · 9 份剧本 · 1117 项\n核验依据 {identity} · 提示 {current.Issues.Count} 项\n{map}\n" +
                    fidelity.notice + "核验原稿与现行游戏的导入文本分别记录。草稿未获执行授权。\n" +
                    (trial ? trialNotice ?? "确认后仅在 Library 独立副本切换剧本和映射，复读后立即回滚并核对原版。其余 8 份剧本冻结核验。\n不导入项目、不试演、不送审，不会改动原稿、草稿或已读记录。"
                        : "仅核对剧本差异，未写入文件。游戏试演与送审需另行核验及人工确认，正式写入未开放。");
                return new WorkbenchDifference(proof, summary, entries, draft.Revision);
            }
            finally { UnityEngine.Object.DestroyImmediate(baseline); }
        }

        internal static WorkbenchReviewArchive Prepare(Ticket ticket, WorkbenchScript script, int selection, bool pending)
        {
            Require(!WorkbenchExchange.IsReceiver && !EditorApplication.isPlayingOrWillChangePlaymode &&
                Eligible(ticket) && selection == 75, "送审仅核验第 76 行横坐标，不能省略其他改动。");
            var result = WorkbenchExchange.ReadResult(ticket, script, selection, pending);
            return new WorkbenchReviewArchive(ticket, result, script);
        }

        private WorkbenchReviewArchive(Ticket ticket, Receipt receipt, WorkbenchScript script)
        {
            Require(Eligible(ticket) && receipt.handed && receipt.moving && receipt.overlap && receipt.next && receipt.stable,
                "需在独立试演中确认入场，观察移动与淡入，并等到第 91 行坐标稳定。");
            var review = new WorkbenchReview(script.Draft);
            var snapshot = WorkbenchImportedEdition.Inspect(review, script.Draft);
            Require(ticket.candidate == review.Candidate.SourceVersion && ticket.manifest == review.Original.ManifestVersion,
                "送审内容与试演版本不符。");
            request = ticket.id;
            var row = script.Beats[75].Row;
            Summary = $"第 76 行 · 侑里入场  /  {ticket.locale}\n− {row.original}\n+ {row.text}\n\n" +
                $"游戏实测 · 第 91 行坐标稳定 ({receipt.anchor.x:0.###}, {receipt.anchor.y:0.###})\n" +
                $"剧本  {ticket.sourceVersion.Substring(0, 12)} → {ticket.candidate.Substring(0, 12)}\n" +
                $"映射  {ticket.manifest.Substring(0, 12)} → {review.Candidate.ManifestVersion.Substring(0, 12)}\n" +
                $"9 份剧本 · 仅改动 1 份 · {review.Candidate.Map.Count} 项片段归属不变\n" +
                $"执行源码 {ticket.runtime.Substring(0, 12)}  ·  请求 {ticket.id.Substring(0, 8)}\n\n" +
                "仅导出送审包，不修改项目、存档或已读记录。原稿已有的兼容性提示仍需另行核对。";
            foreach (var pair in snapshot.ReviewDocuments())
                files.Add("Resources/" + pair.Key + ".txt", pair.Value);
            files.Add("Evidence/request.json", Utf8.GetBytes(JsonUtility.ToJson(ticket)));
            files.Add("Evidence/observation.json", Utf8.GetBytes(JsonUtility.ToJson(receipt)));
            files.Add("Evidence/inputs.txt", Utf8.GetBytes(snapshot.Proof));
        }

        private static string Folder()
        {
            string path = Path.GetFullPath("Library");
            foreach (string part in new[] { "", "GoldfishWorkbench", "Reviews" })
            {
                path = Path.Combine(path, part);
                if (part.Length != 0) Directory.CreateDirectory(path);
                Require(Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0,
                    "送审目录缺失或含有链接。");
            }
            return path;
        }

        internal static string Location(string id)
        {
            Require(Guid.TryParseExact(id, "N", out var token) && token.ToString("N") == id, "送审包编号无效。");
            return Path.Combine(Folder(), id + ".zip");
        }

        private void Check(byte[] bytes)
        {
            using var input = new MemoryStream(bytes, false);
            using var zip = new ZipArchive(input, ZipArchiveMode.Read);
            Require(zip.Entries.Count == files.Count && zip.Entries.Select(e => e.FullName).SequenceEqual(files.Keys),
                "送审文件清单与核验版本不一致。");
            foreach (var entry in zip.Entries)
            {
                var expected = files[entry.FullName];
                Require(entry.Length == expected.Length, "送审文件长度不符 · " + entry.FullName);
                using var stream = entry.Open();
                using var reader = new BinaryReader(stream);
                Require(reader.ReadBytes(expected.Length).SequenceEqual(expected) && stream.ReadByte() == -1,
                    "送审内容已变化 · " + entry.FullName);
            }
        }

        internal string Export(Ticket ticket, WorkbenchScript script, int selection, bool pending)
        {
            Require(ticket?.id == request && script != null && !pending && selection == 75 &&
                script.Draft.Current && script.Draft.Revision == ticket.revision && script.Revision == ticket.revision &&
                WorkbenchExchange.Hash(script.Draft.Encode()) == ticket.candidate,
                "当前稿或试演请求已改变，请重新核对。");
            string id = Guid.NewGuid().ToString("N");
            string path = Location(id);
            string staging = path + ".pending";
            using (var file = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
                    foreach (var pair in files)
                    {
                        using var entry = zip.CreateEntry(pair.Key, CompressionLevel.Fastest).Open();
                        entry.Write(pair.Value, 0, pair.Value.Length);
                    }
                file.Flush(true);
            }
            var bytes = File.ReadAllBytes(staging);
            Check(bytes);
            // Re-read the request, receipt, complete registry and dependencies
            // after the confirmation and the write, just before making it visible.
            Prepare(ticket, script, selection, pending).Check(bytes);
            File.Move(staging, path);
            return id;
        }
    }
}