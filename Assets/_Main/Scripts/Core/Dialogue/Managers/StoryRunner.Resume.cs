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
