#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using History;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;

namespace VISUALNOVEL
{
    // Disposable capture and scratch restoration only. The immutable log never enters a player slot.
    internal sealed partial class ResumeCapture
    {
        internal readonly string Data;
        private readonly string[] log;

        private ResumeCapture(string data, string[] history)
        {
            Data = data;
            log = history;
        }

        internal static ResumeCapture Take(ResumeCatalog catalog, StoryRunner owner, StoryRunner.Step wait)
        {
            var session = VNManager.Session;
            var game = DialogueSystem.instance;
            var history = HistoryManager.instance;
            if (owner == null || session.Trial != owner || wait == null || owner.Current != wait ||
                !owner.MediaTrial || session.PendingQueue != null || game == null || game.isRunningConversation ||
                game.conversationManager.GetConversationQueue().Length != 0 || history == null ||
                history.isViewHistory || history.history.Count > HistoryManager.HISTORY_CACHE_LIMIT ||
                session.File.playerName != null ||
                (wait.Reason == StoryRunner.Wait.Choice ? ChoicePanel.instance?.MatchesTrialChoice(
                    owner.Line.dialoguesData.rawData, owner.ChoiceTitles) != true :
                 wait.Reason != StoryRunner.Wait.Confirm || !game.prormpt.isShowing))
                throw new InvalidDataException("not-capturable");

            var values = ReadValues(session);
            var log = history.history.Select(h => JsonUtility.ToJson(h)).ToArray();
            var candidate = catalog.Capture(owner, wait, owner.ConfirmedStage, values, Array.Empty<ResumeAddress>());
            return new ResumeCapture(ResumeMemory.Encode(candidate), log);
        }

        internal static Dictionary<string, object> ReadValues(GameSession session)
        {
            var values = new Dictionary<string, object>();
            foreach (var db in session.Databases.Values)
                foreach (var pair in db.Variables)
                {
                    if (db.name == "VN" && pair.Key == "mainCharName") continue;
                    var name = db.name == "Default" ? pair.Key : db.name + "." + pair.Key;
                    values.Add(name, pair.Value.Get());
                }
            return values;
        }

        internal void RestoreLog()
        {
            var history = HistoryManager.instance;
            if (history == null || history.history.Count != 0) throw new InvalidDataException("busy-history");
            foreach (var json in log)
            {
                var item = JsonUtility.FromJson<HistoryState>(json);
                if (item?.dialogue == null || JsonUtility.ToJson(item) != json)
                    throw new InvalidDataException("invalid-log");
                history.history.Add(item);
                history.logManager.AddLog(item);
            }
        }

        internal bool SameLog() => HistoryManager.instance != null &&
            log.SequenceEqual(HistoryManager.instance.history.Select(h => JsonUtility.ToJson(h)));
    }

    public partial class VNManager
    {
        internal sealed class ResumeRequest
        {
            internal readonly GameSession Previous = Session;
            internal readonly GameSession Detached;
            internal readonly ResumeCapture Capture;
            internal readonly ResumeRule Rule;
            internal readonly ResumeCandidate Candidate;
            internal bool Validating, Published;
            internal InputRouter Input;
            internal int InputEpoch;

            internal bool Interrupted => Input != null && (DialogueSystem.instance == null ||
                DialogueSystem.instance.Inputs != Input || InputEpoch != Input.ResumeInputEpoch ||
                !Input.AllowsResume(Candidate.Boundary.Reason == StoryRunner.Wait.Choice));
            internal string Error;

            internal readonly OpeningResume Opening;
            internal StoryRunner Owner => Detached.Route ?? Detached.Trial;

