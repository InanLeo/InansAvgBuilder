#if UNITY_EDITOR
// Copy beside ResumeCandidateTrial and the P6 trials in a disposable batch project.
// ResumeCandidateTrial.Begin -activateResume [-trialEnglish]. Never opens a player slot.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Newtonsoft.Json.Linq;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;

public static partial class ResumeCandidateTrial
{
    private static ResumeCatalog ActorBook()
    {
        var view = Read(Yuri);
        int row = English ? 215 : 217;
        view.SetProgress(row - 1);
        var next = new ResumeAddress(view.Origin, Locale + ":yuri/honda/change-face@1", row + 1);
        var visuals = new StageVisuals(true, false, new StagePanel("Background",
            new StageLayer(0, FilePaths.resources_backgroundImages + "Background09")),
            new StagePanel("Cinematic", new StageLayer(0)), new StagePanel("ForeGround"));
        var audio = new StageAudio(new StageTrack(1, FilePaths.resources_music + "Honda_and_Asako_maou_bgm_healing12b"));
        var layout = ActorStageTrial.ReviewedYuri(view).WithVisuals(visuals).WithAudio(audio);
        return new ResumeCatalog(Locale, new ResumeRule(map, view, Wait.Confirm, 1, next, Empty, Types(), layout));
    }

    private static ResumeCatalog FlowerBook()
    {
        var source = Read(StoryRunner.FlowerKey);
        source.SetProgress(9);
        var types = Types();
        types.Add("Raelin.love", typeof(int));
        types.Add("Stella.love", typeof(int));
        var rules = new List<ResumeRule>
        {
            new ResumeRule(map, source, Wait.Choice, 0, null, Empty, types, null,
                "zh-Hans:flowers/prompt/gift@1", "Give flowers to who?", new[] { "Raelin", "Stella" })
        };
        foreach (int row in new[] { 20, 24 })
        {
            var arm = row == 20 ? DialogueOrigin.Route.If : DialogueOrigin.Route.Else;
            var body = new List<string> { source.GetLines()[row - 1] };
            var child = new Conversation(body);
            child.SetOrigin(source.Origin.Child(arm, null, 17, 25, body, new List<int> { row - 1 }));
            var speech = new StageSpeech(child.SegmentSource(0, 1).Value, null, "narrator", "", "",
                DialogueParser.Parse(body[0]).dialoguesData.segments[0].dialogues, 1);
            var layout = new StageState(Array.Empty<StageActor>(), speech,
                new StageVisuals(false, false, new StagePanel("Background"), new StagePanel("Cinematic"),
                    new StagePanel("ForeGround")), new StageAudio());
            var branch = new Dictionary<string, Type>(types);
            branch[row == 20 ? "Raelin.love" : "Stella.love"] = typeof(double);
            var heading = new ResumeAddress(source.Origin, "zh-Hans:flowers/parent/heading@1", 28, 1);
            rules.Add(new ResumeRule(map, child, Wait.Confirm, 1, heading, Empty, branch, layout));
        }
        return new ResumeCatalog(Locale, rules.ToArray());
    }

    private static Button[] Buttons()
    {
        var layout = (VerticalLayoutGroup)new SerializedObject(ChoicePanel.instance)
            .FindProperty("buttonLayoutGroup").objectReferenceValue;
        return layout.GetComponentsInChildren<Button>().Where(b => b.gameObject.activeInHierarchy).ToArray();
    }

    private static void Value(string key, object expected) =>
        Check(VariableStore.TryGetValue(key, out var actual) && Equals(actual, expected), key + " type/value " + actual);

    private static void WaitAt(StoryRunner runner, int row)
    {
        Check(runner.Current.Reason == Wait.Confirm && runner.Current.Instruction == row - 1 &&
            runner.PendingStage == null && runner.PendingMedia == null && Game.prormpt.isShowing &&
            runner.ConfirmedStage.Speech.Line == row && Story.architect.currentText ==
            runner.ConfirmedStage.Speech.Prefix + runner.ConfirmedStage.Speech.Text, "settled " + row);
    }

    private static bool Awaiting(StoryRunner runner, int row)
    {
        if (runner.Current?.Terminal == true) throw new InvalidDataException(stage + " " + runner.Diagnostic);
        return runner.Current?.Reason != Wait.Confirm || runner.Current.Instruction != row - 1 ||
            !Game.prormpt.isShowing || !Game.PresentsDialogue;
    }

