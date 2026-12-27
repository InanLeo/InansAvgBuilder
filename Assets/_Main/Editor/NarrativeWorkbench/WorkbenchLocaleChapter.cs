using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using DIALOGUE.LogicalLines;
using UnityEditor;
using Object = UnityEngine.Object;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // One authoring owner per document. A bilingual association must be
    // witnessed separately. It never establishes play or read eligibility.
    internal sealed class WorkbenchLocaleChapter : IWorkbenchLocaleSource
    {
        internal const string Previous = "director-chapter/1";
        internal const string Schema = "director-chapter/2";
        internal const int Limit = 512;
        internal static string Scope(string document) => document switch
        {
            Original => "YuriChapter",
            "Dialogue Files/Honda event DEMO" => "HondaChapter",
            "Dialogue Files/Natasha Dream DEMO" => "NatashaChapter",
            "Dialogue Files/Tsumugi Dream DEMO" => "TsumugiChapter",
            WorkbenchBranchReview.Resource => "Load2Choices",
            _ => null
        };

        internal sealed class Item
        {
            internal int Line, OriginalLine, Start, Length;
            internal string Origin, Speaker, Text, Route;
            internal WorkbenchLocaleProtection Protection;
            internal LogicProjection Projection;
            internal LogicField Field;
        }

        internal readonly List<Item> Items = new();
        internal readonly List<(int line, string reason)> Excluded = new();
        private readonly DialogueSourceEdition edition;
        private readonly string[] rows;
        internal readonly int[] SpeechLines;
        internal readonly string Version;
        internal string DraftId { get; private set; }
        internal int LineCount => rows.Length;
        internal string SourceLine(int line) => rows[line - 1];
        internal string Document => edition.ResourceKey;
        internal string Store => Scope(Document);

        internal static WorkbenchLocaleChapter Capture(WorkbenchScript script)
        {
            Require(!WorkbenchExchange.IsReceiver && !EditorApplication.isPlayingOrWillChangePlaymode &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating, "请先停止运行，等待创作工程导入与编译结束。");
            var draft = script.Draft;
            string key = WorkbenchCatalog.Key(draft.SourcePath);
            Require(Scope(key) != null && draft.Current && draft.CanEdit && script.Revision == draft.Revision &&
                !script.Blocked && script.Reading?.Reviewed != null, "请检查草稿、原稿或脚本错误。");
            var catalog = script.Catalog;
            catalog.InvalidateBindings();
            Require(catalog.MapIssue == null && catalog.BindingCount == 1117 &&
                WorkbenchExchange.Hash(WorkbenchPair.Imported(DialogueSegmentMap.Resource).bytes) == WorkbenchCatalog.AuthoringManifest,
                "语言、资源或导入映射已改变，原译文保留。");
            var imported = WorkbenchPair.Imported(key);
            Require(AssetDatabase.GetAssetPath(imported) == draft.SourcePath && draft.Matches(imported.bytes) &&
                script.Reading.Reviewed.ExecutionVersion == draft.ReviewedSource &&
                script.Reading.Reviewed.RawVersion == WorkbenchExchange.Hash(imported.bytes),
                "读取契约与中文导入文件不一致。");
            bool inserted = draft.Rows.Any(r => r.sourceLine == 0);
            if (!inserted && draft.Changed) WorkbenchReviewArchive.InspectChanges(script, false);
            if (inserted) Require(key != WorkbenchBranchReview.Resource &&
                draft.Rows.All(r => r.sourceLine == 0 || !r.Changed), "插入演出时只核对新增演出，请分开处理其他改动。");
            var original = WorkbenchDraft.Open(draft.SourcePath);
            try
            {
                (string unit, string route) Read(int index, int part) => Address(catalog, original, index, part);
                var result = new WorkbenchLocaleChapter(script.Reading.Reviewed, original.Rows, script.Beats,
                    WorkbenchExchange.Hash(draft.Encode()), Read, b => WorkbenchReview.CheckStage(script, b))
                    { DraftId = WorkbenchLocaleAdmission.DraftId(script) };
                Require(draft.Current && script.Revision == draft.Revision, "提取期间中文来源已变化。");
                return result;
            }
            finally { Object.DestroyImmediate(original); }
        }

        internal WorkbenchLocaleChapter(DialogueSourceEdition source, IReadOnlyList<WorkbenchDraft.Row> baseline,
            IReadOnlyList<Beat> beats, string version, Func<int, int, (string unit, string route)> read, Action<Beat> verifyStage)
        {
            edition = source;
            Version = version;
            Require(source.Locale == "zh-Hans" && Store != null && string.Concat(baseline.Select(r => r.original + r.ending)) == source.Text,
                "没有该语言和剧本的已核对原稿。");
            WorkbenchLocaleOrigins.Check(baseline, beats, verifyStage);
            rows = beats.Select(b => b.Text).ToArray();
            SpeechLines = beats.Where(b => b.Kind == BeatKind.Speech).Select(b => b.Index + 1).ToArray();
            foreach (var beat in beats)
            {
                int line = beat.Row.sourceLine;
                if (line == 0) continue;
                if (beat.Kind is BeatKind.Choice or BeatKind.Input)
                {
                    AddLogic(beat);
                    continue;
                }
                if (beat.Kind != BeatKind.Speech) continue;
                try { Items.Add(SpeechItem(beat, read)); }
                catch (InvalidDataException ex)
                {
                    Require(!beat.Row.Changed, $"第 {beat.Index + 1} 行为未支持的改动 · {ex.Message}");
                    Excluded.Add((beat.Index + 1, ex.Message));
                }
            }
            Require(Items.Count is > 0 and <= Limit && Items.Select(i => i.Origin).Distinct().Count() == Items.Count,
                "没有可确认的内容或发现多处相同的来源身份。");
        }

        internal static (string unit, string route) Address(WorkbenchCatalog catalog, WorkbenchDraft original, int index, int part)
        {
            var single = catalog.SingleUnit(original, index);
            if (part == 1 && single.unit != null) return single;
            return (catalog.TerminalUnit(original, index, part), "root");
        }

        internal static Item SpeechItem(Beat beat, Func<int, int, (string unit, string route)> read)
        {
            string raw = beat.Text;
            int line = beat.Row.sourceLine;
            Require(beat.HasQuote && beat.Cues.Count == 0 && raw.Count(c => c == '"') == 2 &&
                raw.Substring(beat.CloseQuote + 1).Trim().Length == 0 && beat.Parsed?.hasDialogue == true &&
                !beat.Parsed.hasComands && !string.IsNullOrWhiteSpace(beat.Parsed.speakerData?.charName),
                "只提取已解析、有说话人且不含尾随指令的完整正文。");
            string speaker = raw.Substring(0, beat.OpenQuote).Trim();
            string body = raw.Substring(beat.OpenQuote + 1, beat.CloseQuote - beat.OpenQuote - 1);
            string before = beat.Row.original;
            Require(before.StartsWith(raw.Substring(0, beat.OpenQuote + 1), StringComparison.Ordinal) &&
                before.EndsWith(raw.Substring(beat.CloseQuote), StringComparison.Ordinal) &&
                before.Count(c => c == '"') == 2 && body == beat.Parsed.dialoguesData.rawData,
                "说话人、正文边界或解析结果已变化。");
            var protection = new WorkbenchLocaleProtection(before.Substring(beat.OpenQuote + 1,
                before.LastIndexOf('"') - beat.OpenQuote - 1));
            protection.Validate(body);
            var owners = new List<string>();
            string route = null;
            for (int part = 1; part <= beat.Parsed.dialoguesData.segments.Count; part++)
            {
                var address = read(line - 1, part);
                if (address.unit == null) continue;
                Require((route == null || route == address.route) && address.unit.StartsWith("zh-Hans:", StringComparison.Ordinal) &&
                    !address.unit.Contains(","), "分段归属不唯一。");
                route = address.route;
                owners.Add(part + "=" + address.unit);
            }
            Require(owners.Count != 0 && !string.IsNullOrEmpty(route), "缺少已核对的原稿片段。");
            return new Item
            {
                Line = beat.Index + 1, OriginalLine = line, Origin = "speech|" + route + "|" + string.Join("|", owners),
                Speaker = speaker, Route = route, Text = body, Protection = protection,
                Start = beat.OpenQuote + 1, Length = body.Length
            };
        }

        private void AddLogic(Beat header)
        {
            // Load2 has no bilingual agreement. Both option targets have
            // independently verified spans but no implicit English read units.
            int line = header.Index + 1;
            var p = WorkbenchCommandAdapter.ProjectLogic(edition, rows, line);
            if (Document != WorkbenchBranchReview.Resource || p.Diagnostic != null ||
                p.Kind is not (LogicKind.Choice or LogicKind.Input) || p.Parents.Count > 0)
            {
                Excluded.Add((line, "共享契约未确认提示或选项的归属。"));
                return;
            }
            foreach (var field in p.Fields.Where(f => f.Role is LogicRole.Label or LogicRole.Prompt))
            {
                if (!field.Writable) { Excluded.Add((field.Line, "提示或选项只读。")); continue; }
                var arm = field.Role == LogicRole.Label ? p.Arms.Single(a => a.Label == field) : null;
                string address = $"logic|{p.Kind}|{p.HeaderLine}|{field.Role}|{arm?.Index}|{p.ReturnLine}";
                string route = WorkbenchLogicSource.Location(p);
                if (arm != null)
                {
                    address += "|" + string.Join(",", arm.Lines);
                    route += " · 执行行 " + string.Join("、", arm.Lines);
                }
                Items.Add(new Item
                {
                    Line = field.Line, OriginalLine = field.Line, Origin = address, Speaker = WorkbenchLogicSource.Name(field, p),
                    Text = field.Raw, Route = route, Field = field, Projection = p
                });
            }
        }

        internal bool NeedsUnion(WorkbenchLocaleSet saved) =>
            Document == Original && (saved == null || saved.schema == Previous);

        internal WorkbenchLocaleSet Propose(WorkbenchLocaleSet saved, WorkbenchLocaleSet pilot = null, string legacyId = "")
        {
            bool joining = NeedsUnion(saved);
            if (saved != null) Bind(saved, joining);
            Require((pilot == null) == (legacyId == "") && (pilot == null || joining),
                "试点版本不完整，或本章已经合并。");
            var model = saved != null && !joining ? saved.Copy() : Assemble(saved, pilot, legacyId);
            model.edition = Version;
            for (int i = 0; i < Items.Count; i++)
            {
                var row = model.rows[i];
                if (row.Chinese == Items[i].Text) continue;
                row.Chinese = Items[i].Text;
                row.sourceVersion = WorkbenchLocaleSet.New("zh.");
            }
            ValidateTable(model);
            return model;
        }

        private WorkbenchLocaleSet Assemble(WorkbenchLocaleSet old, WorkbenchLocaleSet pilot, string stamp)
        {
            if (pilot != null)
            {
                pilot.Validate();
                Require(!pilot.Chapter && pilot.rows.All(r => r.tableId != 0), "旧表身份或编号缺失，已保留原件。");
            }
            var known = old?.rows.ToDictionary(r => r.from) ?? new Dictionary<string, WorkbenchLocaleSet.Row>();
            if (pilot != null)
                foreach (var row in pilot.rows) known.Add(Origin(row.from), row);
            var model = new WorkbenchLocaleSet
            {
                schema = Schema, document = Document, carrierVersion = edition.RawVersion, registry = WorkbenchCatalog.AuthoringManifest,
                importedPilot = stamp, useWait = pilot?.useWait ?? false, waitSeconds = pilot?.waitSeconds ?? .5f,
                rows = Items.Select(item =>
                {
                    string destination = Destination(Document, item.Origin, item.OriginalLine, item.Speaker);
                    var r = known.TryGetValue(item.Origin, out var prior) ? prior.Copy() : new WorkbenchLocaleSet.Row
                    {
                        key = WorkbenchLocaleSet.New("gf.dlg."), targetVersion = WorkbenchLocaleSet.New("en."),
                        reviewedSource = "", English = "", note = "", to = destination
                    };
                    Require(r.to == destination, "旧译文与章节目标身份冲突。");
                    r.from = item.Origin;
                    r.speaker = item.Speaker;
                    r.originalLine = item.OriginalLine;
                    return r;
                }).ToArray()
            };
            Require(known.Keys.All(origin => model.rows.Any(r => r.from == origin)), "合并不能遗漏原有表项。");
            return model;
        }

        private void Bind(WorkbenchLocaleSet model, bool legacy = false)
        {
            model.Validate();
            var items = legacy ? Items.Where(i => Destination(Document, i.Origin, i.OriginalLine, i.Speaker) == "").ToArray() : Items.ToArray();
            Require(model.Chapter && (Document != Original || legacy || model.Unified) &&
                model.document == Document && model.carrierVersion == edition.RawVersion &&
                model.rows.Length == items.Length && model.rows.Zip(items, (r, item) =>
                    r.from == item.Origin && r.speaker == item.Speaker && r.originalLine == item.OriginalLine).All(v => v),
                "整章标识、绑定角色或分支结构与已保存的版本不同，不能沿用或重新分配。");
        }

        public void ValidateTranslation(int index, string text)
        {
            var item = Items[index];
            if (item.Field == null) { item.Protection.Validate(text); return; }
            Require(text?.Length <= 2000 && !string.IsNullOrWhiteSpace(text), "提示或选项不能为空或过长。");
            var latest = WorkbenchCommandAdapter.ProjectLogic(edition, rows, item.Projection.HeaderLine);
            if (!item.Projection.TryRewrite(item.Field, text, latest, out _, out string issue))
                throw new InvalidDataException(WorkbenchLogicSource.Problem(issue));
        }

        // A single translated source span for the reviewer. No attempt to
        // turn a Chinese projection into a playable English file.
        internal string ProjectLine(WorkbenchLocaleSet model, int index)
        {
            var item = Items[index];
            var row = model.rows[index];
            Require(model.document == Document && model.edition == Version && row.from == item.Origin &&
                row.Chinese == item.Text && row.speaker == item.Speaker, "预演条目已变化。");
            ValidateTranslation(index, row.English);
            if (item.Field != null)
            {
                var latest = WorkbenchCommandAdapter.ProjectLogic(edition, rows, item.Projection.HeaderLine);
                Require(item.Projection.TryRewrite(item.Field, row.English, latest, out string replacement, out _),
                    "无法按已核对的选择或输入位置投影译文。");
                return replacement;
            }
            string line = rows[item.Line - 1];
            string result = line.Remove(item.Start, item.Length).Insert(item.Start, row.English);
            var projected = DialogueParser.Parse(result);
            Require(projected?.hasDialogue == true && !projected.hasComands &&
                projected.dialoguesData.rawData == row.English, "译文改变了正文边界或指令。");
            return result;
        }

        public void ValidateTable(WorkbenchLocaleSet model)
        {
            Bind(model);
            Require(model.edition == Version && model.rows.Select(r => r.Chinese).SequenceEqual(Items.Select(i => i.Text)),
                "草稿版本或正文已变化，请先刷新。");
            // Reproject all translated fields together. Two individually valid
            // returns can collide in a single choice after merging the CSV.
            string[] combined = (string[])rows.Clone();
            for (int i = 0; i < Items.Count; i++)
            {
                string value = model.rows[i].English;
                if (value == "") continue;
                ValidateTranslation(i, value);
                var item = Items[i];
                if (item.Field == null) continue;
                int header = item.Projection.HeaderLine;
                var projection = WorkbenchCommandAdapter.ProjectLogic(edition, combined, header);
                var field = projection.Fields.SingleOrDefault(f => f.Line == item.Line && f.Role == item.Field.Role);
                if (field == null || !projection.TryRewrite(field, value, projection, out string next, out _))
                    throw new InvalidDataException($"第 {item.Line} 行与其他选项的译文冲突，整批未写入。");
                combined[item.Line - 1] = next;
            }
        }
    }
}
