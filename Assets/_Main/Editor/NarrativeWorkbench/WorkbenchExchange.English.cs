#if GOLDFISH_DIRECTOR_ENGLISH
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using VISUALNOVEL;
using Request = Goldfish.Narrative.Editor.WorkbenchGameRoute.Request;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal static partial class WorkbenchExchange
    {
        // The private English fixture requires a nested pair. Never let the
        // receiver read a sibling by guessing from a request or from the CWD.
        private static string EnglishAuthor()
        {
            string root = Root(IsReceiver);
            string author = root.Substring(0, root.Length - Target.Length - 1);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\', '/');
            foreach (var folder in new[] { home + "/GoldfishDirector", home + "/GoldfishDirector/575b481",
                author + "/ProjectSettings", author + "/Assets", author + "/Assets/_Main",
                author + "/Assets/_Main/Resources", author + "/Assets/_Main/Resources/Dialogue Files" }) Plain(folder);
            bool Project(string path, string name, string guid)
            {
                string settings = path + "/ProjectSettings/ProjectSettings.asset";
                Plain(settings);
                string[] fields = File.ReadAllLines(settings);
                return !File.Exists(path + "/.git") && !Directory.Exists(path + "/.git") &&
                    Array.IndexOf(fields, "  companyName: GoldfishWorkbenchIsolation") >= 0 &&
                    Array.IndexOf(fields, "  productName: " + name) >= 0 &&
                    Array.IndexOf(fields, "  productGUID: " + guid) >= 0;
            }
            Require(author == home + "/GoldfishDirector/575b481/Author" &&
                (IsReceiver || Path.GetFullPath(".").TrimEnd('/', '\\').Replace('\\', '/') == author) &&
                Project(author, "DirectorAuthor575B481", "a69ebd9e481a40f3a3609f1424d0fb9c") &&
                Project(root, "WorkbenchPlayEE84C42", "71c4301acb844b1b95dd0b91cdb9863e"),
                "英文试演仅支持已核验的独立创作与试演配对工程。");
            string OriginalHash(string key) =>
                Hash(WorkbenchLocaleJournal.Read(author + "/Assets/_Main/Resources/" + key + ".txt"));
            Require(OriginalHash(Original) == WorkbenchGameRoute.Version && OriginalHash(English) == Carrier &&
                OriginalHash(DIALOGUE.DialogueSegmentMap.Resource) == WorkbenchGameRoute.Manifest,
                "发送端双语原稿或映射已变化，不能沿用旧请求。");
            return author;
        }

        private static string EnglishSummary(Ticket item) =>
#if GOLDFISH_DIRECTOR_CHAPTER
            item.ChapterSelection ? ChapterSummary(item) :
#endif
            $"英文试演 · 侑里 · 第 {item.selected} 行\n第 71 行接手" +
            (item.selected == 91 ? "，须在游戏视图重新确认，等待第 91 行。" : "，不核验后续移动。") +
            $"\n章节 {item.snapshot.Substring(0, 12)}   片段 {item.release.Substring(0, 12)}   英文 {item.candidate.Substring(0, 12)}" +
            "\n仅含 71、91 两句译文、共享移动及等待。其余沿用旧英文稿，不代表整章。" +
            $"\n整版执行 {item.readers.Substring(0, 12)}   依赖 {item.dependencies.Substring(0, 12)}" +
            $"\n仅用审核版本，后续未保存的输入不参与。无存档、已读或发布权限。\n请求 {item.id} · 20 分钟内有效";

        internal static Ticket PrepareEnglish(int stop, string version, string master, string draftId)
        {
            Require(!IsReceiver && Tracked() == null, "请先结束当前请求的跟踪，再发送英文试演。");
            var candidate = WorkbenchEnglishCandidate.Capture(EnglishAuthor(), Guid.NewGuid().ToString("N"),
                DateTime.UtcNow.Ticks, stop, draftId, null);
            Require(candidate.Request.snapshot == version && candidate.Request.master == master,
                "固定的候选与当前中文稿或表格不一致，请重新预检。");
            return candidate.Request;
        }

        internal static void SendEnglish(Ticket ticket)
        {
            Require(!IsReceiver && Tracked() == null, "已有待处理的试演。");
            VerifyEnglish(ticket, null);
            Publish(ticket);
        }

        private static WorkbenchEnglishCandidate VerifyEnglish(Ticket ticket, byte[] imported)
        {
            Fresh(ticket);
#if GOLDFISH_DIRECTOR_CHAPTER
            if (ticket.ChapterSelection)
            {
                Require(ticket.English && ticket.edits?.Length == 0 && ticket.fields?.Length is 1 or 2 &&
                    (ticket.Continuous ? ticket.admission == string.Empty : ticket.source == English && ticket.admission?.Length == 64),
                    "选句试演请求无效。");
                var selected = WorkbenchEnglishCandidate.CaptureFields(EnglishAuthor(),
                    ticket.Continuous ? WorkbenchChapterFields.Natasha : Original,
                    ticket.snapshot, ticket.fields, ticket.id, ticket.issued, imported);
                Require(Fingerprint(selected.Request) == Fingerprint(ticket), "选句、审核依据、入口或执行版本已改变。");
                return selected;
            }
#endif
            Require(ticket.English && ticket.source == English && ticket.edits?.Length == 0 &&
                ticket.selected is 71 or 91 && ticket.handoff == 71 && ticket.part == 1,
                "英文请求目标、片段或来源不符。");
            var candidate = WorkbenchEnglishCandidate.Capture(EnglishAuthor(), ticket.id, ticket.issued, ticket.selected, ticket.draftId, imported);
            Require(Fingerprint(candidate.Request) == Fingerprint(ticket),
                "英文请求与当前候选、执行源码或导入依赖不一致，请重新预检。");
            return candidate;
        }

        internal static WorkbenchEnglishCandidate ReconfirmEnglish(Request plan)
        {
            var ticket = Active;
            string folder = DirectoryName(true);
            Require(IsReceiver && ticket != null && ticket.id == plan.id && ticket.selected == plan.selected &&
                ticket.handoff == plan.line && ticket.part == plan.segment &&
                ticket.source == plan.key && ticket.locale == plan.locale && ticket.sourceVersion == plan.sourceVersion &&
                ticket.manifest == plan.mapVersion && ticket.candidate == plan.importVersion && ticket.readers == plan.readers &&
                ticket.dependencies == plan.dependencies && ticket.runtime == plan.runtime &&
                !File.Exists(FileName(folder, plan.id, "result")) && !File.Exists(FileName(folder, plan.id, "withdrawn")) &&
                Fingerprint(Read<Ticket>(FileName(folder, plan.id, "accepted"))) == Fingerprint(ticket),
                "英文试演已失去当前请求或导入依据。");
            return VerifyEnglish(ticket, WorkbenchDraftPlay.ReadEnglish(plan));
        }

        [Serializable]
        internal sealed partial class EnglishObservation
        {
            public string id, request, firstText, secondText, firstParent, secondParent;
            public int first = -1, second = -1;
            public bool confirmed, waited, settled, invalid;

            internal void Record(DirectorRehearsal.Witness seen, WorkbenchEnglishCandidate candidate, string digest,
                int line, string actual)
            {
                var expected = candidate.Request;
                Require(!invalid && id == expected.id && request == digest && seen.Request == id &&
                    seen.Language == "en" && seen.Resource == English && seen.Version == expected.candidate &&
                    seen.Execution == expected.readers && seen.Wait == "Confirm" && seen.Line == line &&
                    seen.Segment == 1 && seen.Presentation >= 0 && line is 71 or 91 &&
                    seen.ParentIdentity == Links[line == 71 ? 0 : 1].to && candidate.Text.Matches(line, 1, actual),
                    "英文接手的来源、显示正文或输入状态不匹配。");
                var stamp = WorkbenchHandoffText.Stamp(digest, line, 1, actual);
                if (line == 71)
                {
                    Require(first == -1 && second == -1, "重复的英文接手。");
                    first = seen.Presentation;
                    firstParent = seen.ParentIdentity;
                    firstText = stamp;
                }
                else
                {
                    Require(expected.selected == 91 && first >= 0 && first != seen.Presentation &&
                        (second == -1 || second == seen.Presentation) && seen.FreshConfirmation && seen.WaitCompleted,
                        "未经过第 71 行的新确认或第 82 行的完整等待。");
                    second = seen.Presentation;
                    secondParent = seen.ParentIdentity;
                    secondText = stamp;
                    confirmed = seen.FreshConfirmation;
                    waited = seen.WaitCompleted;
                    settled = seen.MovementSettled;
                }
            }

            internal string Describe(WorkbenchEnglishCandidate candidate, string digest)
            {
                Require(id == candidate.Request.id && request == digest, "英文回执不属于本次请求。");
                if (invalid) return "试演期间的来源、输入或隔离状态异常，本次记录无效。";
#if GOLDFISH_DIRECTOR_CHAPTER
                if (candidate.Request.ChapterSelection) return DescribeFields(candidate, digest);
#endif
                if (first == -1)
                {
                    Require(second == -1 && !confirmed && !waited && !settled, "回执缺少接手。");
                    return "接手前已退出，未观察到英文对白。";
                }
                Require(first >= 0 && firstParent == Links[0].to &&
                    firstText == WorkbenchHandoffText.Stamp(digest, 71, 1, candidate.First), "第 71 行回执与正文不符。");
                if (second == -1)
                {
                    Require(!confirmed && !waited && !settled, "缺少第 91 行到达记录。");
                    return candidate.Request.selected == 71 ? "第 71 行英文已接手。未核验后续演出。" :
                        "第 71 行英文已接手，提前退出，未核验第 91 行。";
                }
                Require(candidate.Request.selected == 91 && second >= 0 && first != second && confirmed && waited &&
                    secondParent == Links[1].to && secondText == WorkbenchHandoffText.Stamp(digest, 91, 1, candidate.Second),
                    "第 91 行回执缺少独立停顿、确认、等待或正文。");
                return "第 71 行英文接手，新确认后完整等待并到达第 91 行。" +
                    (settled ? "侑里位置已稳定。" : "未确认侑里位置稳定。");
            }
        }

        internal static void ObserveEnglish(WorkbenchEnglishCandidate candidate, DirectorRehearsal.Witness seen,
            int line, string text)
        {
            string digest = Fingerprint(candidate.Request);
            string proof = SessionState.GetString(Evidence, "");
            var result = proof.Length == 0 ? new EnglishObservation { id = candidate.Request.id, request = digest } :
                JsonUtility.FromJson<EnglishObservation>(proof);
            result.Record(seen, candidate, digest, line, text);
            SessionState.SetString(Evidence, JsonUtility.ToJson(result));
        }

        internal static void InvalidateEnglish()
        {
            var ticket = Active;
            if (ticket?.English != true) return;
            SessionState.SetString(Evidence, JsonUtility.ToJson(new EnglishObservation
                { id = ticket.id, request = Fingerprint(ticket), invalid = true }));
        }

        private static void FinishEnglish(Ticket ticket, string folder, string proof)
        {
            string digest = Fingerprint(ticket);
            var result = string.IsNullOrEmpty(proof) ? new EnglishObservation { id = ticket.id, request = digest } :
                JsonUtility.FromJson<EnglishObservation>(proof);
            string trial = WorkbenchDraftPlay.Folder(ticket.id);
            result.invalid |= WorkbenchGameRoute.Isolation() != null || WorkbenchDraftPlay.Occupied ||
                Directory.Exists(trial) || File.Exists(trial + ".meta");
            try { result.Describe(VerifyEnglish(ticket, null), digest); }
            catch (Exception ex) { result.invalid = true; Debug.LogWarning("英文回执失效 · " + ex.Message); }
            Write(FileName(folder, ticket.id, "result"), result);
            Debug.Log($"DIRECTOR_ENGLISH_RETURN {ticket.id} first={result.first} second={result.second} settled={result.settled} invalid={result.invalid}");
        }

        internal static string EnglishReport(string version, string master, string draftId)
        {
            var ticket = Tracked();
            Require(ticket?.English == true && ticket.snapshot == version && ticket.master == master && ticket.draftId == draftId,
                "本次跟踪没有对应当前主稿和译表的英文请求。");
            Require(Progress(ticket) == Transfer.Returned, "回执尚未返回或请求已过期。请在试演工程退出运行后核对。");
            var candidate = VerifyEnglish(ticket, null);
            string folder = DirectoryName(false);
            string digest = Fingerprint(ticket);
            Require(Fingerprint(Read<Ticket>(FileName(folder, ticket.id, "accepted"))) == digest,
                "原接收记录不属于本次请求。");
            var report = Read<EnglishObservation>(FileName(folder, ticket.id, "result")).Describe(candidate, digest);
            Own(ticket);
            return ticket.Summary + "\n\n" + report;
        }
    }

    internal sealed partial class WorkbenchChapterWindow
    {
        private void EnglishControls(bool supported)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Click("第 71 行接手", () => SendEnglish(71), supported);
                Click("观察至第 91 行", () => SendEnglish(91), supported);
                ReceiptControl();
            }
        }

        private void ReceiptControl()
        {
            Click("核对英文回执", () =>
            {
                CheckSaved();
                string result = WorkbenchExchange.EnglishReport(version, source.Version, source.DraftId);
                EditorUtility.DisplayDialog("英文游戏试演 · 本次核对", result, "关闭");
            });
        }

        private void SendEnglish(int line)
        {
            CheckSaved();
            Require(review == null && source.DraftId != null, "请先保存中文草稿并完成回导核对。");
            var request = WorkbenchExchange.PrepareEnglish(line, version, source.Version, source.DraftId);
            if (!EditorUtility.DisplayDialog("发送本次章节片段", request.Summary, "发送请求", "返回")) return;
            CheckSaved();
            WorkbenchExchange.SendEnglish(request);
            NarrativeWorkbenchWindow.RefreshEnglishTracking();
            message = "已发送英文请求，请到独立工程的 Goldfish Director 中点击「接收试演」。";
        }
    }
}
#endif
