using System;
using System.IO;
using System.Linq;
using DIALOGUE;
using History;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using VISUALNOVEL;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class SlotConfirmationSmoke
    {
        const string Key = "Goldfish.D8";
        const string Stamp = "26-12-28 12:34:56";
        static int step, next;
        static SaveAndLoadMenu Menu => SaveAndLoadMenu.instance;
        static SaveLoadSlot Slot => Menu.saveSlots[0];
        static string PathName => FilePaths.gameSaves + "81.vns";
        static string Image => Path.ChangeExtension(PathName, ".jpg");
        static UIConfirmationMenu Dialog => (UIConfirmationMenu)new SerializedObject(VNMenuManager.instance)
            .FindProperty("uiChiceMenu").objectReferenceValue;
        static T Field<T>(string name) where T : UnityEngine.Object =>
            (T)new SerializedObject(Dialog).FindProperty(name).objectReferenceValue;
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("D8 " + what);
        }

        static SlotConfirmationSmoke()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(Key, false)) return;
            WorkbenchLocalPreview.Observe += Tick;
            WorkbenchLocalPreview.Closed += () => EditorApplication.delayCall += () =>
            {
                bool ok = SessionState.GetBool(Key + ".ok", false) && !WorkbenchLocalPreview.Active;
                Debug.Log("D8 EXIT " + ok);
                EditorApplication.Exit(ok ? 0 : 2);
            };
        }

        internal static void Run()
        {
            Check(Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode, "batch only");
            SessionState.SetBool(Key, true);
            WorkbenchLocalPreview.Start(new() { "narrator \"测试\"" }, "slot");
        }

        static void Seed(string stamp)
        {
            var sample = new VNGameSave { slotNumber = 81, newGame = false, timestamp = stamp,
                activeState = new HistoryState { dialogue = new DialogueData() }, historyLogs = Array.Empty<HistoryState>(),
                variables = Array.Empty<VN_VariableData>(), activeConversations = new[] { "fixture" } };
            FileManager.Save(PathName, JsonUtility.ToJson(sample), true);
        }

        static void Click(Button button)
        {
            Check(button && button.isActiveAndEnabled && button.IsInteractable(), "inactive button " + button?.name);
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
        }

        static void Answer(bool yes) => Click(Field<Button>(yes ? "yesButton" : "noButton"));
        static void Prompt(string first, string second)
        {
            var title = Field<TMP_Text>("title");
            title.ForceMeshUpdate();
            Debug.Log("D8 PROMPT " + title.text.Replace("\n", " / "));
            Check(title.text == first + "\n" + second && title.textInfo.lineCount == 2 && !title.isTextOverflowing,
                "text or layout " + title.text);
        }

        static byte[] initial;
        static string EndSlot(int slot) => FilePaths.gameSaves + slot + ".vns";
        static void Tick(DialogueSystem game)
        {
            Check(Time.realtimeSinceStartup < 65 && FilePaths.DirectorRoot != null &&
                FilePaths.gameSaves == FilePaths.DirectorRoot + "Save Files/" &&
                FilePaths.DirectorRoot.Contains("DirectorPreview") && FilePaths.root == FilePaths.DirectorRoot, "isolation or timeout");
            if (Time.frameCount < next || step == 0 && (!game.prormpt.isShowing || game.conversationManager.architect.isBuilding)) return;
            if ((step == 17 || step == 22) &&
                Slot.date.text == LocalizationManager.Instance.GetLocalizedString("savePending")) return;
            next = Time.frameCount + 8;
            Debug.Log("D8 STEP " + step);
            switch (step++)
            {
                case 0:
                    Check(!Directory.Exists(FilePaths.gameSaves), "occupied folder");
                    Seed(Stamp);
                    initial = File.ReadAllBytes(PathName);
                    VNMenuManager.instance.OpenSavePage();
                    Menu.PopulateSaveSlotForPage(11);
                    next += 35;
                    break;
                case 1:
                    Check(Slot.fileNumber == 81 && Slot.filePath == PathName, "slot");
                    Click(Slot.saveButton);
                    break;
                case 2:
                    Prompt("确定覆盖存档 81 吗？", "原存档时间  " + Stamp);
                    Answer(false);
                    Check(initial.SequenceEqual(File.ReadAllBytes(PathName)), "save cancel");
                    break;
                case 3: Click(Slot.deleteButton); break;
                case 4:
                    Prompt("确定删除存档 81 吗？", "原存档时间  " + Stamp);
                    Answer(false);
                    Check(initial.SequenceEqual(File.ReadAllBytes(PathName)), "delete cancel");
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == "en");
                    next += 35;
                    break;
                case 5: Click(Slot.saveButton); break;
                case 6:
                    Prompt("Overwrite slot 81?", "Saved on " + Stamp);
                    var prior = File.GetLastWriteTimeUtc(PathName);
                    Seed("26-12-28 12:34:57");
                    File.SetLastWriteTimeUtc(PathName, prior);
                    var changed = File.ReadAllBytes(PathName);
                    Answer(true);
                    Check(changed.SequenceEqual(File.ReadAllBytes(PathName)) && Slot.date.text.EndsWith("57"), "stale overwrite");
                    break;
                case 7: Click(Slot.deleteButton); break;
                case 8:
                    Prompt("Delete save in slot 81?", "Saved on 26-12-28 12:34:57");
                    Seed(Stamp);
                    Answer(true);
                    Check(initial.SequenceEqual(File.ReadAllBytes(PathName)) && Slot.date.text == Stamp, "stale delete");
                    File.WriteAllBytes(PathName, new byte[] { 1, 2, 3 });
                    break;
                case 9: Click(Slot.deleteButton); break;
                case 10:
                    Prompt("Delete save in slot 81?", "Save data unreadable");
                    Answer(false);
                    Check(File.ReadAllBytes(PathName).Length == 3, "corrupt cancel");
                    File.Delete(PathName);
                    File.WriteAllBytes(Image, new byte[] { 1 });
                    break;
                case 11: Click(Slot.saveButton); break;
                case 12:
                    Prompt("Overwrite slot 81?", "Screenshot only. No save data.");
                    File.WriteAllBytes(Image, new byte[] { 2 });
                    Answer(true);
                    Check(!File.Exists(PathName) && File.ReadAllBytes(Image)[0] == 2, "changed screenshot");
                    File.Delete(Image);
                    Seed(Stamp);
                    Menu.PopulateSaveSlotForPage(11);
                    break;
                case 13: Click(Slot.deleteButton); break;
                case 14:
                    Menu.PopulateSaveSlotForPage(10);
                    Field<Button>("yesButton").onClick.Invoke();
                    Check(initial.SequenceEqual(File.ReadAllBytes(PathName)), "page cancel");
                    Menu.PopulateSaveSlotForPage(11);
                    break;
                case 15: Click(Slot.saveButton); break;
                case 16: Answer(true); next += 40; break;
                case 17:
                    Debug.Log($"D8 overwrite date={Slot.date.text}, slot={VNGameSave.activeFile.slotNumber}, title={Field<TMP_Text>("title").text}");
                    Check(File.Exists(PathName) && !initial.SequenceEqual(File.ReadAllBytes(PathName)) &&
                        Slot.date.text != Stamp && VNGameSave.activeFile.slotNumber == 81, "confirmed overwrite");
                    Click(Slot.deleteButton);
                    break;
                case 18:
                    Answer(true);
                    Check(!File.Exists(PathName), "confirmed delete");
                    if (File.Exists(Image)) File.Delete(Image);
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.Single(l => l.Identifier.Code == "zh-Hans");
                    next += 30;
                    break;
                case 19:
                    Seed("");
                    Click(Slot.saveButton);
                    break;
                case 20:
                    Prompt("确定覆盖存档 81 吗？", "原存档时间未知");
                    Answer(false);
                    File.Delete(PathName);
                    break;
                case 21:
                    Click(Slot.saveButton);
                    next += 40;
                    break;
                case 22:
                    Check(File.Exists(PathName) && Slot.date.text != "EMPTY FILE", "direct empty slot save");
                    File.Delete(PathName);
                    if (File.Exists(Image)) File.Delete(Image);
                    foreach (var suffix in new[] { ".preview", ".preview.pending", ".bak" })
                        File.Delete(PathName + suffix);
                    Menu.PopulateSaveSlotForPage(13);
                    Check(Menu.saveSlots.Take(3).Select(s => s.fileNumber).SequenceEqual(new[] { 97, 98, 99 }) &&
                        !Menu.saveSlots[3].gameObject.activeSelf, "last page");
                    break;
                case 23: Click(Menu.saveSlots[0].saveButton); next += 35; break;
                case 24: Click(Menu.saveSlots[1].saveButton); next += 35; break;
                case 25: Click(Menu.saveSlots[2].saveButton); next += 35; break;
                case 26:
                    Check(Menu.saveSlots.Take(3).All(s => File.Exists(EndSlot(s.fileNumber)) &&
                        s.PreviewImage.texture && s.PreviewImage.texture != Menu.emptyFileImage), "last previews");
                    initial = File.ReadAllBytes(EndSlot(97));
                    Click(Menu.saveSlots[0].deleteButton);
                    break;
                case 27: Answer(false); break;
                case 28: Click(Menu.saveSlots[1].deleteButton); break;
                case 29:
                    Answer(true);
                    Check(initial.SequenceEqual(File.ReadAllBytes(EndSlot(97))) && !File.Exists(EndSlot(98)) &&
                        File.Exists(EndSlot(99)), "cancel 97 then delete only 98");
                    foreach (int slot in new[] { 97, 98, 99 })
                    {
                        File.Delete(Path.ChangeExtension(EndSlot(slot), ".jpg"));
                        foreach (var suffix in new[] { "", ".preview", ".preview.pending", ".bak" })
                            File.Delete(EndSlot(slot) + suffix);
                    }
                    Directory.Delete(FilePaths.gameSaves);
                    SessionState.SetBool(Key + ".ok", true);
                    WorkbenchLocalPreview.Stop();
                    break;
            }
        }
    }
}
