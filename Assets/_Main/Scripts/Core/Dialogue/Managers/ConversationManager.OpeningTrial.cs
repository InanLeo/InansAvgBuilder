#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using COMMANDS;
using UnityEngine;
using VISUALNOVEL;
using Signal = DIALOGUE.DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal;
using Wait = DIALOGUE.StoryRunner.Wait;

namespace DIALOGUE
{
    // Editor-only bridge. The legacy queue, coroutine and reader stay idle for this entire session.
    public partial class ConversationManager
    {
        private static StoryRunner Trial => VNManager.Session.Trial;
        private StoryRunner.Step presented;
        private Coroutine trialProcess;
        private ChoicePanel.ChoicePanelDecision pendingChoice;
        private InputPanel.TrialRequest pendingText;

        // P5a accepts exactly the reviewed eight-row opening. Pin the editions independently of
        // future read-map additions. No other source can reach a command handler from this bridge.
        internal static bool VerifiedYuri(Conversation source)
        {
            const string key = "Dialogue Files/Yuri event DEMO";
            var origin = source?.Origin;
            return origin != null && origin.Parent == null && source.Count >= 8 && source.GetProgress() == 0 &&
                ((origin.Locale == "zh-Hans" && origin.ResourceKey == key &&
                  origin.Version == "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B") ||
                 (origin.Locale == "en" && origin.ResourceKey == key + "_eng" &&
                  origin.Version == "BD9E24617D0C9ACF596167336F37402C0330AC67C86DC2E62BFF8DF50ECDBB13"));
        }

        internal static void PrepareOpening(StoryRunner runner, Conversation source, CommandCatalog catalog)
        {
            var origin = source?.Origin;
            if (!VerifiedYuri(source))
            {
                runner.Reject(origin?.ResourceKey ?? "未知来源", (source?.GetProgress() ?? 0) + 1,
                    "仅支持已核实版本的 Yuri 开场，请返回主菜单重新开始。");
                return;
            }

            var lines = new DialogueLine[8];
            for (int i = 0; i < lines.Length; i++)
            {
                string raw = source.GetLines()[i];
                var calls = catalog.Project(origin.ResourceKey, i + 1, raw);
                foreach (var call in calls)
                {
                    // The two approved shots retain the legacy default speed. Never reinterpret -s.
                    bool shot = (i == 1 || i == 4) && call.Name == "SetLayerMedia" &&
                        call.Issues == CommandIssue.UnusedFlag && call.UnusedFlags.Count == 1 &&
                        call.UnusedFlags[0].Text == "-s" &&
                        call.Values.Any(v => v.Field.Name == "speed" && !v.Supplied && Equals(v.Value, 1f));
                    if (!shot && !(call.Issues == CommandIssue.None &&
                        (call.Name == "wait" || call.Name == "autohighlight")))
                    {
                        runner.Reject(origin.ResourceKey, i + 1, $"无法执行第 {call.Column} 列的指令 {call.Name}。");
                        return;
                    }
                }
                var line = lines[i] = DialogueParser.Parse(raw);
                if (line.hasDialogue == line.hasComands || (line.hasComands && calls.Count != line.commandData.commands.Count) ||
                    (i == 7 && (!line.hasDialogue || line.dialoguesData.segments.Count != 2 ||
                     line.dialoguesData.segments[1].startSignal != Signal.WA ||
                     line.dialoguesData.segments[1].signalDelay != 0.5f)))
                {
                    runner.Reject(origin.ResourceKey, i + 1, "对白解析结果与已核实的开场不符。");
                    return;
                }
            }
            runner.Begin(lines, origin);
        }

