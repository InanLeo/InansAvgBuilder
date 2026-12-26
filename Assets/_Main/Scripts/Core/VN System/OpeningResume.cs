#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CHARACTERS;
using COMMANDS;
using DIALOGUE;
using History;
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

namespace VISUALNOVEL
{
    // One reviewed root and no queued tail. Never infer history, speaker, or credit from an offset.
    internal sealed class OpeningResume
    {
        private const string Key = "Dialogue Files/Yuri event DEMO";
        private readonly ResumeRule rule;
        private readonly StageState stage;
        private readonly string expected;
        internal readonly ResumeCatalog Catalog;

        private static Conversation Source()
        {
            if (!ConversationManager.YuriRouteRequested() ||
                !Environment.GetCommandLineArgs().Contains("-p8RouteResume") ||
                !Environment.GetCommandLineArgs().Contains("-p8FullDemo"))
                throw new InvalidDataException("route-opt-in-required");
            var view = FileManager.ReadConversation(Resources.Load<TextAsset>(Key), Key);
            if (!ConversationManager.VerifiedYuri(view) ||
                view.Origin.Locale != LocalizationSettings.SelectedLocale.Identifier.Code)
                throw new InvalidDataException("wrong-route-edition");
            return view;
        }

        internal const string Face = ":yuri/route/change-face@1";
        internal int Index => rule.Boundary.Current.Row - 1;
        internal int HistorySize => Index == 6 ? 1 : 100;

