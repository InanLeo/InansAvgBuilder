#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using Wait = DIALOGUE.StoryRunner.Wait;

namespace VISUALNOVEL
{
    // A trusted, independently reviewed wait in an imported source view. IDs for commands and
    // interactive prompts are supplied explicitly because the speech map cannot resolve them.
    internal sealed class ResumeRule
    {
        internal ResumeBoundary Boundary { get; }
        internal DialogueOrigin Origin { get; }
        private readonly Dictionary<string, Type> variables;
        private readonly StageState layout;

        internal ResumeRule(DialogueSegmentMap map, Conversation source, Wait wait, int part,
            ResumeAddress next, IEnumerable<ResumeAddress> queue, IDictionary<string, Type> types, StageState layout,
            string promptId = null, string prompt = null, string[] options = null)
        {
            Origin = source?.Origin ?? throw new ArgumentException("Unverified source.");
            int row = Origin.SourceLine(source.GetProgress()) ?? throw new ArgumentException("Unknown row.");
            string id = promptId;
            if (wait == Wait.Confirm)
            {
                var ids = map?.Resolve(source, source.SegmentSource(source.GetProgress(), part));
                if (ids == null || ids.Count != 1 || id != null) throw new ArgumentException("Unmapped or ambiguous speech.");
                id = ids[0];
            }
            else if (part != 0 || string.IsNullOrWhiteSpace(id) || !id.StartsWith(Origin.Locale + ":", StringComparison.Ordinal))
                throw new ArgumentException("Missing reviewed prompt identity.");

            Boundary = new ResumeBoundary(new ResumeAddress(Origin, id, row, part), wait, next, Origin,
                queue, prompt, options ?? Array.Empty<string>());
            variables = new Dictionary<string, Type>(types, StringComparer.Ordinal);
            this.layout = layout;
            if (layout == null && wait == Wait.Confirm) throw new ArgumentException("Missing confirmed stage.");
            if (layout != null)
            {
                var speech = layout.Speech;
                if (layout.Visuals == null || layout.Audio == null || speech.Resource != Origin.ResourceKey ||
                    speech.Version != Origin.Version || speech.Locale != Origin.Locale ||
                    (wait == Wait.Confirm && (speech.Line != row || speech.Part != part)))
                    throw new ArgumentException("Invalid stage layout.");
            }
        }

        internal bool Matches(StoryRunner runner, StoryRunner.Step step)
        {
            var b = Boundary;
            if (step.Reason != b.Reason || !b.Current.SameEdition(runner.Origin) ||
                step.Instruction != b.Current.Row - 1 || step.SegmentOffset != b.Current.Part - 1 ||
                step.NextInstruction != (b.Next?.Row ?? 0) - 1 ||
                step.NextSegmentOffset != Math.Max(0, (b.Next?.Part ?? 0) - 1)) return false;
            var stack = ResumeFrame.Read(runner.Origin);
            if (stack.Count != b.Stack.Count || stack.Where((f, i) => !f.Matches(b.Stack[i])).Any()) return false;
            switch (b.Reason)
            {
                case Wait.Choice:
                    return runner.ChoiceTitles.SequenceEqual(b.Options) &&
                        runner.Line.dialoguesData.segments[0].dialogues == b.Prompt;
                case Wait.TextInput:
                    return runner.InputTitle == b.Prompt;
                default:
                    return true;
            }
        }

        // This bounded trial admits a reviewed cast, per-layer sprite set, media inventory and
        // resolved speech. Pose, visibility, order, absolute filters and mix parameters are data.
        internal void Validate(ResumeCandidate candidate)
        {
            if (candidate.Variables.Count != variables.Count || candidate.Variables.Any(pair =>
                !variables.TryGetValue(pair.Key, out var type) || pair.Value.GetType() != type))
                throw new InvalidDataException("bad-type");
            var stage = candidate.Stage;
            if ((stage == null) != (layout == null)) throw new InvalidDataException("missing-stage");
            if (stage == null) return;
            var text = stage.Speech;
            var rule = layout.Speech;
            if (text.Resource != rule.Resource || text.Version != rule.Version || text.Locale != rule.Locale ||
                text.Line != rule.Line || text.Part != rule.Part || text.ActorId != rule.ActorId ||
                text.Speaker != rule.Speaker || text.Label != rule.Label || text.Prefix != rule.Prefix ||
                text.Text != rule.Text || text.Speed != rule.Speed)
                throw new InvalidDataException("bad-speech");
            if (stage.Actors.Count != layout.Actors.Count) throw new InvalidDataException("missing-actor");
            foreach (var actor in stage.Actors)
            {
                var spec = layout.Actors.SingleOrDefault(a => a.Id == actor.Id);
                if (spec == null || spec.Definition != actor.Definition || spec.DisplayName != actor.DisplayName)
                    throw new InvalidDataException("unknown-actor");
                if (!actor.Sprites.SequenceEqual(spec.Sprites)) throw new InvalidDataException("unknown-sprite");
            }
            if (stage.Visuals == null || stage.Audio == null) throw new InvalidDataException("missing-stage");
            var panels = stage.Visuals.Panels;
            if (panels.Count != layout.Visuals.Panels.Count) throw new InvalidDataException("missing-panel");
            for (int i = 0; i < panels.Count; i++)
            {
                var panel = panels[i];
                var expected = layout.Visuals.Panels[i];
                if (panel.Name != expected.Name || !panel.Layers.Select(l => (l.Depth, l.Asset, l.Video))
                    .SequenceEqual(expected.Layers.Select(l => (l.Depth, l.Asset, l.Video))))
                    throw new InvalidDataException("unknown-layer");
            }
            if (!stage.Audio.Tracks.Select(t => (t.Channel, t.Asset))
                .SequenceEqual(layout.Audio.Tracks.Select(t => (t.Channel, t.Asset))))
                throw new InvalidDataException("unknown-track");
        }
    }

