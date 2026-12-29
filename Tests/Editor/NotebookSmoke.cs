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
