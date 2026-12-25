// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod SessionReplacement.Begin.
using System;
using System.IO;
using System.Linq;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;

[InitializeOnLoad]
public static class SessionReplacement
{
    private const string Timer = "Goldfish.SessionReplacement.Deadline";
    private static int step, failures, checks;
    private static int Page => int.Parse(Environment.GetCommandLineArgs().Single(x => x.StartsWith("-fixturePage")).Substring(12));
    private static double next;
    private static int staleWrites;
    private static VNGameSave loaded;
    private static byte[] valid, damaged;

    static SessionReplacement()
    {
        EditorApplication.update += Tick;
    }

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (Page < 3 || Page > 10 || !Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.persistentDataPath.EndsWith("/P0Isolation/" + Application.productName) ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != Application.dataPath + "/Appdata/Save Files/" ||
            FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use an isolated Editor copy with a disposable product identity.");

        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 100);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok)
            failures++;
        Debug.Log($"P2b step={step} {(ok ? "PASS" : "FAIL")} {message}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Debug.Log($"P2b exit={code} step={step} checks={checks} failures={failures}");
        EditorApplication.Exit(code);
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0)
            return;

        double now = EditorApplication.timeSinceStartup;
        if (now > deadline)
        {
            Finish(3);
            return;
        }
        if (!EditorApplication.isPlaying || Time.frameCount < 10 || now < next)
            return;

        try
        {
            var dialogue = DialogueSystem.instance;
            if (step == 0 && MainMenu.instance != null)
            {
                MainMenu.instance.ClickStartNewGame();
            }
            else if (step == 1 && dialogue != null && dialogue.prormpt.isShowing)
            {
                LoadFromGame(dialogue);
            }
            else if (step == 2 && dialogue != null && dialogue.prormpt.isShowing)
            {
                Check(dialogue.conversationManager.conversationProgress == 2, "restored opening");
                RejectFromGame(dialogue);
                SaveAndLoadMenu.instance.Close(closeAllMenus: true);
            }
            else if (step == 3)
            {
                dialogue.OnUserPrompt_next();
            }
            else if (step == 4 && dialogue.prormpt.isShowing)
            {
                Check(ReferenceEquals(loaded, VNGameSave.activeFile) && dialogue.conversationManager.conversationProgress == 6,
                    "original session can advance after rejection");
                VNMenuManager.instance.Home();
            }
            else if (step == 5 && SceneManager.GetActiveScene().name == MainMenu.MAIN_MENU_SCENE && MainMenu.instance != null)
            {
                SelectSlot(1);
            }
            else if (step == 6)
            {
                Check(SceneManager.GetActiveScene().name == MainMenu.MAIN_MENU_SCENE && VNGameSave.activeFile == null,
                    "menu rejects damaged queue");
                Check(valid.SequenceEqual(File.ReadAllBytes(PathFor(0))) && damaged.SequenceEqual(File.ReadAllBytes(PathFor(1))),
                    "slot bytes unchanged");
                SelectSlot(0);
            }
            else if (step == 7 && dialogue != null && dialogue.prormpt.isShowing)
            {
                Check(VNGameSave.activeFile.slotNumber == Slot(0) && dialogue.conversationManager.conversationProgress == 2,
                    "menu can load valid slot after rejection");
                Finish(failures == 0 ? 0 : 2);
                return;
            }
            else
                return;
            step++;
            next = now + 3;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Finish(4);
        }
    }

    private static int Slot(int offset) => (Page - 1) * 8 + 1 + offset;
    private static string PathFor(int offset) => FilePaths.gameSaves + Slot(offset) + VNGameSave.FILE_TYPE;

    private static byte[] WriteFixture(VNGameSave file, int offset)
    {
        file.slotNumber = Slot(offset);
        if (File.Exists(file.filePath) || File.Exists(file.screenshotPath))
            throw new IOException("Fixture slot already occupied.");
        FileManager.Save(file.filePath, JsonUtility.ToJson(file), VNGameSave.ENCRYPT);
        return File.ReadAllBytes(file.filePath);
    }

    private static void SelectSlot(int offset)
    {
        VNMenuManager.instance.OpenLoadPage();
        var menu = SaveAndLoadMenu.instance;
        menu.PopulateSaveSlotForPage(Page);
        var slot = menu.saveSlots[offset];
        Check(slot.fileNumber == Slot(offset) && slot.loadButton.gameObject.activeSelf, "readable slot " + slot.fileNumber);
        slot.loadButton.onClick.Invoke();
    }

    private static void LoadFromGame(DialogueSystem dialogue)
    {
        var original = VNGameSave.activeFile;
        original.playerName = "A";
        var oldLink = VariableStore.GetDatabase("VN").Variables["mainCharName"];
        VariableStore.CreateVariable("Branch.oldOnly", true);
        VariableStore.CreateVariable("Branch.score", 1, setter: value => staleWrites++);
        var conversation = dialogue.conversationManager.GetConversationQueue().First();
        var data = new VN_ConversationData { conversation = conversation.GetLines(), progress = conversation.GetProgress() };
        var file = new VNGameSave
        {
            newGame = false,
            playerName = "B",
            timestamp = "SessionReplacement",
            activeState = HistoryState.Capture(),
            historyLogs = Array.Empty<HistoryState>(),
            activeConversations = new[]
            {
                JsonUtility.ToJson(data),
                JsonUtility.ToJson(new VN_ConversationdataCompressed
                {
                    fileName = "Dialogue Files/Honda event DEMO", startIndex = 1, endIndex = 3, Compressedprogress = 3
                })
            },
            variables = new[]
            {
                new VN_VariableData { name = "VN.mainCharName", value = "B" },
                new VN_VariableData { name = "Branch.score", value = "37" }
            }
        };
        valid = WriteFixture(file, 0);
        file.playerName = "Rejected";
        file.activeConversations = new[] { JsonUtility.ToJson(data), "{" };
        damaged = WriteFixture(file, 1);

        SelectSlot(0);
        loaded = VNGameSave.activeFile;
        var queue = dialogue.conversationManager.GetConversationQueue();
        Check(queue.Length == 2 && queue[1].Count == 3 && queue[1].GetProgress() == 3, "completed compressed parent retained");
        Check(loaded != original && loaded.slotNumber == Slot(0) && loaded.playerName == "B", "loaded B");
        Check(!VariableStore.HasVariable("Branch.oldOnly"), "A-only value gone");
        Check(staleWrites == 0 && VariableStore.TryGetValue("Branch.score", out object value) && Equals(value, 37),
            "saved number restored without A callback");
        Check(Equals(oldLink.Get(), "A"), "old getter isolated");
        oldLink.Set("late");
        Check(loaded.playerName == "B", "old setter isolated");
        Check(VariableStore.TrySetValue("VN.mainCharName", "Current") && loaded.playerName == "Current", "live setter");
    }

    private static void RejectFromGame(DialogueSystem dialogue)
    {
        var history = HistoryManager.instance.history;
        var current = dialogue.conversationManager.GetConversationQueue().First();
        var link = VariableStore.GetDatabase("VN").Variables["mainCharName"];
        string text = dialogue.dialogueContainer.dialogueText.text;
        SelectSlot(1);
        Check(!SaveAndLoadMenu.instance.saveSlots[1].loadButton.gameObject.activeSelf, "rejected slot unavailable");
        Check(dialogue.dialogueContainer.dialogueText.text == text, "same visible dialogue");
        Check(ReferenceEquals(loaded, VNGameSave.activeFile) && loaded.playerName == "Current", "same file and name");
        Check(ReferenceEquals(history, HistoryManager.instance.history), "same history");
        Check(ReferenceEquals(current, dialogue.conversationManager.GetConversationQueue().First()) &&
            dialogue.conversationManager.conversationProgress == 2, "no partial queue replacement");
        Check(ReferenceEquals(link, VariableStore.GetDatabase("VN").Variables["mainCharName"]) &&
            VariableStore.TrySetValue("VN.mainCharName", "StillLive") && loaded.playerName == "StillLive", "same live binding");
    }
}