        private Coroutine StartTrial(StoryRunner runner, Conversation source)
        {
            if (runner.ChapterTrial) return StartChapterTrial(runner, source);
            if (runner.Started)
            {
                Debug.LogWarning("试验会话不允许替换对白，请返回主菜单重新开始。");
                return null;
            }
            if (runner.VideoTrial)
                runner.BeginVideo(source);
            else if (runner.ActorTrial)
                runner.BeginActors(source, CommandManager.instance.Contracts);
            else if (runner.InputSource != null)
                runner.BeginTextInput(source);
            else if (runner.FlowerTrial)
                runner.BeginFlowers(source);
            else
                PrepareOpening(runner, source, CommandManager.instance.Contracts);
            if (runner.MediaTrial && !runner.FlowerTrial && runner.Diagnostic == null)
                runner.PrepareMedia(source, CommandManager.instance.Contracts);
            if (!runner.VideoTrial && !runner.ActorTrial && runner.InputSource == null && !runner.FlowerTrial && runner.Diagnostic == null)
            {
                // Both image calls use the Cinematic panel. Check the actual dependencies before row one.
                if (GraphicPanelManager.instance?.GetPanel("Cinematic") == null ||
                    Resources.Load<Texture>(FilePaths.resources_backgroundImages + "Shot19") == null)
                    runner.Reject(runner.Origin.ResourceKey, 2, "找不到 Cinematic 图层面板或 Shot19 图片。");
                else if (Resources.Load<Texture>(FilePaths.resources_backgroundImages + "Shot20") == null)
                    runner.Reject(runner.Origin.ResourceKey, 5, "找不到 Shot20 图片。");
            }
            if (runner.Diagnostic != null)
            {
                Debug.LogWarning(runner.Diagnostic);
                return null;
            }
            trialProcess = dialogueSystem.StartCoroutine(PresentTrial(runner));
            return trialProcess;
        }

        internal void RenewReviewPrompt() => PromptStartedAt = Time.realtimeSinceStartupAsDouble;

        internal void ConfirmTrial(StoryRunner runner)
        {
            if (runner != Trial) return;
            if (runner.Reviewing)
            {
                runner.NavigateReview(runner.Current, runner.ReviewView, VISUALNOVEL.ReviewHistory.Direction.Forward);
                return;
            }
            if (!allowUserprompts) return;
            if (runner.StageTrial && presented?.Reason == Wait.Reveal)
            {
                runner.AccelerateStage(presented, runner.PendingStage, Time.frameCount);
                return;
            }
            if (presented?.Reason == Wait.Reveal && !architect.isBuilding) return;

            if (runner.ChapterTrial && runner.WaitingOperation != System.Guid.Empty)
            {
                CommandManager.instance.EndOperation(runner.WaitingOperation, true);
                return;
            }
            switch (runner.ConfirmManual(presented, Time.frameCount, dialogueSystem))
            {
                // Do not expose the next cursor with the previous row's active prompt.
                case StoryRunner.Input.Advance when runner.ChapterTrial: dialogueSystem.prormpt.Hide(); break;
                case StoryRunner.Input.Hurry: architect.hurryUp = true; break;
                case StoryRunner.Input.FinishText: architect.ForceComplete(); break;
            }
        }

        private void StopTrial(StoryRunner runner)
        {
            runner.Cancel();
            if (runner.ChapterTrial) CancelChapterOperations();
            presented = null;
            if (trialProcess == null) return;
            dialogueSystem.StopCoroutine(trialProcess);
            if (pendingChoice != null && ChoicePanel.instance != null)
                ChoicePanel.instance.CancelTrialChoice(pendingChoice);
            pendingChoice = null;
            if (pendingText != null && InputPanel.instance != null && InputPanel.instance.ActiveTrial == pendingText)
                InputPanel.instance.Hide();
            pendingText = null;
            trialProcess = null;
            if (!runner.StageTrial)
            {
                architect.Stop();
                architect.hurryUp = false;
            }
            dialogueSystem.prormpt.Hide();
        }