            internal ResumeRequest(ResumeCapture capture, ResumeCatalog catalog, ResumeCandidate candidate,
                OpeningResume opening = null)
            {
                Capture = capture;
                Candidate = candidate;
                var site = candidate.Boundary.Current;
                Rule = catalog.Resolve(site.Resource, site.Version, site.Locale, site.Id);
                Opening = opening;
                if (opening == null && candidate.Boundary.Next?.Id ==
                    candidate.Boundary.Current.Locale + OpeningResume.Face)
                    throw new InvalidDataException("route-required");
                opening?.Check(capture);
                var session = Detached = new GameSession { File = new VNGameSave() };
                if (opening == null) session.Trial = StoryRunner.Rebuild(candidate);
                else session.Route = StoryRunner.ForChapters();
                foreach (var pair in candidate.Variables)
                {
                    var name = pair.Key.Split('.');
                    if (name.Length > 2 || name.Any(string.IsNullOrEmpty) ||
                        (name.Length == 2 && (name[0] == "VN" || name[0] == "Default")))
                        throw new InvalidDataException("unsupported-variable");
                    var key = name.Length == 2 ? name[0] : "Default";
                    if (!session.Databases.TryGetValue(key, out var db))
                        session.Databases.Add(key, db = new VariableStore.Database(key));
                    db.Variables.Add(name.Last(), new VariableStore.Variable<object>(pair.Value));
                }
                var links = new VariableStore.Database("VN");
                links.Variables.Add("mainCharName", new VariableStore.Variable<string>("",
                    () => session.File.playerName, value => session.File.playerName = value));
                session.Databases.Add("VN", links);
            }
        }

        private static ResumeRequest reserved;
        private ResumeRequest staging;
        internal static bool StagingResume => reserved != null || (instance != null && instance.staging != null);
        internal static GameSession PresentationSession =>
            instance != null && instance.staging != null ? instance.staging.Detached : Session;

        internal static bool TryResume(ResumeCapture capture, ResumeCatalog catalog, out ResumeRequest request,
            out string issue, OpeningResume opening = null)
        {
            request = null;
            issue = "unavailable";
            if (!Application.isBatchMode || Application.companyName != "P0Isolation" || StagingResume ||
                capture == null || catalog == null || instance != null || MainMenu.instance == null ||
                Session.File != null || Session.Trial != null || Session.Route != null || Session.PendingQueue != null ||
                (opening != null && opening.Catalog != catalog)) return false;
            if (!ResumeMemory.TryPrepare(capture.Data, catalog, out var candidate, out issue)) return false;
            if (candidate.Boundary.Current.Locale != LocalizationSettings.SelectedLocale.Identifier.Code)
            {
                issue = "locale-mismatch";
                return false;
            }
            try
            {
                request = reserved = new ResumeRequest(capture, catalog, candidate, opening);
                MainMenu.instance.ContinueGame();
                return true;
            }
            catch (Exception ex)
            {
                reserved?.Owner.Cancel();
                reserved = request = null;
                issue = ex.Message;
                return false;
            }
        }

