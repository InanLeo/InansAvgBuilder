using System;
using System.IO;
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using Request = Goldfish.Narrative.Editor.WorkbenchGameRoute.Request;

namespace Goldfish.Narrative.Editor
{
    internal static partial class WorkbenchExchange
    {
        [Serializable]
        internal sealed class Receipt
        {
            public string id, request, activeKey, version, locale, runtime, dependencies, readers, playerModule, editorModule;
            public int selected, line, part, editedPart;
            public string[] bound;
            public float fadeFrom, fadeTo;

            internal bool Layers => bound is { Length: 3 };
            internal bool Fading => fadeFrom >= 0 && fadeFrom < fadeTo && fadeTo < 1;
            public bool handed, moving, overlap, next, stable, invalid;
            public bool movingAtWait, layoutPainted, layoutFallback;
            public string automaticText, arrivalText, followingText;
            public string handoffStamp, continuationStamp;
            public bool resumed;
            internal bool Displayed => !string.IsNullOrEmpty(automaticText);
            public Vector2 expected, anchor, arrivalMin, settledMin, travel;

            internal string Summary
            {
                get
                {
                    if (invalid) return "试演环境发生变化，本次记录无效。";
                    if (!handed) return "接手前已中止，未观察演出。";
                    if (layoutPainted || layoutFallback)
                        return $"第 {line} 行第 {part} 段已接手 · " +
                            (layoutPainted ? "本句中文布局已显示。" : "已回退底部，未验证布局。");
                    if (editedPart > 0 && line == selected)
                        return $"第 {line} 行第 {part} 段已接手 · 草稿改在第 {editedPart} 段，已核对整句。";
                    if (WorkbenchGameRoute.WatchesNext(line, selected))
                    {
                        string targetText = Displayed ? "第 30 行已完整显示（自动计时中）" : "尚未核对第 30 行显示";
                        return "第 28 行第 3 段已接手  ·  " + targetText +
                            (resumed ? "  ·  已到第 31 行第 2 段。" : "  ·  未确认下一停顿。");
                    }
                    if (line == 91)
                        return "第 91 行第 1 段已接手，已核对对白。" +
                            (string.IsNullOrEmpty(followingText) ? "未确认下一停顿。" : "已到第 94 行第 2 段。") +
                            "未核验移动完成。";
                    if (line != 71) return $"第 {line} 行第 {part} 段已接手。";
                    string target = selected switch
                    {
                        73 => Layers ? "已核对侑里三层立绘" : "尚未核对第 73 行立绘",
                        81 => Fading ? "已观察浅子淡入" : "尚未观察第 81 行淡入",
                        _ => ""
                    };
                    if (!moving && !next) return "第 71 行已接手，" + (target.Length > 0 ? target : "尚未观察第 76 行移动") + "。";
                    if (target.Length > 0) target += "  ·  ";
                    if (!next) return target + "已观察移动，提前退出，未到第 91 行。";
                    if (!moving) return target + "已到第 91 行，未确认第 76 行移动。";
                    string position = stable ? $"相对坐标已稳定 ({anchor.x:0.###}, {anchor.y:0.###})" : "锚点未确认稳定";
                    return target + "已到第 91 行  ·  " + position + (overlap ? "  ·  已观察同时入场" : "  ·  未确认重叠");
                }
            }
        }

        private static Receipt observed;
        private static int sampledFrame, stableFrames;
        private static string[] expectedLayers;
        private static float priorAlpha;

        private static Ticket Active => JsonUtility.FromJson<Ticket>(SessionState.GetString(Running, ""));
        private static void SaveObservation() => SessionState.SetString(Evidence, JsonUtility.ToJson(observed));

