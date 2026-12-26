#if UNITY_EDITOR
using System;
using UnityEngine;
using VISUALNOVEL;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        internal bool MediaTrial { get; }
        internal bool VideoTrial { get; }
        private readonly bool waitProbe;
        private StageVisualPresenter visuals;
        private StageAudioPresenter audio;
        private StageState replay;

        // One group can start on a non-waiting command and join its specified reveal.
        // No presenter owns a prompt, advances an instruction or publishes a partial result.
        internal sealed class MediaGroup
        {
            internal Step Owner;
            internal readonly int Join;
            internal readonly double Deadline;
            internal StageVisualPresenter.Operation Visual;
            internal StageAudioPresenter.Operation Sound;
            internal MediaGroup(Step owner, int join)
            {
                Owner = owner;
                Join = join;
                Deadline = Time.realtimeSinceStartupAsDouble + 20;
            }
        }

        internal MediaGroup PendingMedia { get; private set; }
        internal bool MediaReady => PendingMedia == null ||
            (visuals != null && audio != null && visuals.Ready(PendingMedia.Visual) && audio.Ready(PendingMedia.Sound));

        // Only the first confirmed Honda wait can be replayed in a new disposable scene.
        // No untrusted state, slot, progress mapping or branch reconstruction enters here.
        internal StoryRunner PrepareStageReplay()
        {
            if (!MediaTrial || !ActorTrial || SessionChanged || Current?.Reason != Wait.Confirm ||
                ConfirmedStage?.Audio == null || ConfirmedStage.Visuals == null ||
                Current.Instruction != (Origin.Locale == "en" ? 214 : 216)) return null;
            return new StoryRunner(StageSample.FullActors) { replay = ConfirmedStage };
        }

        internal bool CanStartReplay => replay != null && !Started;

        private void StartMedia(Step owner, int join, StageVisuals image, StageAudio sound, bool restore,
            bool immediate = false, float speed = 1, float startGain = 0)
        {
            if (PendingMedia != null || PresentationChanged || Current != owner)
                throw new InvalidOperationException("Invalid stage operation owner.");
            visuals ??= StageVisualPresenter.Bind(GraphicPanelManager.instance, MemoryController.instance,
                MaterialSwitchController.instance);
            audio ??= StageAudioPresenter.Bind(AudioManager.instance);
            var group = PendingMedia = new MediaGroup(owner, join);
            group.Visual = restore ? visuals.Restore(image) : visuals.Present(image, speed);
            if (immediate && !visuals.FastForward(group.Visual))
                throw new InvalidOperationException("Visual operation retired.");
            group.Sound = restore ? audio.Restore(sound) : audio.Present(sound, startGain);
        }

        internal bool HasMediaCommand(Step step) =>
            MediaTrial && step?.Reason == Wait.Commands && mediaPlans.ContainsKey(step.Instruction);

        internal MediaGroup LaunchMediaCommand(Step step)
        {
            if (!HasMediaCommand(step) || step != Current || SessionChanged || PendingMedia != null) return null;
            var plan = mediaPlans[step.Instruction];
            try
            {
                StartMedia(step, plan.Join, plan.Image, plan.Sound, false, plan.Immediate, plan.Speed);
                return PendingMedia;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                Reject(step, "图像或音频指令启动失败。 " + ex.Message);
                return null;
            }
        }

        internal bool FinishMediaCommand(Step step, MediaGroup group)
        {
            if (group == null || group != PendingMedia || !HasMediaCommand(step) ||
                group.Owner != step || step != Current || SessionChanged || !CheckMedia(step)) return false;
            if (mediaPlans[step.Instruction].Wait && !MediaReady) return false;
            Advance(step);
            return true;
        }

        private void JoinMedia(Step step)
        {
            int index = step.Instruction;
            if (PendingMedia != null)
            {
                if (PendingMedia.Join != index || step.SegmentOffset != 0 ||
                    PendingMedia.Owner.Reason != Wait.Commands)
                    throw new InvalidOperationException("Unexpected media boundary.");
                PendingMedia.Owner = step;
            }
            else if (replay != null)
            {
                var display = replay.Speech;
                if (display.Resource != Origin.ResourceKey || display.Version != Origin.Version ||
                    display.Locale != Origin.Locale || display.Line != index + 1 || display.Part != step.SegmentOffset + 1)
                    throw new InvalidOperationException("Incompatible replay edition.");
                StartMedia(step, index, replay.Visuals, replay.Audio, true);
            }
            else if (FlowerTrial && ConfirmedStage == null)
                StartMedia(step, index, new StageVisuals(false, false, new StagePanel("Background"),
                    new StagePanel("Cinematic"), new StagePanel("ForeGround")), new StageAudio(), false);
            else if (ActorTrial && step.SegmentOffset == 0 && mediaPlans.TryGetValue(index, out var plan))
                StartMedia(step, index, plan.Image, plan.Sound, false, plan.Immediate, plan.Speed, plan.StartGain);
            else
                StartMedia(step, index, ConfirmedStage.Visuals, ConfirmedStage.Audio, false);
        }

        private bool OwnsMedia(Step step) =>
            !PresentationChanged && step != null && Current == step && PendingMedia?.Owner == step &&
            visuals != null && audio != null && visuals.Current(PendingMedia.Visual) && audio.Current(PendingMedia.Sound);

        private bool CheckMedia(Step step)
        {
            if (OwnsMedia(step) && (MediaReady || Time.realtimeSinceStartupAsDouble <= PendingMedia.Deadline))
                return true;
            Reject(step, "舞台图像或音轨已失效或准备超时，请返回主菜单。 " + PendingMedia?.Visual?.Error);
            return false;
        }

        internal bool FastForwardMedia(Step step, MediaGroup expected)
        {
            if (expected == null || expected != PendingMedia || !OwnsMedia(step)) return false;
            return visuals.FastForward(expected.Visual) && audio.FastForward(expected.Sound);
        }

        private bool CommitMedia(Step step, ref StageState state)
        {
            var group = PendingMedia;
            if (!OwnsMedia(step) || !MediaReady ||
                !visuals.TryConfirm(group.Visual, out var picture) ||
                !audio.TryConfirm(group.Sound, out var sound) ||
                PendingMedia != group || PresentationChanged || Current != step) return false;
            PendingMedia = null;
            state = state.WithVisuals(picture).WithAudio(sound);
            return true;
        }

        // Redrawing the same live wait must never start a new decoder or yield to a new prompt.
        private bool RedrawMedia(Step step)
        {
            if (PendingMedia != null) return false;
            var state = ConfirmedStage;
            try
            {
                StartMedia(step, step.Instruction, state.Visuals, state.Audio, true);
                if (!MediaReady) return false;
                presenter.Restore(state);
                return CommitMedia(step, ref state);
            }
            finally { CancelMedia(); }
        }

        private void CancelMedia()
        {
            var group = PendingMedia;
            PendingMedia = null;
            if (group == null) return;
            try { if (visuals != null) visuals.Cancel(group.Visual); }
            finally { if (audio != null) audio.Cancel(group.Sound); }
        }
    }
}
#endif
