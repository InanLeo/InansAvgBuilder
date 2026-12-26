#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
using System;
using System.Collections;
using System.Linq;
using COMMANDS;
using UnityEngine;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;

namespace DIALOGUE
{
    public partial class ConversationManager
    {
        private static StoryRunner Route => VNManager.Session.Route;

        // Player compilation needs a dedicated define. Only a batch isolation build can
        // opt in, and only at a new game. Restored files always follow their original reader.
        internal static bool YuriRouteRequested()
        {
            if (!Application.isBatchMode || Application.companyName != "P0Isolation") return false;
#if UNITY_EDITOR
            if (!Application.productName.StartsWith("GoldfishP6a", StringComparison.Ordinal)) return false;
#else
            if (!Application.productName.StartsWith("GoldfishP8", StringComparison.Ordinal)) return false;
#endif
            return Environment.GetCommandLineArgs().Contains("-goldfishYuriRoute");
        }

        private Coroutine StartYuriRoute(StoryRunner runner, Conversation source)
        {
            if (runner.Started || process != null || !conversationQueue.isEmpty())
            {
                Debug.LogWarning("章节正在运行，无法替换当前进度。");
                return null;
            }
            ClearSegmentSource();
            userPrompt = revealRequested = false;
            PromptStartedAt = Time.realtimeSinceStartupAsDouble;
            if (!PrepareYuriRoute(runner, source))
            {
                Debug.LogWarning(runner.Diagnostic);
                return null;
            }
            CommandManager.instance.EnableOperationOwnership();
            return process = dialogueSystem.StartCoroutine(RunYuriRoute(runner));
        }

        private static bool PrepareYuriRoute(StoryRunner runner, Conversation source)
        {
            int row = 1;
            try
            {
                bool first = runner.Chapter == null;
                string key = first ? "Dialogue Files/Yuri event DEMO" : "Dialogue Files/Tsumugi Dream DEMO";
                var origin = source?.Origin;
                if (origin == null || source.GetProgress() != 0 || origin.Parent != null ||
                    (origin.Locale != "en" && origin.Locale != "zh-Hans") ||
                    origin.ResourceKey != key + (origin.Locale == "en" ? "_eng" : "") ||
                    ChapterWindow(source) != (first ? 3 : 5) || (!first && runner.Origin.Locale != origin.Locale))
                    throw new InvalidOperationException("章节或语言版本未经验证。");

                // Use the raw legacy parser and registry for these immutable editions. No
                // projection may supply a guessed receiver, argument, translation or default.
                var catalog = CommandManager.instance.Contracts;
                int length = first ? source.Count : 5;
                var parsed = new DialogueLine[length];
                int speech = 0, segments = 0, commands = 0;
                for (int index = 0; index < length; index++)
                {
                    row = index + 1;
                    string raw = source.GetLines()[index];
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var line = parsed[index] = DialogueParser.Parse(raw);
                    var calls = catalog.Project(origin.ResourceKey, row, raw);
                    if (line.hasDialogue == line.hasComands || (line.commandData?.commands.Count ?? 0) != calls.Count)
                        throw new InvalidOperationException("行结构与已核实的脚本不符。");
                    if (line.hasDialogue)
                    {
                        speech++;
                        segments += line.dialoguesData.segments.Count;
                    }
                    foreach (var call in calls)
                    {
                        var command = line.commandData.commands[call.Ordinal - 1];
                        const CommandIssue legacyFlags = CommandIssue.ReceiverUnverified | CommandIssue.TargetsUnverified |
                            CommandIssue.UnusedFlag | CommandIssue.DiscardedTerminator | CommandIssue.EmptyTargets;
                        if (call.Definition == null || (call.Issues & ~legacyFlags) != 0 ||
                            call.Name != command.name || call.ExplicitWait != command.waitForCompletionm ||
                            !command.arguments.SequenceEqual(call.Tokens.Select(t => t.Text)))
                            throw new InvalidOperationException($"未验证的指令 {call.Name}（{call.Issues}）。");
                        commands++;
                    }
                }
                if (first ? speech != 172 || segments != 279 || commands != (origin.Locale == "en" ? 200 : 199)
                          : speech != 2 || segments != 2 || commands != 3)
                    throw new InvalidOperationException("章节内的对白或指令数量不符。");
                return runner.ActivateChapter(source, parsed);
            }
            catch (Exception error)
            {
                runner.RejectIncoming(source, row, "章节验证失败。 " + error.Message);
                return false;
            }
        }

        private IEnumerator RunYuriRoute(StoryRunner runner)
        {
            while (Route == runner && !runner.Current.Terminal)
            {
                var step = runner.Current;
                if (step.Reason == Wait.Transition)
                {
                    CancelChapterOperations();
                    if (!PrepareYuriRoute(runner, runner.Incoming)) break;
                    continue;
                }
                if (runner.Chapter.Origin != runner.Origin || runner.Chapter.GetProgress() != step.Instruction)
                {
                    runner.Reject(step, "章节来源已变化。");
                    break;
                }
                var line = runner.Line;
                if (step.Reason == Wait.Commands)
                {
                    yield return RunChapterCommands(runner, step, line);
                    yield return null;
                }
                else
                {
                    yield return Line_RunDialogue(runner.Chapter, line);
                    if (Route != runner || runner.Current.Terminal) break;
                    var prompt = runner.Current;
                    if (prompt.Reason != Wait.Confirm || prompt.Instruction != step.Instruction)
                    {
                        runner.Reject(prompt, "对白尚未到达确认点。");
                        break;
                    }
                    yield return WaitForUserInput();
                    FinishBackground(runner);
                    if (Route != runner || runner.Current != prompt) break;
                    dialogueSystem.OnSystemPrompt_Clear();
                    if (runner.Confirm(prompt, Time.frameCount) != StoryRunner.Input.Advance)
                        runner.Reject(prompt, "当前确认请求已失效。");
                }
                ClearSegmentSource();
            }
            CancelChapterOperations();
            if (runner.Diagnostic != null) Debug.LogWarning(runner.Diagnostic);
            else if (runner.Current.Reason == Wait.Finished)
                Debug.Log("章节试验已在 Tsumugi 第二段对白后停止。");
            process = null;
        }

        // The shared presenter renders the exact segment selected by the runner.
        // Its local loop index checks order and never writes the conversation cursor.
        private static bool AcceptSignal(StoryRunner owner, StoryRunner.Step signal, int index, int part)
        {
            if (owner != Route || signal != owner.Current) return false;
            if (signal.Reason == Wait.Pause) owner.Complete(signal);
            else if (signal.Reason == Wait.Confirm) owner.Confirm(signal, Time.frameCount);
            var current = owner.Current;
            if (current.Reason == Wait.Reveal && current.Instruction == index && current.SegmentOffset == part)
                return true;
            owner.Reject(current, "分段顺序与当前进度不符。");
            return false;
        }
    }
}
#endif