        internal static void Handoff(Request plan, DialogueSegmentSource segment)
        {
            if (string.IsNullOrEmpty(SessionState.GetString(Running, ""))) return;
            var ticket = Active;
            var origin = segment.Origin;
            Require(ticket.id == plan.id && ticket.selected == plan.selected && ticket.handoff == segment.Line && ticket.part == segment.Segment &&
                ticket.layout == plan.layout && ticket.editedPart == plan.editedPart && ticket.candidate == origin.Version && ticket.locale == origin.Locale &&
                ticket.dependencies == plan.dependencies &&
                ticket.readers?.Length == 64 && plan.readers == ticket.readers && ticket.runtime == plan.runtime &&
                plan.runtime == Revision(), "实际入口、执行版本或依赖与请求不符。");
            string fingerprint = Fingerprint(ticket);
            string text = DialogueSystem.instance.conversationManager.architect.currentText;
            Require(text == plan.prompt && WorkbenchDraftPlay.MatchesText(segment, text), "实际接手正文与当前试演不同。");
            sampledFrame = -1;
            priorAlpha = -1;
            expectedLayers = plan.entrySprites;
            stableFrames = 0;
            observed = new Receipt
            {
                id = ticket.id, request = fingerprint, activeKey = origin.ResourceKey, version = origin.Version,
                handoffStamp = WorkbenchHandoffText.Stamp(fingerprint, segment.Line, segment.Segment, text),
                locale = origin.Locale, runtime = ticket.runtime, dependencies = plan.dependencies, readers = plan.readers, expected = plan.moveTarget,
                playerModule = typeof(DialogueSystem).Module.ModuleVersionId.ToString("N"),
                editorModule = typeof(WorkbenchGameRoute).Module.ModuleVersionId.ToString("N"),
                arrivalText = plan.AtArrival ? Hash(Utf8.GetBytes(text)) : null,
                selected = ticket.selected, line = segment.Line, part = segment.Segment,
                layoutPainted = WorkbenchDraftPlay.View?.Layout?.Ready == true,
                layoutFallback = WorkbenchDraftPlay.View?.Layout?.Fallback == true,
                editedPart = plan.editedPart, handed = true
            };
            SaveObservation();
        }

        // 91 is a manual handoff, not evidence of completed movement. The next
        // line appends after a timed segment. Only the full second part counts.
        internal static void ObserveArrival(Request plan, DialogueSystem game, ConversationManager story)
        {
            if (!plan.AtArrival || story.CurrentSegment is not DialogueSegmentSource segment ||
                segment.Line != 94 || segment.Segment != 2 || segment.Origin != story.conversation.Origin ||
                segment.Origin.SourceLine(story.conversationProgress) != 94 || story.PendingSegment != null ||
                game.autoReader.isOn || !WorkbenchGameRoute.Presented(game, story)) return;
            bool matches = story.architect.currentText == plan.following;
            WorkbenchDraftPlay.View?.Label(matches ? "第 94 行第 2 段 · 已到下一停顿" : "第 94 行显示内容不符");
            if (observed == null || observed.invalid || !string.IsNullOrEmpty(observed.followingText)) return;
            if (!matches || observed.id != plan.id || observed.line != 91) observed.invalid = true;
            else
            {
                observed.followingText = Hash(Utf8.GetBytes(story.architect.currentText));
                observed.continuationStamp = WorkbenchHandoffText.Stamp(observed.request, 94, 2, story.architect.currentText);
            }
            SaveObservation();
        }

        // A timer may be interrupted by input. Record a fully presented line
        // while the timer is active and a later manual stop independently.
        internal static void ObserveAutomatic(DialogueSystem game, ConversationManager story)
        {
            if (story.CurrentSegment is not DialogueSegmentSource segment || segment.Origin != story.conversation.Origin ||
                segment.Origin.SourceLine(story.conversationProgress) != segment.Line || story.PendingSegment != null ||
                segment.Line is not (30 or 31) || !WorkbenchGameRoute.Presented(game, story)) return;
            if (segment.Line == 30 && segment.Segment == 1 && game.autoReader.isOn && !game.autoReader.skip)
            {
                WorkbenchDraftPlay.View?.Label("第 30 行已显示 · 自动计时中");
                if (observed == null || observed.Displayed || observed.resumed) return;
                observed.automaticText = Hash(Utf8.GetBytes(story.architect.currentText));
            }
            else if (segment.Line == 31 && segment.Segment == 2 && !game.autoReader.isOn)
            {
                WorkbenchDraftPlay.View?.Label("第 31 行第 2 段 · 等待确认");
                if (observed == null || observed.resumed) return;
                observed.resumed = true;
                observed.continuationStamp = WorkbenchHandoffText.Stamp(observed.request, 31, 2, story.architect.currentText);
            }
            else return;
            SaveObservation();
        }

