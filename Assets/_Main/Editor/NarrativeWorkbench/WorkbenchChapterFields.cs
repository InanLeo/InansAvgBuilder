using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEditor;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using Edition = DIALOGUE.DialogueSourceEdition;
using Object = UnityEngine.Object;
using Incoming = Goldfish.Narrative.Editor.WorkbenchLocaleCsv.Incoming;
using Kind = Goldfish.Narrative.Editor.WorkbenchLocaleCsv.Origin;
using Passage = Goldfish.Narrative.Editor.WorkbenchLocaleCsv.Passage;
using Association = Goldfish.Narrative.Editor.WorkbenchLocaleCsv.Association;
#if GOLDFISH_DIRECTOR_ENGLISH
using Lease = VISUALNOVEL.DirectorRehearsal;
using Ticket = Goldfish.Narrative.Editor.WorkbenchExchange.Ticket;
#endif

namespace Goldfish.Narrative.Editor
{
    // The selected unit and optional earlier manual stop are explicit keys.
    // Core alone resolves their target spans, adjacency and right to enter.
    internal sealed class WorkbenchChapterFields : IDisposable
    {
        internal const string Natasha = "Dialogue Files/Natasha Dream DEMO";
        internal const string LaterEnglish = Natasha + "_eng";
        internal string ParentVersion => parent.RawVersion;
        private readonly DialogueSegmentMap map;
        private readonly WorkbenchCatalog catalog = new();
        private readonly WorkbenchDraft clean;
        private readonly Edition source, parent;
        private readonly byte[] raw;
        private readonly WorkbenchLocaleSet set;
        private readonly string inventoryVersion;

        internal WorkbenchChapterFields(WorkbenchLocaleSet set, string author = null)
        {
            Require(set.HasChapterIdentity && set.document != WorkbenchBranchReview.Resource,
                "当前选择或输入没有经核对的跨语言演出目标。");
            var inventory = WorkbenchImportedEdition.ReadInventory(out inventoryVersion);
            if (set.document == Natasha && author != null)
            {
                foreach (var pair in inventory)
                {
                    var pathOnDisk = "/Assets/_Main/Resources/" + pair.Key + ".txt";
                    Require(WorkbenchLocaleJournal.Read(author + pathOnDisk).SequenceEqual(pair.Value) &&
                        WorkbenchLocaleJournal.Read("." + pathOnDisk).SequenceEqual(pair.Value),
                        "跨章原稿与导入版本不一致 · " + pair.Key);
                }
            }
            map = DialogueSegmentMap.CreateReviewed(inventory[DialogueSegmentMap.Resource], key => inventory[key]);
            string path = "Assets/_Main/Resources/" + set.document + ".txt";
            string other = catalog.Alternate(path);
            Require(other != null && catalog.MapIssue == null && catalog.BindingCount == 1117,
                "找不到已核对的双语原稿或片段表。");
            string key = WorkbenchCatalog.Key(other);
            source = Edition.ReadAuthoring(set.document, "zh-Hans", inventory[set.document], WorkbenchCatalog.AuthoringManifest);
            raw = inventory[key];
            parent = Edition.ReadReviewed(key, "en", raw);
            Require(source.RawVersion == set.carrierVersion && set.registry == WorkbenchCatalog.AuthoringManifest &&
                AssetDatabase.GetAssetPath(WorkbenchPair.Imported(set.document)) == path &&
                AssetDatabase.GetAssetPath(WorkbenchPair.Imported(key)) == other,
                "中文原稿、英文原稿或片段映射已变化。");
            clean = WorkbenchDraft.Open(path);
            this.set = set;
        }

        public void Dispose() { if (clean) Object.DestroyImmediate(clean); }