    internal sealed class ResumeCatalog
    {
        private readonly ResumeRule[] rules;
        private readonly string locale;

        internal ResumeCatalog(string locale, params ResumeRule[] verified)
        {
            if (string.IsNullOrWhiteSpace(locale) || verified == null || verified.Any(r => r == null))
                throw new ArgumentException("Invalid resume catalog.");
            this.locale = locale;
            rules = (ResumeRule[])verified.Clone();
        }

        internal ResumeRule Resolve(string resource, string version, string language, string id)
        {
            if (language != locale) throw new InvalidDataException("locale-mismatch");
            var edition = rules.Where(r => r.Boundary.Current.Resource == resource &&
                r.Boundary.Current.Version == version && r.Boundary.Current.Locale == locale).ToArray();
            if (edition.Length == 0) throw new InvalidDataException("unmapped-edition");
            var matches = edition.Where(r => r.Boundary.Current.Id == id).ToArray();
            if (matches.Length != 1) throw new InvalidDataException(matches.Length == 0 ? "unknown-id" : "ambiguous-id");
            return matches[0];
        }

        // The caller must supply the owner's complete, settled media, typed store and queued tail.
        // This method observes only. It never advances, dispatches, requests input or swaps a session.
        internal ResumeCandidate Capture(StoryRunner runner, StoryRunner.Step step, StageState confirmed,
            IDictionary<string, object> variables, IReadOnlyList<ResumeAddress> tail)
        {
            if (runner == null || runner != VNManager.Session.Trial || step == null || runner.Current != step ||
                runner.PendingStage != null || runner.PendingMedia != null || runner.Origin == null || runner.Diagnostic != null ||
                (step.Reason != Wait.Confirm && step.Reason != Wait.Choice && step.Reason != Wait.TextInput))
                throw new InvalidDataException("not-settled");
            if (runner.InputSource != null)
            {
                var root = runner.Origin;
                while (root.Parent != null) root = root.Parent;
                if (runner.InputSource.Origin != root) throw new InvalidDataException("changed-source");
            }
            if (runner.StageTrial && (runner.ConfirmedStage?.Speech != confirmed?.Speech ||
                (confirmed != null && (!runner.ConfirmedStage.Actors.SequenceEqual(confirmed.Actors) ||
                    runner.ConfirmedStage.Visuals != null && runner.ConfirmedStage.Visuals != confirmed.Visuals ||
                    runner.ConfirmedStage.Audio != null && runner.ConfirmedStage.Audio != confirmed.Audio))))
                throw new InvalidDataException("unconfirmed-stage");
            var matches = rules.Where(r => r.Matches(runner, step)).ToArray();
            if (matches.Length != 1) throw new InvalidDataException(matches.Length == 0 ? "unknown-wait" : "ambiguous-id");
            var boundary = matches[0].Boundary;
            var site = boundary.Current;
            var rule = Resolve(site.Resource, site.Version, site.Locale, site.Id);
            if (tail == null || tail.Count != boundary.Queue.Count ||
                boundary.Queue.Where((q, i) => !q.Matches(tail[i])).Any())
                throw new InvalidDataException("invalid-tail");
            var candidate = new ResumeCandidate(boundary, confirmed, variables);
            rule.Validate(candidate);
            if (runner.StageTrial && confirmed != null && !ResumeReadback.Matches(confirmed, out var issue))
                throw new InvalidDataException(issue);
            if (runner != VNManager.Session.Trial || runner.Current != step) throw new InvalidDataException("stale-owner");
            return candidate;
        }
    }
}
#endif