        private static bool MatchesLayers(Character_Sprite actor)
        {
            if (expectedLayers?.Length != 3 || actor.layers.Count < 3 || actor.config?.sprites == null) return false;
            for (int i = 0; i < expectedLayers.Length; ++i)
            {
                var layer = actor.layers[i];
                if (layer.layer != i || layer.isTransitioningLayer || !layer.renderer || !layer.renderer.isActiveAndEnabled ||
                    !actor.config.sprites.TryGetValue(expectedLayers[i], out var actual) || !actual ||
                    layer.renderer.overrideSprite != actual) return false;
            }
            return true;
        }

        // The normal Game View owns all input at this point. Observe the live
        // presentation and transform, never infer success from the source cursor.
        internal static void Observe(ConversationManager story, bool ready)
        {
            if (observed == null || observed.line != 71 || sampledFrame == Time.frameCount || observed.invalid) return;
            sampledFrame = Time.frameCount;
            bool oldMove = observed.moving, oldNext = observed.next, oldStable = observed.stable, oldOverlap = observed.overlap;
            bool hadLayers = observed.Layers, hadFade = observed.Fading;
            var actor = CharacterManager.instance.allCharacters.SingleOrDefault(a => a.name == "Yuri");
            var other = CharacterManager.instance.allCharacters.SingleOrDefault(a => a.name == "Asako");
            var fade = other?.root ? other.root.GetComponent<CanvasGroup>() : null;
            if (observed.selected == 73 && !hadLayers && story.conversationProgress >= 72 &&
                actor is Character_Sprite sprite && sprite.root && sprite.isVisable && MatchesLayers(sprite))
                observed.bound = expectedLayers;
            if (observed.selected == 81 && !hadFade && fade && fade.isActiveAndEnabled)
            {
                float alpha = fade.alpha;
                if (story.conversationProgress >= 80 && priorAlpha >= 0 && priorAlpha < alpha && alpha < 1)
                {
                    observed.fadeFrom = priorAlpha;
                    observed.fadeTo = alpha;
                }
                priorAlpha = alpha;
            }
            bool atNext = ready && story.CurrentSegment is DialogueSegmentSource segment && segment.Line == 91 &&
                segment.Segment == 1 && segment.Origin == story.conversation.Origin &&
                segment.Origin.SourceLine(story.conversationProgress) == 91;
            if (atNext && !observed.next)
            {
                observed.next = true;
                observed.continuationStamp = WorkbenchHandoffText.Stamp(observed.request, 91, 1, story.architect.currentText);
                if (actor?.root)
                {
                    observed.arrivalMin = actor.root.anchorMin;
                    observed.movingAtWait = actor.isMoving;
                }
            }
            bool settled = false;
            if (actor?.root && actor.isVisable && (actor.targetPosition - observed.expected).sqrMagnitude < 1e-8f)
            {
                observed.moving |= actor.isMoving;
                observed.overlap |= actor.isMoving && fade && fade.alpha > 0 && fade.alpha < 1;
                var travel = Vector2.one - (actor.root.anchorMax - actor.root.anchorMin);
                if (atNext && observed.moving && !actor.isMoving && Mathf.Abs(travel.x) > .0001f && Mathf.Abs(travel.y) > .0001f)
                {
                    var anchor = actor.root.anchorMin / travel;
                    settled = (anchor - observed.expected).sqrMagnitude < 1e-8f;
                    if (settled)
                    {
                        observed.anchor = anchor;
                        observed.settledMin = actor.root.anchorMin;
                        observed.travel = travel;
                    }
                }
            }
            stableFrames = settled ? stableFrames + 1 : 0;
            observed.stable = stableFrames >= 2;
            if (observed.moving == oldMove && observed.next == oldNext && observed.stable == oldStable &&
                observed.overlap == oldOverlap && hadLayers == observed.Layers && hadFade == observed.Fading) return;
            SaveObservation();
            WorkbenchDraftPlay.View?.Label(observed.next ? observed.stable ? "第 91 行 · 锚点稳定" : "第 91 行 · 待核对锚点" :
                observed.overlap ? "第 76–81 行 · 同时入场" : "已观察移动");
        }

