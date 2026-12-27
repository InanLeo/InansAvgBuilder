#if GOLDFISH_DIRECTOR_ENGLISH
using System;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using VISUALNOVEL;
using System.Linq;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // Only Core owns the session and the menu start. Director fences input
    // through the first admitted presentation, then observes without another prompt.
    internal static partial class WorkbenchGameRoute
    {
        private static DirectorRehearsal englishLease;
        private static WorkbenchEnglishCandidate confirmedEnglish;
        private static bool handedEnglish, arrivedEnglish, finishedEnglish;
        private static double nextObservation, settleUntil;

        internal static void StartEnglish(WorkbenchExchange.Ticket item, byte[] bytes)
        {
            Require(!Busy && !WorkbenchDraftPlay.Occupied && Isolation() == null && WorkbenchExchange.IsReceiver,
                "英文试演须使用空闲的独立接收工程。");
            var menu = CheckMenu();
            var plan = new Request
            {
                id = item.id, key = item.source, locale = item.locale, importVersion = item.candidate,
                sourceVersion = item.sourceVersion, mapVersion = item.manifest, dependencies = item.dependencies,
                readers = item.readers, runtime = item.runtime, modules = LoadedModules,
                selected = item.selected, line = item.handoff, segment = item.part
            };
            WorkbenchDraftPlay.ImportEnglish(plan, bytes);
            Launch(plan, menu);
        }

        private static void EnterEnglish()
        {
            Require(Isolation() == null && WorkbenchExchange.IsReceiver && WorkbenchDraftPlay.Occupied &&
                target.modules == LoadedModules && target.line > 0 && target.segment == 1,
                "编译模块、接手目标或隔离环境已改变。");
            englishLease = null;
            confirmedEnglish = null;
            handedEnglish = arrivedEnglish = finishedEnglish = false;
            nextObservation = 0;
        }

        private static DialogueSourceEdition Reconfirm()
        {
            try
            {
                Require(target != null && CurrentRequest == target.id && target.modules == LoadedModules &&
                    Isolation() == null && WorkbenchDraftPlay.Occupied, "试演已结束或隔离环境已改变。");
                var current = WorkbenchExchange.ReconfirmEnglish(target);
                // Preserve the in-process grant only when the reconstructed request is identical.
                if (confirmedEnglish != null)
                    Require(WorkbenchExchange.Fingerprint(current.Request) == WorkbenchExchange.Fingerprint(confirmedEnglish.Request),
                        "试演期间章节请求已改变。");
                confirmedEnglish ??= current;
                return current.Edition;
            }
            catch
            {
                WorkbenchExchange.InvalidateEnglish();
                throw;
            }
        }

        private static void TickEnglish()
        {
            if (!started)
            {
                Require(SceneManager.GetActiveScene().path == Menu, "英文试演未从核验的主菜单启动。");
                if (!MainMenu.instance || !LocalizationSettings.InitializationOperation.IsDone) return;
                var language = LocalizationSettings.AvailableLocales.Locales.SingleOrDefault(l => l.Identifier.Code == "en");
                Require(language != null, "缺少唯一英文语言包。");
                LocalizationSettings.SelectedLocale = language;
#if GOLDFISH_DIRECTOR_CHAPTER
                Reconfirm();
                if (confirmedEnglish.Request.Continuous)
                    englishLease = DirectorRehearsal.PrepareEntry(target.id, confirmedEnglish.Plan("continuous"), Reconfirm);
                else if (confirmedEnglish.Route != null)
                    englishLease = DirectorRehearsal.Start(target.id, confirmedEnglish.Route, Reconfirm);
                else
#endif
                    englishLease = DirectorRehearsal.Start(target.id, target.selected, Reconfirm);
                started = true;
                Report($"英文候选 · 从主菜单回放至第 {target.line} 行。");
                return;
            }

            Require(englishLease != null && englishLease.Active && englishLease.RequestId == target.id &&
                englishLease.StopLine == target.selected && englishLease.Source.ExecutionVersion == target.readers &&
                LocalizationSettings.SelectedLocale?.Identifier.Code == "en" &&
                WorkbenchExchange.InTime(confirmedEnglish.Request), "英文试演的请求、会话或语言已变化。");
            if (finishedEnglish) return;
            var game = DialogueSystem.instance;
            var story = game ? game.conversationManager : null;
            if (story?.conversation == null)
            {
                Require(!loaded, "到达英文目标前会话已结束。");
                return;
            }
#if GOLDFISH_DIRECTOR_CHAPTER
            if (confirmedEnglish.Request.Continuous)
            {
                TickApproach(game, story);
                return;
            }
#endif
            var origin = story.conversation.Origin;
            owner ??= story.conversation;
            Require(owner == story.conversation && origin != null && origin.Parent == null &&
                origin.Branch == DialogueOrigin.Route.Root && origin.ResourceKey == English && origin.Locale == "en" &&
                origin.Version == target.importVersion && origin.ExecutionVersion == target.readers &&
                !story.isOnLogicalLine && confirmedEnglish.Text.SameLines(owner.GetLines()),
                "英文根会话、分支或实际正文不符。");
            loaded = true;
            if (handedEnglish)
            {
                ObserveEnglishArrival(game, story);
                return;
            }

            input ??= new WorkbenchInputFence();
            Require(input.Owned, "英文试演确认输入已被其他界面接管。");
            if (input.Held)
            {
                Require(story.CurrentSegment?.Line == target.line, "请松开确认键后重试。");
                if (!waitingRelease) Report("请先松开确认键，稍后在游戏视图重新确认。");
                waitingRelease = true;
                return;
            }
            if (waitingRelease) { waitingRelease = false; return; }
            if (game.autoReader.isOn)
            {
                Require(previousLine == 28 && story.conversationProgress is 28 or 29, "英文开场出现计划外自动推进。");
                return;
            }
            if (!Presented(game, story)) return;
            if (story.CurrentSegment is not DialogueSegmentSource segment || segment.Origin != origin ||
                origin.SourceLine(story.conversationProgress) != segment.Line || segment.Line > target.line)
                throw new InvalidOperationException("英文停顿不属于已核对的开场路线。");
            if (segment.Line == previousLine && segment.Segment == previousPart) return;
            string actual = story.architect.currentText;
            Require(story.PendingSegment == null && story.architect.tmpro.text == actual &&
                confirmedEnglish.Text.Follows(previousLine, previousPart, segment.Line, segment.Segment, actual),
                $"英文第 {segment.Line} 行的正文、顺序或段落不符。");

            if (segment.Line == target.line)
            {
                HandoffEnglish(game, story, actual);
                return;
            }

            Require(input.Owned && !input.Held && owner == story.conversation && Equals(story.CurrentSegment, segment) &&
                Presented(game, story), "英文回放的输入所有权或停顿已变化。");
            previousLine = segment.Line;
            previousPart = segment.Segment;
            ++Prompts;
            game.OnSystemPrompt_next();
        }

        private static void HandoffEnglish(DialogueSystem game, ConversationManager story, string actual)
        {
            int presentation;
#if GOLDFISH_DIRECTOR_CHAPTER
            if (confirmedEnglish.Route != null)
            {
                var route = confirmedEnglish.Route;
                if (!englishLease.TryObserve(route.Handoff, out var first)) return;
                Require(input.Owned && !input.Held && Presented(game, story) && story.architect.currentText == actual,
                    "选句接手期间输入或对白已变化。");
                WorkbenchExchange.RecordField(confirmedEnglish, first, actual, true);
                presentation = first.Presentation;
            }
            else
#endif
            {
                if (!englishLease.TryObserve(71, out var seen)) return;
                Require(input.Owned && !input.Held && Presented(game, story) && story.architect.currentText == actual,
                    "接手期间输入或对白已变化。");
                WorkbenchExchange.ObserveEnglish(confirmedEnglish, seen, 71, actual);
                presentation = seen.Presentation;
            }
            handedEnglish = true;
            input.Dispose();
            input = null;
            finishedEnglish = target.selected == target.line;
            SessionState.SetBool(Token + "Reached", finishedEnglish);
            Report(finishedEnglish ? $"已在英文第 {target.line} 行接手。退出运行后核对回执。" :
                $"英文第 {target.line} 行已接手 · 请在游戏视图确认一次并等待第 {target.selected} 行。");
            Debug.Log($"DIRECTOR_ENGLISH_{target.line} id={target.id} presentation={presentation} prompts={Prompts} execution={target.readers}");
            deadline = EditorApplication.timeSinceStartup + (finishedEnglish ? 1200 : 180);
        }

#if GOLDFISH_DIRECTOR_CHAPTER
        // Core checks every predecessor and owns the fence at the landing.
        // Never project a later admission from source rows or a saved receipt.
        private static void TickApproach(DialogueSystem game, ConversationManager story)
        {
            var current = story.conversation;
            var origin = current.Origin;
            if (confirmedEnglish.Route != null)
            {
                Require(current == owner && origin?.ResourceKey == target.key && origin.Locale == "en" &&
                    origin.Version == target.importVersion && origin.ExecutionVersion == target.readers,
                    "跨章入口的来源或执行版本已变化。");
                if (handedEnglish)
                {
                    ObserveEnglishArrival(game, story);
                    return;
                }
            }
            input ??= new WorkbenchInputFence();
            Require(input.Owned, "跨章试演已失去确认输入。");
            int line = story.conversationProgress + 1;
            bool atHandoff = origin?.ResourceKey == target.key && line == target.line;
            if (input.Held)
            {
                if (!waitingRelease) Report("请松开确认键，跨章试演已暂停。");
                waitingRelease = true;
                return;
            }
            if (waitingRelease) { waitingRelease = false; return; }
            if (!atHandoff && story.architect.isBuilding) story.architect.ForceComplete();
            if (story.architect.isBuilding || !(bool)CanAdvance.GetValue(story) || !(bool)Visible.GetValue(game)) return;
            Require(origin != null && origin.Parent == null && origin.Locale == "en" &&
                origin.Branch == DialogueOrigin.Route.Root && !story.isOnLogicalLine,
                "试演前章进入了未经核准的分支或语言。");

            if (owner != current)
            {
                owner = current;
                previousLine = previousPart = -1;
                Report($"跨章回放 · {origin.ResourceKey} · 请保持焦点，等待接手。");
                Debug.Log($"DIRECTOR_APPROACH id={target.id} key={origin.ResourceKey} line={line}");
            }
            if (confirmedEnglish.Route == null)
            {
                if (englishLease.TryEntry(out string entry, out string reason))
                {
                    var verified = Reconfirm();
                    if (!DirectorRehearsal.TryAdmit(verified, confirmedEnglish.Plan(entry), out var grant, out reason))
                        throw new InvalidOperationException("当前场景未通过跨章核验 · " + reason);
                    confirmedEnglish.CheckLanding(grant, entry);
                    Require(ReferenceEquals(englishLease, DirectorRehearsal.Start(target.id, grant, Reconfirm)),
                        "跨章入口未沿用当前试演会话。");
                    WorkbenchExchange.RecordLanding(confirmedEnglish);
                    loaded = true;
                    Debug.Log($"DIRECTOR_LANDING id={target.id} entry={entry} route={grant.RouteVersion} line={line}");
                    Report($"已核验跨章入口 · 正在前往英文第 {target.line} 行。");
                }
                else if (reason == "route-entry-busy") return;
                else if (reason != "route-approaching")
                    throw new InvalidOperationException("跨章试演入口已失效 · " + reason);
            }

            if (origin.ResourceKey == target.key)
            {
                Require(line <= target.line, "已越过目标停顿，试演未能接手。");
                if (atHandoff)
                {
                    Require(confirmedEnglish.Route != null, "接手前未取得入口许可。");
                    if (Presented(game, story)) HandoffEnglish(game, story, story.architect.currentText);
                    return;
                }
            }

            int part = story.CurrentSegment?.Segment ?? 0;
            if (previousLine == line && previousPart == part) return;
            Require(input.Owned && !input.Held && current == story.conversation && line == story.conversationProgress + 1 &&
                !story.architect.isBuilding && (bool)CanAdvance.GetValue(story), "跨章试演的停顿或输入已改变。");
            previousLine = line;
            previousPart = part;
            deadline = EditorApplication.timeSinceStartup + 45;
            ++Prompts;
            game.OnSystemPrompt_next();
        }
#endif

        private static void ObserveEnglishArrival(DialogueSystem game, ConversationManager story)
        {
#if GOLDFISH_DIRECTOR_CHAPTER
            if (confirmedEnglish.Route != null)
            {
                var route = confirmedEnglish.Route;
                Require(input == null && route.Next.HasValue && route.NextLine == target.selected &&
                    story.conversationProgress < route.NextLine, "已越过目标或选句入口失效。");
                if (story.conversationProgress != route.NextLine - 1 || !Presented(game, story) ||
                    !englishLease.TryObserve(route.Next.Value, out var next)) return;
                WorkbenchExchange.RecordField(confirmedEnglish, next, story.architect.currentText, false);
                arrivedEnglish = finishedEnglish = true;
                SessionState.SetBool(Token + "Reached", true);
                Report($"已到达英文第 {route.NextLine} 行。仅核对对白。退出运行后核对回执。");
                deadline = EditorApplication.timeSinceStartup + 1200;
                return;
            }
#endif
            Require(target.selected == 91 && input == null, "英文接手状态已改变。");
            if (story.conversationProgress > 90 || arrivedEnglish && EditorApplication.timeSinceStartup >= settleUntil)
            {
                Require(arrivedEnglish, "已越过目标，未核验第 91 行的完整等待。");
                finishedEnglish = true;
                Report("第 91 行已到达，观察结束时未确认角色到位。");
                return;
            }
            if (story.conversationProgress != 90 || !Presented(game, story) ||
                EditorApplication.timeSinceStartup < nextObservation) return;
            nextObservation = EditorApplication.timeSinceStartup + .15;
            if (!englishLease.TryObserve(91, out var seen)) return;
            WorkbenchExchange.ObserveEnglish(confirmedEnglish, seen, 91, story.architect.currentText);
            if (!arrivedEnglish || seen.MovementSettled)
            {
                Debug.Log($"DIRECTOR_ENGLISH_91 id={target.id} presentation={seen.Presentation} fresh={seen.FreshConfirmation} waited={seen.WaitCompleted} settled={seen.MovementSettled}");
                Report(seen.MovementSettled ? "英文第 91 行已到达，侑里位置已稳定。退出运行后核对回执。" :
                    "英文第 91 行已到达，尚未确认侑里位置稳定。");
            }
            if (!arrivedEnglish)
            {
                settleUntil = EditorApplication.timeSinceStartup + 15;
                deadline = EditorApplication.timeSinceStartup + 1200;
            }
            arrivedEnglish = true;
            finishedEnglish = seen.MovementSettled;
            SessionState.SetBool(Token + "Reached", true);
        }
    }
}
#endif