    private static void AdvanceOnce(StoryRunner runner)
    {
        var before = runner.Current;
        Game.ConfirmAt(Story.PromptStartedAt - .01);
        Check(runner.Current == before, "pre-prompt input");
        Game.OnUserPrompt_next();
        var next = runner.Current;
        accepted = next != before ? 1 : 0;
        Game.OnUserPrompt_next();
        repeated = runner.Current != next ? 1 : 0;
        Check(before != next && runner.Current == next &&
            runner.Confirm(before, Time.frameCount + 1) == StoryRunner.Input.Rejected &&
            !runner.Reject(before, "late") && !runner.Cancel(before), "first confirm once");
    }

    private static IEnumerator SelectMenuLocale()
    {
        while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
        Check(LocalizationSettings.SelectedLocale.Identifier.Code == Locale, "selected menu locale");
    }

    private static IEnumerator Home()
    {
        Time.timeScale = 1;
        SceneManager.LoadScene(MainMenu.MAIN_MENU_SCENE);
        while (Game != null || MainMenu.instance == null) yield return null;
        yield return null;
        Check(VNManager.Session.File == null && VNManager.Session.Trial == null &&
            AudioManager.instance.StageOwner == null && !VNManager.StagingResume, "released scene");
        var locale = SelectMenuLocale();
        while (locale.MoveNext()) yield return null;
    }

    private static IEnumerator InterruptRestore(ResumeCapture snapshot, ResumeCatalog book, bool menu)
    {
        var previous = VNManager.Session;
        Check(VariableStore.CreateVariable("menu", "retained"), "interruption sentinel");
        Check(VNManager.TryResume(snapshot, book, out var request, out var issue), "interrupt reserve " + issue);
        while (!request.Validating && request.Error == null) yield return null;
        Check(request.Error == null && !request.Published && VNManager.Session == previous, "interrupt validation");
        Game.SendMessage("OnApplicationFocus", true);
        Game.OnUserPrompt_next();
        if (menu) VNMenuManager.instance.OpenLoadPage();
        else Game.SendMessage("OnApplicationFocus", false);
        while (!request.Published && request.Error == null) yield return null;
        yield return null;
        Check(!request.Published && request.Error == "input-owner" && VNManager.Session == previous &&
            request.Detached.Trial.Current.Reason == Wait.Cancelled && VNManager.StagingResume &&
            (menu ? VNMenuManager.instance.IsOpen : !Game.Inputs.HasFocus), "retain competing owner " + request.Error);
        Value("menu", "retained");
        if (menu) VNMenuManager.instance.CloseRoot();
        else Game.SendMessage("OnApplicationFocus", true);
        yield return null;
        Game.OnUserPrompt_next();
        Check(!request.Published && !Game.Inputs.CanRoute && VNManager.Session == previous &&
            !VNManager.TryResume(snapshot, book, out _, out _), "release cannot revive stale request");
        var home = Home();
        while (home.MoveNext()) yield return null;
        Check(VNManager.Session == previous && !request.Published, "explicit return");
        VariableStore.RemoveVariable("menu");
        Debug.Log("P7 retained previous session during " + (menu ? "Load menu" : "focus loss"));
    }