        private static string Problem(string reason) => reason switch
        {
            "field-edition" => "原稿版本、语言或读取契约未对应。",
            "field-role" => "共享接口仅支持单段对白正文。",
            "field-owner" => "缺少可核验的原片段归属。",
            "field-context" => "两种语言的说话人、分支或正文边界不一致。",
            "field-unpaired-or-protected" => "该句尚未配对，或有分段、标记及演出指令。",
            "route-entry-state" => "双语正文可核对，当前场景还没有可验证的游戏入口。",
            "route-handoff" => "不支持这两个停顿的连续接手。请核对顺序及中间对白、分支或指令。",
            "route-decisions" => "缺少经核验的分支选择，不能自动代选。",
            "selection-codec" => "英文译文无法按原稿编码完整保存。",
            "selection-order" => "请按英文实际顺序选择前停和目标，不能重复选择同一句。",
            "selection-body" or "selection-structure" => "共享接口仅接受不含控制标记、转义或指令的单段译文。",
            _ => "未通过共享正文或路线核验，不能进入游戏。"
        };

        // Compare the stable owner and the field resolved by Core. The line
        // witnesses the association. It can never nominate an English row.
        private string Resolve(WorkbenchLocaleSet.Row row, out Edition.Change change, Action<int> reserve = null)
        {
            change = null;
            var (owner, route) = catalog.SingleUnit(clean, row.originalLine - 1);
            if (owner == null || route != "root" || Origin(owner) != row.from)
                return "未找到唯一的原稿主线单段正文。不能按行号猜测英文目标。";
            var id = new Edition.FieldId(new Edition.EditionId(source), owner, "speech.body", 0);
            if (!map.TryBind(source, parent, id, out var from, out var to, out var issue)) return Problem(issue);
            reserve?.Invoke(to.Line);
            if (from.Line != row.originalLine || from.Original != row.Chinese ||
                !string.IsNullOrEmpty(row.to) && row.to != to.Id.Owner)
                return "中文正文已变更，或目标与已核对的片段不符。本次只读对照。";
            change = new Edition.Change(row.key, from, to, row.English);
            return null;
        }

        private static void CheckEdition(string expected)
        {
            var documents = WorkbenchImportedEdition.ReadInventory(out string actual);
            Require(actual == expected, "英文引用的导入版本已变化，请取消并重新核对。");
            foreach (var document in documents)
            {
                string path = "Assets/_Main/Resources/" + document.Key + ".txt";
                Require(AssetDatabase.GetAssetPath(WorkbenchPair.Imported(document.Key)) == path &&
                    WorkbenchLocaleJournal.Read(path).SequenceEqual(document.Value),
                    "磁盘原稿、导入资源或映射不一致 · " + document.Key);
            }
        }

