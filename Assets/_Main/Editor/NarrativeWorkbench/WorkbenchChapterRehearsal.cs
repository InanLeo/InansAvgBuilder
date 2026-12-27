#if GOLDFISH_DIRECTOR_ENGLISH && GOLDFISH_DIRECTOR_CHAPTER
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using Lease = VISUALNOVEL.DirectorRehearsal;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchChapterWindow
    {
        private string fieldNote, earlierKey, earlierVersion;
        private int earlierLine;
        private bool fieldBound;

        private void ProjectChapterField()
        {
            fieldBound = false;
            if (earlierVersion != version) earlierKey = null;
            try
            {
                using var bindings = new WorkbenchChapterFields(saved);
                var change = bindings.Bind(Entry);
                fieldNote = $"中文第 {change.Origin.Line} 行 → 英文第 {change.Target.Line} 行 · 原英文 {change.Target.Original}";
                fieldBound = true;
            }
            catch (InvalidDataException e) { fieldNote = e.Message; }
        }

        private void DrawChapterField()
        {
            Text(fieldBound ? "原稿双语归属" : "仅静态核对", fieldNote);
            bool continuous = saved.document == WorkbenchChapterFields.Natasha;
            if (continuous) ReceiptControl();
            if (!fieldBound) return;
            if (source.DraftId != WorkbenchTableRelease.Empty || saved.useWait)
            {
                Text("选句试演", "只支持原有演出与核对后的英文正文。不会跳过中文草稿或专属等待。");
                return;
            }
            if (saved.document != Original && !continuous)
            {
                Text("实机范围", "可确认原稿对应关系。当前章节缺少经核验的场景入口，不能直接接手。");
                return;
            }
            Text("英文选句", "仅替换所选句的已核对译文，其他对白和演出沿用英文原稿。游戏入口需另行核验。");
            if (continuous) Text("跨章接手", "从英文主菜单顺序回放前章。独立工程核验场景和历史后才可接手。请保持焦点，不要提前确认。");
            if (!Entry.Approved) Text("尚未准入", "请先补齐并核对本条译文。");
            bool ready = Entry.Approved && !Editing;
            using (new EditorGUILayout.HorizontalScope())
            {
                Click("在此句接手", () => SendFields(false), ready);
                Click("设为前停", () =>
                {
                    CheckSaved();
                    earlierKey = Entry.key;
                    earlierVersion = version;
                    earlierLine = Entry.originalLine;
                }, ready);
            }
            if (earlierKey != null)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                Click($"第 {earlierLine} 行接手后观察此句", () => SendFields(true),
                    ready && earlierKey != Entry.key);
                Click("清除前停", () => earlierKey = null);
            }
        }

        internal WorkbenchExchange.Ticket SelectedRequest(bool preceding)
        {
            CheckSaved();
            Require(preview && fieldBound && Entry.Approved && review == null &&
                source.DraftId == WorkbenchTableRelease.Empty && !saved.useWait,
                "请刷新选句预演，确认已核对译文且没有额外演出改动。");
            Require(!preceding || earlierKey != null && earlierVersion == version && earlierKey != Entry.key,
                "请先在本次预演中选择不同的前停。");
            return WorkbenchExchange.PrepareFields(saved.document, version,
                preceding ? new[] { earlierKey, Entry.key } : new[] { Entry.key });
        }

        private void SendFields(bool preceding)
        {
            var ticket = SelectedRequest(preceding);
            if (!EditorUtility.DisplayDialog("英文选句 · 游戏试演", ticket.Summary, "发送请求", "返回")) return;
            CheckSaved();
            Require(ticket.fields.Last() == Entry.key && (!preceding || ticket.fields[0] == earlierKey),
                "所选目标已改变，请重新确认。");
            WorkbenchExchange.SendEnglish(ticket);
            NarrativeWorkbenchWindow.RefreshEnglishTracking();
            message = "已发出选句请求。请在独立试演工程接收，退出运行后再核对英文回执。";
        }
    }

    internal static partial class WorkbenchExchange
    {
        internal static Ticket PrepareFields(string document, string snapshot, string[] keys)
        {
            Require(!IsReceiver && Tracked() == null, "请先结束现有试演跟踪。");
            return WorkbenchEnglishCandidate.CaptureFields(EnglishAuthor(), document, snapshot, keys,
                Guid.NewGuid().ToString("N"), DateTime.UtcNow.Ticks, null).Request;
        }

        private static string ChapterSummary(Ticket item) =>
            (item.Continuous ? "娜塔莎 · 顺序回放前章，需在游戏中核验场景和历史，不会自动选择分支。\n" : "") +
            $"英文选句 · 中文第 {item.originalLine} 行 → 英文第 {item.selected} 行\n" +
            $"英文第 {item.handoff} 行接手" +
            (item.handoff == item.selected ? "，只核对此句。" : $"，请在游戏中确认一次，观察至第 {item.selected} 行。") +
            $"\n仅替换 {item.fields.Length} 句，其他文字与演出沿用英文原稿。\n" +
            $"章节 {item.snapshot.Substring(0, 12)} · " +
            (item.Continuous ? "入口待核验" : "路线 " + item.admission.Substring(0, 12)) + " · 无读档或发布权限\n" +
            $"请求 {item.id} · 20 分钟内有效";

        // A later route is witnessed only in Play. Keep its one-time grant separate
        // from the receipt so a cold Author can compare both without replaying it.
        [Serializable]
        private sealed class Landing
        {
            public string request, digest, entry, route, execution, first, last;
            public string[] decisions;
        }

        internal static void RecordLanding(WorkbenchEnglishCandidate candidate)
        {
            var item = candidate.Request;
            var route = candidate.Route;
            Require(IsReceiver && item.Continuous && route != null && Active?.id == item.id &&
                Fingerprint(Active) == Fingerprint(item), "本次入口不属于已接收的跨章试演。");
            Write(FileName(DirectoryName(true), item.id, "entry"), new Landing
            {
                request = item.id, digest = Fingerprint(item), entry = route.EntryState,
                route = route.RouteVersion, execution = route.Execution,
                first = route.Handoff.Field.Owner, last = route.Selected.Field.Owner,
                decisions = Array.Empty<string>()
            });
        }

        internal sealed partial class EnglishObservation
        {
            public string admitted, entry;
            public string[] decisions;
            public int confirmedToken = -1;

            internal void Field(WorkbenchEnglishCandidate candidate, string digest, Lease.Observation seen,
                string actual, bool handoff)
            {
                var route = candidate.Route;
                Require(handoff || route.Next.HasValue, "本次只核对接手停顿。");
                var target = handoff ? route.Handoff : route.Next.Value;
                int line = handoff ? route.HandoffLine : route.NextLine;
                Require(!invalid && id == candidate.Request.id && id == seen.Request && request == digest &&
                    route.RouteVersion == seen.RouteVersion && seen.Execution == candidate.Request.readers &&
                    seen.Actual.Equals(target) && seen.Presentation >= 0 && seen.Ready && seen.InputOwner == "manual" &&
                    actual == (handoff ? candidate.First : candidate.Second) &&
                    (candidate.Request.Continuous || candidate.Text.Matches(line, target.Segment, actual)),
                    "实机来源、接手令牌、输入或显示正文不符。");
                string stamp = WorkbenchHandoffText.Stamp(digest, line, target.Segment, actual);
                if (handoff)
                {
                    Require(first == -1 && second == -1, "重复的选句接手。");
                    admitted = seen.RouteVersion;
                    entry = route.EntryState;
                    decisions = Array.Empty<string>();
                    first = seen.Presentation;
                    firstParent = target.Field.Owner;
                    firstText = stamp;
                    return;
                }
                Require(admitted == route.RouteVersion && route.EntryState == entry && first >= 0 && second == -1 &&
                    seen.ConfirmedPresentation == first && first != seen.Presentation,
                    "选句缺少接手后的新确认，或目标停顿已改变。");
                second = seen.Presentation;
                confirmedToken = seen.ConfirmedPresentation;
                confirmed = true;
                secondParent = target.Field.Owner;
                secondText = stamp;
            }

            private string DescribeFields(WorkbenchEnglishCandidate candidate, string digest)
            {
                var item = candidate.Request;
                Require(!settled && !waited, "选句回执不能推断演出已完成。");
                if (first == -1)
                {
                    Require(second == -1 && !confirmed && confirmedToken == -1, "缺少接手回执。");
                    return "接手前已退出。";
                }
                Require(decisions?.Length == 0, "本次试演不允许代选分支。");
                if (item.Continuous)
                {
                    var grant = Read<Landing>(FileName(DirectoryName(IsReceiver), item.id, "entry"));
                    Require(grant.request == item.id && grant.digest == digest && grant.entry == entry &&
                        entry?.Length == 67 && entry.StartsWith("p7/", StringComparison.Ordinal) &&
                        grant.execution == item.readers && grant.decisions?.Length == 0 &&
                        grant.first == candidate.Handoff.Field.Owner && grant.last == candidate.Selected.Field.Owner &&
                        grant.route == admitted && admitted?.Length == 64, "跨章入口与本次实机记录不符。");
                }
                else Require(admitted == candidate.Route.RouteVersion && entry == candidate.Route.EntryState,
                    "英文开场入口已变化。");
                Require(first >= 0 && firstParent == candidate.Handoff.Field.Owner &&
                    firstText == WorkbenchHandoffText.Stamp(digest, item.handoff, candidate.Handoff.Segment, candidate.First),
                    "回执与接手对白或路线不符。");
                string intro = (item.Continuous ? $"已核验跨章入口 {entry.Substring(3, 12)} · " : "") +
                    $"英文第 {item.handoff} 行已接手。";
                if (second == -1)
                {
                    Require(!confirmed && confirmedToken == -1, "后续停顿证据缺失。");
                    return intro + (item.fields.Length == 2 ? "提前退出，未核对目标对白。" : "仅核对此处。");
                }
                Require(item.fields.Length == 2 && confirmed && confirmedToken == first && second >= 0 && first != second &&
                    secondParent == candidate.Selected.Field.Owner &&
                    secondText == WorkbenchHandoffText.Stamp(digest, item.selected, candidate.Selected.Segment, candidate.Second),
                    "目标缺少对应的独立确认和完整显示证据。");
                return intro + $"新确认后到达英文第 {item.selected} 行。只核对对白，不推断演出已结束。";
            }
        }

        internal static void RecordField(WorkbenchEnglishCandidate candidate, Lease.Observation seen, string actual, bool handoff)
        {
            string digest = Fingerprint(candidate.Request), proof = SessionState.GetString(Evidence, "");
            var result = proof.Length == 0 ? new EnglishObservation { id = candidate.Request.id, request = digest } :
                JsonUtility.FromJson<EnglishObservation>(proof);
            result.Field(candidate, digest, seen, actual, handoff);
            SessionState.SetString(Evidence, JsonUtility.ToJson(result));
            Debug.Log($"DIRECTOR_CHAPTER_OBSERVED request={seen.Request} handoff={handoff} presentation={seen.Presentation} confirmed={seen.ConfirmedPresentation} waits={seen.CompletedOperations.Count} owner={seen.Actual.Field.Owner}");
        }
    }
}
#endif