    private static IEnumerator Restore(ResumeCapture snapshot, ResumeCatalog book, StoryRunner.Step stale, bool damage = false, bool disableBody = false)
    {
        var previous = VNManager.Session;
        Check(VariableStore.CreateVariable("menu", "retained"), "menu sentinel");
        double old = Time.realtimeSinceStartupAsDouble;
        Check(!VNManager.TryResume(snapshot, new ResumeCatalog(Locale), out _, out _) &&
            VNManager.Session == previous && !VNManager.StagingResume, "reject bad edition before scene");
        if (!damage) BeginScope(true);
        Check(VNManager.TryResume(snapshot, book, out var request, out var issue), "reserve " + issue);
        if (!damage) restoring = request;
        Check(!VNManager.TryResume(snapshot, book, out _, out _) && request.Previous == previous &&
            request.Detached != previous && request.Candidate != null && !request.Published &&
            VNManager.Session == previous, "one reservation");
        var runner = request.Detached.Trial;
        while (!request.Validating && request.Error == null) yield return null;
        Check(request.Error == null && VNManager.StagingResume && VNManager.Session == previous &&
            !request.Published && VNGameSave.activeFile == null, "pre-commit " + request.Error);
        Value("menu", "retained");
        var current = runner.Current;
        Game.SendMessage("OnApplicationFocus", true);
        Game.OnUserPrompt_next();
        if (current.Reason == Wait.Choice) Buttons()[0].onClick.Invoke();
        Check(runner.Current == current && !runner.Choose(current, 0) &&
            runner.Confirm(current, Time.frameCount) == StoryRunner.Input.Rejected &&
            !Game.Inputs.CanSubmitPanel, "staged callbacks fenced");
        if (damage)
        {
            var actor = CharacterManager.instance.GetCharacter("Yuri");
            var destination = actor.targetPosition;
            if (disableBody)
            {
                var body = ((Character_Sprite)CharacterManager.instance.GetCharacter("Asako")).layers[0].renderer;
                Check(body.isActiveAndEnabled && body.sprite.name == "asako_body", "recreated body");
                body.enabled = false;
            }
            else actor.root.anchorMin += Vector2.right * .13f;
            Check(actor.targetPosition == destination, "wrong actual anchor with right destination");
        }
        while (!request.Published && request.Error == null) yield return null;
        if (damage)
        {
            while (MainMenu.instance == null || Game != null) yield return null;
            yield return null;
            Check(request.Error == "unsettled-actor" && !request.Published && previous == VNManager.Session &&
                runner.Current.Reason == Wait.Cancelled && !VNManager.StagingResume && AudioManager.instance.StageOwner == null,
                "rollback " + request.Error);
            Value("menu", "retained");
            // The existing menu applies its authored default in LocalSelector.Start on each return.
            while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
            if (LocalizationSettings.SelectedLocale.Identifier.Code != Locale)
                Check(!VNManager.TryResume(snapshot, book, out _, out var mismatch) && mismatch == "locale-mismatch" &&
                    previous == VNManager.Session, "never reinterpret the same row in the default language");
            var locale = SelectMenuLocale();
            while (locale.MoveNext()) yield return null;
            VariableStore.RemoveVariable("menu");
            Debug.Log("P7 handoff rejected " + (disableBody ? "disabled Asako body" : "actual anchor drift") + " before swap");
            yield break;
        }
        Check(request.Published && request.Error == null && VNManager.Session == request.Detached &&
            runner.Current == current && !VNManager.StagingResume && !Game.autoReader.isOn &&
            !Story.isRunning && Story.GetConversationQueue().Length == 0 &&
            ReferenceEquals(VNGameSave.activeFile, request.Detached.File), "atomic handoff " + request.Error);
        Game.ConfirmAt(old);
        yield return null;
        Game.ConfirmAt(old);
        oldCallbacks = new[] { runner.Complete(stale), runner.Cancel(stale), runner.Reject(stale, "foreign"),
            runner.Confirm(stale, Time.frameCount) != StoryRunner.Input.Rejected, runner.Choose(stale, 0),
            runner.Current != current }.Count(result => result);
        Check(oldCallbacks == 0 && snapshot.SameLog() &&
            !VariableStore.HasVariable("menu") && previous.Databases["Default"].Variables["menu"].Get().Equals("retained"),
            "old session and stale input");
        Value("code", "007");
        Value("flag", false);
        Check(ResumeCapture.Take(book, runner, current).Data == snapshot.Data, "recapture equality");
        Time.timeScale = 4;
    }

    private static StoryRunner StartLive(StoryRunner.StageSample sample)
    {
        var runner = VNManager.BeginStageTrial(sample);
        Check(VariableStore.CreateVariable("code", "007") && VariableStore.CreateVariable("flag", false), "live seeds");
        MainMenu.instance.ContinueGame();
        return runner;
    }