        internal WorkbenchLocaleCsv.Review Existing(WorkbenchLocaleChapter chapter, bool suggestions = false)
        {
            chapter.ValidateTable(set);
            string evidence = inventoryVersion;
            CheckEdition(evidence);
            var items = new List<Incoming>();
            var used = new HashSet<int>();
            var known = new Dictionary<int, int>();
            for (int i = 0; i < set.rows.Length; i++)
            {
                var row = set.rows[i];
                var item = chapter.Items[i];
                var candidate = new Incoming
                {
                    Index = i, Key = row.key, SourceLine = item.Line, Current = row.Chinese, Local = row.English,
                    Note = row.note, Kind = Kind.Unbound
                };
                items.Add(candidate);
                if (item.Field != null || item.Route != "root")
                {
                    candidate.Reason = "选择、输入或分支 · 暂无双语绑定";
                    continue;
                }
                if (!string.IsNullOrEmpty(item.Protection?.Controls))
                {
                    candidate.Reason = "多段或含标记 · 保留各语言节奏";
                    candidate.Kind = Kind.Protected;
                    continue;
                }
                string issue = Resolve(row, out var match, line => known.Add(item.Line, line));
                if (issue != null) { candidate.Reason = issue; continue; }
                var field = match.Target;
                Require(used.Add(field.Line), "同一英文正文对应多个来源，已停止整批引用。");
                candidate.EnglishLine = field.Line;
                candidate.Unit = field.Id.Owner;
                candidate.Returned = field.Original;
                if (row.English.Length != 0)
                {
                    candidate.Kind = Kind.Retained;
                    candidate.Reason = row.English == field.Original ? "已有相同译文 · 保留审核状态" : "译文不同 · 保留当前译文";
                    continue;
                }
                try { chapter.ValidateTranslation(i, field.Original); }
                catch (InvalidDataException e)
                {
                    candidate.Kind = Kind.Protected;
                    candidate.Reason = e.Message;
                    continue;
                }
                candidate.Kind = Kind.Empty;
                candidate.Reason = "可补入 · 待核对";
                candidate.Valid = candidate.Selected = true;
            }
            foreach (var excluded in chapter.Excluded)
                items.Add(new Incoming { Kind = Kind.Excluded, SourceLine = excluded.line,
                    Current = chapter.SourceLine(excluded.line), Reason = "未纳入 · " + excluded.reason });
            Action verify = () => CheckEdition(evidence);
            var english = WorkbenchDraft.Open(AssetDatabase.GetAssetPath(WorkbenchPair.Imported(parent.ResourceKey)));
            try
            {
                Require(english.Current && english.Matches(raw) && english.ReviewedSource == parent.ExecutionVersion &&
                    string.Concat(english.Rows.Select(r => r.original + r.ending)) == parent.Text,
                    "英文原稿与共享读取结果不一致。");
                var beats = new WorkbenchScript(english, catalog).Beats;
                if (suggestions) return Compare(chapter, english, beats, known, verify);
                if (set.rows.Any(r => !string.IsNullOrEmpty(r.referenceUnit)))
                {
                    // Keep an adopted citation visible on reopen without promoting
                    // it to a rehearsal binding or replacing a later manual edit.
                    var owners = beats.Where(b => b.Kind == BeatKind.Speech)
                        .Select(b => (beat: b, id: catalog.SingleUnit(english, b.Index)))
                        .Where(p => p.id.route == "root" && p.id.unit != null)
                        .ToDictionary(p => p.id.unit, p => p.beat);
                    foreach (var item in items.Where(r => r.Index >= 0 && !string.IsNullOrEmpty(set.rows[r.Index].referenceUnit)))
                    {
                        var saved = set.rows[item.Index];
                        Require(owners.TryGetValue(saved.referenceUnit, out var origin) && origin.HasQuote &&
                            origin.Text.Substring(0, origin.OpenQuote).Trim() == saved.speaker &&
                            used.Add(origin.Index + 1), "原有英文引用已变化或与其他条目冲突。");
                        item.EnglishLine = origin.Index + 1;
                        item.Unit = saved.referenceUnit;
                        item.Returned = origin.Summary;
                        item.Kind = Kind.Retained;
                        item.Reason = item.Local == origin.Summary ? "人工引用 · 保留审核状态" : "引用后译文已改动 · 保留当前译文";
                    }
                }
                foreach (var row in items.Where(item => item.EnglishLine > 0))
                {
                    var line = beats[row.EnglishLine - 1];
                    Require(line.Kind == BeatKind.Speech && line.Parsed.dialoguesData.rawData == row.Returned &&
                        line.Parsed.dialoguesData.segments.Count == 1 && line.Cues.Count == 0 &&
                        catalog.SingleUnit(english, line.Index) == (row.Unit, "root"),
                        $"英文第 {row.EnglishLine} 行的正文或归属已变化。");
                    row.EnglishSource = line.Text;
                }
                // English-only speech is visible for manual comparison. Never zip
                // the scripts by position or assign unmatched English to a key.
                foreach (var beat in beats)
                {
                    if (used.Contains(beat.Index + 1) || beat.Kind != BeatKind.Speech &&
                        !(beat.Kind == BeatKind.Raw && beat.Text.Contains('"'))) continue;
                    string reason = beat.Kind == BeatKind.Raw ? "英文原样保留 · 无法解析" :
                        beat.Parsed.dialoguesData.segments.Count > 1 || WorkbenchScript.Tokens(beat.Summary).Any() ?
                        "英文多段或含标记 · 保留原节奏" : beat.Cues.Count != 0 ? "英文含演出指令 · 保留原行" :
                        "无可靠中文对应 · 英文原样保留";
                    items.Add(new Incoming { EnglishLine = beat.Index + 1, EnglishSource = beat.Text,
                        Kind = Kind.EnglishOnly, Reason = reason });
                }
            }
            finally { Object.DestroyImmediate(english); }
            return new WorkbenchLocaleCsv.Review(chapter, set, items, verify);
        }

