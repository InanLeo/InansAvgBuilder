#if GOLDFISH_DIRECTOR_ENGLISH
using System;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using Object = UnityEngine.Object;
using Ticket = Goldfish.Narrative.Editor.WorkbenchExchange.Ticket;

namespace Goldfish.Narrative.Editor
{
    // The receiver reads the author's immutable records through the verified
    // nested pair. A ticket never specifies a directory, filename or dialogue.
    internal static partial class WorkbenchLocaleJournal
    {
        internal static WorkbenchLocaleSet ReadChapter(string author, string document, out string snapshot)
        {
            string scope = WorkbenchLocaleChapter.Scope(document);
            Require(scope != null, "无法确认试演的章节归属。");
            string folder = author;
            foreach (string part in new[] { "GoldfishDirector", "Localization", scope })
            {
                folder = Path.Combine(folder, part);
                Require(Directory.Exists(folder), "请先在创作端保存章节表。");
                Plain(folder);
            }
            snapshot = Head(folder);
            Require(snapshot != "", "请先在创作端确认章节表。");
            var set = Load(folder, snapshot).sidecar;
            Require(set.Chapter && set.document == document && Head(folder) == snapshot,
                "章节身份不符，或核验期间审核记录已变化。");
            return set;
        }
    }

    internal sealed partial class WorkbenchEnglishCandidate
    {
        internal readonly Ticket Request;
        internal readonly byte[] Bytes;
        internal readonly DialogueSourceEdition Edition;
        internal readonly WorkbenchHandoffText Text;
        internal readonly string First, Second;

        private WorkbenchEnglishCandidate(Ticket request, byte[] bytes, DialogueSourceEdition edition,
            WorkbenchLocaleSet set)
        {
            Request = request;
            Bytes = bytes;
            Edition = edition;
            First = set.rows[0].English;
            Second = set.rows[1].English;
            Text = new WorkbenchHandoffText(edition, request.candidate);
            Require(Text.Matches(71, 1, First) && Text.Matches(91, 1, Second),
                "英文显示文本与已核对的表格不一致。");
        }

        // The proposal is reconstructed from the original CP936 carrier.
        // The real lease always supplies fresh bytes from Resources.Load.
        internal static WorkbenchEnglishCandidate Build(WorkbenchChapterCandidate pin, string snapshot, string inputs,
            WorkbenchLocaleSet set, WorkbenchYuriExcerpt master, byte[] parent, byte[] imported,
            string id, long issued, int stop, string runtime, string route)
        {
            Require(stop is 71 or 91 && Guid.TryParseExact(id, "N", out var parsed) && parsed != Guid.Empty &&
                parsed.ToString("N") == id && runtime?.Length == 64 && route?.Length == 64,
                "英文试演只支持第 71 或 91 行的独立请求。");
            pin.Verify(set, snapshot, inputs, BoundRows(set).Select(row => row.key));
            set = master.Projection(set);
            Require(set.rows.All(row => row.Approved) &&
                (pin.Draft == WorkbenchTableRelease.Empty) == (set.edition == WorkbenchGameRoute.Version),
                "两条译文均须核对，且对应同一份已保存的中文版本。");
            var reference = DialogueSourceEdition.ReadReviewed(English, "en", parent);
            Require(reference.RawVersion == Carrier, "英文载体版本不符。");
            byte[] bytes = master.Candidate(set, false);
            DialogueSourceEdition edition;
            try
            {
                edition = DialogueSourceEdition.ReadRehearsal(reference, bytes, imported ?? bytes,
                    new DialogueSourceEdition.YuriChanges(set.rows[0].English, set.rows[1].English, master.Movement, set.Timing));
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("英文试演未获准入，请核对原文、译文、坐标、等待及导入版本。", ex);
            }
            var ticket = new Ticket
            {
                id = id, issued = issued, source = English, locale = "en", sourceVersion = Carrier,
                master = master.Edition, draftId = pin.Draft, release = pin.Id, snapshot = pin.Snapshot,
                manifest = set.registry, selected = stop, handoff = 71, part = 1,
                candidate = edition.RawVersion, runtime = runtime, dependencies = route,
                readers = edition.ExecutionVersion, edits = Array.Empty<WorkbenchExchange.Edit>()
            };
            Require(WorkbenchExchange.InTime(ticket), "英文请求已过期，请重新发送。");
            return new WorkbenchEnglishCandidate(ticket, bytes, edition, set);
        }

        internal static WorkbenchEnglishCandidate Capture(string author, string id, long issued, int stop, string draftId, byte[] imported)
        {
            bool receiving = WorkbenchExchange.IsReceiver;
            var set = WorkbenchLocaleJournal.ReadChapter(author, Original, out string snapshot);
            string inputs = receiving ? WorkbenchTableTarget.ReceiverProof(set) : WorkbenchTableTarget.Capture(set);
            var pin = new WorkbenchChapterCandidate(set, snapshot, inputs, draftId, BoundRows(set).Select(r => r.key));
            string path = AssetDatabase.GetAssetPath(WorkbenchPair.Imported(Original));
            var parent = WorkbenchPair.Imported(English);
            string carrier = AssetDatabase.GetAssetPath(parent);
            Require(path == "Assets/_Main/Resources/" + Original + ".txt" &&
                carrier == "Assets/_Main/Resources/" + English + ".txt", "原稿或英文载体位置不符。");
            var zh = WorkbenchDraft.Open(path);
            WorkbenchDraft en = null, edited = null;
            try
            {
                en = WorkbenchDraft.Open(carrier);
                if (!receiving) WorkbenchLocaleAdmission.Restore(pin.Draft, set);
                if (pin.Draft != WorkbenchTableRelease.Empty)
                {
                    var record = receiving ? WorkbenchDraftRecord.FromAuthor(author, path, pin.Draft) :
                        WorkbenchDraftRecord.Read(path, Path.Combine(WorkbenchDraftRecord.Location(path), pin.Draft + ".gfdraft"));
                    Require(record.Id == pin.Draft, "保存的中文草稿版本不同。");
                    edited = zh.PreviewRecord(record);
                }
                var master = new WorkbenchYuriExcerpt(edited ? edited : zh, zh, en);
                var catalog = new WorkbenchCatalog();
                foreach (var link in Links)
                    Require(catalog.SingleUnit(zh, link.line - 1) == (link.from, "root") &&
                        catalog.SingleUnit(en, link.line - 1) == (link.to, "root"), "原版双语片段归属不符。");
                var evidence = WorkbenchRouteEvidence.EnglishOpening(new WorkbenchScript(en, catalog));
                string route = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(evidence.Version + "\n" + evidence.ContentProof()));
                var result = Build(pin, pin.Snapshot, inputs, set, master, parent.bytes, imported,
                    id, issued, stop, WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(
                        "director-english/2\n" + WorkbenchExchange.Revision())), route);
                var check = WorkbenchLocaleJournal.ReadChapter(author, Original, out var current);
                pin.Verify(check, current, inputs, BoundRows(check).Select(r => r.key));
                return result;
            }
            finally
            {
                if (edited) Object.DestroyImmediate(edited);
                if (en) Object.DestroyImmediate(en);
                Object.DestroyImmediate(zh);
            }
        }
    }
}
#endif
