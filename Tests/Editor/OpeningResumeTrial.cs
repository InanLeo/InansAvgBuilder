#if UNITY_EDITOR
// Invoke in a private P0Isolation test copy with the Yuri journey profile redirect installed.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

[InitializeOnLoad]
public static class OpeningResumeTrial
{
    private const string Clock = "P8.OpeningResumeTrial";
    private static readonly string[] Args = Environment.GetCommandLineArgs();
    private static bool Cold => Args.Contains("-p8Cold");
    private static string Locale => Args.Contains("-trialEnglish") ? "en" : "zh-Hans";
    private static Guid Token => Guid.ParseExact(Args[Array.IndexOf(Args, "-p8Scratch") + 1], "N");
    private static string Scratch => Path.Combine(Directory.GetParent(Application.dataPath).FullName,
        "P7Scratch-" + Token.ToString("N"));
    private static DialogueSystem Game => DialogueSystem.instance;
    private static ConversationManager Manager => Game.conversationManager;
    private static GameSession Live => VNManager.Session;
    private static StoryRunner Owner => Live.Route;
    private static int Count => HistoryManager.instance.history.Count;
    private static int last, checks, errors;
    private static string phase;
    private static readonly Stack<IEnumerator> stack = new();
    private static Keyboard keyboard;
    private static InputSettings saved;
    private static string revision;

    static OpeningResumeTrial() => EditorApplication.update += Tick;