        // Strict structural intervals provide suggestions only. Keep every speech
        // (including protected/excluded lines) in the sequence. Missing dialogue
        // or a changed role must not shift the rest of a scene.
        private static Passage Context(int[] lines, int index, int total, Func<int, string> read,
            string body, string owner, string block)
        {
            int line = lines[index];
            int previous = index == 0 ? 0 : lines[index - 1];
            int after = index + 1 < lines.Length ? lines[index + 1] : total;
            string raw = read(line);
            int quote = raw.IndexOf('"');
            string role = quote > 0 ? raw.Substring(0, quote).Trim() : "";
            var lead = new List<string>();
            var context = new List<string>();
            for (int i = Math.Max(previous, 1); i <= after; i++)
            {
                string text = read(i);
                if (string.IsNullOrWhiteSpace(text)) continue;
                if (i > previous && i < line) lead.Add(text.Trim());
                context.Add(i + "   " + text);
            }
            return new Passage(line, role, raw, body, owner, string.Join("\n", lead), string.Join("\n", context), block);
        }

        private static Dictionary<int, Passage> Suggest(Passage[] left, Passage[] right,
            Dictionary<int, int> known)
        {
            var result = new Dictionary<int, Passage>();
            var cuts = new List<(int zh, int en)> { (-1, -1) };
            foreach (var bound in known.OrderBy(p => p.Key))
            {
                int a = Array.FindIndex(left, p => p.Line == bound.Key);
                int b = Array.FindIndex(right, p => p.Line == bound.Value);
                Require(a > cuts.Last().zh && b > cuts.Last().en, "已核对的跨语言停顿顺序不一致，请保留原稿。");
                cuts.Add((a, b));
            }
            cuts.Add((left.Length, right.Length));
            for (int i = 1; i < cuts.Count; i++)
            {
                var start = cuts[i - 1];
                var end = cuts[i];
                var a = left.Skip(start.zh + 1).Take(end.zh - start.zh - 1).ToArray();
                var b = right.Skip(start.en + 1).Take(end.en - start.en - 1).ToArray();
                // Separate unchanged scenes by unique, ordered command blocks.
                // If a block moved, don't use it to bridge a gap.
                var matches = a.Where(p => p.Lead.Length != 0 && a.Count(x => x.Lead == p.Lead) == 1)
                    .Where(p => b.Count(x => x.Lead == p.Lead) == 1)
                    .Select(p => (zh: Array.IndexOf(a, p), en: Array.FindIndex(b, x => x.Lead == p.Lead)))
                    .Where(p => a[p.zh].Speaker == b[p.en].Speaker).ToList();
                if (!matches.Select(p => p.en).SequenceEqual(matches.Select(p => p.en).OrderBy(x => x)))
                    matches.Clear();
                matches.Add((a.Length, b.Length));
                int l = 0, r = 0;
                foreach (var (zh, en) in matches)
                {
                    if (zh - l == en - r &&
                        a.Skip(l).Take(zh - l).Select(x => x.Speaker).SequenceEqual(b.Skip(r).Take(en - r).Select(x => x.Speaker)))
                        for (int j = 0; j < zh - l; j++) result.Add(a[l + j].Line, b[r + j]);
                    l = zh;
                    r = en;
                }
            }
            return result;
        }

        private static string Tone(string body)
        {
            var text = body.Trim();
            if (text.Length == 0) return "";
            return text[text.Length - 1] switch
            {
                '！' or '!' => "感叹", '？' or '?' => "疑问", '…' => "省略",
                '.' when text.EndsWith("...", StringComparison.Ordinal) => "省略",
                _ => "陈述"
            };
        }

