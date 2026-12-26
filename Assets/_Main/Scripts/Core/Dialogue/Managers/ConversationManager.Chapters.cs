#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using COMMANDS;
using UnityEngine;
using Wait = DIALOGUE.StoryRunner.Wait;

namespace DIALOGUE
{
    public partial class ConversationManager
    {
        private readonly List<(StoryRunner.Step Owner, CoroutineWrapper Handle)> chapterHandles = new();

#if UNITY_EDITOR
        private Coroutine StartChapterTrial(StoryRunner runner, Conversation source)
        {
            CommandManager.instance.EnableOperationOwnership();
            if (runner.Current?.Terminal == true)
            {
                Debug.LogWarning("章节试验已结束，请返回主菜单重新开始。");
                return null;
            }
            if (runner.Started) StopTrial(runner);
            ClearSegmentSource();
            PrepareChapter(runner, source);
            if (runner.Diagnostic != null)
            {
                Debug.LogWarning(runner.Diagnostic);
                return null;
            }
            trialProcess = dialogueSystem.StartCoroutine(PresentTrial(runner));
            return trialProcess;
        }

#endif

        // Only the reviewed command windows and disposable QA resources can run here.
        private static int ChapterWindow(Conversation source)
        {
            var origin = source.Origin;
#if UNITY_EDITOR
            if (origin == null) return !source.HasOriginRecord && source.Count <= 16 && source.file == "" ? source.Count : 0;
#else
            if (origin == null) return 0;
#endif
            if (origin.Parent != null) return 0;
            string key = origin.ResourceKey;
            if (key.StartsWith("Dialogue Files/P5QA_", StringComparison.Ordinal)) return Math.Min(64, source.Count);
            return (key, origin.Version) switch
            {
                ("Dialogue Files/Yuri event DEMO", "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B") => 3,
                ("Dialogue Files/Yuri event DEMO_eng", "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13") => 3,
                ("Dialogue Files/Tsumugi Dream DEMO", "1948C1B71EC8D04CAD91618B0987B3E9620DB5E839B89ED1BE64BD28C13F547A") => 5,
                ("Dialogue Files/Tsumugi Dream DEMO_eng", "37F92DD797DE7A3B05807E4390A8B234B6CD3FEE5E4D4F2A7C7C8E549D42A7FF") => 5,
                _ => 0
            };
        }

#if UNITY_EDITOR
        private static bool Supported(CommandProjection call, bool authored)
        {
            if (call.Definition == null) return false;
            if (authored && call.Name == "SetLayerMedia")
                return call.Issues == CommandIssue.UnusedFlag && call.UnusedFlags.Count == 1 &&
                    call.UnusedFlags[0].Text == "-s" && call.Values.Any(v => v.Field.Name == "speed" &&
                    !v.Supplied && Equals(v.Value, 1f));
            if (call.Name == "wait") return call.Issues == CommandIssue.None && call.Tokens.Count == 1;
            if (authored) return call.Name == "autohighlight" && call.Issues == CommandIssue.None;
            if (call.Name == "Load")
                return call.Issues == CommandIssue.None && call.Tokens.Count > 0 &&
                    (call.Tokens[0].Text == "Tsumugi Dream DEMO" || call.Tokens[0].Text.StartsWith("P5QA_", StringComparison.Ordinal));
            if (call.Name == "p5qa.watch") return call.Issues == CommandIssue.None && call.Tokens.Count == 0;
            return (call.Name == "p5seq.hold" || call.Name == "p5seq.mark" || call.Name == "p5ops.probe") &&
                call.Issues == CommandIssue.Unsupported && call.Tokens.Count == 1;
        }

