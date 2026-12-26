#if UNITY_EDITOR
using System;
using System.Linq;
using CHARACTERS;
using VISUALNOVEL;
using Signal = DIALOGUE.DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal;
using Operation = VISUALNOVEL.StagePresenter.Operation;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        internal enum StageSample { Opening, Flowers, Actors, FullOpening, FullActors, Video, WaitVideo, FullFlowers, ActorsWithPrelude }
        internal bool StageTrial { get; }
        internal bool ActorTrial { get; }
        internal StageState ConfirmedStage { get; private set; }
        internal Operation PendingStage { get; private set; }
        private bool PresentationChanged => VNManager.PresentationSession.Trial != this;
        private readonly bool prelude;
        private Step presenting;
        private StagePresenter presenter;

        internal StoryRunner(StageSample sample) : this(sample == StageSample.Flowers || sample == StageSample.FullFlowers)
        {
            if (!Enum.IsDefined(typeof(StageSample), sample)) throw new ArgumentOutOfRangeException(nameof(sample));
            StageTrial = true;
            prelude = sample == StageSample.ActorsWithPrelude;
            ActorTrial = sample == StageSample.Actors || sample == StageSample.FullActors || prelude;
            VideoTrial = sample == StageSample.Video || sample == StageSample.WaitVideo;
            MediaTrial = sample == StageSample.FullOpening || sample == StageSample.FullActors ||
                sample == StageSample.FullFlowers || prelude || VideoTrial;
            waitProbe = sample == StageSample.WaitVideo;
        }

        private StageState StageTarget(Step step)
        {
            var part = Line.dialoguesData.segments[step.SegmentOffset];
            var prior = ConfirmedStage?.Speech;
            string prefix = part.appendText && prior != null ? prior.Prefix + prior.Text : "";
            float speed = part.startSignal == Signal.NONE ? prior?.Speed ?? 1f : part.speechSpeed;
            var speaker = Line.hasSpeaker ? Line.speakerData : null;
            string id = speaker?.charName ?? "narrator";
            string label = TagManager.Inject(speaker?.displayName ?? "");
            if (string.Equals(label, "narrator", StringComparison.OrdinalIgnoreCase)) label = "";
            var source = new DialogueSegmentSource(Origin, step.Instruction + 1, step.SegmentOffset + 1);
            var speech = new StageSpeech(source, ActorTrial && actorWindow[step.Instruction].Actors.Length != 0 ? id : null, id, label,
                prefix, TagManager.Inject(part.dialogues), speed);
            return new StageState(ActorTrial ? actorWindow[step.Instruction].Actors : Array.Empty<StageActor>(), speech);
        }

        internal Operation PresentStage(Step step, DialogueSystem system)
        {
            if (!StageTrial || PresentationChanged || step != Current || step?.Reason != Wait.Reveal ||
                presenting != null) return null;

            presenting = step;
            try
            {
                presenter ??= new StagePresenter(system, CharacterManager.instance);
                var target = replay ?? StageTarget(step);
                if (MediaTrial) JoinMedia(step);
                var fades = target.Actors.Where(a => a.Visible !=
                    (ConfirmedStage?.Actors.FirstOrDefault(old => old.Id == a.Id)?.Visible ?? false))
                    .Select(a => a.Id).ToArray();
                var operation = replay == null ? presenter.Present(target, fades) : presenter.BeginRestore(target);
                if (step != Current || PresentationChanged || presenting != step)
                {
                    presenter.Cancel(operation);
                    return null;
                }
                return PendingStage = operation;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                Reject(step, "舞台资源或呈现状态无效，请返回主菜单重新开始。 " + ex.Message);
                return null;
            }
        }

        private bool OwnsStage(Step step, Operation operation) =>
            !PresentationChanged && step != null && step == Current && step == presenting &&
            operation != null && operation == PendingStage;

        internal bool AccelerateStage(Step step, Operation operation, int frame)
        {
            if (!OwnsStage(step, operation) || !presenter.Current(operation) ||
                (MediaTrial && !OwnsMedia(step)) || (!presenter.IsAnimating(operation) && MediaReady)) return false;
            switch (Confirm(step, frame))
            {
                case Input.Hurry when presenter.Hurry(operation): return true;
                case Input.Hurry:
                case Input.FinishText:
                    return presenter.FastForward(operation) && (!MediaTrial || FastForwardMedia(step, PendingMedia));
                default: return false;
            }
        }

        internal bool TryConfirmStage(Step step, Operation operation)
        {
            if (!OwnsStage(step, operation)) return false;
            if (MediaTrial && !CheckMedia(step)) return false;
            if (presenter.Current(operation) && (presenter.IsAnimating(operation) || !MediaReady)) return false;
            if (!presenter.TryConfirm(operation, out var result))
            {
                Reject(step, "舞台呈现已被替换或未完整结束，请返回主菜单重新开始。");
                return false;
            }
            if (MediaTrial)
            {
                if (!CommitMedia(step, ref result))
                {
                    Reject(step, "舞台图像或音轨已经失效。");
                    return false;
                }
                replay = null;
            }
            if (!OwnsStage(step, operation)) return false;
            presenting = null;
            PendingStage = null;
            ConfirmedStage = result;
            return CompleteCore(step);
        }

        internal bool RestoreStage(Step step)
        {
            if (PresentationChanged || step != Current || step?.Reason != Wait.Confirm ||
                ConfirmedStage == null || presenting != null) return false;
            try
            {
                if (MediaTrial) return RedrawMedia(step);
                presenter.Restore(ConfirmedStage);
            }
            catch (InvalidOperationException) { return false; }
            catch (ArgumentException) { return false; }
            return true;
        }

        private void RetireStage()
        {
            var operation = PendingStage;
            presenting = null;
            PendingStage = null;
            try { CancelMedia(); }
            finally
            {
                if (operation != null) presenter.Cancel(operation);
            }
        }
    }
}
#endif