    private static void CheckBodyVisibility(ResumeCatalog book, StoryRunner runner)
    {
        var wait = runner.Current;
        var asako = (Character_Sprite)CharacterManager.instance.GetCharacter("Asako");
        var body = asako.layers[0].renderer;
        var group = body.GetComponent<CanvasGroup>();
        var parent = body.transform.parent.gameObject;
        var empty = asako.layers.Single(l => l.layer == 1).renderer;
        Check(body.isActiveAndEnabled && body.sprite.name == "asako_body" && group != null &&
            group.alpha == 1 && empty.sprite.name == "empty", "real body, layer group and empty slot");
        void Refused()
        {
            InvalidCapture(() => ResumeCapture.Take(book, runner, wait));
            Check(!ResumeReadback.Matches(runner.ConfirmedStage, out var why) && why == "unsettled-actor" &&
                runner.Current == wait && Game.prormpt.isShowing, "invisible body cannot be captured");
        }
        try
        {
            body.enabled = false;
            Refused();
            body.enabled = true;
            group.alpha = 0;
            Refused();
            group.alpha = 1;
            parent.SetActive(false);
            Refused();
            parent.SetActive(true);
            empty.enabled = false;
            Check(ResumeReadback.Matches(runner.ConfirmedStage, out _), "intentional empty and hidden layers");
        }
        finally
        {
            body.enabled = true;
            group.alpha = 1;
            parent.SetActive(true);
            empty.enabled = true;
        }
    }

