using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DIALOGUE;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Propose a reviewed pair. Row lineage comes from the draft, never text matching.
    // The initial identity migration is deliberately limited to root, single-part lines.
    internal sealed class WorkbenchReview
    {
        internal sealed class Identity
        {
            public int NewLine;
            public string NewUnit;
            public int SplitFrom;
            public bool RetainOnSecond;
        }

        internal readonly WorkbenchPair.Edition Original, Candidate;
        internal readonly List<string> Changes = new();
        internal readonly int Moved;
        private readonly WorkbenchDraft draft;
        private readonly int revision;
        internal bool Approved { get; private set; }
        internal WorkbenchImportedEdition Imported { get; private set; }
        private static readonly UTF8Encoding Utf8 = new(false, true);

        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        internal WorkbenchReview(WorkbenchDraft draft, Identity identity = null)
        {
            Require(draft && draft.CanEdit && draft.Changed && draft.Current, "需要一份基于当前原稿的有效草稿。");
            this.draft = draft;
            revision = draft.Revision;
            string key = WorkbenchCatalog.Key(draft.SourcePath);
            Require(key.StartsWith("Dialogue Files/", StringComparison.Ordinal) &&
                draft.SourcePath.StartsWith("Assets/", StringComparison.Ordinal), "仅能以项目中已映射的剧本建立试提交副本。");
            var source = WorkbenchPair.Imported(key);
            Require(draft.Matches(source.bytes) && UnityEditor.AssetDatabase.GetAssetPath(source) == draft.SourcePath,
                "草稿来源与当前资源不一致。");
            var map = WorkbenchPair.Imported(DialogueSegmentMap.Resource);
            Original = new WorkbenchPair.Edition(key, source.bytes, map.bytes);
            var catalog = new WorkbenchCatalog();
            Require(catalog.MapIssue == null, "当前映射不可用。");
            var script = new WorkbenchScript(draft, catalog);
            Require(!script.Blocked, "请先修复草稿中的错误。");
            var baseline = WorkbenchDraft.Open(draft.SourcePath);
            try
            {
                var before = new WorkbenchScript(baseline, catalog);
                var destination = new Dictionary<int, int>();
                int observed = 0, insertions = 0;
                foreach (var beat in script.Beats)
                {
                    int old = beat.Row.sourceLine;
                    if (old != 0)
                    {
                        Require(old == ++observed && old <= baseline.Rows.Count &&
                            beat.Row.original == baseline.Rows[old - 1].text && beat.Row.ending == baseline.Rows[old - 1].ending,
                            "原始行来源、顺序或换行符已改变。");
                        destination.Add(old, beat.Index + 1);
                    }
                    if (!beat.Row.Changed) continue;
                    Require(beat.Arms.Count == 0, "分支内的改动需要独立核验路线。");
                    if (beat.Kind == BeatKind.Speech)
                    {
                        Require(identity != null, "新增或拆分对白需要逐项核验片段标识。");
                        CheckSpeech(beat);
                        if (old == 0)
                        {
                            insertions++;
                            Require(beat.Index + 1 == identity.NewLine, "指定的新片段行与插入位置不一致。");
                        }
                        else
                        {
                            Require(old == identity.SplitFrom && beat.Index + 2 == identity.NewLine,
                                "原对白发生变化，需要明确拆分来源。");
                            var previous = before.Beats[old - 1];
                            CheckSpeech(previous);
                            Require(beat.Index + 1 < script.Beats.Count, "缺少拆分后的第二行。");
                            var second = script.Beats[beat.Index + 1];
                            CheckSpeech(second);
                            Require(second.Row.sourceLine == 0 && Prefix(previous) == Prefix(beat) && Prefix(previous) == Prefix(second) &&
                                Contents(beat) + Contents(second) == Contents(previous), "仅支持正文与说话人不变的逐字拆分。");
                            if (identity.RetainOnSecond) destination[old] = identity.NewLine;
                        }
                    }
                    else
                    {
                        CheckStage(script, beat);
                        if (old > 0) CheckStage(before, before.Beats[old - 1]);
                    }
                }
                Require(observed == baseline.Rows.Count, "禁止删除原稿行。");
                Require(identity == null || insertions == 1 && identity.SplitFrom >= 0 &&
                    (identity.SplitFrom != 0 || !identity.RetainOnSecond), "每次只核验一条新增或拆分的对白。");
                if (identity?.SplitFrom > 0)
                    Require(script.Beats.Any(b => b.Row.Changed && b.Row.sourceLine == identity.SplitFrom &&
                        b.Kind == BeatKind.Speech), "找不到原始拆分行。");
                byte[] bytes = draft.Encode();
                using var edited = new WorkbenchPair.Asset(bytes);
                string hash = DialogueSegmentMap.Version(edited.Value);
                Require(hash != Original.SourceVersion, "试提交没有有效差异。");
                var manifest = Remap(Original, hash, destination, identity, out int moved);
                Moved = moved;
                Candidate = new WorkbenchPair.Edition(key, bytes, manifest);
                Require(Candidate.Map.Count == Original.Map.Count + insertions, "核验标识总数不一致。");
            }
            finally { Object.DestroyImmediate(baseline); }
        }

        private static string Prefix(Beat beat) => beat.Text.Substring(0, beat.OpenQuote);
        private static string Contents(Beat beat) => beat.Text.Substring(beat.OpenQuote + 1, beat.CloseQuote - beat.OpenQuote - 1);

        internal static void CheckSpeech(Beat beat)
        {
            Require(beat.Arms.Count == 0, "目前只能试提交主线对白。");
            CheckPlainSpeech(beat);
        }

        internal static void CheckPlainSpeech(Beat beat)
        {
            Require(beat.Kind == BeatKind.Speech && beat.HasQuote && beat.Cues.Count == 0 &&
                beat.Parsed?.dialoguesData?.segments?.Count == 1 && beat.Text.Substring(beat.CloseQuote + 1).Trim().Length == 0 &&
                !string.IsNullOrWhiteSpace(Contents(beat)) && !Regex.IsMatch(Contents(beat), @"[{}<>$]"),
                "目前只能核验无标签、无变量、无指令的单段对白。");
        }

        internal static void CheckStage(WorkbenchScript script, Beat beat)
        {
            Require(beat.Kind is BeatKind.Command or BeatKind.Wait && beat.Cues.Count > 0 &&
                beat.Arms.Count == 0 && !script.Issues.Any(i => i.Index == beat.Index),
                "仅支持通过完整校验的主线演出和等待指令。");
            foreach (var cue in beat.Cues)
            {
                Require(cue.Supported && cue.Operation is "setlayermedia" or "clearlayermedia" or "wait" or
                    "setposition" or "move" or "setsprite" or "setscale" or "setpriority" or "show" or "hide",
                    "该指令需要额外的行为核验。");
                if (cue.Media || cue.Operation == "wait") continue;
                var frame = new WorkbenchStage(script, beat.Index, cue.Call.Ordinal);
                var actor = frame.Actors.FirstOrDefault(a => a.Name.Equals(cue.Receiver, StringComparison.OrdinalIgnoreCase));
                Require(!frame.SkippedBranches && actor != null && actor.Root, "角色或入口状态无法确认。");
                if (cue.Operation == "setsprite")
                    Require(cue.Layer >= 0 && cue.Layer < actor.Layers.Count && actor.Config != null &&
                        actor.Config.sprites.TryGetValue(cue.Key, out var sprite) && sprite, "无法验证立绘图层或资源。");
                Require(float.IsFinite(cue.Position.x) && float.IsFinite(cue.Position.y) && float.IsFinite(cue.Amount) &&
                    float.IsFinite(cue.Speed) && (cue.Operation != "move" || cue.Immediate || cue.Speed > 0),
                    "演出参数无效。");
            }
        }

        private byte[] Remap(WorkbenchPair.Edition original, string hash, Dictionary<int, int> destination,
            Identity identity, out int moved)
        {
            moved = 0;
            var parts = Regex.Split(Utf8.GetString(original.Manifest), @"(\r\n|\n|\r)");
            bool active = false, splitSeen = false;
            int header = -1;
            for (int i = 0; i < parts.Length; i += 2)
            {
                string text = parts[i];
                if (text.Length == 0 || text.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] fields = text.Split('|');
                if (fields.Length == 3)
                {
                    active = fields[0] == original.Key && fields[1] == WorkbenchCatalog.Locale(draft.SourcePath);
                    if (!active) continue;
                    Require(header == -1 && fields[2] == original.SourceVersion, "目标文档的导入版本不一致。");
                    header = i;
                    fields[2] = hash;
                    parts[i] = string.Join("|", fields);
                    continue;
                }
                if (!active) continue;
                Require(fields.Length == 4 && int.TryParse(fields[0], out _), "条目格式无法核验。");
                int old = int.Parse(fields[0]), next = destination[old];
                if (destination.Count != draft.Rows.Count)
                    Require(fields[2] == "root", "插入会影响分支坐标，需独立核验分支映射。");
                if (identity?.SplitFrom == old)
                {
                    Require(!splitSeen && fields[1] == "1" && !fields[3].Contains(","), "只允许拆分单一、已核验的片段。");
                    splitSeen = true;
                    Changes.Add($"原标识保留在第 {next} 行  ·  {fields[3]}");
                }
                if (old == next) continue;
                Changes.Add($"{old} → {next}  ·  {fields[3]}");
                fields[0] = next.ToString(System.Globalization.CultureInfo.InvariantCulture);
                parts[i] = string.Join("|", fields);
                ++moved;
            }
            Require(header >= 0, "当前剧本没有已核验的文档映射。");
            if (identity != null)
            {
                Require(identity.SplitFrom == 0 || splitSeen, "原片段尚无已核验标识，不允许猜测。");
                Require(Regex.IsMatch(identity.NewUnit ?? "", @"\A[a-z][a-z0-9-]*(/[a-z][a-z0-9-]*){2,}@[1-9][0-9]*\z"),
                    "请明确填写经审核的新标识，例如 yuri/dialogue/new-beat@1。");
                int line = identity.RetainOnSecond ? identity.NewLine - 1 : identity.NewLine;
                parts[header] += parts[header + 1] + line + "|1|root|" + identity.NewUnit;
                Changes.Insert(0, $"新增第 {line} 行  ·  {identity.NewUnit}");
            }
            return Utf8.GetBytes(string.Concat(parts));
        }

        internal void Approve()
        {
            Verify(Original);
            Imported = null;
            Approved = true;
        }

        internal void ApproveImported()
        {
            Verify(Original);
            Imported = WorkbenchImportedEdition.Freeze(this, draft);
            Approved = true;
        }

        internal void Verify(WorkbenchPair.Edition active)
        {
            Require(draft && revision == draft.Revision && draft.Current && draft.Matches(active.Script) &&
                active.Key == Original.Key && active.ManifestVersion == Original.ManifestVersion &&
                WorkbenchPair.Imported(DialogueSegmentMap.Resource).bytes.SequenceEqual(active.Manifest) &&
                WorkbenchPair.Imported(active.Key).bytes.SequenceEqual(active.Script) && draft.Encode().SequenceEqual(Candidate.Script),
                "原稿、映射、草稿或副本版本已变化，请重新检查差异。");
        }
    }
}
