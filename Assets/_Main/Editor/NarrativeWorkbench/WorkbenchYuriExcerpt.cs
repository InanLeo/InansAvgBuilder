using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // A reviewed association for exactly two speeches. The identifiers are witnesses
    // for their original documents. Neither language lends the other read credit.
    internal sealed class WorkbenchYuriExcerpt : IWorkbenchLocaleSource
    {
        internal const string Original = WorkbenchGameRoute.Key;
        internal const string English = Original + "_eng";
        internal const string Carrier = "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13";
        internal static readonly (int line, string from, string to)[] Links =
        {
            (71, "zh-Hans:yuri/speech/ud5d796bcdfe90ed5@1", "en:yuri/speech/u8c869c64bdb88f79@1"),
            (91, "zh-Hans:yuri/speech/u9f307b2d91b06cc0@1", "en:yuri/speech/ubd9065297c7cc27f@1")
        };
        // These are the only reviewed cross-language claims. Document position
        // and actor are independent witnesses, never the lookup key.
        internal static string Origin(string unit) => "speech|root|1=" + unit;

        internal static string Destination(string document, string origin, int line, string speaker)
        {
            if (document != Original) return "";
            foreach (var link in Links)
            {
                if (origin != Origin(link.from)) continue;
                Require(line == link.line && speaker == "Yuri", "双语片段的原始位置或说话人已变化。");
                return link.to;
            }
            Require(!Links.Any(l => l.line == line), "原稿双语片段身份不一致。");
            return "";
        }

        internal static WorkbenchLocaleSet.Row[] BoundRows(WorkbenchLocaleSet chapter)
        {
            chapter.Validate();
            Require(chapter.Unified && chapter.carrierVersion == WorkbenchGameRoute.Version,
                "请先使用当前中文原稿确认章节身份。");
            return Links.Select(l => chapter.rows.Single(r => r.from == Origin(l.from) && r.to == l.to)).ToArray();
        }

        // A detached compatibility projection for the current Core adapter.
        // No new keys, approval, table, pointer or usable registration grant.
        internal WorkbenchLocaleSet Projection(WorkbenchLocaleSet chapter)
        {
            var entries = BoundRows(chapter).Select(r => r.Copy()).ToArray();
            for (int i = 0; i < entries.Length; i++) entries[i].from = Links[i].from;
            var set = new WorkbenchLocaleSet
            {
                schema = "director-yuri-translation/1", document = Original, carrierVersion = Carrier,
                edition = chapter.edition, registry = chapter.registry, rows = entries,
                useWait = chapter.useWait, waitSeconds = chapter.waitSeconds
            };
            set.Match(this);
            return set;
        }

        internal readonly string[] Chinese, Reference;
        internal readonly string Movement, Edition;
        internal string DraftId { get; private set; }
        private readonly (string text, string ending)[] carrier;
        private readonly byte[] original;
        private readonly Encoding codec;

        internal static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }

        internal static WorkbenchYuriExcerpt Capture(WorkbenchScript script)
        {
            Require(!WorkbenchExchange.IsReceiver && !EditorApplication.isPlayingOrWillChangePlaymode &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating, "请在创作工程停止运行，等待导入和编译完成。");
            var draft = script.Draft;
            Require(draft.Current && draft.CanEdit && draft.Revision == script.Revision &&
                WorkbenchCatalog.Key(draft.SourcePath) == Original && !script.Blocked,
                "中文草稿来源、版本或校验有变化，请返回剧本检查。");
            var catalog = script.Catalog;
            catalog.InvalidateBindings();
            var partner = catalog.Alternate(draft.SourcePath);
            Require(partner != null && WorkbenchCatalog.Key(partner) == English && catalog.MapIssue == null &&
                catalog.BindingCount == 1117 && WorkbenchExchange.Hash(WorkbenchPair.Imported(DialogueSegmentMap.Resource).bytes) ==
                WorkbenchCatalog.AuthoringManifest, "本次本地化试点需要核验过的双语原稿与片段映射。");
            Require(AssetDatabase.GetAssetPath(WorkbenchPair.Imported(Original)) == draft.SourcePath &&
                AssetDatabase.GetAssetPath(WorkbenchPair.Imported(English)) == partner, "导入剧本的资源路径不同。");
            // Validate all changes, including the actor binding, before taking a detached snapshot.
            if (draft.Changed) WorkbenchReviewArchive.InspectChanges(script, false);
            var zh = WorkbenchDraft.Open(draft.SourcePath);
            WorkbenchDraft en = null;
            try
            {
                en = WorkbenchDraft.Open(partner);
                foreach (var key in Links)
                    Require(catalog.SingleUnit(zh, key.line - 1) == (key.from, "root") &&
                        catalog.SingleUnit(en, key.line - 1) == (key.to, "root"), $"第 {key.line} 行双语归属不符，不能推断译文。");
                return new WorkbenchYuriExcerpt(draft, zh, en) { DraftId = WorkbenchLocaleAdmission.DraftId(script) };
            }
            finally
            {
                Object.DestroyImmediate(zh);
                if (en) Object.DestroyImmediate(en);
            }
        }

        internal WorkbenchYuriExcerpt(WorkbenchDraft draft, WorkbenchDraft zh, WorkbenchDraft en)
        {
            original = en.Encode();
            var source = zh.Encode();
            Require(!zh.Changed && !en.Changed && draft.Matches(source) && draft.Rows.Count == zh.Rows.Count &&
                DialogueSourceEdition.ReadReviewed(Original, "zh-Hans", source).RawVersion == WorkbenchGameRoute.Version &&
                DialogueSourceEdition.ReadReviewed(English, "en", original).RawVersion == Carrier, "原稿或解码版本与试点不符。");
            for (int i = 0; i < draft.Rows.Count; i++)
            {
                var row = draft.Rows[i];
                Require(row.sourceLine == i + 1 && row.original == zh.Rows[i].text && row.ending == zh.Rows[i].ending &&
                    (!row.Changed || row.sourceLine is 71 or 76 or 91), $"本次只支持第 71、91 行正文和第 76 行坐标，无法包含第 {i + 1} 行。");
            }
            // Equal pinned performance is a precondition of reusing this carrier.
            for (int i = 70; i < 91; i++)
                if (i != 70 && i != 90) Require(zh.Rows[i].text == en.Rows[i].text, $"第 {i + 1} 行有未核对的英文演出差异。");
            Chinese = Links.Select(l => Speech(zh.Rows[l.line - 1].text, draft.Rows[l.line - 1].text, l.line)).ToArray();
            Reference = Links.Select(l => Speech(en.Rows[l.line - 1].text, en.Rows[l.line - 1].text, l.line)).ToArray();
            Movement = draft.Rows[75].text;
            if (draft.Rows[75].Changed)
            {
                var commands = new WorkbenchCommandAdapter();
                Beat Project(WorkbenchDraft.Row row)
                {
                    var beat = new Beat(row, 75) { Kind = BeatKind.Command };
                    foreach (var call in commands.Project(Original, 76, row.text)) beat.Cues.Add(new Cue(call, row.text));
                    return beat;
                }
                WorkbenchDifference.CheckCoordinates(Original, 76, Project(zh.Rows[75]), Project(draft.Rows[75]), out _);
            }
            Edition = WorkbenchExchange.Hash(draft.Encode());
            carrier = en.Rows.Select(r => (r.text, r.ending)).ToArray();
            codec = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            Require(codec.GetBytes(string.Concat(carrier.Select(r => r.text + r.ending))).SequenceEqual(original),
                "英文原稿不能按登记编码无损往返。");
        }

        private static string Speech(string previous, string current, int line)
        {
            Beat Parse(string text)
            {
                Require(text.StartsWith("Yuri \"", StringComparison.Ordinal) && text.EndsWith("\"", StringComparison.Ordinal) &&
                    !text.Any(char.IsControl), $"第 {line} 行的说话人或对白边界不符。");
                return new Beat(new WorkbenchDraft.Row { text = text, original = previous, sourceLine = line }, line - 1)
                {
                    Kind = BeatKind.Speech, Parsed = DialogueParser.Parse(text),
                    OpenQuote = text.IndexOf('"'), CloseQuote = text.LastIndexOf('"')
                };
            }
            var after = Parse(current);
            WorkbenchDifference.CheckText(Parse(previous), after);
            return after.Parsed.dialoguesData.segments[0].dialogues;
        }

        public void ValidateTable(WorkbenchLocaleSet proposal) => proposal.Match(this);
        public void ValidateTranslation(int index, string text) => EnglishRow(index, text);

        internal string EnglishRow(int i, string value)
        {
            string originalLine = carrier[Links[i].line - 1].text;
            int start = originalLine.IndexOf('"') + 1;
            string text = originalLine.Substring(0, start) + value + originalLine.Substring(originalLine.LastIndexOf('"'));
            Require(!string.IsNullOrWhiteSpace(value) && value.Length <= 2000 &&
                value.IndexOfAny(new[] { '\r', '\n', '\0', '"', '\\', '{', '}', '$', '<', '>' }) < 0 &&
                Speech(originalLine, text, Links[i].line) == value, "只能写单段纯正文，不能增删标记、变量或指令。");
            try { Require(codec.GetString(codec.GetBytes(text)) == text, "译文不能无损编码。"); }
            catch (ArgumentException) { throw new InvalidDataException("英文兼容稿使用 GBK，请检查无法表示的字符。"); }
            return text;
        }

        internal string Wait(float? seconds)
        {
            string raw = carrier[81].text;
            if (!seconds.HasValue) return raw;
            Require(float.IsFinite(seconds.Value) && seconds.Value > 0, "英文等待秒数必须为正数。");
            var commands = new WorkbenchCommandAdapter();
            var call = commands.Project(English, 82, raw).Single();
            var cue = new Cue(call, raw);
            Require(cue.Supported && cue.Operation == "wait" && cue.Value("time")?.Supplied == true, "第 82 行不是预期的等待。");
            return WorkbenchCommandEdit.Write(commands, "Assets/_Main/Resources/" + English + ".txt", 82,
                call.Definition, cue.Receiver, call.ExplicitWait, new Dictionary<string, object> { ["time"] = seconds.Value }, cue);
        }

        // Copy untouched ranges from the original bytes, including CP936 punctuation
        // outside this interval. The ordinary runtime must never load this candidate.
        internal byte[] Candidate(WorkbenchLocaleSet set, bool allowUnreviewed)
        {
            set.Match(this);
            Require(set.rows.All(r => r.English.Length > 0 && (allowUnreviewed || r.Approved)),
                "缺少译文或仍待核对，不能按已核对稿生成。");
            var changes = new Dictionary<int, string> { [76] = Movement, [82] = Wait(set.Timing) };
            for (int i = 0; i < Links.Length; i++) changes.Add(Links[i].line, EnglishRow(i, set.rows[i].English));
            using var output = new MemoryStream();
            int at = 0;
            for (int i = 0; i < carrier.Length; i++)
            {
                var row = carrier[i];
                int length = codec.GetByteCount(row.text + row.ending);
                if (changes.TryGetValue(i + 1, out string next))
                {
                    var bytes = codec.GetBytes(next + row.ending);
                    Require(codec.GetString(bytes) == next + row.ending, $"第 {i + 1} 行回读不符。");
                    output.Write(bytes, 0, bytes.Length);
                }
                else output.Write(original, at, length);
                at += length;
            }
            Require(at == original.Length, "英文候选字节边界不符。");
            return output.ToArray();
        }
    }
}
