#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
using System;
using Signal = DIALOGUE.DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal;

namespace DIALOGUE
{
    // One session, one private window of parsed lines. No Unity clock or presentation dependencies.
    internal sealed partial class StoryRunner
    {
        public enum Wait { Commands, Transition, Choice, TextInput, Assignment, Reveal, Pause, Confirm, Finished, Unsupported, Cancelled }
        internal enum Input { Rejected, Hurry, FinishText, Advance }

        // Capture the object when starting work. Even the same coordinates in another wait are stale.
        public sealed class Step
        {
            public int Instruction { get; }
            public int SegmentOffset { get; }
            public Wait Reason { get; }
            public int NextInstruction { get; }
            public int NextSegmentOffset { get; }
            public bool Terminal => Reason == Wait.Finished || Reason == Wait.Unsupported || Reason == Wait.Cancelled;

            internal Step(int instruction, int offset, Wait reason, bool anotherPart, int? nextInstruction = null)
            {
                Instruction = instruction;
                SegmentOffset = offset;
                Reason = reason;
                NextInstruction = nextInstruction ?? (anotherPart || reason == Wait.Unsupported || reason == Wait.Cancelled
                    ? instruction : instruction + 1);
                NextSegmentOffset = anotherPart ? offset + 1 : 0;
            }
        }

        public DialogueOrigin Origin { get; private set; }
        public Step Current { get; private set; }
        public string Diagnostic { get; private set; }

        private DialogueLine[] lines;
        private int lastFrame = -1;
        private int revealRequests;

        internal DialogueLine Line => lines[Current.Instruction];
        internal bool Started => Current != null;

        internal void Begin(DialogueLine[] window, DialogueOrigin origin = null)
        {
            if (Started || window == null || window.Length == 0) throw new InvalidOperationException();
            Origin = origin;
            lines = window;
            Enter(0, 0);
        }

        // Asynchronous signals must carry the exact wait object even when two windows have the same site.
        internal bool Reject(Step owner, string reason)
        {
            if (owner == null || owner != Current || owner.Terminal) return false;
            Fail(Origin?.ResourceKey ?? "Say", owner.Instruction + 1, reason);
            return true;
        }

        internal bool Cancel(Step owner)
        {
            if (owner == null || owner != Current || owner.Terminal) return false;
            Cancel();
            return true;
        }

        // Synchronous source validation only. This overload is not a callback entry.
        internal void Reject(string resource, int row, string reason)
        {
            // Setup errors have no operation ID. A retired session or foreign source cannot claim this step.
            if (Current?.Terminal == true || (Started && Origin != null && Origin.ResourceKey != resource)) return;
            Fail(resource, row, reason);
        }

        private void Fail(string resource, int row, string reason)
        {
            if (ChapterTrial) ClearOperations();
            Diagnostic = $"{resource}:{row}: {reason}";
            Current = new Step(row - 1, -1, Wait.Unsupported, false);
#if UNITY_EDITOR
            RetireStage();
#endif
        }

        // Session teardown owns the whole runner, including work that has no pending step yet.
        internal void Cancel()
        {
            // Retire the wait and its callbacks before touching any Unity objects.
            if (ChapterTrial)
            {
                ClearOperations();
                Incoming = null;
                dequeue = false;
            }
            if (Current == null || !Current.Terminal)
                Current = new Step(Current?.Instruction ?? -1, Current?.SegmentOffset ?? -1, Wait.Cancelled, false);
#if UNITY_EDITOR
            RetireStage();
#endif
        }

        private void Enter(int index, int part)
        {
            revealRequests = 0;
            if (ChapterTrial)
            {
                launched = 0;
                Chapter.SetProgress(index);
                bool command = lines[index].hasComands;
                bool more = !command && part + 1 < lines[index].dialoguesData.segments.Count;
                int next = more ? index : index + 1;
                while (next < lines.Length && lines[next] == null) next++;
                Current = new Step(index, command ? -1 : part, command ? Wait.Commands : Wait.Reveal, more, next);
                return;
            }
#if UNITY_EDITOR
            if (actorWindow != null)
            {
                bool more = part + 1 < lines[index].dialoguesData.segments.Count;
                Current = new Step(index, part, Wait.Reveal, more, more ? index : actorWindow[index].Next);
            }
            else if (branches != null)
            {
                bool more = part + 1 < lines[index].dialoguesData.segments.Count;
                Current = new Step(index, part, Wait.Reveal, more, more ? index : branches[index].Next);
            }
            else
#endif
            if (lines[index].hasComands)
                Current = new Step(index, -1, Wait.Commands, false);
            else
                Current = new Step(index, part, Wait.Reveal, part + 1 < lines[index].dialoguesData.segments.Count);
        }

        private void Advance(Step step)
        {
            if (ChapterTrial)
            {
                AdvanceChapter(step);
                return;
            }
#if UNITY_EDITOR
            if (branches != null && step.NextInstruction != step.Instruction)
            {
                if (SourceIntact(step.Instruction)) EnterBranch(step.NextInstruction);
                return;
            }
            if (actorWindow != null && step.NextInstruction != step.Instruction && step.NextInstruction < lines.Length)
            {
                Enter(actorWindow[step.Instruction].NextSpeech, 0);
                return;
            }
            if (FlowerTrial && step.NextInstruction == parentIndex)
                Origin = Origin.Parent;
#endif
            if (step.NextInstruction < lines.Length)
                Enter(step.NextInstruction, step.NextSegmentOffset);
            else
                Current = new Step(step.Instruction, step.SegmentOffset, Wait.Finished, false);
        }

        internal Input Confirm(Step step, int frame)
        {
#if UNITY_EDITOR
            if (Reviewing || (StageTrial && SessionChanged)) return Input.Rejected;
#endif
            if (step == null || step != Current || frame <= lastFrame ||
                (step.Reason != Wait.Reveal && step.Reason != Wait.Confirm)) return Input.Rejected;

            lastFrame = frame;
            if (step.Reason == Wait.Reveal)
            {
                if (revealRequests == 2) return Input.Rejected;
                return ++revealRequests == 1 ? Input.Hurry : Input.FinishText;
            }
            Advance(step);
            return Input.Advance;
        }

        internal bool Complete(Step step)
        {
#if UNITY_EDITOR
            if (StageTrial && (SessionChanged || step?.Reason == Wait.Reveal || HasMediaCommand(step))) return false;
#endif
            return CompleteCore(step);
        }

        private bool CompleteCore(Step step)
        {
            if (step == null || step != Current) return false;
            if (ChapterTrial && step.Reason == Wait.Commands) return false;
            if (step.Reason == Wait.Commands || step.Reason == Wait.Pause)
            {
                Advance(step);
                return true;
            }
            if (step.Reason != Wait.Reveal) return false;

            // A boundary is encoded on the following part. The visible part remains current through it.
            bool another = step.NextInstruction == step.Instruction;
            if (another)
            {
                var signal = Line.dialoguesData.segments[step.NextSegmentOffset].startSignal;
                if (signal == Signal.S)
                {
                    Advance(step);
                    return true;
                }
                if (signal == Signal.WA || signal == Signal.WC)
                {
                    Current = new Step(step.Instruction, step.SegmentOffset, Wait.Pause, true);
                    return true;
                }
            }

            Current = new Step(step.Instruction, step.SegmentOffset, Wait.Confirm, another, step.NextInstruction);
            return true;
        }
    }
}
#endif
