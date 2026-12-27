using System;
using System.IO;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // Selection is an assertion about an edition, never a seek instruction.
    // A receiver must independently match its trusted P7 rule and open the
    // exact session with history before asking VNManager to publish it.
    internal static class WorkbenchCheckpoint
    {
        internal interface IReceiver
        {
            // Zero means unavailable. A different, earlier row must be a
            // reviewed choice. No requested answer travels with a selection.
            int Handoff(string key, int line);
            // Empty unless a completed run, independently identified by the
            // receiver, proved this exact branch. Never encode an answer.
            string BranchReceipt { get; }
            void Begin(Request selection);
        }

        [Serializable]
        internal sealed class Request
        {
            public string id, resource, locale, sourceVersion, manifest, edition, runtime, unit;
            public int line, part, handoff;
            public string route, receipt;

            // The receiver independently checks the P7 rule, branch stack,
            // variables and continuation against the live owner. Match that
            // owner's address and the active localization, never a saved label.
            internal bool MatchesTarget(DialogueOrigin live, string activeLocale, int observedLine,
                int observedPart, string observedUnit) => live != null && live.ResourceKey == resource &&
                live.Version == sourceVersion && activeLocale == locale && live.Locale == locale &&
                WorkbenchBranchReview.MatchesOrigin(live, route) &&
                observedLine == line && observedPart == part && !string.IsNullOrEmpty(unit) && unit == observedUnit;

            internal string Target => WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(
                $"{resource}\n{locale}\n{sourceVersion}\n{manifest}\n{edition}\n{runtime}\n{unit}\n{line}\n{part}\n{route}"));

            internal string Identity => WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(
                $"{Target}\n{handoff}\n{receipt}"));
        }

        // There is deliberately no normal Editor or player implementation.
        private static IReceiver receiver;
        internal static bool RecordedBranch => !string.IsNullOrEmpty(receiver?.BranchReceipt);

        internal static void Register(IReceiver value)
        {
            if (!Application.isBatchMode || Application.companyName != "P0Isolation" ||
                !Application.productName.StartsWith("GoldfishP6aDirector", StringComparison.Ordinal) ||
                receiver != null || value == null)
                throw new InvalidOperationException("仅允许在独立批处理核验工程登记一次检查点接收端。");
            receiver = value;
        }

        internal static int Handoff(WorkbenchScript script, int index)
        {
            if (receiver == null || script == null || index < 0 || index >= script.Beats.Count ||
                script.Beats[index].Kind != BeatKind.Speech) return 0;
            int entry = receiver.Handoff(WorkbenchCatalog.Key(script.Draft.SourcePath), index + 1);
            if (entry == index + 1) return entry;
            return entry > 0 && entry <= index && script.Beats[entry - 1].Kind == BeatKind.Choice ? entry : 0;
        }

        internal static Request Prepare(WorkbenchScript script, int index, bool pending)
        {
            int entry = Handoff(script, index);
            if (entry == 0)
                throw new InvalidDataException("所选对白没有已核验的检查点。");
            var draft = script.Draft;
            if (pending || draft.Changed || script.Revision != draft.Revision || !draft.Current ||
                draft.Rows[index].sourceLine != index + 1)
                throw new InvalidDataException("仅支持已核对的原稿。草稿或外部修改无法沿用原稿检查点。");
            string key = WorkbenchCatalog.Key(draft.SourcePath);
            var source = WorkbenchPair.Imported(key);
            var manifest = WorkbenchPair.Imported(DialogueSegmentMap.Resource);
            var (unit, route) = script.Catalog.SingleUnit(draft, index);
            bool direct = entry == index + 1;
            string receipt = receiver.BranchReceipt;
            bool recorded = !string.IsNullOrEmpty(receipt);
            if (string.IsNullOrEmpty(route) || (route == "root" && !direct) ||
                recorded != (direct && route != "root"))
                throw new InvalidDataException("检查点与目标分支不符。");
            if (recorded && (receipt.Length != 64 || !Array.TrueForAll(receipt.ToCharArray(), Uri.IsHexDigit)))
                throw new InvalidDataException("缺少已核对的分支试演记录。");
            if (string.IsNullOrEmpty(unit) || draft.SourcePath != AssetDatabase.GetAssetPath(source) ||
                !draft.Matches(source.bytes) || DialogueSegmentMap.Version(manifest) != WorkbenchGameRoute.Manifest)
                throw new InvalidDataException("原稿版本、片段标识或映射与检查点不符。");
            return new Request
            {
                id = Guid.NewGuid().ToString("N"), resource = key, line = index + 1, part = 1,
                locale = WorkbenchCatalog.Locale(draft.SourcePath), unit = unit, route = route, handoff = entry, receipt = receipt,
                sourceVersion = DialogueSegmentMap.Version(source), manifest = DialogueSegmentMap.Version(manifest),
                edition = WorkbenchImportedEdition.InventoryVersion(), runtime = WorkbenchExchange.Revision()
            };
        }

        internal static void Recheck(Request request)
        {
            if (request == null || !Guid.TryParseExact(request.id, "N", out var token) || token == Guid.Empty ||
                request.id != token.ToString("N") || receiver == null || request.handoff <= 0 ||
                receiver.Handoff(request.resource, request.line) != request.handoff)
                throw new InvalidDataException("检查点请求无效。");
            var asset = WorkbenchPair.Imported(request.resource);
            var source = WorkbenchDraft.Open(AssetDatabase.GetAssetPath(asset));
            try
            {
                var script = new WorkbenchScript(source, new WorkbenchCatalog());
                if (Prepare(script, request.line - 1, false).Identity != request.Identity)
                    throw new InvalidDataException("核验后剧本、片段或执行版本已变化，已取消恢复。");
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
        }

        internal static void Start(WorkbenchScript script, int index, bool pending)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请先结束当前试演。");
            var request = Prepare(script, index, pending);
            receiver.Begin(request);
        }
    }
}