        // Scope this in-game entry to a completed, identical presentation. Preparing a
        // different picture or prompt in a live scene would mutate the previous owner.
        internal static bool TrySwapVisible(ResumeCapture capture, ResumeCatalog catalog, GameSession expected,
            StoryRunner.Step wait, out string issue)
        {
            issue = "unavailable";
            var game = DialogueSystem.instance;
            var owner = Session.Trial;
            bool choosing = wait?.Reason == StoryRunner.Wait.Choice;
            if (!Application.isBatchMode || Application.companyName != "P0Isolation" || instance == null ||
                capture == null || catalog == null || expected != Session || StagingResume || game == null ||
                owner == null || owner.Current != wait || (!choosing && wait?.Reason != StoryRunner.Wait.Confirm) ||
                !(choosing ? game.Inputs.CanSubmitPanel : game.Inputs.CanRoute) ||
                game.autoReader?.isOn == true || !capture.SameLog()) return false;
            if (!ResumeMemory.TryPrepare(capture.Data, catalog, out var candidate, out issue)) return false;
            ResumeRequest request;
            Action renew = null;
            try
            {
                if (candidate.Boundary.Current.Locale != LocalizationSettings.SelectedLocale.Identifier.Code)
                    throw new InvalidDataException("locale-mismatch");
                if (candidate.Boundary.Reason != wait.Reason || (candidate.Stage == null) != choosing)
                    throw new InvalidDataException("different-wait");
                if (!choosing && !ResumeReadback.Matches(candidate.Stage, out issue)) return false;
                var observed = ResumeCapture.Take(catalog, owner, wait);
                if (!observed.SameLog() || !ResumeMemory.TryPrepare(observed.Data, catalog, out var active, out issue))
                    return false;
                var values = candidate.Variables.ToDictionary(p => p.Key, p => p.Value);
                if (ResumeMemory.Encode(new ResumeCandidate(active.Boundary, active.Stage, values)) != capture.Data)
                    throw new InvalidDataException("different-presentation");
                request = new ResumeRequest(capture, catalog, candidate);
                var incoming = request.Detached.Trial;
                if (choosing)
                {
                    renew = ChoicePanel.instance.PrepareTrialRenewal(incoming.Line.dialoguesData.rawData, incoming.ChoiceTitles);
                    if (renew == null) throw new InvalidDataException("changed-choice");
                }
                else if (!incoming.PrepareAdoption(owner, candidate))
                    throw new InvalidDataException("invalid-adoption");
                if (!request.Rule.Matches(incoming, incoming.Current))
                    throw new InvalidDataException("invalid-adoption");
                request.Detached.Presentation = expected.Presentation;
            }
            catch (Exception ex)
            {
                issue = ex.Message;
                return false;
            }
            if (Session != expected || owner.Current != wait || Session.Trial != owner ||
                game != DialogueSystem.instance || !(choosing ? game.Inputs.CanSubmitPanel : game.Inputs.CanRoute) ||
                !game.conversationManager.DetachPublished(owner, wait))
            {
                issue = "changed-owner";
                return false;
            }
            // No yields or external setters between the final ownership check and publication.
            renew?.Invoke();
            Session = request.Detached; // Retain the settled scene and issue a new input owner.
            owner.RetireAdopted();
            game.Inputs.WaitForRelease();
            game.conversationManager.ResumeTrial(Session.Trial);
            issue = null;
            return true;
        }

        private bool TakePendingResume()
        {
            staging = reserved;
            reserved = null;
            return staging != null;
        }

        private bool RetirePendingResume()
        {
            if (staging == null) return false;
            var outgoing = staging;
            outgoing.Error ??= "scene-retired";
            try { outgoing.Owner.Cancel(); }
            finally
            {
                if (staging == outgoing) staging = null;
                if (ReferenceEquals(instance, this)) instance = null;
            }
            return true;
        }

