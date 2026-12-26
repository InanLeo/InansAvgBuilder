#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using VISUALNOVEL;

namespace DIALOGUE
{
    // The trial reuses the active speech presenter only when all media already match
    // and the cast is unchanged. It never calls HistoryState.Load or restores variables.
    internal sealed partial class StoryRunner
    {
        private static long nextReviewOwner;
        private long reviewOwner;
        private ResumeCatalog reviewCatalog;
        private ReviewHistory review;
        private ResumeCandidate reviewLive;
        internal ReviewHistory.View ReviewView { get; private set; }
        private Step reviewWait;
        private long reviewOrdinal;
        internal int ReviewGeneration { get; private set; }
        internal bool Reviewing => reviewWait != null;
        internal bool ReviewBound => review != null;
        private bool reviewFailed;

        internal void EnableReview(ResumeCatalog catalog)
        {
            if (!Application.isBatchMode || Application.companyName != "P0Isolation" || !ActorTrial ||
                !MediaTrial || SessionChanged || ReviewBound || Current?.Reason != Wait.Confirm ||
                catalog == null) throw new InvalidOperationException("当前会话不支持回看试验。");
            reviewCatalog = catalog;
            reviewOwner = System.Threading.Interlocked.Increment(ref nextReviewOwner);
            review = new ReviewHistory(reviewOwner, catalog);
        }

        private ResumeCandidate ReviewedWait(Step expected)
        {
            if (!ReviewBound || Reviewing || SessionChanged || expected != Current ||
                expected?.Reason != Wait.Confirm || presenter?.CanTransfer != true ||
                visuals == null || !visuals.CanTransfer || audio == null || !audio.CanTransfer) return null;
            try
            {
                return reviewCatalog.Capture(this, expected, ConfirmedStage, ResumeCapture.ReadValues(VNManager.Session),
                    Array.Empty<ResumeAddress>());
            }
            catch (InvalidDataException) { return null; }
        }

        private void RecordReview(ResumeCandidate captured)
        {
            reviewOrdinal++;
            if (captured != null)
                review.TryAppend(reviewOwner, reviewOrdinal, captured, out _);
        }

        internal bool NavigateReview(Step wait, ReviewHistory.View expected, ReviewHistory.Direction direction)
        {
            var game = DialogueSystem.instance;
            if (SessionChanged || !ReviewBound || reviewFailed || wait == null || wait != Current ||
                wait.Reason != Wait.Confirm || ReviewView != expected || game == null ||
                VNManager.StagingResume || game.autoReader?.isOn == true) return false;

            ReviewHistory.View target;
            if (!Reviewing)
            {
                if (direction != ReviewHistory.Direction.Back || !game.prormpt.isShowing) return false;
                var candidate = ReviewedWait(wait);
                if (candidate == null || !review.TryOpen(reviewOwner, reviewOrdinal + 1, candidate, out target, out _))
                    return false;
                reviewWait = wait;
                reviewLive = candidate;
                ReviewGeneration++;
                game.OnStartViewingHistory();
            }
            else if (reviewWait != wait || !review.TryMove(reviewOwner, reviewOrdinal + 1, reviewLive, expected,
                direction, out target, out _)) return false;

            game.Inputs.WaitForRelease();
            try
            {
                var frame = target.Presentation.Stage;
                if (presenter?.CanTransfer != true || visuals == null || !visuals.CanTransfer ||
                    audio == null || !audio.CanTransfer || !ReviewCompatible(frame, reviewLive.Stage))
                    throw new InvalidDataException();
                presenter.Restore(frame);
                if (!ResumeReadback.Matches(frame, out _) || Current != wait || SessionChanged)
                    throw new InvalidDataException();
            }
            catch (Exception error) when (error is InvalidDataException || error is InvalidOperationException ||
                error is ArgumentException)
            {
                reviewFailed = true;
                Debug.LogWarning("回看画面无法核验，已暂停输入，请返回主菜单。");
                return false;
            }
            ReviewView = target.IsLive ? null : target;
            if (target.IsLive)
            {
                reviewLive = null;
                reviewWait = null;
                game.OnStopViewingHistory();
            }
            game.conversationManager.RenewReviewPrompt();
            return true;
        }

        private static bool ReviewCompatible(StageState a, StageState b)
        {
            if (a.Actors.Count != b.Actors.Count || a.Visuals.Memory != b.Visuals.Memory ||
                a.Visuals.Crt != b.Visuals.Crt || a.Visuals.Panels.Count != b.Visuals.Panels.Count ||
                a.Audio.Tracks.Count != b.Audio.Tracks.Count) return false;
            for (int i = 0; i < a.Actors.Count; i++)
                if (a.Actors[i].Id != b.Actors[i].Id || a.Actors[i].Definition != b.Actors[i].Definition) return false;
            for (int i = 0; i < a.Audio.Tracks.Count; i++)
            {
                var x = a.Audio.Tracks[i];
                var y = b.Audio.Tracks[i];
                if (x.Asset != y.Asset || x.Channel != y.Channel || x.Gain != y.Gain || x.Pitch != y.Pitch ||
                    x.Loop != y.Loop) return false;
            }
            for (int i = 0; i < a.Visuals.Panels.Count; i++)
            {
                var x = a.Visuals.Panels[i];
                var y = b.Visuals.Panels[i];
                if (x.Name != y.Name || x.Layers.Count != y.Layers.Count) return false;
                for (int j = 0; j < x.Layers.Count; j++)
                {
                    var first = x.Layers[j];
                    var second = y.Layers[j];
                    if (first.Asset != second.Asset || first.Depth != second.Depth || first.Video != second.Video ||
                        first.Audio != second.Audio) return false;
                }
            }
            return true;
        }
    }
}
#endif
