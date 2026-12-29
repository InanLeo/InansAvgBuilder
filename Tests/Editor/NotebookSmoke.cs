// Opt-in editor QA, compiled beside the isolated sandbox for the duration of one test.
using System;
using System.IO;
using System.Linq;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine;
using static Goldfish.Narrative.Editor.NotebookRun;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class NotebookSmoke
    {
        private const string Flag = "Goldfish.Notebook.Test";
        private static int phase, since, step, seen = -1, origin, history;
        private static string root;
        private static Keyboard keyboard;
        private static Mouse pointer;
        private static void ClickMouse(bool down)
        {
            var button = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None)
                .Single(b => b.name.StartsWith("本多的笔记", StringComparison.Ordinal));
            var rect = (RectTransform)button.transform;
            var pos = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            InputSystem.QueueStateEvent(pointer, new MouseState { position = pos }.WithButton(MouseButton.Left, down));
        }
        private static InputSettings previous;
        private static void ReleaseInput()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            keyboard = null;
            if (pointer != null && pointer.added) InputSystem.RemoveDevice(pointer);
            pointer = null;
            if (previous)
            {
                var test = InputSystem.settings;
                InputSystem.settings = previous;
                previous = null;
                UnityEngine.Object.DestroyImmediate(test);
            }
        }
        private static void Press(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        private static double started;
        private static void Check(bool value, string what)
        {
            if (!value) throw new InvalidOperationException("Notebook QA " + phase + " " + what);
        }

        public static string Run()
        {
            var raw = File.ReadAllBytes(NotebookFixture.PathName);
            var source = NotebookFixture.Read(raw);
            raw[40] ^= 1;
            try { NotebookFixture.Read(raw); throw new Exception("Tamper accepted"); }
            catch (InvalidDataException) { }
            string quote = source.Quote(3);
            Check(quote.Contains("我不知道该怎么说") && quote.Contains("本多　“那么是") &&
                quote.Contains("娜塔莎　“并不是。”") && quote.EndsWith("并不是……”"), "source");
            int paths = 0;
            foreach (Route route in Enum.GetValues(typeof(Route)))
                for (int read = 0; read <= 2; read++)
                {
                    var s = new NotebookRun(source, route);
                    for (int i = 0; i <= s.end; i++)
                    {
                        s.Enter(i);
                        Check(!s.open && !s.quotes && s.Supplement == (i == s.end && route == Route.Changed), "automatic open");
                        if (s.HasVisit)
                            Check(s.Note == (s.Changed ? "昆虫、植物。她用的比方。" : "昆虫、植物。我用的比方。") &&
                                s.data.Quote(3) == quote, "one word");
                        if (s.Available && read != 0)
                        {
                            Check(!s.Toggle(s.epoch, false) && s.Toggle(s.epoch, true), "pause");
                            s.quotes = read == 2;
                            s.Move(s.epoch, 3);
                            Check(s.entry == (s.HasVisit ? 3 : 0), "knowledge");
                            s.Toggle(s.epoch, true);
                        }
                    }
                    if (route == Route.Changed)
                    {
                        s.Toggle(s.epoch, true);
                        int epoch = s.epoch;
                        s.Enter(s.a, true);
                        Check(!s.Toggle(epoch, true) && !s.Supplement && !s.Changed && !s.open, "stale restore");
                        s.Enter(s.b);
                        Check(!s.Supplement && s.Changed, "skip B");
                        s.Enter(s.pause);
                        Check(!s.Supplement, "pause before D");
                    }
                    paths++;
                }
            Check(!WorkbenchLocalPreview.Active && !EditorApplication.isPlayingOrWillChangePlaymode, "busy");
            SessionState.SetBool(Flag, true);
            WorkbenchNotebookSandbox.Launch(Route.Changed);
            return "PASS 9 paths, 27 anchored lines, A/B/C/D, reverse, chronology, quote, tamper. Started Play.";
        }

        static NotebookSmoke()
        {
            if (!SessionState.GetBool(Flag, false) || WorkbenchLocalPreview.Mode != WorkbenchNotebookSandbox.Mode) return;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingPlayMode) ReleaseInput();
                if (s == PlayModeStateChange.EnteredPlayMode && WorkbenchLocalPreview.Mode == WorkbenchNotebookSandbox.Mode)
                    Application.runInBackground = true;
            };
            root = Path.Combine("Library", "GoldfishNotebookReview", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            started = EditorApplication.timeSinceStartup;
            WorkbenchLocalPreview.Observe += Observe;
            WorkbenchLocalPreview.Closed += () =>
            {
                ReleaseInput();
                Debug.Log($"NOTEBOOK_CLOSE phase={phase} captures={root} clean={!WorkbenchLocalPreview.Active}");
                SessionState.EraseBool(Flag);
            };
        }

        private static void Observe(DialogueSystem game)
        {
            if (phase < 0 || step == Time.frameCount) return;
            step = Time.frameCount;
            var run = WorkbenchNotebookSandbox.run;
            if (run == null) return;
            Check(EditorApplication.timeSinceStartup - started < 90 && FilePaths.DirectorRoot != null &&
                AudioListener.volume == 0, "timeout/unsafe at " + run.at + " owner " + DialogueSystemInspector.Owner(game));
            if (DialogueSystemInspector.Owner(game) == "失去焦点")
                game.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
            if (run.at != seen) { seen = run.at; since = step; return; }
            if (step - since < 4 || run.at < 1) return;
            bool Ready() => !game.conversationManager.architect.isBuilding && game.prormpt.isShowing;
            void Advance()
            {
                if (Ready() || game.conversationManager.architect.isBuilding) game.OnSystemPrompt_next();
                since = step;
            }
            void Next() { phase++; since = step; }
            void Shot(string file) => ScreenCapture.CaptureScreenshot(Path.GetFullPath(Path.Combine(root, file + ".png")));
            switch (phase)
            {
                case 0:
                    Check(!run.open, "auto-opened");
                    if (run.at != run.end || !Ready()) { Advance(); return; }
                    Check(run.Supplement, "never-open result");
                    WorkbenchNotebookSandbox.OpenPage(game);
                    Check(run.open, "open D");
                    run.quotes = true;
                    run.epoch++;
                    Next();
                    break;
                case 1:
                    Shot("D");
                    Next();
                    break;
                case 2:
                    WorkbenchNotebookSandbox.Restore(game, run.a, Route.Changed);
                    Next();
                    break;
                case 3:
                    if (!Ready()) { Advance(); return; }
                    Check(run.at == run.a && !run.open && !run.Supplement && !run.Changed, "reverse");
                    history = HistoryManager.instance.history.Count;
                    HistoryManager.instance.logManager.Open();
                    WorkbenchNotebookSandbox.OpenPage(game);
                    Check(!run.open, "history");
                    HistoryManager.instance.logManager.Close();
                    game.autoReader.skip = true;
                    WorkbenchNotebookSandbox.OpenPage(game);
                    Check(!run.open, "skip");
                    game.autoReader.skip = false;
                    WorkbenchNotebookSandbox.OpenPage(game);
                    Check(run.open, "open A");
                    origin = run.at;
                    game.OnSystemPrompt_next();
                    Next();
                    break;
                case 4:
                    Check(origin == run.at && Time.timeScale == 0 && HistoryManager.instance.history.Count == history, "modal");
                    Shot("A");
                    Next();
                    break;
                case 5:
                    WorkbenchNotebookSandbox.ClosePage(game);
                    Next();
                    break;
                case 6:
                    Check(!run.open && run.at == origin && Time.timeScale > 0, "release");
                    game.autoReader.Enable();
                    Next();
                    break;
                case 7:
                    if (run.at != run.b || game.conversationManager.architect.isBuilding) return;
                    WorkbenchNotebookSandbox.OpenPage(game);
                    if (!run.open) return;
                    Check(game.autoReader.isOn && run.Changed, "Auto B");
                    Next();
                    break;
                case 8:
                    if (step - since < 30) return;
                    Check(run.at == run.b && run.open && Time.timeScale == 0 && game.autoReader.isOn, "Auto held");
                    Shot("B");
                    Next();
                    break;
                case 9:
                    if (run.open) { WorkbenchNotebookSandbox.ClosePage(game); return; }
                    if (run.at == run.b) return;
                    Check(run.at == run.c && game.autoReader.isOn, "Auto resumes once");
                    WorkbenchNotebookSandbox.Restore(game, run.b, Route.Control);
                    Next();
                    break;
                case 10:
                    if (!Ready()) { Advance(); return; }
                    Check(!run.Changed && !run.Supplement && !run.open && !game.autoReader.isOn, "control");
                    WorkbenchNotebookSandbox.Restore(game, 22, Route.NoVisit);
                    Next();
                    break;
                case 11:
                    if (!Ready()) { Advance(); return; }
                    Check(!run.HasVisit && !run.Changed && !run.open, "other branch");
                    WorkbenchNotebookSandbox.OpenPage(game);
                    Check(run.open && run.entry == 0, "Yuri only");
                    run.Move(run.epoch, 1);
                    run.quotes = true;
                    run.epoch++;
                    Next();
                    break;
                case 12:
                    Shot("Yuri");
                    Next();
                    break;
                case 13:
                    Check(File.Exists(Path.Combine(root, "Yuri.png")), "capture");
                    previous = InputSystem.settings;
                    InputSystem.settings = UnityEngine.Object.Instantiate(previous);
                    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    keyboard = InputSystem.AddDevice<Keyboard>();
                    Press(Key.Escape);
                    Next();
                    break;
                case 14:
                    Press();
                    Check(!run.open, "Esc close");
                    Next();
                    break;
                case 15:
                    Press(Key.N);
                    Next();
                    break;
                case 16:
                    Press();
                    Check(run.open && !run.quotes && run.entry == 1 && run.at == 22, "keyboard reopen");
                    Next();
                    break;
                case 17:
                    Press(Key.Q);
                    Next();
                    break;
                case 18:
                    Press();
                    Check(run.quotes, "keyboard quotes");
                    Next();
                    break;
                case 19:
                    Press(Key.Equals);
                    Next();
                    break;
                case 20:
                    Press();
                    Next();
                    break;
                case 21:
                    Press(Key.DownArrow);
                    Next();
                    break;
                case 22:
                    Press();
                    var scroll = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.ScrollRect>(FindObjectsSortMode.None)
                        .Single(r => r.name == "Read");
                    Check(scroll.verticalNormalizedPosition < 1 && scroll.content.GetComponent<TMPro.TMP_Text>().fontSize == 42, "zoom scroll");
                    Shot("large");
                    Next();
                    break;
                case 23:
                    Press(Key.LeftArrow);
                    Next();
                    break;
                case 24:
                    Press();
                    Check(run.entry == 0 && !run.quotes, "keyboard back");
                    game.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);
                    Check(run.open && DialogueSystemInspector.Owner(game) == "失去焦点", "focus");
                    game.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
                    WorkbenchNotebookSandbox.ClosePage(game);
                    Next();
                    break;
                case 25:
                    pointer = InputSystem.AddDevice<Mouse>();
                    ClickMouse(false);
                    Next();
                    break;
                case 26:
                    ClickMouse(true);
                    Next();
                    break;
                case 27:
                    ClickMouse(false);
                    Next();
                    break;
                case 28:
                    Check(run.open && run.at == 22, "mouse page");
                    Debug.Log("NOTEBOOK_PASS never-open / D to A / history / Skip gate / Auto pause+resume / B / control / no visit / keyboard / scroll / focus / mouse");
                    WorkbenchNotebookSandbox.ClosePage(game);
                    Next();
                    WorkbenchLocalPreview.Stop();
                    break;
            }
        }
    }
}