        private WorkbenchLocaleCsv.Review Compare(WorkbenchLocaleChapter chapter, WorkbenchDraft english,
            List<Beat> beats, Dictionary<int, int> known, Action verify)
        {
            var reserved = new HashSet<int>(known.Values);
            var cited = new HashSet<string>(set.rows.Select(r => r.referenceUnit).Where(u => !string.IsNullOrEmpty(u)));
            var speech = beats.Where(b => b.Kind == BeatKind.Speech).ToArray();
            int[] englishLines = speech.Select(b => b.Index + 1).ToArray();
            var right = speech.Select((beat, index) =>
            {
                var (unit, route) = catalog.SingleUnit(english, beat.Index);
                string block = reserved.Contains(beat.Index + 1) ? "已核对的原有配对" :
                    unit != null && cited.Contains(unit) ? "其他条目已引用" :
                    !beat.HasQuote || beat.Cues.Count > 0 || beat.Parsed.hasComands ||
                    beat.Text.Count(c => c == '"') != 2 || beat.Text.Substring(beat.CloseQuote + 1).Trim() != "" ||
                    beat.Text.Substring(beat.OpenQuote + 1, beat.CloseQuote - beat.OpenQuote - 1) != beat.Summary ?
                    "英文包含指令或正文边界不明" :
                    beat.Parsed.dialoguesData.segments.Count != 1 || WorkbenchScript.Tokens(beat.Summary).Any() ?
                    "英文分段或标记需单独核对" :
                    unit == null || route != "root" || !unit.StartsWith("en:", StringComparison.Ordinal) ?
                    "没有唯一英文主线片段" : null;
                return Context(englishLines, index, beats.Count, line => beats[line - 1].Text, beat.Summary, unit, block);
            }).ToArray();
            Require(cited.All(unit => right.Count(p => p.Unit == unit && !reserved.Contains(p.Line)) == 1),
                "已有引用的英文来源已改变。保留现有译文，请核对原稿。");
            var items = chapter.Items.ToDictionary(item => item.Line);
            var left = chapter.SpeechLines.Select((line, index) =>
            {
                items.TryGetValue(line, out var item);
                return Context(chapter.SpeechLines, index, chapter.LineCount, chapter.SourceLine, item?.Text ?? "", item?.Origin, null);
            }).ToArray();
            var suggestions = Suggest(left, right, known);
            var groups = new List<Association>();
            for (int i = 0; i < chapter.Items.Count; i++)
            {
                var item = chapter.Items[i];
                var row = set.rows[i];
                if (known.ContainsKey(item.Line) || item.Field != null || item.Route != "root") continue;
                var chinese = left.Single(p => p.Line == item.Line);
                suggestions.TryGetValue(item.Line, out var proposed);
                if (!string.IsNullOrEmpty(row.referenceUnit)) proposed = right.Single(p => p.Unit == row.referenceUnit);
                var original = catalog.SingleUnit(clean, item.OriginalLine - 1);
                string block = row.English != "" ? "已有译文 · 保留现有值" :
                    !string.IsNullOrEmpty(item.Protection?.Controls) ? "中文含分段或标记 · 单独核对" :
                    original.unit == null || original.route != "root" || Origin(original.unit) != row.from ||
                    row.to != "" || row.speaker != chinese.Speaker ? "没有唯一未配对的中文主线片段" : null;
                var choices = block != null ? Array.Empty<Passage>() :
                    right.Where(p => p.Block == null && p.Speaker == item.Speaker).ToArray();
                bool repeated = left.Count(x => x.Body.Trim() == chinese.Body.Trim()) > 1 ||
                    proposed != null && right.Count(x => x.Body.Trim() == proposed.Body.Trim()) > 1;
                bool sameCue = proposed != null && proposed.Lead == chinese.Lead;
                bool sameTone = proposed != null && Tone(chinese.Body) == Tone(proposed.Body);
                bool sameDigits = proposed != null && chinese.Body.Where(char.IsDigit).SequenceEqual(proposed.Body.Where(char.IsDigit));
                bool changed = clean.Rows[item.OriginalLine - 1].original != chinese.Raw;
                string reason = proposed == null ? "区间内发言顺序不同 · 请手动选择" :
                    !string.IsNullOrEmpty(row.referenceUnit) ? "已引用的英文来源" :
                    "同一发言顺序" + (sameCue ? chinese.Lead.Length > 0 ? " · 前置演出相同" : "" : " · 前置演出不同") +
                    (sameTone ? " · 句尾语气一致" : " · 句尾语气不同") + (repeated ? " · 重复正文" : "") +
                    (sameDigits ? "" : " · 数字不同") + (changed ? " · 中文已改动" : "");
                groups.Add(new Association(i, row, chinese, proposed, choices, reason, block,
                    !changed && sameCue && sameTone && sameDigits && !repeated));
            }
            return new WorkbenchLocaleCsv.Review(chapter, set, groups.ToArray(), verify);
        }

#if GOLDFISH_DIRECTOR_ENGLISH
        internal Edition.Change Bind(WorkbenchLocaleSet.Row row)
        {
            if (Resolve(row, out var change) is string issue) throw new InvalidDataException(issue);
            return change;
        }