        internal static void EndObservation(Request plan, bool invalid = false)
        {
            if (observed == null) return;
            try
            {
                observed.invalid |= invalid || observed.id != plan.id || WorkbenchGameRoute.Isolation() != null ||
                    WorkbenchGameRoute.Validate(plan, out _) != null || observed.runtime != Revision();
            }
            catch (Exception) { observed.invalid = true; }
            SaveObservation();
            observed = null;
        }

        internal static void Finish()
        {
            if (string.IsNullOrEmpty(SessionState.GetString(Running, ""))) return;
            var ticket = Active;
            try
            {
                var folder = DirectoryName(true);
                string digest = Fingerprint(ticket);
                var request = Read<Ticket>(FileName(folder, ticket.id, "accepted"));
                Require(digest == Fingerprint(request), "试演请求已被修改。");
                string proof = SessionState.GetString(Evidence, "");
#if GOLDFISH_DIRECTOR_ENGLISH
                if (ticket.English) { FinishEnglish(ticket, folder, proof); return; }
#endif
                var receipt = proof.Length == 0 ? new Receipt { id = ticket.id, request = digest } : JsonUtility.FromJson<Receipt>(proof);
                receipt.invalid |= WorkbenchGameRoute.Isolation() != null || WorkbenchDraftPlay.Occupied ||
                    Directory.Exists(WorkbenchDraftPlay.Folder(ticket.id));
                Write(FileName(folder, ticket.id, "result"), receipt);
                Debug.Log($"WORKBENCH_EXCHANGE returned {ticket.id} {receipt.Summary}");
            }
            catch (Exception ex) { Debug.LogWarning("试演回执未写入 · " + ex.Message); }
            finally
            {
                SessionState.EraseString(Running);
                SessionState.EraseString(Evidence);
            }
        }

        internal static bool Ready(Ticket ticket) => File.Exists(FileName(DirectoryName(false), ticket.id, "result"));

        // Compare displayed text with the sender's fresh candidate. An early
        // exit is valid evidence of an interruption, never of a later prompt.
        internal static void CheckPresentations(Ticket ticket, Receipt receipt, string digest, Func<int, int, string> read)
        {
            string Expected(int line, int part) => WorkbenchHandoffText.Stamp(digest, line, part, read(line, part));
            string continuation = null;
            if (receipt.handed)
            {
                Require(receipt.editedPart == ticket.editedPart && (ticket.editedPart == 0 ||
                    ticket.selected == ticket.handoff && ticket.part > 1 && ticket.editedPart > 0 &&
                    ticket.editedPart <= ticket.part && ticket.edits?.Length == 1 && ticket.edits[0]?.line == ticket.selected),
                    "原稿停顿或草稿改动段与当前试演请求不同。");
                Require(receipt.handoffStamp == Expected(ticket.handoff, ticket.part),
                    "接手时显示的对白与所选试演版本不一致。");
                if (receipt.next)
                {
                    Require(ticket.handoff == 71, "入场记录缺少第 71 行接手。");
                    continuation = Expected(91, 1);
                }
                if (receipt.resumed)
                {
                    Require(ticket.handoff == 28 && ticket.selected is 29 or 30, "自动推进记录缺少对应接手。");
                    continuation = Expected(31, 2);
                }
                if (!string.IsNullOrEmpty(receipt.followingText))
                {
                    Require(ticket.handoff == 91, "后续对白缺少第 91 行接手。");
                    continuation = Expected(94, 2);
                }
            }
            else Require(receipt.editedPart == 0 && string.IsNullOrEmpty(receipt.handoffStamp) && !receipt.next && !receipt.resumed &&
                !receipt.Displayed && string.IsNullOrEmpty(receipt.followingText), "接手前已中止，不能沿用演出记录。");
            Require((receipt.continuationStamp ?? "") == (continuation ?? ""), "下一停顿的正文或版本与试演请求不符。");
        }

