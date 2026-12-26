#if UNITY_EDITOR
using System;
using System.IO;
using COMMANDS;
using UnityEngine;
using VISUALNOVEL;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        // This explicit opt-in belongs to the disposable play session. It is never serialized
        // or inherited by another runner, an ordinary player load or a Director preview.
        private ReadLedger trialLedger;
        private Conversation trialSource;

        internal void BindTrialReads(ReadLedger ledger)
        {
            if (Application.companyName != "P0Isolation" || !Application.isBatchMode || !MediaTrial ||
                SessionChanged || trialLedger != null || Origin == null || ledger == null)
                throw new InvalidOperationException("无法绑定试验会话的已读记录。");
            string key = FlowerTrial ? FlowerKey : "Dialogue Files/Yuri event DEMO";
            var source = FileManager.ReadConversation(Resources.Load<TextAsset>(key), key);
            if (source?.Origin == null || source.Origin.ResourceKey != Origin.ResourceKey ||
                source.Origin.Locale != Origin.Locale || source.Origin.Version != Origin.Version)
                throw new InvalidOperationException("试验文本版本不匹配。");
            trialSource = source;
            trialLedger = ledger;
        }

        internal Input ConfirmManual(Step expected, int frame, DialogueSystem system)
        {
            var origin = Origin;
            var captured = ReviewedWait(expected);
            var result = Confirm(expected, frame);
            if (result == Input.Advance && ReviewBound) RecordReview(captured);
            if (result == Input.Advance && trialLedger != null) RecordManualRead(expected, origin, system);
            return result;
        }

        private void RecordManualRead(Step accepted, DialogueOrigin origin, DialogueSystem system)
        {
            if (trialLedger == null || SessionChanged || accepted == Current || accepted?.Reason != Wait.Confirm ||
                system == null || !system.PresentsDialogue || system.Inputs.ReadingPaused || origin == null ||
                ConfirmedStage == null) return;
            var speech = ConfirmedStage.Speech;
            var text = system.conversationManager.architect;
            if (text.isBuilding || text.tmpro == null || !text.tmpro.isActiveAndEnabled ||
                text.tmpro.text != speech.Prefix + speech.Text || text.tmpro.textInfo.characterCount == 0 ||
                text.tmpro.maxVisibleCharacters < text.tmpro.textInfo.characterCount) return;
            if (speech.Line != accepted.Instruction + 1 || speech.Part != accepted.SegmentOffset + 1 ||
                speech.Resource != origin.ResourceKey || speech.Locale != origin.Locale || speech.Version != origin.Version)
                return;
            int index = origin.Parent == null ? accepted.Instruction : 0;
            if (origin.SourceLine(index) != speech.Line) return;
            var body = origin.Parent == null ? trialSource.GetLines() :
                trialSource.GetLines().GetRange(accepted.Instruction, 1);
            var view = new Conversation(body, index);
            view.SetOrigin(origin);
            trialLedger.TryMark(view, view.SegmentSource(index, speech.Part));
        }

        // A fresh scene is required to change the cast or media. For a provably identical
        // published presentation, transfer the existing settled handles without replaying it.
        internal bool PrepareAdoption(StoryRunner previous, ResumeCandidate candidate)
        {
            var current = previous.Current;
            if (candidate.Stage == null || previous.ConfirmedStage == null || previous.SessionChanged ||
                !SessionChanged || current?.Reason != Wait.Confirm || previous.PendingStage != null ||
                previous.PendingMedia != null || previous.presenting != null ||
                previous.presenter?.CanTransfer != true || previous.visuals == null || !previous.visuals.CanTransfer ||
                previous.audio == null || !previous.audio.CanTransfer || Current?.Reason != Wait.Reveal ||
                replay != candidate.Stage || Current.Instruction != current.Instruction ||
                Current.SegmentOffset != current.SegmentOffset || Current.NextInstruction != current.NextInstruction)
                return false;
            ConfirmedStage = candidate.Stage;
            replay = null;
            if (!CompleteCore(Current) || Current.Reason != Wait.Confirm) return false;
            presenter = previous.presenter;
            visuals = previous.visuals;
            audio = previous.audio;
            return true;
        }

        internal void RetireAdopted()
        {
            presenter = null;
            visuals = null;
            audio = null;
            Cancel();
        }

        // Recompute the executable continuation from the edition, never from a serialized row alone.
        // No assignments, input or command handlers run while preparing the detached runner.
        internal static StoryRunner Rebuild(ResumeCandidate candidate)
        {
            var boundary = candidate.Boundary;
            var site = boundary.Current;
            if (boundary.Queue.Count != 0) throw new InvalidDataException("unsupported-queue");
            bool flowers = site.Resource == FlowerKey;
            string key = flowers ? FlowerKey : "Dialogue Files/Yuri event DEMO";
            var asset = Resources.Load<TextAsset>(key);
            if (asset == null) throw new InvalidDataException("missing-source");
            var source = FileManager.ReadConversation(asset, key);
            if (!site.SameEdition(source.Origin)) throw new InvalidDataException("changed-source");

            var runner = new StoryRunner(flowers ? StageSample.FullFlowers : StageSample.FullActors);
            if (flowers)
            {
                runner.PrepareFlowers(source, true);
                if (runner.Diagnostic != null) throw new InvalidDataException(runner.Diagnostic);
                bool prompt = site.Row == 10 && boundary.Reason == Wait.Choice && candidate.Stage == null;
                bool first = site.Row == 20;
                if (!prompt && ((!first && site.Row != 24) || boundary.Reason != Wait.Confirm))
                    throw new InvalidDataException("unsupported-branch");
                var values = candidate.Variables;
                if (!values.TryGetValue("Raelin.love", out var raelin) ||
                    !values.TryGetValue("Stella.love", out var stella) ||
                    !Equals(raelin, first ? (object)42d : 32) ||
                    !Equals(stella, site.Row == 24 ? (object)37d : 27))
                    throw new InvalidDataException("unreachable-reward");
                if (prompt) return runner;
                runner.Origin = first ? runner.ifArm : runner.elseArm;
                runner.Current = new Step(runner.Origin.SourceLine(0).Value - 1, 0, Wait.Reveal, false, runner.parentIndex);
            }
            else
            {
                var catalog = CommandCatalog.Create();
                runner.PrepareActors(source, catalog, true);
                if (runner.Diagnostic == null) runner.PrepareMedia(source, catalog);
                if (runner.Diagnostic != null) throw new InvalidDataException(runner.Diagnostic);
            }
            if (boundary.Reason != Wait.Confirm || candidate.Stage == null || runner.Current.Instruction != site.Row - 1 ||
                runner.Current.SegmentOffset != site.Part - 1 || runner.Current.NextInstruction != boundary.Next.Row - 1)
                throw new InvalidDataException("unsupported-wait");
            runner.replay = candidate.Stage;
            return runner;
        }
    }
}
#endif
