// Compile temporarily alongside WorkbenchLocalPreview, then invoke Run in an idle Editor.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CHARACTERS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Users;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class TimedHistorySmoke
    {
        const string Id = "Goldfish.TimedHistory";
        const string Source = "Dialogue Files/Natasha Dream DEMO";
        static DialogueSystem game;
        static Keyboard keyboard;
        static Mouse mouse;
        static InputSettings original;
        static double deadline;
        static int checks;
        static ConversationManager Story => game.conversationManager;
        static HistoryManager History => HistoryManager.instance;
        static string Text => Story.architect.currentText;
        static int Row => Story.conversationProgress + 1;
        static bool Waiting => game.prormpt.isShowing && !Story.architect.isBuilding && !Story.isWaitingOnAutuTimer;
        static string Face => ((Character_Sprite)CharacterManager.instance.GetCharacter("Kiyooka Natasha")).layers[2].renderer.sprite.name;

        static TimedHistorySmoke()
        {
            if (!SessionState.GetBool(Id, false)) return;
            WorkbenchLocalPreview.Observe += Tick;
            WorkbenchLocalPreview.Closed += () => SessionState.EraseBool(Id);
        }

        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || WorkbenchLocalPreview.Active)
                throw new InvalidOperationException("Busy");
            var rows = File.ReadAllLines("Assets/_Main/Resources/" + Source + ".txt");
            var setup = new[] { 2, 4, 7, 10, 444, 445, 448, 461 }.Select(i => rows[i - 1]).ToList();
            SessionState.SetBool(Id, true);
            SessionState.SetString(Id + ".result", "starting");
            try { WorkbenchLocalPreview.Start(setup, Id); }
            catch { SessionState.EraseBool(Id); throw; }
        }

        static void Tick(DialogueSystem ds)
        {
            if (WorkbenchLocalPreview.Mode != Id) return;
            if (!game)
            {
                game = ds;
                deadline = EditorApplication.timeSinceStartup + 180;
                Debug.Log("TimedHistory private " + FilePaths.DirectorRoot);
                game.StartCoroutine(Guard());
            }
            if (EditorApplication.timeSinceStartup < deadline) return;
            End($"timeout at {checks} row {Row} {Text}");
        }

        static void End(string result)
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (original)
            {
                var temporary = InputSystem.settings;
                InputSystem.settings = original;
                if (temporary != original) UnityEngine.Object.Destroy(temporary);
            }
            SessionState.SetString(Id + ".result", result);
            Debug.Log("TimedHistory " + result);
            WorkbenchLocalPreview.Stop();
        }

        static IEnumerator Guard()
        {
            var run = new Stack<IEnumerator>();
            run.Push(Exercise());
            while (run.Count > 0)
            {
                object wait;
                try
                {
                    if (!run.Peek().MoveNext()) { run.Pop(); continue; }
                    wait = run.Peek().Current;
                }
                catch (Exception e) { End($"failed {checks} row {Row} {Text} {e}"); yield break; }
                if (wait is IEnumerator child && !(wait is CustomYieldInstruction)) run.Push(child);
                else yield return wait;
            }
            End($"passed {checks}");
        }

        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Debug.Log($"TimedHistory {++checks} {name}");
        }

        static IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        static IEnumerator Click(string name, string target = null)
        {
            var rect = (RectTransform)GameObject.Find(name).transform;
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var pos = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : canvas.worldCamera, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pos }, hits);
            Debug.Log($"TimedHistory {name} {pos} at {Screen.width}x{Screen.height} hit " +
                string.Join(",", hits.Select(h => h.gameObject.name)));
            Check(hits.FirstOrDefault().gameObject?.name == (target ?? name), "pointer hit " + (target ?? name));
            var state = new MouseState { position = pos };
            InputSystem.QueueStateEvent(mouse, state);
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pos });
            yield return null;
            yield return null;
        }

        static List<HistoryLog> Logs => (List<HistoryLog>)typeof(HistoryLogManager)
            .GetField("logs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(History.logManager);

        static string Profile() => string.Join("|", Directory.GetFiles(FilePaths.DirectorRoot, "*", SearchOption.AllDirectories)
            .OrderBy(p => p).Select(p => p + Convert.ToBase64String(File.ReadAllBytes(p))));

        static void Start(Conversation conversation)
        {
            game.prormpt.Hide();
            game.Say(conversation);
        }

        static IEnumerator Exercise()
        {
            Check(FilePaths.DirectorRoot != null && FilePaths.root == FilePaths.DirectorRoot &&
                FilePaths.runtimePath == FilePaths.DirectorRoot && FilePaths.gameSaves == FilePaths.DirectorRoot + "Save Files/" &&
                !Directory.Exists(FilePaths.gameSaves), "empty isolated profile");
            yield return new WaitUntil(() => Waiting);
            original = InputSystem.settings;
            InputSystem.settings = UnityEngine.Object.Instantiate(original);
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerInput>();
            InputUser.PerformPairingWithDevice(keyboard, player.user);
            InputUser.PerformPairingWithDevice(mouse, player.user);
            player.actions.devices = new InputDevice[] { keyboard, mouse };
            game.SendMessage("OnApplicationFocus", true);
            yield return null;

            foreach (string locale in new[] { "zh-Hans", "en" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == locale);
                yield return LocalizationSettings.InitializationOperation;
                var source = (Conversation)typeof(FileManager).GetMethod("ReadConversation", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { Resources.Load<TextAsset>(Source), Source });
                var lines = source.GetLines();
                int wc = locale == "en" ? 465 : 469;
                var parts = DialogueParser.Parse(lines[wc - 1]).dialoguesData.segments;
                string before = DialogueParser.Parse(lines[wc - 5]).dialoguesData.segments.Last().dialogues;
                string after = DialogueParser.Parse(lines[wc + 2]).dialoguesData.rawData;
                string full = parts[1].dialogues + parts[2].dialogues;
                Check(source.Origin != null && parts.Count == 3 && parts[2].signalDelay == 0.1f &&
                    full.Contains(locale == "en" ? "another husk" : "下次还会"), locale + " original WC");
                source.SetProgress(wc - 7);
                Start(source);
                yield return new WaitUntil(() => Waiting && Row == wc - 4);
                Check(Text == before, "original question " + Row);
                int initial = Logs.Count;
                yield return Tap(Key.Space);
                yield return new WaitUntil(() => Story.isWaitingOnAutuTimer && Row == wc);
                Check(Text == parts[1].dialogues && Logs.Count == initial + 1, "long phrase visible before timer");
                yield return new WaitUntil(() => Waiting);
                Check(Text == parts[2].dialogues && Row == wc && Face == "ntsq_face_09" &&
                    Logs.Count == initial + 1, "short question only at WC wait " + Row);
                var slot = VNGameSave.activeFile;
                slot.slotNumber = locale == "en" ? 98 : 99;
                yield return new WaitForSecondsRealtime(0.6f);
                slot.Save();
                Check(File.Exists(slot.filePath) && slot.activeState.dialogue.currentDialogue == Text, "isolated live save");
                yield return Tap(Key.Space);
                yield return new WaitUntil(() => Waiting && Row == wc + 3);
                Check(Text == after && Face == "ntsq_face_06" && Logs.Count == initial + 2, "next live " + Row);
                var logs = History.history.ToArray();
                string profile = Profile();
                var segment = Story.CurrentSegment;
                yield return Tap(Key.LeftArrow);
                Check(History.isViewHistory && Text == full && Face == "ntsq_face_06" &&
                    !Story.architect.tmpro.isTextTruncated, "one back complete WC on live stage");
                slot.Save();
                yield return Tap(Key.LeftArrow);
                Check(Text == before, "second back previous speech");
                yield return Tap(Key.RightArrow);
                Check(Text == full, "forward complete WC");
                yield return Tap(Key.RightArrow);
                Check(!History.isViewHistory && Text == after, "keyboard live frontier");

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftArrow));
                yield return new WaitUntil(() => History.isViewHistory && Text == before);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return new WaitForSecondsRealtime(0.3f);
                Check(Text == before && Row == wc + 3, "hold repeats then stops on release");
                yield return Tap(Key.RightArrow);
                yield return Tap(Key.RightArrow);
                yield return Tap(Key.Backquote);
                yield return new WaitForSecondsRealtime(0.5f);
                Check(History.logManager.isOpen && !Logs.Last().dialogueText.isTextTruncated && Logs.Last().dialogueText.text == full &&
                    Logs.Skip(initial).Count(l => l.dialogueText.text == full) == 1 &&
                    logs.Last().dialogue.currentDialogue == parts[2].dialogues, "History Log full once, raw stage short");
                yield return Tap(Key.Backquote);
                yield return new WaitForSecondsRealtime(0.5f);
                Check(!History.logManager.isOpen && Row == wc + 3 && Text == after && Face == "ntsq_face_06" &&
                    Equals(Story.CurrentSegment, segment) && logs.SequenceEqual(History.history) && profile == Profile(),
                    "no progression, profile or stage change");
                Check(VNGameSave.Load(slot.filePath, true) != null, "accepted WC slot");
                yield return new WaitUntil(() => Waiting);
                Check(Row == wc && Text == parts[2].dialogues && Face == "ntsq_face_09", "restored short wait");
                game.autoReader.Toggle_Auto();
                yield return new WaitUntil(() => Waiting && Row == wc + 3);
                game.autoReader.Disable();
                Check(Text == after && Logs.Count == initial + 2 && Logs.Last().dialogueText.text == full,
                    "resumed WC retires once");
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Click("HistoryBack");
                Check(History.isViewHistory && Text == full, "mouse back");
                yield return Click("HistoryForward");
                Check(!History.isViewHistory && Text == after && Row == wc + 3, "mouse forward");
                yield return Click("HistoryForward");
                Check(!History.isViewHistory && Text == after && Row == wc + 3, "mouse stops at frontier");
                yield return Click("ToggleDialogue");
                yield return Click("ToggleDialogue", "ScreenClick");
                Check(Text == after && Row == wc + 3 && Waiting, "hidden click only restores");
                var saved = VNGameSave.activeFile;
                saved.slotNumber -= 2;
                saved.Save();
                Check(File.Exists(saved.filePath) && VNGameSave.Load(saved.filePath, true) != null, "accepted post-WC slot");
                yield return new WaitUntil(() => Waiting);
                Check(Text == after && Logs.Last().dialogueText.text == full, "rebuilt log preserves WC");
                Start(new Conversation(new List<string> { lines[175], lines[119], lines[wc + 2] }));
                yield return new WaitUntil(() => Waiting && Row == 1);
                string wa = string.Concat(DialogueParser.Parse(lines[175]).dialoguesData.segments.Select(s => s.dialogues));
                Check(Text == wa, "WA appends once");
                yield return Tap(Key.Space);
                yield return new WaitUntil(() => Waiting && Row == 2);
                Check(Text == string.Concat(DialogueParser.Parse(lines[119]).dialoguesData.segments.Select(s => s.dialogues)) &&
                    Logs.Any(l => l.dialogueText.text == wa), "chained WA and legacy log");
            }

            Start(new Conversation(new List<string> { "narrator \"A{wc 0.1}B{wc 0.1}C{c}D{a}E\"",
                "narrator \"Next\"", "narrator \"Last\"", "narrator \"Hold\"" }));
            yield return new WaitUntil(() => Waiting && Text == "C");
            yield return Tap(Key.LeftArrow);
            yield return Tap(Key.RightArrow);
            Check(Text == "C" && !History.isViewHistory, "return to live short text before C");
            yield return Tap(Key.Space);
            yield return new WaitUntil(() => Waiting && Text == "D");
            Check(Logs.Last().dialogueText.text == "ABC", "chained WC stops at explicit C");
            yield return Tap(Key.Space);
            yield return new WaitUntil(() => Waiting && Text == "DE");
            yield return Tap(Key.Space);
            yield return new WaitUntil(() => Waiting && Text == "Next");
            Check(Logs.Last().dialogueText.text == "DE", "A retains its own prefix only");
            VN_Configuration.activeConfig.skipUnreadText = false;
            game.autoReader.Toggle_Skip();
            yield return new WaitForSecondsRealtime(0.35f);
            Check(!game.autoReader.isOn && Text == "Next", "read-only Skip refuses unknown speech");
            game.autoReader.Toggle_Auto();
            yield return new WaitUntil(() => Waiting && Text == "Last");
            game.SendMessage("OnApplicationFocus", false);
            yield return new WaitForSecondsRealtime(game.autoReader.AutoDelay + 0.3f);
            Check(Text == "Last" && Logs.Last().dialogueText.text == "Next", "ordinary Auto, focus loss");
            game.SendMessage("OnApplicationFocus", true);
            game.autoReader.Disable();

            foreach (bool skip in new[] { false, true })
            {
                Start(new Conversation(new List<string> { "narrator \"Start\"",
                    "narrator \"<mainChar>!{wc 0.1}End\"", "narrator \"After\"", "narrator \"Guard\"" }));
                yield return new WaitUntil(() => Waiting && Text == "Start");
                int prior = Logs.Count;
                VN_Configuration.activeConfig.skipUnreadText = skip;
                if (skip) game.autoReader.Toggle_Skip();
                else game.autoReader.Toggle_Auto();
                yield return new WaitUntil(() => Row == 3);
                game.autoReader.Disable();
                Check(Logs.Count == prior + 2 && Logs.Last().dialogueText.text == "summer!End",
                    (skip ? "Skip" : "Auto") + " WC retains injected text");
            }
        }
    }
}