// Arm a single path in Edit mode and click the actual sandbox button with its window open.
// 1: changed with lookup; 2: control with lookup; 3: changed without ever opening the notebook.
namespace Goldfish.Narrative.Editor
{
    internal static class NotebookMenuSmoke
    {
        private const string Mark = "Goldfish.Notebook.MenuSmoke";
        private static int path, lastFrame, frame, line = -1, action, pages, reached, prompts;
        private static double start;
        private static bool keyDown, finished;
        private static Keyboard keyboard;
        private static InputSettings prior;
        private static string root;

        [InitializeOnLoadMethod]
        private static void Connect()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode && prior)
                {
                    if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                    var test = InputSystem.settings;
                    InputSystem.settings = prior;
                    prior = null;
                    UnityEngine.Object.DestroyImmediate(test);
                }
                if (state != PlayModeStateChange.EnteredPlayMode ||
                    WorkbenchLocalPreview.Mode != WorkbenchNotebookSandbox.Mode) return;
                path = SessionState.GetInt(Mark, 0);
                if (path < 1 || path > 3) return;
                SessionState.EraseInt(Mark);
                Application.runInBackground = true;
                root = Path.Combine("Library", "GoldfishNotebookReview", "Menu-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                start = EditorApplication.timeSinceStartup;
                WorkbenchLocalPreview.Observe += Drive;
            };
        }

        private static void Check(bool value, string tag)
        {
            if (!value) throw new InvalidOperationException($"Notebook menu path {path}, line {line}, step {action}: {tag}");
        }

        private static void Press(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            keyDown = true;
            frame = Time.frameCount;
        }

        private static void Capture(string title) =>
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Path.Combine(root, title + ".png")));

        private static void Drive(DialogueSystem game)
        {
            if (finished || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            var run = WorkbenchNotebookSandbox.run;
            Check(EditorApplication.timeSinceStartup - start < 75 && FilePaths.DirectorRoot != null &&
                AudioListener.volume == 0, "timeout or isolation");
            if (run == null) return;
            if (keyboard == null)
            {
                Check(run.route == (path == 2 ? Route.Control : Route.Changed), "wrong menu selection");
                prior = InputSystem.settings;
                InputSystem.settings = UnityEngine.Object.Instantiate(prior);
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>();
                var player = UnityEngine.Object.FindFirstObjectByType<UnityEngine.InputSystem.PlayerInput>();
                UnityEngine.InputSystem.Users.InputUser.PerformPairingWithDevice(keyboard, player.user);
                player.actions.devices = new InputDevice[] { keyboard };
                game.onUserPrompt_Next += () => prompts++;
            }
            if (DialogueSystemInspector.Owner(game) == "失去焦点")
                game.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
            if (keyDown)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                keyDown = false;
                return;
            }
            if (run.at != line)
            {
                Check(!run.open && (action == 0 || action == 5), "page changed the dialogue");
                line = run.at;
                action = 0;
                frame = lastFrame;
                return;
            }
            if (lastFrame - frame < 5 || line < 1) return;
            if (path == 3) Check(!run.open, "never-open path");
            if (game.conversationManager.architect.isBuilding)
            {
                if (line == run.c + 3 && path == 1 && action == 0)
                {
                    action = -1;
                    Press(Key.N);
                    return;
                }
                Check(!run.open, "opened while revealing");
                Press(Key.Space);
                return;
            }
            if (action == -1) { Check(!run.open, "stale early open"); action = 0; }
            if (!game.prormpt.isShowing || game.conversationManager.conversationProgress != line) return;
            Check(run.lines[line].EndsWith("\"" + game.conversationManager.architect.currentText + "\"", StringComparison.Ordinal), "wrong live text");
            if (action == 0)
            {
                reached++;
                if (line == run.a + 2) { Check(!run.Available, "bridge"); Capture("bridge"); }
                if (line == run.c + 3 && path != 2) Capture("question");
                if (line == run.end) Capture("end");
                if (line == run.a || line == run.b || run.CheckingSource || line == run.end)
                {
                    if (path != 3)
                    {
                        Check(!run.open, "automatic opening");
                        action = 1;
                        Press(Key.N);
                        return;
                    }
                }
            }
            else if (action == 1)
            {
                Check(run.open && !run.quotes && run.entry == 3, "lookup");
                Check(run.Note == (path == 1 && line >= run.b ? run.data.notes[3].Replace("我用", "她用") : run.data.notes[3]), "attribution");
                Check(run.Supplement == (path == 1 && line == run.end), "early addendum");
                Capture("page-" + line);
                pages++;
                action = 2;
                Press(Key.Q);
                return;
            }
            else if (action == 2)
            {
                Check(run.open && run.quotes, "quote");
                var text = UnityEngine.Object.FindObjectsByType<TMPro.TextMeshProUGUI>(FindObjectsSortMode.None);
                Check(text.Any(t => t.name == "Record" && t.text.Contains(run.data.Quote(3).Replace("\n\n", "\n"))) &&
                    text.Any(t => t.name == "Note" && t.text.Contains(run.Note)), "source or note missing");
                Capture("quote-" + line);
                action = 3;
                Press(Key.Space);
                return;
            }
            else if (action == 3)
            {
                Check(run.open && run.at == line, "space leaked from modal");
                action = 4;
                Press(Key.Escape);
                return;
            }
            else if (action == 4)
            {
                Check(!run.open && run.at == line && Time.timeScale > 0, "close advanced");
                action = 5;
            }
            if (line < run.end)
            {
                action = 5;
                Press(Key.Space);
                return;
            }
            Check(pages == (path == 1 ? 5 : path == 2 ? 3 : 0) && reached >= run.end - 2, "path length");
            Debug.Log($"NOTEBOOK_MENU_PASS path={path} pages={pages} lines={reached} prompts={prompts} end={line} captures={root}");
            finished = true;
            WorkbenchLocalPreview.Stop();
        }
    }
}