        internal (Edition edition, Lease.Admission route, byte[] bytes, DIALOGUE.DialogueSourceEdition.Change[] changes) Build(
            WorkbenchChapterCandidate pin, string inputs, string[] keys, string dependencies, byte[] imported)
        {
            pin.Verify(set, pin.Snapshot, inputs, keys);
            Require(keys.Length is 1 or 2 && set.edition == source.RawVersion && !set.useWait &&
                pin.Draft == WorkbenchTableRelease.Empty,
                "选句试演只支持未改演出的原稿及已核对译文。不能省略中文草稿或专属等待。");
            var changes = keys.Select(key => Bind(set.rows.Single(r => r.key == key))).ToArray();
            var edit = changes.Last();
            var selection = new Edition.Selection(set.Scope, pin.Snapshot, pin.Draft, pin.Id, dependencies, changes);
            string[] lines = parent.Text.Split(new[] { "\r\n" }, StringSplitOptions.None);
            foreach (var change in changes)
            {
                var field = change.Target;
                string line = lines[field.Line - 1];
                Require(line.Substring(field.Start, field.Length) == field.Original, "英文原稿位置已变化。");
                lines[field.Line - 1] = line.Remove(field.Start, field.Length).Insert(field.Start, change.Replacement);
            }
            byte[] bytes;
            Edition verified;
            try
            {
                var codec = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                Require(codec.GetBytes(parent.Text).SequenceEqual(raw), "英文原稿编码不能无损往返。");
                bytes = codec.GetBytes(string.Join("\r\n", lines));
                verified = Edition.ReadRehearsal(source, parent, bytes, imported ?? bytes, selection);
            }
            catch (EncoderFallbackException) { throw new InvalidDataException(Problem("selection-codec")); }
            catch (InvalidDataException e) { throw new InvalidDataException(Problem(e.Message), e); }
            // A later landing is an observation in the receiving player.
            // The sender can verify the edition and fields, never mint its grant.
            if (set.document == Natasha)
                return (verified, null, bytes, changes);
            var intent = new Lease.Intent(new Lease.Target(edit.Target.Id, edit.Target.Segment),
                Array.Empty<Lease.Decision>(), "opening", keys.Length == 2);
            if (!Lease.TryAdmit(verified, intent, out var grant, out var reason))
                throw new InvalidDataException(Problem(reason));
            Require(grant.Handoff.Field.Equals(changes[0].Target.Id) && grant.Selected.Field.Equals(edit.Target.Id) &&
                grant.Execution == verified.ExecutionVersion && grant.Dependencies == dependencies &&
                (keys.Length == 1 ? !grant.Next.HasValue : grant.Next.HasValue && grant.Next.Value.Equals(grant.Selected)),
                "共享接口返回的接手目标与本次选择不一致。");
            return (verified, grant, bytes, changes);
        }
#endif
    }

#if GOLDFISH_DIRECTOR_ENGLISH
    internal sealed partial class WorkbenchEnglishCandidate
    {
        internal Lease.Admission Route { get; private set; }
        internal readonly Lease.Target Handoff, Selected;

        internal Lease.Intent Plan(string state) =>
            new Lease.Intent(Selected, Array.Empty<Lease.Decision>(), state, Request.fields.Length == 2);

        internal void CheckLanding(Lease.Admission grant, string entry)
        {
            Require(Request.Continuous && Route == null && !string.IsNullOrEmpty(entry) &&
                entry.StartsWith("p7/", StringComparison.Ordinal) && grant?.EntryState == entry &&
                grant.Execution == Request.readers && grant.Dependencies == Request.dependencies &&
                grant.HandoffLine == Request.handoff && grant.SelectedLine == Request.selected &&
                grant.Handoff.Equals(Handoff) && grant.Selected.Equals(Selected) && grant.InputKind == "Confirm" &&
                (Request.fields.Length == 1 ? !grant.Next.HasValue :
                    grant.NextLine == Request.selected && grant.Next.HasValue && grant.Next.Value.Equals(Selected)),
                "跨章接手与本次选择、执行版本或已核验入口不一致。");
            Route = grant;
        }

