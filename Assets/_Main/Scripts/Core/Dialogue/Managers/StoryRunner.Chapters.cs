#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
using System;
using System.Collections.Generic;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        // A chapter owns its command IDs, queue and cursor. No Unity scheduling or handler code here.
        internal static StoryRunner ForChapters() => new StoryRunner { ChapterTrial = true };
        internal bool ChapterTrial { get; private set; }
        internal int ChapterExits { get; private set; }
        internal Guid WaitingOperation { get; private set; }
        internal Conversation Chapter => chapters.Count == 0 ? null : chapters.Peek();
        internal Conversation[] Chapters => chapters.ToArray();
        internal Conversation Incoming { get; private set; }

        private readonly Queue<Conversation> chapters = new();
        private readonly Dictionary<Guid, Step> operations = new();
        private readonly HashSet<Guid> issued = new();
        private readonly HashSet<Guid> loads = new();
        private bool dequeue;
        private int launched;

        internal bool ActivateChapter(Conversation source, DialogueLine[] prepared)
        {
            if (!ChapterTrial || source == null || prepared == null || prepared.Length == 0) return false;
            if (Current?.Reason == Wait.Transition ? source != Incoming : Started && Current.Reason != Wait.Cancelled)
                return false;
            if (Chapter != null) ChapterExits++;
            if (dequeue) chapters.Dequeue();
            else
            {
                chapters.Clear();
                chapters.Enqueue(source);
            }
            Incoming = null;
            dequeue = false;
            ClearOperations();
            Origin = source.Origin;
            Diagnostic = null;
            lines = prepared;
            Enter(0, 0);
            return true;
        }

        internal void RejectIncoming(Conversation source, int row, string reason)
        {
            if (!ChapterTrial || (Started && Current.Reason != Wait.Cancelled &&
                (Current.Reason != Wait.Transition || Incoming != source))) return;
            Fail(source?.Origin?.ResourceKey ?? "Say", row, reason);
        }

        internal bool RequestLoad(Guid operation, Conversation target, bool enqueue)
        {
            if (!ChapterTrial || operation == Guid.Empty || target == null || Chapter == null ||
                Current.Terminal || Current.Reason == Wait.Transition || issued.Contains(operation) || !loads.Add(operation)) return false;
            if (enqueue) chapters.Enqueue(target);
            else TransitionTo(target, false);
            return true;
        }

        private void TransitionTo(Conversation target, bool consumeQueue)
        {
            // Freeze the outgoing cursor until the presenter has cancelled its remaining operations.
            Incoming = target;
            dequeue = consumeQueue;
            Current = new Step(Current.Instruction, -1, Wait.Transition, false, 0);
            ClearOperations();
        }

        private void ClearOperations()
        {
            WaitingOperation = Guid.Empty;
            operations.Clear();
        }

        private void AdvanceChapter(Step step)
        {
            if (step.NextInstruction < lines.Length)
                Enter(step.NextInstruction, step.NextSegmentOffset);
            else if (chapters.Count > 1)
                TransitionTo(chapters.ToArray()[1], true);
            else
                Current = new Step(step.Instruction, step.SegmentOffset, Wait.Finished, false);
        }

        internal bool StartOperation(Step owner, Guid id, bool wait)
        {
            if (!ChapterTrial || owner == null || owner != Current || owner.Reason != Wait.Commands ||
                id == Guid.Empty || WaitingOperation != Guid.Empty || launched >= Line.commandData.commands.Count ||
                !issued.Add(id)) return false;
            launched++;
            operations.Add(id, owner);
            if (wait) WaitingOperation = id;
            return true;
        }

        internal bool EndOperation(Step owner, Guid id, CoroutineWrapper.Ending result, string failure = null)
        {
            if (owner == null || result == CoroutineWrapper.Ending.Pending ||
                !operations.TryGetValue(id, out Step registered) || registered != owner) return false;
            operations.Remove(id);
            if (id == WaitingOperation) WaitingOperation = Guid.Empty;
            if (result == CoroutineWrapper.Ending.Failed && !Current.Terminal)
                Fail(Origin?.ResourceKey ?? "Say", owner.Instruction + 1, failure ?? "指令执行失败。");
            else if (result == CoroutineWrapper.Ending.Cancelled)
                Cancel(owner);
            return true;
        }

        // A pinned legacy rejection never launched work. It cannot complete a real operation.
        internal bool FinishUnavailable(Step owner)
        {
            if (!ChapterTrial || owner == null || owner != Current || owner.Reason != Wait.Commands ||
                WaitingOperation != Guid.Empty || launched != 0 || Line.commandData.commands.Count != 1) return false;
            AdvanceChapter(owner);
            return true;
        }

        internal bool FinishCommands(Step owner)
        {
            if (!ChapterTrial || owner == null || owner != Current || owner.Reason != Wait.Commands ||
                WaitingOperation != Guid.Empty || launched != Line.commandData.commands.Count) return false;
            AdvanceChapter(owner);
            return true;
        }
    }
}
#endif
