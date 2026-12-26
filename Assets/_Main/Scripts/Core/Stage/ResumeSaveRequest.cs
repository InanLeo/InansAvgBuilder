#if UNITY_EDITOR
using System;
using System.IO;
using DIALOGUE;
using UnityEngine;

namespace VISUALNOVEL
{
    // A request follows at most one reveal to its own stable wait. It never pauses playback
    // or silently moves a requested save onto another branch, segment or replacement session.
    internal sealed class ResumeSaveRequest
    {
        internal enum Status { Pending, Publishing, Written, Cancelled, Expired, Failed }
        internal Status State { get; private set; }
        internal string Issue { get; private set; }
        private readonly GameSession owner;
        private readonly StoryRunner runner;
        private readonly DialogueOrigin origin;
        private readonly StoryRunner.Step initial;
        private readonly int reviewGeneration;
        private readonly ResumeCatalog catalog;
        private StoryRunner.Step observed;

        private readonly OpeningResume opening;
        private readonly InputRouter inputs;
        private readonly int inputEpoch;

        internal ResumeSaveRequest(ResumeCatalog catalog, StoryRunner runner, OpeningResume opening = null)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.runner = runner ?? throw new ArgumentNullException(nameof(runner));
            owner = VNManager.Session;
            initial = runner.Current;
            reviewGeneration = runner.ReviewGeneration;
            origin = runner.Origin;
            this.opening = opening;
            if (opening != null)
            {
                inputs = DialogueSystem.instance?.Inputs;
                if (inputs == null || !inputs.CanRoute || catalog != opening.Catalog || runner != owner.Route ||
                    initial == null || initial.Instruction != opening.Index || initial.SegmentOffset != 0 ||
                    (initial.Reason != StoryRunner.Wait.Reveal && initial.Reason != StoryRunner.Wait.Confirm))
                    throw new InvalidOperationException("当前章节不能在此处保存。");
                inputEpoch = inputs.ResumeInputEpoch;
                return;
            }
            if (!Application.isBatchMode || Application.companyName != "P0Isolation" ||
                owner.Trial != runner || !runner.MediaTrial || runner.Reviewing || initial == null || origin == null ||
                (initial.Reason != StoryRunner.Wait.Reveal && initial.Reason != StoryRunner.Wait.Confirm &&
                 initial.Reason != StoryRunner.Wait.Choice))
                throw new InvalidOperationException("当前会话不支持此存档请求。");
        }

        internal bool Cancel()
        {
            if (State != Status.Pending) return false;
            State = Status.Cancelled;
            return true;
        }

        private bool Owns(StoryRunner.Step step) =>
            owner == VNManager.Session && runner.Origin == origin &&
            (opening == null ? runner == owner.Trial : runner == owner.Route &&
                DialogueSystem.instance?.Inputs == inputs && inputs.ResumeInputEpoch == inputEpoch && inputs.CanRoute) &&
            !runner.Reviewing && runner.ReviewGeneration == reviewGeneration &&
            runner.Current == step && (observed != null ? step == observed :
                step == initial || initial.Reason == StoryRunner.Wait.Reveal &&
                step?.Reason == StoryRunner.Wait.Confirm && step.Instruction == initial.Instruction &&
                step.SegmentOffset == initial.SegmentOffset);

        // The writer must verify its replacement before returning true. A captured snapshot
        // alone is never a receipt. Re-entry during publication cannot start a second write.
        internal Status Poll(Func<ResumeCapture, bool> publish)
        {
            if (State != Status.Pending) return State;
            if (publish == null) throw new ArgumentNullException(nameof(publish));
            var step = runner.Current;
            if (!Owns(step)) return State = Status.Expired;
            if (step.Reason == StoryRunner.Wait.Reveal || runner.PendingStage != null || runner.PendingMedia != null)
                return State;
            observed = step;
            ResumeCapture capture;
            try { capture = opening == null ? ResumeCapture.Take(catalog, runner, step) : opening.Take(owner, step); }
            catch (InvalidDataException ex)
            {
                Issue = ex.Message;
                if (Issue == "not-capturable" || Issue.StartsWith("unsettled-", StringComparison.Ordinal))
                    return State;
                return State = Status.Failed;
            }
            if (State != Status.Pending) return State;
            if (!Owns(step)) return State = Status.Expired;
            State = Status.Publishing;
            Issue = null;
            try
            {
                if (publish(capture)) return State = Status.Written;
                Issue = "write-refused";
            }
            catch (Exception ex)
            {
                Issue = ex.Message;
            }
            return State = Status.Failed;
        }
    }
}
#endif