        private static void PrepareChapter(StoryRunner runner, Conversation source)
        {
            string key = source?.Origin?.ResourceKey ?? "Say";
            int length = source == null ? 0 : ChapterWindow(source);
            bool authored = key != "Say" && !key.StartsWith("Dialogue Files/P5QA_", StringComparison.Ordinal);
            if (length == 0 || length > source.Count || source.GetProgress() != 0 || (!authored && length != source.Count))
            {
                runner.RejectIncoming(source, 1, "此章节来源或版本未通过试验验证。");
                return;
            }
            var window = new DialogueLine[length];
            var catalog = CommandManager.instance.Contracts;
            for (int index = 0; index < length; index++)
            {
                string raw = source.GetLines()[index];
                var calls = catalog.Project(key, index + 1, raw);
                foreach (var call in calls)
                {
                    if (Supported(call, authored)) continue;
                    runner.RejectIncoming(source, index + 1, $"不支持第 {call.Column} 列的指令 {call.Name}（{call.Issues}）。");
                    return;
                }
                var line = window[index] = DialogueParser.Parse(raw);
                if (line.hasComands == line.hasDialogue || (line.hasComands && line.commandData.commands.Count != calls.Count) ||
                    (line.hasDialogue && (!authored && line.speakerData?.charName != "narrator" ||
                    line.dialoguesData.segments.Count != 1)))
                {
                    runner.RejectIncoming(source, index + 1, "仅支持已核实的章节指令或单段对白。");
                    return;
                }
            }
            if (!runner.ActivateChapter(source, window)) runner.RejectIncoming(source, 1, "章节切换已失效。");
        }

#endif

        private void CancelChapterOperations()
        {
            CommandManager.instance?.CancelOperations();
            chapterHandles.Clear();
            ClearSegmentSource();
        }

        private void PollOperations(StoryRunner runner)
        {
            for (int i = chapterHandles.Count - 1; i >= 0; i--)
            {
                var (owner, handle) = chapterHandles[i];
                if (!handle.isDone) continue;
                chapterHandles.RemoveAt(i);
                runner.EndOperation(owner, handle.OperationId, handle.Result, handle.Failure);
            }
        }

        private void FinishBackground(StoryRunner runner)
        {
            foreach (var (_, handle) in chapterHandles.ToArray())
                if (!handle.isDone) CommandManager.instance.EndOperation(handle.OperationId, true);
            PollOperations(runner);
        }

        private IEnumerator RunChapterCommands(StoryRunner runner, StoryRunner.Step step, DialogueLine line)
        {
            foreach (var command in line.commandData.commands)
            {
                if (runner.Current != step) yield break;
                if (Route == runner && line.commandData.commands.Count == 1 && !command.waitForCompletionm &&
                    command.arguments.Length == 0 && KnownRejection(runner.Chapter, step.Instruction + 1, command.name))
                {
                    Debug.LogWarning($"{runner.Origin.ResourceKey}:{step.Instruction + 1}：沿用旧版行为，未执行 {command.name}。");
                    if (!runner.FinishUnavailable(step))
                        runner.Reject(step, "无效指令已过期。");
                    yield break;
                }
                if (command.name == "SetLayerMedia" && (command.arguments.Length < 2 ||
                    GraphicPanelManager.instance?.GetPanel(command.arguments[0]) == null ||
                    Resources.Load<Texture>(FilePaths.resources_backgroundImages + command.arguments[1]) == null))
                {
                    runner.Reject(step, "过场图层或图片缺失。");
                    yield break;
                }
                bool wait = command.waitForCompletionm || command.name == "wait";
                var handle = CommandManager.instance.Execute(command.name, command.arguments);
                // A successful replacement Load retires this step synchronously inside its handler.
                if (runner.Current != step) yield break;
                if (handle == null || !runner.StartOperation(step, handle.OperationId, wait))
                {
                    runner.Reject(step, $"指令未能启动 {command.name}。");
                    yield break;
                }
                if (wait && Route == runner) waitingCommand = handle;
                chapterHandles.Add((step, handle));
                PollOperations(runner);
                while (runner.Current == step && runner.WaitingOperation != Guid.Empty)
                {
                    yield return null;
                    PollOperations(runner);
                }
                if (wait && Route == runner) waitingCommand = null;
            }
            if (runner.Current == step && !runner.FinishCommands(step))
                runner.Reject(step, "指令完成记录与当前行不一致。");
        }
    }
}
#endif