        internal bool DetachPublished(StoryRunner owner, StoryRunner.Step wait)
        {
            if (Trial != owner || owner.Current != wait || wait == null || trialProcess == null ||
                pendingText != null) return false;
            if (wait.Reason == Wait.Choice)
            {
                if (pendingChoice == null || pendingChoice != ChoicePanel.instance.lastDecision ||
                    !ChoicePanel.instance.isWaitingOnUserChoice || presented != null) return false;
            }
            else if (wait.Reason != Wait.Confirm || presented != wait || !allowUserprompts ||
                     pendingChoice != null) return false;
            dialogueSystem.StopCoroutine(trialProcess);
            pendingChoice = null;
            trialProcess = null;
            presented = null;
            return true;
        }

        internal void ResumeTrial(StoryRunner runner)
        {
            PromptStartedAt = Time.realtimeSinceStartupAsDouble;
            trialProcess = dialogueSystem.StartCoroutine(PresentTrial(runner, true));
        }

        private IEnumerator PresentTrial(StoryRunner runner, bool resumed = false)
        {
            if (runner.MediaTrial && !resumed)
            {
                // Main Menu releases its persistent music channel on scene change.
                var first = runner.Current;
                double deadline = Time.realtimeSinceStartupAsDouble + 20;
                yield return null;
                while (Trial == runner && runner.Current == first &&
                    (MemoryController.instance == null || !MemoryController.instance.StageReady ||
                     AudioManager.instance == null || AudioManager.instance.channels.Values.Any(c => !c.StageIdle)))
                {
                    if (Time.realtimeSinceStartupAsDouble >= deadline)
                    {
                        runner.Reject(first, "舞台或菜单音轨尚未释放，请返回主菜单。");
                        Debug.LogWarning(runner.Diagnostic);
                        break;
                    }
                    yield return null;
                }
                if (Trial != runner) yield break;
            }
            while (!runner.Current.Terminal)
            {
                var step = runner.Current;
                if (step.Reason == Wait.Transition)
                {
                    CancelChapterOperations();
                    PrepareChapter(runner, runner.Incoming);
                    continue;
                }
                var line = runner.Line;
                if (step.Reason == Wait.TextInput)
                {
                    yield return null;
                    var panel = InputPanel.instance;
                    if (panel == null || panel.isWaitingOnUserInput)
                    {
                        runner.Reject(step, "找不到可用的输入面板。");
                        Debug.LogWarning(runner.Diagnostic);
                        continue;
                    }
                    var request = pendingText = panel.ShowTrial(runner.InputTitle);
                    while (panel != null && panel.ActiveTrial == request) yield return null;
                    pendingText = null;
                    if (panel == null || panel.isWaitingOnUserInput || request.Accepted == null)
                        runner.CancelText(step);
                    else if (!runner.SubmitText(step, request.Accepted) && runner.Diagnostic != null)
                        Debug.LogWarning(runner.Diagnostic);
                    continue;
                }
                if (step.Reason == Wait.Choice)
                {
                    // Scene components initialize in Start. Bind this exact panel request after that frame.
                    if (!resumed) yield return null;
                    var panel = ChoicePanel.instance;
                    if (panel == null || panel.isWaitingOnUserChoice != resumed)
                    {
                        runner.Reject(step, "找不到可用的选项面板。");
                        Debug.LogWarning(runner.Diagnostic);
                        continue;
                    }
                    if (!resumed) panel.Show(line.dialoguesData.rawData, runner.ChoiceTitles);
                    var request = pendingChoice = panel.lastDecision;
                    while (panel != null && panel.isWaitingOnUserChoice && panel.lastDecision == request)
                        yield return null;
                    pendingChoice = null;
                    if (panel == null || panel.lastDecision != request || !runner.Choose(step, request.answerIndex))
                    {
                        if (!runner.Current.Terminal)
                            runner.Reject(step, "选项已过期，无法继续。");
                        if (runner.Diagnostic != null) Debug.LogWarning(runner.Diagnostic);
                    }
                    continue;
                }
                if (step.Reason == Wait.Commands)
                {
                    if (runner.ChapterTrial)
                    {
                        yield return RunChapterCommands(runner, step, line);
                        continue;
                    }
                    if (runner.HasMediaCommand(step))
                    {
                        var group = runner.LaunchMediaCommand(step);
                        // The sole parallel command in the pinned opening enables speaker highlighting.
                        if (group != null && line.commandData.commands.Count == 2)
                        {
                            var other = line.commandData.commands[1];
                            CommandManager.instance.Execute(other.name, other.arguments);
                        }
                        while (runner.Current == step && !runner.FinishMediaCommand(step, group))
                            yield return null;
                        if (runner.Diagnostic != null) Debug.LogWarning(runner.Diagnostic);
                        continue;
                    }
                    // Retain the verified legacy handlers and wait order. No command can change chapters.
                    yield return Line_RunCommands(line);
                    runner.Complete(step);
                    continue;
                }

                var parts = line.dialoguesData.segments;
                var part = parts[step.SegmentOffset];
                bool more = step.NextInstruction == step.Instruction;
                var next = more ? parts[step.NextSegmentOffset] : default;
                if (step.Reason == Wait.Pause)
                {
                    if (!runner.StageTrial) architect.CharacterMod = next.speechSpeed;
                    yield return new WaitForSeconds(next.signalDelay);
                    if (runner.Complete(step) && next.startSignal == Signal.WA)
                        dialogueSystem.OnSystemPrompt_Clear();
                    continue;
                }

                presented = step;
                PromptStartedAt = Time.realtimeSinceStartupAsDouble;
                if (step.Reason == Wait.Reveal)
                {
                    if (runner.StageTrial)
                    {
                        if (!dialogueSystem.dialogueContainer.isVisable) dialogueSystem.dialogueContainer.Show();
                        var operation = runner.PresentStage(step, dialogueSystem);
                        while (runner.Current == step && !runner.TryConfirmStage(step, operation))
                            yield return null;
                        if (runner.Diagnostic != null) Debug.LogWarning(runner.Diagnostic);
                        presented = null;
                        continue;
                    }
                    if (runner.ChapterTrial)
                        CurrentSegment = runner.Chapter.SegmentSource(step.Instruction, step.SegmentOffset + 1);
                    if (step.SegmentOffset == 0)
                    {
                        if (line.hasSpeaker) HandleSpeakerLogic(line.speakerData);
                        if (!dialogueSystem.dialogueContainer.isVisable) dialogueSystem.dialogueContainer.Show();
                    }
                    if (part.startSignal != Signal.NONE) architect.CharacterMod = part.speechSpeed;
                    string text = TagManager.Inject(part.dialogues);
                    if (part.appendText) architect.Append(text);
                    else architect.Build(text);
                    while (architect.isBuilding) yield return null;
                    runner.Complete(step);
                }
                else
                {
                    if (more && !runner.StageTrial) architect.CharacterMod = next.speechSpeed;
                    dialogueSystem.prormpt.Show();
                    while (runner.Current == step)
                    {
                        if (runner.ChapterTrial) PollOperations(runner);
                        yield return null;
                    }
                    dialogueSystem.prormpt.Hide();
                    if (runner.ChapterTrial && runner.Current.Reason != Wait.Transition)
                        FinishBackground(runner);
                    // These two shots have an authored wait before replacement. Let their existing fades
                    // finish. Global command termination can destroy a renderer while it is still fading.
                    if (!more || next.startSignal == Signal.C) dialogueSystem.OnSystemPrompt_Clear();
                }
                presented = null;
            }
            if (runner.ChapterTrial)
            {
                CancelChapterOperations();
                if (runner.Diagnostic != null) Debug.LogWarning(runner.Diagnostic);
            }
            trialProcess = null;
        }
    }
}
#endif