    private static IEnumerator Activation()
    {
        var locale = SelectMenuLocale();
        while (locale.MoveNext()) yield return null;
        InitializeEvidence();
        var actors = ActorBook();
        stage = "actor-control";
        int row = English ? 215 : 217;
        int last = English ? 367 : 365;
        var control = StartLive(StoryRunner.StageSample.ActorsWithPrelude);
        while (control.PendingStage == null && control.Diagnostic == null) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        Time.timeScale = 4;
        var oldOperation = control.PendingStage;
        var oldStep = control.Current;
        while (Awaiting(control, 3)) yield return null;
        WaitAt(control, 3);
        AdvanceOnce(control);
        ObserveCancel(control, actors);
        InvalidCapture(() => ResumeCapture.Take(actors, control, control.Current));
        while (Awaiting(control, row)) yield return null;
        var original = control.Current;
        var snapshot = ResumeCapture.Take(actors, control, original);
        CheckBodyVisibility(actors, control);
        var log = HistoryManager.instance.history.Single();
        Check(!string.IsNullOrEmpty(log.dialogue.currentDialogue) && log.graphics.Count > 0 &&
            !VNManager.TryResume(snapshot, actors, out _, out _) && VNManager.Session.Trial == control,
            "real opening history and no in-game replacement");
        string downstream = null;
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                stage = "actor-rollback";
                var fail = Restore(snapshot, actors, original, true);
                while (fail.MoveNext()) yield return null;
                var body = Restore(snapshot, actors, original, true, true);
                while (body.MoveNext()) yield return null;
                stage = "actor-interrupt";
                foreach (bool menu in new[] { true, false })
                {
                    var interrupted = InterruptRestore(snapshot, actors, menu);
                    while (interrupted.MoveNext()) yield return null;
                }
                stage = "actor-restore";
                var restore = Restore(snapshot, actors, original);
                while (restore.MoveNext()) yield return null;
                var restored = HistoryManager.instance.history.Single();
                Check(restored != log && restored.dialogue != log.dialogue && snapshot.SameLog() &&
                    !VNManager.Session.Trial.TryConfirmStage(oldStep, oldOperation) &&
                    !control.TryConfirmStage(oldStep, oldOperation), "independent history and retired operation");
            }
            var runner = VNManager.Session.Trial;
            WaitAt(runner, row);
            var yuri = CharacterManager.instance.GetCharacter("Yuri");
            var face = runner.ConfirmedStage.Actors.Single(a => a.Id == "HondaL").Sprites.ToArray();
            Check(!yuri.isVisable && runner.ConfirmedStage.Speech.Label == "Honda" &&
                runner.Current.NextInstruction == row && MemoryController.instance.StageEnabled &&
                AudioManager.instance.channels[1].activeTrack.StageStarts == 1 &&
                HistoryManager.instance.history.Count == 1, "first wait");
            var point = ObservePoint("yuri", runner, snapshot, actors, pass == 0);
            if (pass == 1) Rejected(actors, snapshot, true);
            int first = runner.Current.NextInstruction + 1;
            var command = DialogueParser.Parse(Read(Yuri).GetLines()[first - 1]).commandData.commands.Single().name;
            AdvanceOnce(runner);
            VerifyCredit(point);
            int firstAccepted = accepted, firstRepeated = repeated;
            while (Awaiting(runner, row + 2)) yield return null;
            WaitAt(runner, row + 2);
            var reply = runner.ConfirmedStage;
            Check(reply.Speech.Part == 2 && reply.Speech.Prefix == (English ? "" : "“") &&
                reply.Speech.Text == runner.Line.dialoguesData.segments[1].dialogues &&
                !face.SequenceEqual(reply.Actors.Single(a => a.Id == "HondaL").Sprites), "face and appended reply");
            var text = Story.architect.currentText;
            int changes = actions.Count(a => a == command);
            int delay = point == null ? 0 : delays.Single();
            AdvanceOnce(runner);
            while (Awaiting(runner, last)) yield return null;
            WaitAt(runner, last);
            Check(yuri == CharacterManager.instance.GetCharacter("Yuri") && yuri.isVisable &&
                !MemoryController.instance.StageEnabled && runner.Current.NextInstruction == last,
                "same hidden actor returns");
            if (point != null) point["subsequent"] = JObject.FromObject(new
            {
                action = original.Reason.ToString().ToLowerInvariant(), accepted = firstAccepted,
                repeated = firstRepeated, first, command, commandCount = changes, row = reply.Speech.Line,
                part = reply.Speech.Part, actor = reply.Speech.ActorId, delayMs = delay, text = Hash(text),
                returned = runner.Current.Instruction + 1, yuriVisible = yuri.isVisable,
                sameActor = yuri == CharacterManager.instance.GetCharacter("Yuri"),
                memory = MemoryController.instance.StageEnabled ? "on" : "off", memoryChanges
            });
            string observations = text + "|" + Story.architect.currentText + "|" +
                string.Join("|", HistoryManager.instance.history.Select(h => h.dialogue.currentDialogue));
            if (pass == 0) downstream = observations;
            else Check(observations == downstream, "same history and continuation");
            Check(VariableStore.TrySetValue("code", "changed") && ResumeMemory.TryPrepare(snapshot.Data, actors,
                out var frozen, out _) && frozen.Variables["code"].Equals("007"), "changed live store");
            Debug.Log($"P7 handoff {stage} locale={Locale} row={row} next={row + 1} reply={row + 2}.{reply.Speech.Part} last={last} " +
                $"history={HistoryManager.instance.history.Count} digest={snapshot.Data.Substring(0, 16)}");
            var home = Home();
            while (home.MoveNext()) yield return null;
        }
        if (!English)
        {
            var flowers = FlowerBook();
            for (int answer = 0; answer < 2; answer++)
            {
                var routes = FlowerRoutes(flowers, answer);
                while (routes.MoveNext()) yield return null;
            }
        }
        Check(!Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any() && errors == 0, "no slots or runtime errors");
        CompleteEvidence();
        stage = "activation-complete";
    }

    private static IEnumerator FlowerRoutes(ResumeCatalog flowers, int answer)
    {
        ResumeCapture prompt = null, result = null;
        StoryRunner.Step oldChoice = null, oldResult = null;
        string heading = null;
        for (int pass = 0; pass < 3; pass++)
        {
            stage = new[] { "flower-control-", "flower-choice-", "flower-return-" }[pass] + answer;
            if (pass == 0)
            {
                var control = StartLive(StoryRunner.StageSample.FullFlowers);
                while (ChoicePanel.instance == null || !ChoicePanel.instance.isWaitingOnUserChoice)
                {
                    if (control.Diagnostic != null) throw new InvalidDataException(control.Diagnostic);
                    yield return null;
                }
                Game.SendMessage("OnApplicationFocus", true);
                Time.timeScale = 4;
                yield return null;
                oldChoice = control.Current;
                prompt = ResumeCapture.Take(flowers, control, oldChoice);
            }
            else
            {
                var restore = Restore(pass == 1 ? prompt : result, flowers, pass == 1 ? oldChoice : oldResult);
                while (restore.MoveNext()) yield return null;
            }
            var runner = VNManager.Session.Trial;
            int row = answer == 0 ? 20 : 24;
            var id = answer == 0 ? "raelin" : "stella";
            JObject choiceSample = null, choiceNext = null;
            if (pass != 2)
            {
                var choice = runner.Current;
                var buttons = Buttons();
                Check(choice.Reason == Wait.Choice && buttons.Length == 2 && choice.NextInstruction == -1 &&
                    ChoicePanel.instance.lastDecision.choices.SequenceEqual(new[] { "Raelin", "Stella" }), "choice");
                Value("Raelin.love", 32);
                Value("Stella.love", 27);
                choiceSample = ObservePoint("choose-" + id, runner, prompt, flowers, pass == 0);
                Game.OnUserPrompt_next();
                buttons[answer].onClick.Invoke();
                var decision = ChoicePanel.instance.lastDecision;
                int selected = decision.answerIndex;
                buttons[answer].onClick.Invoke();
                int duplicate = decision.answerIndex == selected && !ChoicePanel.instance.isWaitingOnUserChoice ? 0 : 1;
                buttons[1 - answer].onClick.Invoke();
                int opposite = decision.answerIndex != selected ? 1 : 0;
                Check(!ChoicePanel.instance.isWaitingOnUserChoice && ChoicePanel.instance.lastDecision.answerIndex == answer,
                    "one button answer");
                while (Awaiting(runner, row)) yield return null;
                Check(!runner.Choose(choice, 1 - answer) && runner.RewardOrigin.ReturnLine == 17 &&
                    runner.RewardOrigin.SourceLine(0) == (answer == 0 ? 13 : 15), "reward once");
                if (choiceSample != null) choiceNext = JObject.FromObject(new
                {
                    action = decision.choices[selected], accepted = selected == answer ? 1 : 0,
                    repeated = duplicate, conflicting = opposite, first = runner.RewardOrigin.SourceLine(0),
                    rewardCount = actions.Count(a => a == "setter"), choiceReturn = runner.RewardOrigin.ReturnLine,
                    condition = runner.Origin.BranchLine, row = runner.Current.Instruction + 1,
                    branchReturn = runner.Origin.ReturnLine, variables = LiveValues()
                });
            }
            else Check(runner.RewardOrigin == null, "no reward replay");
            WaitAt(runner, row);
            var child = runner.Current;
            Value("Raelin.love", answer == 0 ? (object)42d : 32);
            Value("Stella.love", answer == 1 ? (object)37d : 27);
            Check(runner.Origin.ReturnLine == 26 && child.NextInstruction == 27 &&
                HistoryManager.instance.history.Count == 0, "parent return before input");
            var copy = ResumeCapture.Take(flowers, runner, child);
            if (pass == 0)
            {
                result = copy;
                oldResult = child;
            }
            else Check(result.Data == copy.Data, "child matches control");
            var returnSample = pass == 1 ? null : ObservePoint("return-" + id, runner, copy, flowers, pass == 0);
            if (pass == 2 && answer == 0) Rejected(flowers, result, false);
            int first = child.NextInstruction + 1;
            AdvanceOnce(runner);
            VerifyCredit(returnSample);
            int firstAccepted = accepted, firstRepeated = repeated;
            while (Awaiting(runner, 28)) yield return null;
            WaitAt(runner, 28);
            if (pass == 0) heading = Story.architect.currentText;
            Check(Story.architect.currentText == heading && runner.Origin.Parent == null &&
                HistoryManager.instance.history.Count == 1 && !runner.Choose(oldChoice, answer), "one heading");
            AdvanceOnce(runner);
            Check(runner.Current.Reason == Wait.Finished && runner.Current.NextInstruction == 28, "leave 29 untouched");
            int parentVisits = visits.Count(v => v == 28);
            if (choiceSample != null)
            {
                choiceNext["parent"] = visits.Last();
                choiceNext["parentVisits"] = parentVisits;
                choiceSample["subsequent"] = choiceNext;
            }
            if (returnSample != null) returnSample["subsequent"] = JObject.FromObject(new
            {
                action = child.Reason.ToString().ToLowerInvariant(), accepted = firstAccepted, repeated = firstRepeated,
                first, rewardCount = actions.Count(a => a == "setter"), parentVisits,
                parentText = runner.ConfirmedStage.Speech.Text, next = runner.Current.NextInstruction + 1,
                variables = LiveValues()
            });
            Value("Raelin.love", answer == 0 ? (object)42d : 32);
            Value("Stella.love", answer == 1 ? (object)37d : 27);
            Debug.Log($"P7 handoff {stage} child={row} return=26 heading=28 next=29 digest={copy.Data.Substring(0, 16)}");
            var home = Home();
            while (home.MoveNext()) yield return null;
        }
    }
}
#endif