        private WorkbenchEnglishCandidate(Ticket request, byte[] bytes, DIALOGUE.DialogueSourceEdition source, Lease.Admission grant,
            DIALOGUE.DialogueSourceEdition.Change[] changes)
        {
            Request = request;
            Bytes = bytes;
            Edition = source;
            Route = grant;
            First = changes[0].Replacement;
            Second = changes.Last().Replacement;
            Handoff = new Lease.Target(changes[0].Target.Id, changes[0].Target.Segment);
            Selected = new Lease.Target(changes.Last().Target.Id, changes.Last().Target.Segment);
            if (request.Continuous) return;
            Text = new WorkbenchHandoffText(source, request.candidate);
            Require(Text.Matches(grant.HandoffLine, grant.Handoff.Segment, First) &&
                Text.Matches(grant.SelectedLine, grant.Selected.Segment, Second), "所选英文停顿不在已核验的开场显示范围。");
        }

        internal static WorkbenchEnglishCandidate CaptureFields(string author, string document, string snapshot,
            string[] keys, string id, long issued, byte[] imported)
        {
            var set = WorkbenchLocaleJournal.ReadChapter(author, document, out string current);
            Require(current == snapshot && keys?.Length is 1 or 2 && set.HasChapterIdentity, "章节版本已变更或选句范围无效。");
            string inputs = WorkbenchExchange.IsReceiver ? WorkbenchTableTarget.ReceiverProof(set) : WorkbenchTableTarget.Capture(set);
            var pin = new WorkbenchChapterCandidate(set, current, inputs, WorkbenchTableRelease.Empty, keys);
            using var fields = new WorkbenchChapterFields(set, author);
            string dependencies = inputs;
            if (document == Original)
            {
                var en = WorkbenchDraft.Open(AssetDatabase.GetAssetPath(WorkbenchPair.Imported(English)));
                try
                {
                    var proof = WorkbenchRouteEvidence.EnglishOpening(new WorkbenchScript(en, new WorkbenchCatalog()));
                    dependencies = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(inputs + "\n" + proof.Version + "\n" + proof.ContentProof()));
                }
                finally { Object.DestroyImmediate(en); }
            }
            var (verified, grant, bytes, edits) = fields.Build(pin, inputs, keys, dependencies, imported);
            Require((document == Original && verified.ResourceKey == English && grant != null &&
                grant.SelectedLine <= 91 && grant.HandoffLine <= grant.SelectedLine && grant.InputKind == "Confirm") ||
                (document == WorkbenchChapterFields.Natasha && verified.ResourceKey == WorkbenchChapterFields.LaterEnglish &&
                    grant == null && edits.All(edit => edit.Target.Segment == 1 && edit.Target.Route == "root")),
                "该目标超出当前可申请的试演范围。");
            var request = new Ticket
            {
                id = id, issued = issued, source = verified.ResourceKey, locale = "en", sourceVersion = fields.ParentVersion,
                master = set.edition, draftId = pin.Draft, release = pin.Id, snapshot = snapshot,
                fields = keys.ToArray(), admission = grant?.RouteVersion ?? string.Empty, originalLine = edits.Last().Origin.Line,
                manifest = set.registry, selected = edits.Last().Target.Line, handoff = edits[0].Target.Line, part = edits[0].Target.Segment,
                candidate = verified.RawVersion, dependencies = dependencies, readers = verified.ExecutionVersion,
                runtime = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes("director-chapter/1\n" + WorkbenchExchange.Revision())),
                edits = Array.Empty<WorkbenchExchange.Edit>()
            };
            var latest = WorkbenchLocaleJournal.ReadChapter(author, document, out current);
            pin.Verify(latest, current, inputs, keys);
            return new WorkbenchEnglishCandidate(request, bytes, verified, grant, edits);
        }
    }
#endif
}