        internal static Receipt ReadResult(Ticket ticket, WorkbenchScript script, int selection, bool pending)
        {
            Own(ticket);
            Match(ticket, script, selection, pending, false);
            string folder = DirectoryName(false);
            string result = FileName(folder, ticket.id, "result");
            Require(File.Exists(result), "尚未收到回执。请在独立编辑器确认试演，结束运行后再核对。");
            var receipt = Read<Receipt>(result);
            string digest = Fingerprint(ticket);
            Require(receipt.id == ticket.id && receipt.request == digest &&
                Fingerprint(Read<Ticket>(FileName(folder, ticket.id, "accepted"))) == digest,
                "试演回执不属于当前请求。");
            Require(!receipt.invalid, receipt.Summary);
            Require(receipt.handed && !string.IsNullOrEmpty(ticket.layout) ?
                receipt.layoutPainted != receipt.layoutFallback : !receipt.layoutPainted && !receipt.layoutFallback,
                "本句布局与接手记录不一致。");
            CheckPresentations(ticket, receipt, digest, (line, part) =>
                WorkbenchHandoffText.Terminal(script.Beats[line - 1].Parsed?.dialoguesData, part));
            if (ticket.selected == 91 && receipt.handed)
            {
                Require(WorkbenchGameRoute.Selection(script, selection, pending, out var arrival) == null &&
                    arrival.AtArrival && receipt.arrivalText == Hash(Utf8.GetBytes(arrival.arrival)) &&
                    (string.IsNullOrEmpty(receipt.followingText) || receipt.followingText == Hash(Utf8.GetBytes(arrival.following))) &&
                    !receipt.stable && !receipt.next && !receipt.moving && !receipt.overlap,
                    "入场对白、下一停顿或试演范围与当前草稿不符。");
            }
            else Require(string.IsNullOrEmpty(receipt.arrivalText) && string.IsNullOrEmpty(receipt.followingText),
                "入场记录与请求的目标行不符。");
            if (receipt.Displayed || receipt.resumed)
                Require(receipt.handed && WorkbenchGameRoute.WatchesNext(ticket.handoff, ticket.selected) &&
                    (!receipt.Displayed || receipt.automaticText ==
                         Hash(Utf8.GetBytes(script.Beats[29].Parsed.dialoguesData.segments.Single().dialogues))),
                    "自动推进时显示的对白或停顿与当前试演请求不同。");
            if (receipt.handed)
            {
                Require(receipt.activeKey == WorkbenchDraftPlay.Resource(ticket.id) && receipt.version == ticket.candidate &&
                    receipt.runtime == ticket.runtime && receipt.dependencies == ticket.dependencies && receipt.readers == ticket.readers &&
                    receipt.locale == ticket.locale && receipt.selected == ticket.selected &&
                    receipt.line == ticket.handoff && receipt.part == ticket.part &&
                    Guid.TryParseExact(receipt.playerModule, "N", out var game) && game != Guid.Empty &&
                    Guid.TryParseExact(receipt.editorModule, "N", out var editor) && editor != Guid.Empty,
                    "实际执行版本、入口或依赖与请求不同。");
                if (receipt.line == 71)
                {
                    if (receipt.bound is { Length: > 0 })
                        Require(ticket.selected == 73 && receipt.Layers && receipt.bound.SequenceEqual(
                            script.Beats[72].Cues.OrderBy(c => c.Layer).Select(c => c.Key)), "立绘图层记录与当前剧本不符。");
                    if (receipt.fadeFrom != 0 || receipt.fadeTo != 0)
                        Require(ticket.selected == 81 && receipt.Fading, "淡入记录与所选演出不符。");
                    var target = script.Beats[75].Cues.Single().Position;
                    Require(target == receipt.expected && (!receipt.stable || (receipt.next && receipt.moving &&
                        Mathf.Abs(receipt.travel.x) > .0001f && Mathf.Abs(receipt.travel.y) > .0001f &&
                        (receipt.anchor - target).sqrMagnitude < 1e-8f &&
                        (receipt.settledMin / receipt.travel - target).sqrMagnitude < 1e-8f)) &&
                        (!receipt.overlap || receipt.moving),
                        "第 76 行目标与实测记录不符。");
                }
            }
            return receipt;
        }
    }
}
