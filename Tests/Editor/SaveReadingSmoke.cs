// Use only in the Editor assembly alongside WorkbenchLocalPreview.
// Invoke SaveReadingSmoke.Run while the Editor is idle. Exits only its own Play session.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using CHARACTERS;
using History;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VISUALNOVEL;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class SaveReadingSmoke
    {
        const string Key = "Goldfish.SaveReadingSmoke";
        static int checks;
        static bool started;
        static double deadline;
        static string folder;
        static DialogueSystem game;
        static ConversationManager Story => game.conversationManager;
        static bool Waiting => !Story.architect.isBuilding && game.prormpt.isShowing;
        static string Text => Story.architect.currentText;
        static SaveAndLoadMenu Menu => SaveAndLoadMenu.instance;
        static SaveLoadSlot Slot => Menu.saveSlots[2];
        static string Record => Path.Combine(folder, "99.vns");
        static string Image => Path.Combine(folder, "99.jpg");

        static SaveReadingSmoke()
        {
            if (!SessionState.GetBool(Key, false)) return;
            WorkbenchLocalPreview.Observe += Tick;
            WorkbenchLocalPreview.Closed += Closed;
        }

        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || WorkbenchLocalPreview.Active)
                throw new InvalidOperationException("Busy");
            SessionState.SetBool(Key, true);
            SessionState.SetString(Key + ".result", "starting");
            try
            {
                var line = File.ReadAllLines("Assets/_Main/Resources/Dialogue Files/Natasha Dream DEMO.txt")[34];
                Check(line.Split(new[] { "{a}" }, StringSplitOptions.None).Length == 3, "fixture changed");
                WorkbenchLocalPreview.Start(new List<string>
                {
                    "narrator \"First\"", "narrator \"Second\"", line, "narrator \"After\"",
                    "narrator \"End\""
                }, "saveReading");
            }
            catch { SessionState.EraseBool(Key); throw; }
        }

        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException($"SaveReading failure {checks} {label}");
            checks++;
            Debug.Log($"SaveReading PASS {checks} {label}");
        }

        static void Tick(DialogueSystem ds)
        {
            if (WorkbenchLocalPreview.Mode != "saveReading") return;
            if (!started)
            {
                started = true;
                game = ds;
                folder = FilePaths.gameSaves;
                deadline = EditorApplication.timeSinceStartup + 75;
                Check(FilePaths.DirectorRoot != null && FilePaths.root == FilePaths.DirectorRoot &&
                    folder == FilePaths.DirectorRoot + "Save Files/" && !Directory.Exists(folder), "private empty profile");
                game.StartCoroutine(Guard());
            }
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException($"SaveReading timed out {checks} cursor {Story.conversationProgress} {Text}");
        }

        static IEnumerator Guard()
        {
            var suite = Exercise();
            while (true)
            {
                object wait;
                try
                {
                    if (!suite.MoveNext()) break;
                    wait = suite.Current;
                }
                catch (Exception error)
                {
                    SessionState.SetString(Key + ".result", error.ToString());
                    Debug.LogException(error);
                    WorkbenchLocalPreview.Stop();
                    yield break;
                }
                yield return wait;
            }
            SessionState.SetString(Key + ".result", "passed " + checks);
            WorkbenchLocalPreview.Stop();
        }

        static void Closed()
        {
            SessionState.EraseBool(Key);
            Debug.Log("SaveReading EXIT " + SessionState.GetString(Key + ".result", "aborted"));
        }

        static void Click(Button button)
        {
            Check(button && button.isActiveAndEnabled && button.IsInteractable(), "interactable " + button?.name);
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
        }

        static void Answer(bool yes)
        {
            var so = new SerializedObject(new SerializedObject(VNMenuManager.instance)
                .FindProperty("uiChiceMenu").objectReferenceValue);
            Click((Button)so.FindProperty(yes ? "yesButton" : "noButton").objectReferenceValue);
        }

        static void Open(bool save)
        {
            if (save) VNMenuManager.instance.OpenSavePage();
            else VNMenuManager.instance.OpenLoadPage();
            Menu.PopulateSaveSlotForPage(13);
            Check(Slot.fileNumber == 99 && Slot.gameObject.activeInHierarchy && !Menu.saveSlots[3].gameObject.activeSelf, "last page");
        }

        static void Point(string name, bool pressed)
        {
            var target = GameObject.Find(name);
            var evt = new PointerEventData(EventSystem.current) { pointerId = 41 };
            if (pressed) ExecuteEvents.Execute(target, evt, ExecuteEvents.pointerDownHandler);
            else ExecuteEvents.Execute(target, evt, ExecuteEvents.pointerUpHandler);
        }

        static IEnumerator Exercise()
        {
            while (!Waiting) yield return null;
            var live = VNGameSave.activeFile;
            game.SendMessage("OnApplicationFocus", true);
            yield return null;
            Check(Text == "First", "manual entry");
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Text == "Second");
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Story.conversationProgress == 2);
            string firstPart = Text;
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Text != firstPart);
            string secondPart = Text;
            Check(Text.StartsWith(firstPart) && !Text.Contains("娜塔莎"), "Natasha part two");
            VariableStore.CreateVariable("Probe.code", "007");
            VariableStore.CreateVariable("Probe.flag", false);
            VariableStore.CreateVariable("Probe.points", 42d);
            Open(true);
            yield return new WaitUntil(() => Slot.saveButton.IsInteractable());
            MemoryController.instance.OpenRoot();
            Click(Slot.saveButton);
            Check(!File.Exists(Record) && Slot.date.text == LocalizationManager.Instance.GetLocalizedString("savePending"),
                "transition defers save");
            Menu.PopulateSaveSlotForPage(12);
            yield return new WaitForSecondsRealtime(1.4f);
            Check(!File.Exists(Record), "paging cancels pending save");
            Menu.PopulateSaveSlotForPage(13);
            var actor = CharacterManager.instance.CreateCharacter("HondaL");
            actor.SetPosition(new Vector2(0.35f, 0.45f));
            actor.SetScale(new Vector3(0.8f, 0.8f, 1));
            actor.isVisable = false;
            MemoryController.instance.CloseRoot();
            Click(Slot.saveButton);
            Check(!File.Exists(Record), "same presentation waits");
            yield return new WaitUntil(() => File.Exists(Record) || Slot.date.text != LocalizationManager.Instance.GetLocalizedString("savePending"));
            Check(File.Exists(Record), "published after transition " + Slot.date.text);
            var first = File.ReadAllBytes(Record);
            var camera = VNManager.instance.mainCamera;
            var original = File.ReadAllBytes(Image);
            Check(original[0] == 255 && original[1] == 216 && Slot.PreviewImage.texture != Menu.emptyFileImage,
                "JPEG and bound preview");
            Click(Slot.saveButton);
            Menu.PopulateSaveSlotForPage(12);
            Menu.PopulateSaveSlotForPage(13);
            Check(first.SequenceEqual(File.ReadAllBytes(Record)), "page cancels confirmation");
            Click(Slot.saveButton);
            Answer(false);
            Check(first.SequenceEqual(File.ReadAllBytes(Record)), "explicit cancel");
            using (File.OpenRead(Record))
            {
                Click(Slot.saveButton);
                Answer(true);
            }
            Check(first.SequenceEqual(File.ReadAllBytes(Record)) && live.slotNumber == 99 &&
                Slot.date.text == LocalizationManager.Instance.GetLocalizedString("saveFailed"), "locked record refuses overwrite");
            try
            {
                VNManager.instance.mainCamera = null;
                Click(Slot.saveButton);
                Answer(true);
            }
            finally { VNManager.instance.mainCamera = camera; }
            var second = File.ReadAllBytes(Record);
            Check(!first.SequenceEqual(second) && first.SequenceEqual(File.ReadAllBytes(Record + ".bak")) &&
                original.SequenceEqual(File.ReadAllBytes(Image)) && Slot.PreviewImage.texture == Menu.emptyFileImage,
                "fresh revision, backup and failed camera");
            Click(Slot.saveButton);
            Answer(true);
            Check(Slot.PreviewImage.texture != Menu.emptyFileImage && !File.Exists(Record + ".preview.pending"),
                "preview retry");
            Menu.Close(true);
            yield return null;
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Text.Contains("娜塔莎"));
            string finalPart = Text;
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Text == "After");
            Point("ToggleDialogue", true);
            Point("ToggleDialogue", false);
            yield return null;
            Check(!game.dialogueContainer.isVisable, "hide dialogue");
            game.OnUserPrompt_next();
            yield return null;
            Check(game.dialogueContainer.isVisable && Text == "After" && Story.conversationProgress == 3,
                "restore consumes confirm");
            var logs = HistoryManager.instance.history.ToArray();
            Point("HistoryBack", true);
            yield return new WaitForSecondsRealtime(0.75f);
            Point("HistoryBack", false);
            Check(HistoryManager.instance.isViewHistory && Text == "First" && Story.conversationProgress == 3,
                "held review stops at oldest");
            Point("HistoryForward", true);
            yield return new WaitForSecondsRealtime(0.9f);
            Point("HistoryForward", false);
            Check(!HistoryManager.instance.isViewHistory && Text == "After" && Story.conversationProgress == 3 &&
                logs.SequenceEqual(HistoryManager.instance.history), "forward stops at live frontier");
            bool skipUnread = VN_Configuration.activeConfig.skipUnreadText;
            VN_Configuration.activeConfig.skipUnreadText = false;
            game.autoReader.Toggle_Skip();
            yield return new WaitForSecondsRealtime(0.2f);
            Check(!game.autoReader.isOn && Waiting && Text == "After", "unknown source blocks read-only Skip");
            VN_Configuration.activeConfig.skipUnreadText = skipUnread;
            game.autoReader.Toggle_Auto();
            yield return new WaitUntil(() => Waiting && Text == "End");
            Open(false);
            yield return new WaitUntil(() => Slot.loadButton.IsInteractable());
            actor.isVisable = true;
            MemoryController.instance.OpenRoot();
            var valid = File.ReadAllBytes(Record);
            var damaged = (byte[])valid.Clone();
            damaged[damaged.Length - 2] ^= 1;
            File.WriteAllBytes(Record, damaged);
            Click(Slot.loadButton);
            Check(VNGameSave.activeFile == live && game.autoReader.isOn && Text == "End",
                "rejected load keeps Auto and original session");
            File.WriteAllBytes(Record, valid);
            Menu.PopulateSaveSlotForPage(13);
            Click(Slot.loadButton);
            yield return new WaitForSecondsRealtime(1.8f);
            Check(VNGameSave.activeFile != live && !game.autoReader.isOn && Waiting && Text == secondPart &&
                Story.conversationProgress == 2, "accepted load restores part two in Manual");
            var restored = CharacterManager.instance.GetCharacter("HondaL");
            Check(restored != actor && !restored.isVisable && restored.root.localScale == new Vector3(0.8f, 0.8f, 1) &&
                restored.targetPosition == new Vector2(0.35f, 0.45f), "hidden actor and pose");
            var memory = (CanvasGroup)new SerializedObject(MemoryController.instance).FindProperty("Memory").objectReferenceValue;
            Check(memory.alpha == 0, "memory reset during fade");
            Check(VariableStore.TryGetValue("Probe.code", out object code) && code.Equals("007") &&
                VariableStore.TryGetValue("Probe.flag", out object flag) && flag.Equals(false) &&
                VariableStore.TryGetValue("Probe.points", out object points) && points.Equals(42d), "typed variables");
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Text == finalPart);
            Check(Story.conversationProgress == 2, "one confirmation reaches part three");
            WhiteScreenController.Instance.TriggerFade();
            game.OnUserPrompt_next();
            VNMenuManager.instance.OpenLoadPage();
            yield return new WaitForSecondsRealtime(0.2f);
            Check(WhiteScreenController.Blocking && Text == finalPart && !Slot.loadButton.IsInteractable(),
                "chapter rejects input and menus");
            var white = WhiteScreenController.Instance.canvasGroup;
            double end = Time.realtimeSinceStartupAsDouble + 6 + WhiteScreenController.Instance.fadeOutDuration;
            while (WhiteScreenController.Blocking && Time.realtimeSinceStartupAsDouble < end) yield return null;
            Check(Text == finalPart && !white.blocksRaycasts && white.alpha == 0,
                $"chapter release alpha={white.alpha} blocked={white.blocksRaycasts} textUnchanged={Text == finalPart}");
            var fixture = File.ReadAllLines("Assets/_Main/Resources/Dialogue Files/testing/Load2.txt")
                .SkipWhile(line => !line.StartsWith("$Raelin.love =")).TakeWhile(line => !line.StartsWith("#")).ToList();
            fixture.Add("narrator \"Frontier\"");
            fixture.Add("narrator \"Still live\"");
            game.Say(new Conversation(fixture));
            yield return new WaitUntil(() => ChoicePanel.instance.isWaitingOnUserChoice);
            yield return new WaitForSecondsRealtime(0.65f);
            var layout = (VerticalLayoutGroup)new SerializedObject(ChoicePanel.instance)
                .FindProperty("buttonLayoutGroup").objectReferenceValue;
            var buttons = layout.GetComponentsInChildren<Button>();
            Check(buttons.Length == 2, "Load2 two choices");
            var stale = buttons[1].onClick;
            Click(buttons[0]);
            stale.Invoke();
            yield return new WaitUntil(() => Waiting && Text.Contains("Raelin is higher"));
            yield return new WaitForSecondsRealtime(0.7f);
            bool FlowerTotals() => VariableStore.TryGetValue("Raelin.love", out object a) && Convert.ToDouble(a) == 42 &&
                VariableStore.TryGetValue("Stella.love", out object b) && Convert.ToDouble(b) == 27;
            Check(FlowerTotals(), "one decision, stale second answer ignored");
            HistoryManager.instance.GoBack();
            Check(!HistoryManager.instance.isViewHistory, "choice is a review boundary");
            Open(true);
            yield return new WaitUntil(() => Slot.saveButton.IsInteractable());
            Click(Slot.saveButton);
            Answer(true);
            yield return new WaitUntil(() => !valid.SequenceEqual(File.ReadAllBytes(Record)));
            Menu.Close(true);
            yield return null;
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Text == "Frontier");
            Open(false);
            yield return new WaitUntil(() => Slot.loadButton.IsInteractable());
            Click(Slot.loadButton);
            yield return new WaitUntil(() => Waiting && Text.Contains("Raelin is higher"));
            yield return null;
            stale.Invoke();
            game.OnUserPrompt_next();
            yield return new WaitUntil(() => Waiting && Text == "Frontier");
            Check(FlowerTotals(), "restore child returns exactly once");
            Open(false);
            yield return new WaitUntil(() => Slot.loadButton.IsInteractable());
            Click(Slot.deleteButton);
            Answer(true);
            Check(!File.Exists(Record) && !File.Exists(Image) && !File.Exists(Record + ".preview"),
                "delete only proven pair");
            File.Delete(Record + ".bak");
            Directory.Delete(folder);
        }
    }
}