        private IEnumerator ActivateResume()
        {
            var request = staging;
            var prepare = StageResume(request);
            double deadline = Time.realtimeSinceStartupAsDouble + 25;
            while (staging == request)
            {
                try
                {
                    if (Session != request.Previous || instance != this ||
                        request.Candidate.Boundary.Current.Locale != LocalizationSettings.SelectedLocale.Identifier.Code)
                        throw new InvalidDataException("stale-owner");
                    if (Time.realtimeSinceStartupAsDouble >= deadline) throw new TimeoutException("stage-timeout");
                    if (request.Interrupted) throw new InvalidDataException("input-owner");
                    if (!prepare.MoveNext())
                    {
                        if (request.Interrupted) throw new InvalidDataException("input-owner");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    // Do not navigate over a user's modal or silently resume after a focus
                    // change. Keep the cancelled scene fenced until explicitly retired.
                    bool interrupted = request.Interrupted || InputRouter.MenuOwnsInput;
                    request.Error = interrupted ? "input-owner" : ex.Message;
                    request.Owner.Cancel();
                    Debug.LogWarning("恢复试验已中止，原会话未被替换。 " + ex.Message);
                    if (!interrupted && instance == this && Session == request.Previous)
                        SceneManager.LoadScene(MainMenu.MAIN_MENU_SCENE);
                    yield break;
                }
                yield return null;
            }
            if (request != staging || instance != this || Session != request.Previous) yield break;
            // The first point at which input, stores, file and progress refer to the new playthrough.
            Session = request.Detached;
            staging = null;
            request.Published = true;
            var manager = DialogueSystem.instance.conversationManager;
            if (request.Opening != null) manager.ResumeOpening(Session.Route);
            else manager.ResumeTrial(Session.Trial);
        }

        private IEnumerator StageResume(ResumeRequest request)
        {
            yield return null;
            while (MemoryController.instance == null || !MemoryController.instance.StageReady ||
                   AudioManager.instance == null || AudioManager.instance.channels.Values.Any(c => !c.StageIdle))
                yield return null;

            var runner = request.Owner;
            var game = DialogueSystem.instance;
            if (game == null || game.isRunningConversation || game.conversationManager.GetConversationQueue().Length != 0 ||
                ChoicePanel.instance == null || ChoicePanel.instance.isWaitingOnUserChoice)
                throw new InvalidDataException("busy-scene");
            if (game.autoReader != null && game.autoReader.isOn) game.autoReader.Disable();
            if (request.Candidate.Stage != null)
            {
                if (!game.dialogueContainer.isVisable) game.dialogueContainer.Show();
                if (request.Opening != null)
                {
                    request.Opening.Prepare(runner);
                    request.Opening.Present();
                }
                else
                {
                    var step = runner.Current;
                    var op = runner.PresentStage(step, game);
                    if (op == null) throw new InvalidDataException(runner.Diagnostic ?? "missing-operation");
                    while (runner.Current == step && !runner.TryConfirmStage(step, op)) yield return null;
                }
                if (runner.Current.Reason != StoryRunner.Wait.Confirm)
                    throw new InvalidDataException(runner.Diagnostic ?? "retired-operation");
                while (!game.PresentsDialogue) yield return null;
            }
            else
            {
                ChoicePanel.instance.Show(runner.Line.dialoguesData.rawData, runner.ChoiceTitles);
            }
            request.Capture.RestoreLog();
            var current = runner.Current;
            var panel = ChoicePanel.instance;
            var decision = panel.lastDecision;
            request.Input = game.Inputs;
            request.InputEpoch = request.Input.ResumeInputEpoch;
            request.Validating = true;
            yield return null; // Allow deferred destruction and layout work before the final readback.
            if (game != DialogueSystem.instance || game.isRunningConversation || game.conversationManager.GetConversationQueue().Length != 0 ||
                runner.Current != current || runner.PendingStage != null || runner.PendingMedia != null ||
                !request.Rule.Matches(runner, current) || !request.Capture.SameLog() || panel != ChoicePanel.instance ||
                panel.lastDecision != decision || panel.isWaitingOnUserChoice != (current.Reason == StoryRunner.Wait.Choice))
                throw new InvalidDataException("changed-boundary");
            if (request.Candidate.Stage != null)
            {
                string reason;
                bool matches = request.Opening == null
                    ? ResumeReadback.Matches(request.Candidate.Stage, out reason)
                    : ResumeReadback.MatchesOpening(request.Candidate.Stage, out reason);
                if (!matches) throw new InvalidDataException(reason);
            }
            else if (!panel.MatchesTrialChoice(runner.Line.dialoguesData.rawData, request.Candidate.Boundary.Options))
                throw new InvalidDataException("changed-choice");
            var session = request.Detached;
            var values = ResumeCapture.ReadValues(session);
            if (request.Opening != null && (!runner.SettledOpening || session.Route != runner ||
                !CharacterHighlighter.Instance.isHighlightingEnabled || !COMMANDS.CommandManager.instance.CanAdoptOpening))
                throw new InvalidDataException("changed-route");
            if (request.Owner != runner || session.File?.newGame != true || session.File.playerName != null ||
                session.PendingQueue != null || values.Count != request.Candidate.Variables.Count ||
                values.Any(pair => !request.Candidate.Variables.TryGetValue(pair.Key, out var expected) ||
                    !Equals(pair.Value, expected)) || game.autoReader?.isOn == true || game.prormpt.isShowing)
                throw new InvalidDataException("changed-session");
            game.Inputs.WaitForRelease();
        }
    }
}
#endif
