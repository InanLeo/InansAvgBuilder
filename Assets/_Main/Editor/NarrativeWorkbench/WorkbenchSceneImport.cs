using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using static Goldfish.Narrative.Editor.WorkbenchManuscript;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // The comparison never aligns by a line number or rewrites the chapter's command order.
    // A correction needs independent, unchanged neighbours on both sides and explicit review.
    internal sealed class WorkbenchSceneImport
    {
        internal enum Mode { Create, Insert, Compare }
        internal sealed class Proposal
        {
            internal Line Incoming, Prior;
            internal int Target;
            internal bool Pick, Done, Conflict, Unchanged;
            internal string Detail;
            internal bool Eligible => !Done && !Unchanged && !Conflict;
            internal string Label => Done ? "已处理" : Unchanged ? "已对应" : Conflict ? "保留原稿" : Prior == null ? "新增" : "待确认";
        }

        internal readonly List<Proposal> Items;
        internal readonly Mode Kind;
        private string revision;
        private readonly int insert;
        internal readonly int OriginalsRetained;
        internal static string FileText(string path)
        {
            Require(Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase), "请选择 TXT 文稿。");
            string text = WorkbenchDraft.Decode(WorkbenchLocaleJournal.Read(path, 8000000), out int code, out bool bom);
            Require(code == 65001 || code == 936 && !bom, "无法无损读取此编码，请使用 UTF-8 或 GBK。");
            return text;
        }

        internal WorkbenchSceneImport(WorkbenchSceneDraft draft, WorkbenchCatalog catalog, string text, Mode kind, int after, string sourceName = "文本")
        {
            revision = draft.Revision;
            Kind = kind;
            insert = after;
            var old = draft.Value.lines;
            Require(after >= 0 && after <= old.Count && (kind != Mode.Create || old.Count == 0), "新建请先打开空白场景，插入位置必须在稿内。");
            Items = Parse(text, catalog).Select(r => new Proposal { Incoming = r, Detail = r.Label, Pick = kind != Mode.Compare }).ToList();
            if (kind != Mode.Compare)
            {
                if (kind == Mode.Insert && Items.Count > 1)
                {
                    var incomingRaw = Items.Select(p => p.Incoming.raw).ToArray();
                    Require(!old.Select(l => l.raw).SequenceEqual(incomingRaw) &&
                        !old.Where(l => l.slots.Length == 0).Select(l => l.raw).SequenceEqual(incomingRaw),
                        "整份原稿已在当前章，请选择保守对照。");
                }
                string version = WorkbenchExchange.Hash(System.Text.Encoding.UTF8.GetBytes(text));
                for (int i = 0; i < Items.Count; i++)
                {
                    Items[i].Incoming.importSource = sourceName + " · " + version;
                    Items[i].Incoming.importRow = i + 1;
                }
                return;
            }

            var previous = old.Select((row, i) => (row, i)).Where(x => x.row.Speech).ToArray();
            var incoming = Items.Where(x => x.Incoming.Speech).ToArray();
            var byText = previous.Select((x, i) => (x.row.body, i)).ToLookup(x => x.body, x => x.i);
            var counts = incoming.ToLookup(x => x.Incoming.body);
            var matches = new int?[incoming.Length];
            foreach (var p in Items.Where(p => !p.Incoming.Speech))
                Block(p, "非对白 · 不替换原演出，可按插入另存");
            for (int i = 0; i < incoming.Length; i++)
            {
                var p = incoming[i];
                string textKey = p.Incoming.body;
                var found = byText[textKey];
                if (counts[textKey].Count() > 1 || found.Count() > 1) Block(p, "重复正文 · 不自动关联");
                else if (found.Any())
                {
                    int index = found.Single();
                    var hit = previous[index];
                    p.Prior = hit.row;
                    p.Target = hit.i;
                    if (p.Incoming.actor != "" && p.Incoming.actor != hit.row.actor) Block(p, "说话人不同 · 原身份保留");
                    else
                    {
                        matches[i] = index;
                        p.Unchanged = true;
                        p.Detail = "唯一相同 · 原位置和身份不变";
                    }
                }
            }
            for (int i = 0; i < incoming.Length; i++)
            {
                var p = incoming[i];
                if (p.Conflict || p.Unchanged) continue;
                int left = i == 0 ? -1 : matches[i - 1] ?? -1;
                int right = i + 1 == incoming.Length ? -1 : matches[i + 1] ?? -1;
                if (left < 0 || right != left + 2 || byText[previous[left + 1].row.body].Count() != 1 ||
                    counts.Contains(previous[left + 1].row.body))
                { Block(p, "新增、移动、拆合或邻句不足 · 不猜测旧键"); continue; }
                var source = previous[left + 1];
                p.Prior = source.row;
                p.Target = source.i;
                if (p.Incoming.actor != "" && p.Incoming.actor != source.row.actor)
                { Block(p, "说话人不一致"); continue; }
                try { new WorkbenchLocaleProtection(source.row.body).Validate(p.Incoming.body); }
                catch (Exception) { Block(p, "分段或控制符变化"); continue; }
                p.Detail = "相邻锚点间唯一改句 · 保留原键，译文待核";
            }
            OriginalsRetained = previous.Length - incoming.Count(p => p.Prior != null && !p.Conflict);
        }

        internal void Correct(Proposal item, string speaker, string body, WorkbenchCatalog catalog)
        {
            Require(Items.Contains(item) && item.Eligible && (item.Incoming.Speech || item.Incoming.kind == "原文"),
                "只能修订尚未确认的正文或待核原文。");
            speaker = speaker.Trim();
            Require(speaker == "" || Known(catalog, speaker), "说话人不在角色库。留空明确表示旁白／内心。");
            Require(body.Length <= 10000 && body.IndexOfAny(new[] { '\r', '\n', '\0', '"' }) < 0, "请使用单行纯正文。");
            var test = new Line { actor = speaker, body = body, kind = "对白" };
            Speech(test, catalog, true);
            if (item.Prior != null)
            {
                Require(speaker == item.Prior.actor, "对照时保留原角色，分角请在工作稿修改。");
                new WorkbenchLocaleProtection(item.Prior.body).Validate(body);
            }
            var row = item.Incoming;
            if (!row.Speech) row.key = WorkbenchLocaleSet.New("gf.dlg.");
            if (row.raw == "【手动新增】" && row.importSource.StartsWith("手动新增 · ", StringComparison.Ordinal))
            {
                row.raw = test.Render;
                row.importSource = "";
                row.importRow = 0;
            }
            row.actor = speaker;
            row.kind = "对白";
            row.body = body;
            item.Detail = "手动修正 · " + row.Label;
        }

        private static void Block(Proposal p, string why) { p.Conflict = true; p.Detail = why; }
        internal int Apply(WorkbenchSceneDraft draft, int start, int count)
        {
            Require(revision == draft.Revision, "场景稿已变化，请重新对照。");
            var approved = Items.Skip(start).Take(count).Where(p => p.Eligible && p.Pick).ToArray();
            Require(approved.Length > 0, "本批没有已勾选且可处理的行。");
            var selection = new HashSet<Proposal>(approved);
            draft.Change("确认导入场景稿", doc =>
            {
                if (Kind != Mode.Compare)
                {
                    // Later pages can be approved before earlier ones. Rebuild just the
                    // contiguous imported interval, retaining the same IDs on prior picks.
                    var done = Items.Where(p => p.Done).Select(p => p.Incoming.id).ToArray();
                    Require(done.SequenceEqual(doc.lines.Skip(insert).Take(done.Length).Select(x => x.id)),
                        "既有导入区间已改变，请重新核对。");
                    doc.lines.RemoveRange(insert, done.Length);
                    doc.lines.InsertRange(insert, Items.Where(p => p.Done || selection.Contains(p)).Select(p => p.Incoming));
                    return;
                }
                foreach (var p in approved)
                {
                    var target = doc.lines[p.Target];
                    Require(target.id == p.Prior.id && target.body == p.Prior.body && target.key == p.Prior.key,
                        "改句对应已变化，请重新对照。");
                    target.body = p.Incoming.body;
                }
            });
            foreach (var p in approved) { p.Done = true; p.Pick = false; }
            revision = draft.Revision;
            return approved.Length;
        }

        internal static int Assign(WorkbenchSceneDraft draft, int first, int last, string a, string b, bool unassigned)
        {
            int n = 0;
            draft.Change(b == null ? "批量分角" : "双人轮换分角", doc =>
            {
                Require(first >= 1 && first <= last && last <= doc.lines.Count && (b == null || a != b), "检查选段和两个不同角色。");
                foreach (var line in doc.lines.Skip(first - 1).Take(last - first + 1))
                {
                    if (!line.Speech || unassigned && (line.actor != "" || line.original > 0)) continue;
                    line.pendingCast = false;
                    line.narrationConfirmed = false;
                    line.castNote = "";
                    line.actor = b == null || n % 2 == 0 ? a : b;
                    n++;
                }
                Require(n > 0, "选段没有可分角的对白。");
            });
            return n;
        }

        internal static string Speech(Line row, WorkbenchCatalog catalog, bool temporary)
        {
            Require(row.Speech, "请选择对白。");
            string actor = row.actor == "" ? "narrator" : row.actor;
            Require(Known(catalog, actor), "角色未在工程角色库中核对。");
            CheckBody(row.body);
            string raw = $"{actor} \"{row.body}\"";
            var parsed = DIALOGUE.DialogueParser.Parse(raw);
            Require(!parsed.hasComands && parsed.speakerData?.rawData == actor && parsed.dialoguesData?.rawData == row.body,
                "无法由游戏解析器无损读取这段对白。");
            return raw;
        }
    }
}