    public static void Begin()
    {
        if (!ConversationManager.YuriRouteRequested() || !Args.Contains("-p8RouteResume") ||
            !Args.Contains("-p8FullDemo") || !Args.Contains("-p8Scratch") || Token == Guid.Empty ||
            Directory.Exists(".git") || File.Exists(".git") || Directory.Exists(YuriJourney.Profile) ||
            FilePaths.runtimePath != YuriJourney.Profile + "Appdata/" ||
            FilePaths.root != YuriJourney.Profile + "gameData/" || Directory.Exists(Scratch) != Cold)
            throw new InvalidOperationException("需要全新的隔离测试资料和对应的临时存档目录。");
        Directory.CreateDirectory(FilePaths.gameSaves);
        Directory.CreateDirectory(FilePaths.root);
        if (!Cold)
        {
            Directory.CreateDirectory(Scratch);
            File.Create(Path.Combine(Scratch, "owner-" + Token.ToString("N") + ".lock")).Dispose();
        }
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Clock, (float)EditorApplication.timeSinceStartup + (Args.Contains("-p8Honda") ? 150 : 55));
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        float end = SessionState.GetFloat(Clock, 0);
        if (end == 0) return;
        int code = 0;
        try
        {
            if (EditorApplication.timeSinceStartup > end) throw new TimeoutException(phase);
            if (!EditorApplication.isPlaying || Time.frameCount < 12 || Time.frameCount == last) return;
            last = Time.frameCount;
            if (stack.Count == 0) stack.Push(Run());
            while (stack.Count != 0)
            {
                var it = stack.Peek();
                if (!it.MoveNext()) { stack.Pop(); continue; }
                if (it.Current is IEnumerator nested) stack.Push(nested);
                else return;
            }
            Check(errors == 0 && !Directory.EnumerateFiles(FilePaths.gameSaves).Any(), "unexpected error or slot");
        }
        catch (Exception error) { Debug.LogException(error); code = 2; }
        SessionState.EraseFloat(Clock);
        if (keyboard != null) InputSystem.RemoveDevice(keyboard);
        if (saved != null) InputSystem.settings = saved;
        Debug.Log($"P8OPEN exit={code} phase={phase} locale={Locale} cold={Cold} checks={checks} errors={errors} id={revision}");
        EditorApplication.Exit(code);
    }

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidDataException(phase + " " + reason);
        checks++;
    }

    private static bool Credits(params string[] ids)
    {
        var path = Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat");
        var units = File.Exists(path) ? File.ReadAllLines(path).Where(s => s.StartsWith("en:") || s.StartsWith("zh-Hans:")) :
            Array.Empty<string>();
        return units.SequenceEqual(ids.Select(id => Locale + ":yuri/opening/" + id + "@1").OrderBy(s => s, StringComparer.Ordinal));
    }

    private static bool At(int row, int part = 1) =>
        Manager.CurrentSegment?.Line == row && Manager.CurrentSegment?.Segment == part &&
        !Manager.architect.isBuilding && Manager.CanAdvance && Game.PresentsDialogue && Game.Inputs.CanRoute;

    private static IEnumerator Menu()
    {
        phase = "menu";
        while (!LocalizationSettings.InitializationOperation.IsDone || MainMenu.instance == null) yield return null;
        LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == Locale);
        yield return null;
        Check(Live.File == null && Live.Route == null && !VNManager.StagingResume, "menu state");
    }

    private static IEnumerator GoHome()
    {
        var old = Owner;
        VNMenuManager.instance.Home();
        while (Game != null || MainMenu.instance == null) yield return null;
        Check(old.Current.Terminal, "old route not retired");
        yield return Menu();
    }

    private static IEnumerator NewGame(bool skip, bool latch = false)
    {
        phase = "new";
        MainMenu.instance.ClickStartNewGame();
        while (Game == null || Game.autoReader == null) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        Time.timeScale = 2;
        while (!At(3)) yield return null;
        Check(Owner != null && Live.Trial == null && Count == 0 && !Manager.CanSkip, "Y3");
        if (skip)
        {
            VN_Configuration.activeConfig.skipUnreadText = true;
            Game.autoReader.Toggle_Skip();
            if (latch)
                while (Manager.CurrentSegment?.Line != 7 || !IsSkipped()) yield return null;
            Game.autoReader.Disable();
            VN_Configuration.activeConfig.skipUnreadText = false;
        }
        else Game.OnUserPrompt_next();
        while (!At(7)) yield return null;
        Check(Count == 1 && !Manager.CanSkip && (skip ? Credits() : Credits("late")), "Y7 history vs read");
    }

    private static bool IsSkipped() => (bool)typeof(ConversationManager)
        .GetField("skipped", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Manager);

    private static void VerifyGuard()
    {
        var save = Live.File;
        string before = JsonUtility.ToJson(save);
        var slot = UnityEngine.Object.FindObjectsByType<SaveLoadSlot>(FindObjectsInactive.Include,
            FindObjectsSortMode.None).FirstOrDefault(s => s.fileNumber != save.slotNumber);
        Check(slot != null, "real slot");
        slot.Save();
        typeof(SaveLoadSlot).GetMethod("OnConfirmSave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(slot, null);
        save.Save();
        Check(JsonUtility.ToJson(save) == before && !Directory.EnumerateFiles(FilePaths.gameSaves).Any(),
            "slot or record changed");
    }


    private static IEnumerator Advance(string path, bool late)
    {
        phase = "advance-" + path;
        while (!At(7)) yield return null;
        var owner = Owner;
        var step = owner.Current;
        Check(Live.Trial == null && owner.SettledOpening && Manager.GetConversationQueue().Single() == owner.Chapter &&
            Manager.CurrentSegment.Value.Origin == owner.Origin && step.NextInstruction == 7 && Count == 1 &&
            !Manager.CanSkip && (late ? Credits("late") : Credits()), "opening ownership");
        int clears = 0;
        Game.onClear += () => clears++;
        Game.ConfirmAt(Manager.PromptStartedAt - 1);
        Check(Manager.CanAdvance && clears == 0 && Count == 1, "stale input");
        Game.OnUserPrompt_next();
        Game.OnUserPrompt_next();
        while (!Manager.isWaitingOnAutuTimer || Manager.CurrentSegment?.Line != 8) yield return null;
        Check(Manager.CurrentSegment.Value.Segment == 1 && owner.Current.Reason == StoryRunner.Wait.Pause &&
            owner.Current.NextSegmentOffset == 1 && Count == 2 && clears == 1 && !Manager.CanSkip &&
            (late ? Credits("late", "greeting") : Credits("greeting")), "8.1 prefix");
        while (!At(8, 2)) yield return null;
        Check(Count == 3 && clears == 2 && Owner == owner && !owner.Reject(step, "stale") &&
            owner.Current.NextInstruction == 8 && !Manager.CanSkip &&
            (late ? Credits("late", "greeting") : Credits("greeting")), "8.2 append");
        Debug.Log($"P8OPEN path={path} locale={Locale} Y7.1>8.1>8.2 history=1>2>3 late={late} clears={clears} " +
            $"state={Digest(Manager.architect.currentText, HistoryManager.instance.history)}");
    }

    private static string Digest(string line, IEnumerable<HistoryState> entries)
    {
        using var hash = System.Security.Cryptography.SHA256.Create();
        string text = line + "\n" + string.Join("\n", entries.Select(h => JsonUtility.ToJson(h)));
        return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-", "");
    }

    private static void Reject(OpeningResume plan)
    {
        try { plan.Take(Live, Owner.Current); }
        catch (InvalidDataException e) { Debug.Log("P8OPEN refused " + e.Message); checks++; return; }
        throw new InvalidDataException("accepted an unstable or skipped wait");
    }

    private static IEnumerator Settle()
    {
        var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0);
        phase = "settle";
        while (layer.oldGraphics.Count != 0 || layer.currentGraphic.renderer.material != layer.currentGraphic.renderer.defaultMaterial ||
            layer.currentGraphic.renderer.texture == null || layer.panel.childCount != 1) yield return null;
        yield return null;
    }

    private static IEnumerator ColdMenu(OpeningResume plan, ResumeCapture capture, bool held)
    {
        phase = "cold menu";
        var before = Live;
        Check(VNManager.TryResume(capture, plan.Catalog, out var request, out var why, plan), "start " + why);
        while (Game == null && request.Error == null) yield return null;
        Check(request.Error == null && Live == before, request.Error);
        Game.SendMessage("OnApplicationFocus", true);
        var player = UnityEngine.Object.FindFirstObjectByType<PlayerInput>();
        UnityEngine.InputSystem.Users.InputUser.PerformPairingWithDevice(keyboard, player.user);
        player.actions.devices = new InputDevice[] { keyboard };
        if (held)
        {
            Check(VNManager.StagingResume && keyboard.added, "binding before publication");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
        }
        phase = "waiting for publication";
        while (!request.Published && request.Error == null) yield return null;
        Check(request.Published && Live == request.Detached && Live != before && request.Error == null,
            "publication " + request.Error);
        if (held)
        {
            for (int i = 0; i < 4; i++) { Game.OnUserPrompt_next(); yield return null; }
            var next = player.actions["Next"];
            Check(next.IsPressed() && Game.Inputs.WaitingForRelease && !Game.Inputs.CanRoute && Count == plan.HistorySize &&
                Owner.SettledOpening && Credits(), $"held confirm escaped next={next.IsPressed()} held={Game.Inputs.WaitingForRelease} " +
                $"canRoute={Game.Inputs.CanRoute} history={Count} key={keyboard.spaceKey.isPressed} device={keyboard.enabled}");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            phase = "fresh confirm";
        }
        while (!At(plan.Index + 1)) yield return null;
        Check(plan.Take(Live, Owner.Current).HistoryPayload == capture.HistoryPayload, "cold history");
    }

    private static ResumeCapture Damage(OpeningResume plan, ResumeCapture capture)
    {
        Check(ResumeMemory.TryPrepare(capture.Data, plan.Catalog, out var valid, out _), "decode");
        var altered = new StageVisuals(!valid.Stage.Visuals.Memory, false, valid.Stage.Visuals.Panels.ToArray());
        return ResumeCapture.FromScratch(new ResumeCandidate(valid.Boundary,
            valid.Stage.WithVisuals(altered), new Dictionary<string, object>()), capture.HistoryPayload);
    }

    private static IEnumerator ReachHonda()
    {
        int row = Locale == "en" ? 215 : 217;
        phase = "route";
        MainMenu.instance.ClickStartNewGame();
        while (Game == null || Game.autoReader == null) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        Time.timeScale = 6;
        int seen = -1;
        while (!At(row))
        {
            if (Owner.Diagnostic != null) throw new InvalidDataException(Owner.Diagnostic);
            if (Manager.architect.isBuilding) Manager.architect.ForceComplete();
            if (Manager.CanAdvance && Game.Inputs.CanRoute && seen != Manager.Presentation && Manager.CurrentSegment?.Line != row)
            {
                seen = Manager.Presentation;
                Game.OnUserPrompt_next();
            }
            yield return null;
        }
        float end = Time.realtimeSinceStartup + 2;
        while (Time.realtimeSinceStartup < end) yield return null;
        Check(Count == 100, "history capacity");
    }

    private static void RejectEntry(ResumeCandidate valid, string[] records)
    {
        string data = Newtonsoft.Json.JsonConvert.SerializeObject(records);
        var bytes = System.Text.Encoding.UTF8.GetBytes(data);
        try { ResumeCapture.FromScratch(valid, Convert.ToBase64String(bytes)); }
        catch (InvalidDataException) { checks++; return; }
        throw new InvalidDataException("bad history accepted");
    }

    private static string[] Ledger()
    {
        var path = Path.Combine(FilePaths.runtimePath, "Profile", "read-ledger.dat");
        return File.Exists(path) ? File.ReadAllLines(path).Where(s => s.StartsWith(Locale + ":")).ToArray() :
            Array.Empty<string>();
    }

    private static IEnumerator RunHonda()
    {
        var plan = new OpeningResume(honda: true);
        int row = plan.Index + 1;
        var store = new ResumeScratchStore(Scratch, Token, plan.Catalog, ResumeCandidateTrial.OpeningDependencies);
        bool control = Args.Contains("-p8Control");
        ResumeCapture capture;
        if (Cold)
        {
            phase = "cold prepare";
            var before = Live;
            Check(store.TryOpenSession(1, false, out capture, out revision, out var problem), "open " + problem);
            Check(!VNManager.TryResume(capture, plan.Catalog, out _, out _) && Live == before &&
                !VNManager.StagingResume, "excerpt must not take over chapter");
            yield return ColdMenu(plan, capture, true);
            Check(Credits(), "cold history granted credit");
        }
        else
        {
            yield return ReachHonda();
            phase = "capture";
            var session = Live;
            var wait = Owner.Current;
            capture = plan.Take(session, wait);
            if (!control)
            {
                Check(ResumeMemory.TryPrepare(capture.Data, plan.Catalog, out var valid, out _), "decode");
                var records = HistoryManager.instance.history.Select(h => JsonUtility.ToJson(h)).ToArray();
                RejectEntry(valid, records.Skip(1).ToArray());
                var swapped = records.ToArray();
                (swapped[49], swapped[50]) = (swapped[50], swapped[49]);
                RejectEntry(valid, swapped);
                int i = Array.FindIndex(records, s => s.Contains("yuri_body_01"));
                records[i] = records[i].Replace("yuri_body_01", "unknown");
                RejectEntry(valid, records);
                var request = new ResumeSaveRequest(plan.Catalog, Owner, plan);
                Check(request.Poll(snapshot => store.TrySaveSession(1, snapshot, null, out revision, out _)) ==
                    ResumeSaveRequest.Status.Written, "save " + request.Issue);
                Check(store.TryOpenSession(1, false, out var opened, out var rev, out var issue) &&
                    rev == revision && opened.HistoryPayload == capture.HistoryPayload, "reload " + issue);
                Check(!VNManager.TrySwapOpening(plan, Damage(plan, capture), session, wait, out _) &&
                    Live == session && Owner.Current == wait && capture.SameLog(), "damaged candidate");
                Check(VNManager.TrySwapOpening(plan, opened, session, wait, out var reason), "swap " + reason);
                Game.OnUserPrompt_next();
                Check(Live != session && Owner != session.Route && session.Route.Current.Terminal &&
                    !session.Route.Reject(wait, "late"), "old session");
            }
        }
        phase = "review";
        Time.timeScale = 6;
        while (!At(row)) yield return null;
        var runner = Owner;
        var step = runner.Current;
        Check(Live.Trial == null && runner.SettledOpening && Manager.GetConversationQueue().Single() == runner.Chapter &&
            Manager.CurrentSegment.Value.Origin == runner.Origin && step.NextInstruction == row && Count == 100 &&
            !Manager.CanSkip && capture.SameLog(), "handoff");
        var ledger = Ledger();
        var history = HistoryManager.instance;
        var prior = history.history.ToArray();
        string digest = Digest(Manager.architect.currentText, prior);
        history.GoBack();
        yield return null;
        Check(history.isViewHistory && !Manager.CanAdvance && Game.dialogueContainer.dialogueText.text ==
            prior.Last().dialogue.currentDialogue, "last review");
        history.GoForward();
        for (int i = 0; i < 10; i++) yield return null;
        Check(!history.isViewHistory && Game.Inputs.CanRoute && At(row) && ledger.SequenceEqual(Ledger()) &&
            runner.Current == step && capture.SameLog() && Game.dialogueContainer.nameContainer.nameText.text == "Honda",
            "review changed live");
        Check(plan.Take(Live, step).HistoryPayload == capture.HistoryPayload, "post-review readback");
        phase = "next";
        int clears = 0;
        Game.onClear += () => clears++;
        Game.ConfirmAt(Manager.PromptStartedAt - 1);
        Check(clears == 0 && Owner.Current == step, "stale input");
        Game.OnUserPrompt_next();
        Game.OnUserPrompt_next();
        while (!At(row + 2, 2)) yield return null;
        Check(Count == 100 && clears == 2 && runner == Owner && !runner.Reject(step, "stale") &&
            Owner.Current.NextInstruction == row + 3 && history.history.Take(98).SequenceEqual(prior.Skip(2)) &&
            history.history[98].dialogue.currentSpeaker == "Honda" && Ledger().Except(ledger).Count() == 1,
            $"unexpected next clears={clears} speaker={history.history[98].dialogue.currentSpeaker} credit={Ledger().Except(ledger).Count()}");
        Debug.Log($"P8OPEN memory={row}.1>{row + 2}.2 next={row + 4} records={Count} clears={clears} " +
            $"prior={digest} credit={Ledger().Except(ledger).Single()} final={Manager.architect.currentText.Length}");
        phase = "complete";
    }

    private static IEnumerator Run()
    {
        Application.logMessageReceived += (_, _, t) =>
        {
            if (t == LogType.Error || t == LogType.Assert || t == LogType.Exception) errors++;
        };
        saved = InputSystem.settings;
        InputSystem.settings = UnityEngine.Object.Instantiate(saved);
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        keyboard = InputSystem.AddDevice<Keyboard>();
        yield return Menu();
        if (Args.Contains("-p8Honda"))
        {
            yield return RunHonda();
            yield break;
        }
        var plan = new OpeningResume();
        var store = new ResumeScratchStore(Scratch, Token, plan.Catalog, ResumeCandidateTrial.OpeningDependencies);
        if (Args.Contains("-p8Control"))
        {
            yield return NewGame(true);
            yield return Settle();
            yield return Advance("control", false);
        }
        else if (!Cold)
        {
            yield return NewGame(true, true);
            yield return Settle();
            Check(IsSkipped(), "missing skipped latch");
            Reject(plan);
            yield return GoHome();
            yield return NewGame(true);
            Check(!IsSkipped(), "Y7 must still be eligible");
            var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0);
            if (layer.oldGraphics.Count > 0 || layer.currentGraphic.renderer.material != layer.currentGraphic.renderer.defaultMaterial)
                Reject(plan);
            yield return Settle();
            phase = "capture";
            VerifyGuard();
            var session = Live;
            var step = Owner.Current;
            var capture = plan.Take(session, step);
            var request = new ResumeSaveRequest(plan.Catalog, Owner, plan);
            var aborted = new ResumeSaveRequest(plan.Catalog, Owner, plan);
            var stale = new ResumeSaveRequest(plan.Catalog, Owner, plan);
            int writes = 0;
            bool Write(ResumeCapture snapshot)
            {
                writes++;
                Check(snapshot.Data == capture.Data && snapshot.HistoryPayload == capture.HistoryPayload &&
                    !request.Cancel() && request.Poll(Write) == ResumeSaveRequest.Status.Publishing, "reentry");
                return store.TrySaveSession(1, snapshot, null, out revision, out _);
            }
            Check(aborted.Cancel() && aborted.Poll(Write) == ResumeSaveRequest.Status.Cancelled && writes == 0, "cancel");
            Check(request.Poll(Write) == ResumeSaveRequest.Status.Written &&
                request.Poll(Write) == request.State && writes == 1, "save " + request.Issue);
            var damaged = Damage(plan, capture);
            Check(!VNManager.TrySwapOpening(plan, damaged, session, step, out _) &&
                Live == session && Owner.Current == step && Count == 1 && Credits(), "damaged candidate");
            Check(Live == session && Owner.Current == step && Count == 1 && Credits(), "capture mutation");
            var oldImage = layer.currentGraphic.renderer.texture;
            layer.currentGraphic.renderer.texture = Texture2D.whiteTexture;
            Check(!VNManager.TrySwapOpening(plan, capture, session, step, out _) &&
                Live == session && Owner.Current == step && Count == 1 && Credits(), "damaged view accepted");
            layer.currentGraphic.renderer.texture = oldImage;
            Game.SendMessage("OnApplicationFocus", false);
            Check(!VNManager.TrySwapOpening(plan, capture, session, step, out _) && session == Live, "focus");
            Game.SendMessage("OnApplicationFocus", true);
            while (!At(7)) yield return null;
            Check(stale.Poll(Write) == ResumeSaveRequest.Status.Expired && writes == 1, "stale request");
            Check(VNManager.TrySwapOpening(plan, capture, session, step, out var error), "swap " + error);
            Game.OnUserPrompt_next();
            Check(Live != session && Owner != session.Route && session.Route.Current.Terminal &&
                !session.Route.Reject(step, "late") && Owner.SettledOpening && Credits(), "retirement");
            yield return Advance("live", false);
        }
        else
        {
            var bad = new ResumeScratchStore(Scratch, Token, plan.Catalog, _ => new string('A', 64));
            var before = Live;
            Check(!bad.TryOpenSession(1, false, out _, out _, out var problem) &&
                problem == "stale-dependencies" && before == Live, "stale resources");
            Check(store.TryOpenSession(1, false, out var capture, out revision, out var issue), "open " + issue);
            Check(!VNManager.TryResume(Damage(plan, capture), plan.Catalog, out _, out _, plan) &&
                before == Live && !VNManager.StagingResume && Credits(), "altered candidate");
            yield return ColdMenu(plan, capture, true);
            Check(Credits(), "history granted credit");
            yield return GoHome();
            yield return NewGame(false);
            yield return Settle();
            Check(Credits("late"), "legitimate credit");
            yield return GoHome();
            yield return ColdMenu(plan, capture, false);
            Check(Credits("late"), "earlier save revoked credit");
            yield return Advance("cold", true);
        }
        phase = "complete";
    }
}

public static partial class ResumeCandidateTrial
{
    internal static string OpeningDependencies(ResumeCandidate candidate) => Dependencies(candidate);
}
#endif