        internal OpeningResume(bool honda = false)
        {
            var view = Source();
            var locale = view.Origin.Locale;
            if (!DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource)?.text,
                Resources.Load<TextAsset>, out var map, out _)) throw new InvalidDataException("invalid-map");
            ResumeAddress next;
            if (honda)
            {
                stage = StoryRunner.MemoryLayout(view);
                view.SetProgress(stage.Speech.Line - 1);
                next = new ResumeAddress(view.Origin, locale + Face, stage.Speech.Line + 1);
            }
            else
            {
                var line = DialogueParser.Parse(view.GetLines()[6]);
                view.SetProgress(6);
                var speech = new StageSpeech(view.SegmentSource(6, 1).Value, null, line.speakerData.charName,
                    line.speakerData.displayName, "", line.dialoguesData.segments.Single().dialogues, 1);
                stage = new StageState(Array.Empty<StageActor>(), speech,
                    new StageVisuals(false, false, new StagePanel("Background"),
                        new StagePanel("Cinematic", new StageLayer(0, FilePaths.resources_backgroundImages + "Shot20")),
                        new StagePanel("ForeGround")), new StageAudio());
                // 8.1 is the instruction before the timed append, not a confirmable read unit.
                next = new ResumeAddress(view.Origin, locale + ":yuri/opening/salesman-start@1", 8, 1);
            }
            rule = new ResumeRule(map, view, StoryRunner.Wait.Confirm, 1, next, Array.Empty<ResumeAddress>(),
                new Dictionary<string, Type>(), stage);
            if (!honda && rule.Boundary.Current.Id != locale + ":yuri/opening/greeting@1")
                throw new InvalidDataException("wrong-greeting");
            Catalog = new ResumeCatalog(locale, rule);
            expected = ResumeMemory.Encode(new ResumeCandidate(rule.Boundary, stage, new Dictionary<string, object>()));
        }

        internal ResumeCapture Take(GameSession session, StoryRunner.Step wait)
        {
            var game = DialogueSystem.instance;
            var runner = session?.Route;
            var history = HistoryManager.instance;
            if (session != VNManager.Session || game == null || runner == null || runner.Current != wait ||
                wait == null || !rule.Matches(runner, wait) ||
                VNManager.StagingResume || session.Trial != null || session.PendingQueue != null ||
                session.File?.newGame != true || session.File.playerName != null ||
                ResumeCapture.ReadValues(session).Count != 0 ||
                runner.Origin.Locale != LocalizationSettings.SelectedLocale.Identifier.Code ||
                !game.conversationManager.CanCaptureOpening(runner) ||
                history == null || history.isViewHistory || history.history.Count != HistorySize ||
                !game.prormpt.isShowing || !game.Inputs.CanRoute || game.autoReader?.isOn == true ||
                !CharacterHighlighter.Instance.isHighlightingEnabled || !CommandManager.instance.OwnsOperations ||
                game.conversationManager.architect.CharacterMod != stage.Speech.Speed)
                throw new InvalidDataException("opening-not-settled");
            if (!game.conversationManager.DrainOpening(runner) || !runner.SettledOpening)
                throw new InvalidDataException("unsettled-command");
            if (!ResumeReadback.MatchesOpening(stage, out var issue)) throw new InvalidDataException(issue);
            return ResumeCapture.Opening(expected, history.history, Catalog);
        }

        internal void Check(ResumeCapture capture)
        {
            if (capture?.Data != expected || !rule.Boundary.Current.SameEdition(Source().Origin))
                throw new InvalidDataException("invalid-opening");
        }

        internal void Prepare(StoryRunner runner)
        {
            var view = Source();
            if (!rule.Boundary.Current.SameEdition(view.Origin) ||
                !ConversationManager.PrepareOpening(runner, view, Index) || !rule.Matches(runner, runner.Current))
                throw new InvalidDataException("invalid-route");
        }

        internal void Present()
        {
            foreach (var panel in stage.Visuals.Panels)
            foreach (var spec in panel.Layers)
            {
                var layer = GraphicPanelManager.instance.GetPanel(panel.Name).GetLayer(spec.Depth, true);
                if (layer.currentGraphic != null || layer.oldGraphics.Count != 0)
                    throw new InvalidDataException("busy-opening");
                if (spec.Empty) continue;
                var image = Resources.Load<Texture>(spec.Asset);
                if (image == null) throw new InvalidDataException("missing-opening");
                layer.SetTexture(image, filePath: spec.Asset, immediate: true);
                Bind(layer.currentGraphic, image);
            }
            if (stage.Visuals.Memory) MemoryController.instance.SetStageMemory(true, 1);
            foreach (var track in stage.Audio.Tracks)
            {
                var clip = Resources.Load<AudioClip>(track.Asset);
                if (clip == null) throw new InvalidDataException("missing-track");
                AudioManager.instance.TryGetChannel(track.Channel, true).PlayTrack(clip, track.Loop,
                    track.Gain, track.Gain, track.Pitch, track.Asset);
            }
            CharacterHighlighter.Instance.isHighlightingEnabled = true;
            new StagePresenter(DialogueSystem.instance, CharacterManager.instance).Restore(stage);
            foreach (var actor in CharacterManager.instance.allCharacters)
                CharacterHighlighter.Instance.RegisterCharacter(actor);
        }

        // Immediate chapter images have no FadeIn completion to bind the RawImage.
        internal static void Bind(GraphicObject graphic, Texture image)
        {
            var renderer = graphic.renderer;
            var transition = renderer.material;
            renderer.texture = image;
            renderer.material = null;
            UnityEngine.Object.Destroy(transition);
        }
    }

    public partial class VNManager
    {
        // A live exchange can adopt only the exact, already presented wait. No redraw or rewind.
        internal static bool TrySwapOpening(OpeningResume opening, ResumeCapture capture, GameSession expected,
            StoryRunner.Step wait, out string issue)
        {
            issue = "wrong-session";
            if (expected != Session || opening == null || capture == null || wait == null || StagingResume ||
                instance == null || DialogueSystem.instance == null) return false;
            var game = DialogueSystem.instance;
            var epoch = game.Inputs.ResumeInputEpoch;
            var manager = game.conversationManager;
            ResumeRequest request;
            try
            {
                opening.Check(capture);
                if (!ResumeMemory.TryPrepare(capture.Data, opening.Catalog, out var snapshot, out issue)) return false;
                request = new ResumeRequest(capture, opening.Catalog, snapshot, opening);
                opening.Prepare(request.Owner);
                var outgoing = opening.Take(expected, wait);
                if (outgoing.HistoryPayload != capture.HistoryPayload || outgoing.Data != capture.Data)
                    throw new InvalidDataException("different-view");
            }
            catch (Exception error) when (error is InvalidDataException || error is ArgumentException ||
                error is InvalidOperationException)
            {
                issue = error.Message;
                return false;
            }
            if (game != DialogueSystem.instance || game.Inputs.ResumeInputEpoch != epoch || !game.Inputs.CanRoute ||
                Session != expected || !manager.DetachOpening(expected.Route, wait))
            {
                issue = "owner-changed";
                return false;
            }
            Session = request.Detached;
            expected.Route.Cancel();
            game.Inputs.WaitForRelease();
            manager.ResumeOpening(Session.Route);
            issue = null;
            return true;
        }
    }

    internal sealed partial class ResumeCapture
    {
        internal static ResumeCapture Opening(string expected, IEnumerable<HistoryState> items, ResumeCatalog catalog)
        {
            var shot = new ResumeCapture(expected, items.Select(item => JsonUtility.ToJson(item)).ToArray());
            if (!ResumeMemory.TryPrepare(expected, catalog, out var candidate, out var issue))
                throw new InvalidDataException(issue);
            return FromScratch(candidate, shot.HistoryPayload);
        }
    }
}

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        // Project the already vetted cast and media commands without running the excerpt.
        internal static StageState MemoryLayout(Conversation source)
        {
            var review = new StoryRunner(StageSample.FullActors);
            var catalog = CommandCatalog.Create();
            review.PrepareActors(source, catalog, true);
            if (review.Diagnostic == null) review.PrepareMedia(source, catalog);
            if (review.Diagnostic != null) throw new InvalidDataException(review.Diagnostic);
            var plan = review.mediaPlans[review.Current.Instruction];
            return review.StageTarget(review.Current).WithVisuals(plan.Image).WithAudio(plan.Sound);
        }

        private bool ReviewedIndex(int index) => index == 6 || index == (Origin.Locale == "en" ? 214 : 216);

        internal bool SettledOpening => ChapterTrial && ChapterExits == 0 && chapters.Count == 1 &&
            Current?.Reason == Wait.Confirm && ReviewedIndex(Current.Instruction) && Current.SegmentOffset == 0 &&
            Chapter.Origin == Origin && Chapter.GetProgress() == Current.Instruction && Incoming == null &&
            WaitingOperation == Guid.Empty && operations.Count == 0 && Diagnostic == null;

        internal bool RestoreOpening(int index)
        {
            if (!ChapterTrial || ChapterExits != 0 || Current?.Instruction != 0 ||
                Current.Reason != Wait.Commands || operations.Count != 0 || chapters.Count != 1) return false;
            if (!ReviewedIndex(index)) return false;
            Enter(index, 0);
            return Complete(Current) && SettledOpening;
        }
    }

    public partial class ConversationManager
    {
        internal static bool PrepareOpening(StoryRunner runner, Conversation source, int index) =>
            !runner.Started && PrepareYuriRoute(runner, source) && runner.RestoreOpening(index);

        internal bool CanCaptureOpening(StoryRunner runner) =>
            Route == runner && process != null && Presenting && CanAdvance && !revealRequested && !skipped &&
            !WaitingForCommand && conversationQueue.isEmpty() &&
            CurrentSegment?.Origin == runner.Origin && CurrentSegment?.Line == runner.Current.Instruction + 1 && CurrentSegment?.Segment == 1 &&
            PendingSegment == null;

        // Non-blocking effects can finish during the prompt. Acknowledge only completed
        // operations. Capturing must never hurry a fade or advance a story instruction.
        internal bool DrainOpening(StoryRunner runner)
        {
            if (runner != Route || chapterHandles.Any(h => !h.Handle.isDone ||
                h.Handle.Result != CoroutineWrapper.Ending.Completed)) return false;
            PollOperations(runner);
            return chapterHandles.Count == 0;
        }

        internal bool DetachOpening(StoryRunner runner, StoryRunner.Step wait)
        {
            if (!CanCaptureOpening(runner) || runner.Current != wait || chapterHandles.Count != 0) return false;
            dialogueSystem.StopCoroutine(process);
            process = null;
            return true;
        }

        internal void ResumeOpening(StoryRunner runner)
        {
            CommandManager.instance.EnableOperationOwnership();
            ClearSegmentSource();
            userPrompt = revealRequested = false;
            CurrentSegment = runner.Chapter.SegmentSource(runner.Current.Instruction, 1);
            Presenting = true;
            process = dialogueSystem.StartCoroutine(RunYuriRoute(runner, runner.Current));
        }
    }
}
#endif
