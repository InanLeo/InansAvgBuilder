#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using History;
using UnityEngine;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;

public static partial class ResumeCandidateTrial
{
    private static IEnumerator ReviewSpeech()
    {
        stage = "review";
        var setup = SelectMenuLocale();
        while (setup.MoveNext()) yield return null;
        int first = English ? 215 : 217;
        var view = Read(Yuri);
        var rules = new ResumeRule[2];
        for (int i = 0; i < rules.Length; i++)
        {
            int row = first + 2 * i;
            view.SetProgress(row - 1);
            var layout = ActorStageTrial.ReviewedYuri(view, i)
                .WithVisuals(new StageVisuals(true, false,
                    new StagePanel("Background", new StageLayer(0, FilePaths.resources_backgroundImages + "Background09")),
                    new StagePanel("Cinematic", new StageLayer(0)), new StagePanel("ForeGround")))
                .WithAudio(new StageAudio(new StageTrack(1, FilePaths.resources_music + "Honda_and_Asako_maou_bgm_healing12b")));
            var next = new ResumeAddress(view.Origin, Locale + ":tests/review/command-" + i + "@1", row + i + 1);
            rules[i] = new ResumeRule(map, view, Wait.Confirm, layout.Speech.Part, next, Empty, Types(), layout);
        }
        var catalog = new ResumeCatalog(Locale, rules);
        var runner = StartLive(StoryRunner.StageSample.FullActors);
        while (Game == null || runner.Current == null) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        Time.timeScale = 4;
        while (Awaiting(runner, first)) yield return null;
        var firstStage = runner.ConfirmedStage;
        var session = VNManager.Session;
        runner.EnableReview(catalog);
        ConfirmWithCredit(catalog, runner);
        while (Awaiting(runner, first + 2)) yield return null;
        yield return null;
        WaitAt(runner, first + 2);
        var wait = runner.Current;
        var now = runner.ConfirmedStage;
        var baseline = ResumeCapture.Take(catalog, runner, wait);
        var track = AudioManager.instance.channels[1].activeTrack;
        var before = Files(readRoot);
        var identifier = view.SegmentSource(first + 1, wait.SegmentOffset + 1);
        bool Credited() => new ReadLedger(map, readRoot).HasRead(view, identifier);
        var history = HistoryManager.instance;
        // The legacy log includes the pre-WA prefix as well as Honda. Only the retired
        // confirmed Honda wait enters the read-only navigation list.
        Check(!Credited() && history.history.Count == 2 && history.history[0].dialogue.currentSpeaker == "Honda" &&
            history.history[1].dialogue.currentDialogue == now.Speech.Prefix, "fresh Asako wait and WA prefix");
        AudioManager.instance.StageCueStarted += ObserveCue;
        ReviewHistory.View stale = null;
        for (int i = 0; i < 2; i++)
        {
            var pending = new ResumeSaveRequest(catalog, runner);
            history.GoBack();
            yield return null;
            var past = runner.ReviewView;
            Check(past != null && past != stale && past.Presentation.Stage == firstStage && history.isViewHistory &&
                !Game.prormpt.isShowing && runner.Current == wait && now == runner.ConfirmedStage &&
                ResumeReadback.Matches(firstStage, out _) && firstStage.Speech.Label == "Honda" &&
                Story.architect.currentText == firstStage.Speech.Prefix + firstStage.Speech.Text,
                "actual historical frame");
            Check(!runner.NavigateReview(wait, stale, ReviewHistory.Direction.Return) &&
                runner.Confirm(wait, Time.frameCount) == StoryRunner.Input.Rejected,
                "stale navigation and live confirm blocked");
            stale = past;
            InvalidCapture(() => ResumeCapture.Take(catalog, runner, wait));
            Check(!VNManager.TrySwapVisible(baseline, catalog, session, wait, out _), "swap blocked in review");
            var earlier = Story.PromptStartedAt;
            if (i == 0) history.GoForward();
            else Game.OnUserPrompt_next();
            Game.OnUserPrompt_next();
            yield return null;
            Game.ConfirmAt(earlier);
            Check(!history.isViewHistory && runner.ReviewView == null && runner.Current == wait &&
                now == runner.ConfirmedStage && VNManager.Session == session &&
                ResumeReadback.Matches(now, out _) && Game.prormpt.isShowing &&
                ResumeCapture.Take(catalog, runner, wait).Data == baseline.Data && baseline.SameLog() &&
                track == AudioManager.instance.channels[1].activeTrack && cues == 0,
                "live text, actor layers, media and history retained");
            Check(pending.Poll(_ => throw new InvalidOperationException()) == ResumeSaveRequest.Status.Expired &&
                !Credited() && before == Files(readRoot), "no save or credit during navigation");
            Value("code", "007");
        }
        AudioManager.instance.StageCueStarted -= ObserveCue;
        AdvanceOnce(runner);
        Check(Credited(), "live confirmation credits Asako");
        while (Awaiting(runner, English ? 367 : 365)) yield return null;
        Check(CharacterManager.instance.GetCharacter("Yuri").isVisable && history.history.Count == 3,
            "one live advance and same actor return");
        var home = Home();
        while (home.MoveNext()) yield return null;
        Check(!runner.NavigateReview(wait, stale, ReviewHistory.Direction.Return) && errors == 0 &&
            !Directory.EnumerateFileSystemEntries(FilePaths.gameSaves).Any(), "retired review session");
        stage = "review-complete";
    }
}
#endif
