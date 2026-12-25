// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod SessionIsolation.Begin.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;

[InitializeOnLoad]
public static class SessionIsolation
{
    private const string Timer = "Goldfish.SessionIsolation.Deadline";
    private static int games, failures, checks;
    private static bool starting;
    private static double next;
    private static VNGameSave previous;
    private static VariableStore.Variable previousLink;
    private static DialogueSystem previousDialogue;
    private static int staleWrites;
    private static VNGameSave candidate;

    static SessionIsolation()
    {
        EditorApplication.update += Tick;
    }

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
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
        Debug.Log($"P2 game={games} {(ok ? "PASS" : "FAIL")} {message}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Debug.Log($"P2 exit={code} games={games} checks={checks} failures={failures}");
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
            string scene = SceneManager.GetActiveScene().name;
            if (!starting && scene == MainMenu.MAIN_MENU_SCENE && MainMenu.instance != null)
            {
                Check(VNGameSave.activeFile == null, "menu has no active file");
                if (games > 0)
                {
                    Check(previousDialogue == null, "old scene unloaded");
                    Check(VariableStore.databases.Values.All(db => db.Variables.Count == 0), "menu has no story bindings");
                }
                if (games == 4)
                {
                    Finish(failures == 0 ? 0 : 2);
                    return;
                }
                starting = true;
                if (games == 3)
                    MainMenu.instance.LoadGame(candidate);
                else
                    MainMenu.instance.ClickStartNewGame();
                next = now + 2;
                return;
            }

            var dialogue = DialogueSystem.instance;
            if (!starting || scene != "Game Scene" || dialogue == null || !dialogue.prormpt.isShowing)
                return;

            games++;
            if (games == 4)
                VerifyRestoredGame(dialogue);
            else
                VerifyGame(dialogue);
            starting = false;
            VNMenuManager.instance.Home();
            next = now + 2;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Finish(4);
        }
    }

    private static void VerifyGame(DialogueSystem dialogue)
    {
        var file = VNGameSave.activeFile;
        Check(file != null && !ReferenceEquals(file, previous) && string.IsNullOrEmpty(file.playerName), "fresh file");
        Check(dialogue.conversationManager.conversationProgress == 2 && HistoryManager.instance.history.Count == 0, "opening and history");
        var handlers = (Delegate)typeof(DialogueSystem).GetField("onClear", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dialogue);
        Check(handlers.GetInvocationList().Count(h => h.Target is HistoryManager) == 1, "one history binding");
        Check(!VariableStore.HasVariable("local") && !VariableStore.HasVariable("Branch.score"), "no local values");
        Check(!VariableStore.TrySetValue("Branch.callback", 1) && staleWrites == 0, "no stale setter");

        var db = VariableStore.GetDatabase("VN");
        var link = db.Variables["mainCharName"];
        Check(db.Variables.Count == 1 && !ReferenceEquals(link, previousLink), "one fresh name binding");
        string name = "Player" + games;
        Check(VariableStore.TrySetValue("VN.mainCharName", name) && file.playerName == name, "write name");
        if (previousLink != null)
        {
            Check(!Equals(previousLink.Get(), name), "retired binding cannot read current file");
            previousLink.Set("late");
            Check(file.playerName == name, "retired binding cannot write current file");
        }
        file.playerName = name;
        Check(VariableStore.TryGetValue("VN.mainCharName", out object read) && Equals(read, name), "read name");
        Check(VariableStore.CreateVariable("local", true) && VariableStore.CreateVariable("Branch.score", 42) &&
              VariableStore.TryGetValue("Branch.score", out object score) && Equals(score, 42), "fresh typed values");
        VariableStore.CreateVariable("Branch.callback", 0, setter: value => staleWrites++);
        if (games == 3)
        {
            var conversation = dialogue.conversationManager.GetConversationQueue().First();
            var data = new VN_ConversationData
            {
                conversation = conversation.GetLines(),
                progress = conversation.GetProgress()
            };
            candidate = new VNGameSave
            {
                newGame = false,
                playerName = "Legacy",
                activeState = HistoryState.Capture(),
                historyLogs = Array.Empty<HistoryState>(),
                activeConversations = new[] { JsonUtility.ToJson(data) },
                variables = new[]
                {
                    new VN_VariableData { name = "VN.mainCharName", value = "Legacy" },
                    new VN_VariableData { name = "Default.local", value = "False" },
                    new VN_VariableData { name = "Branch.score", value = "37" },
                    new VN_VariableData { name = "Branch.label", value = "rose" }
                }
            };
        }
        previousLink = link;
        previous = file;
        previousDialogue = dialogue;
    }

    private static void VerifyRestoredGame(DialogueSystem dialogue)
    {
        Check(ReferenceEquals(candidate, VNGameSave.activeFile) && dialogue.conversationManager.conversationProgress == 2, "menu load");
        Check(VariableStore.TryGetValue("local", out object local) && Equals(local, false), "legacy default value");
        Check(VariableStore.TryGetValue("Branch.score", out object score) && Equals(score, 37), "legacy named value");
        Check(VariableStore.TryGetValue("Branch.label", out object text) && Equals(text, "rose"), "legacy string");
        Check(VariableStore.TryGetValue("VN.mainCharName", out object name) && Equals(name, "Legacy"), "restored player");
        Check(!VariableStore.HasVariable("Branch.callback"), "previous callback absent after load");
        previousLink.Set("stale");
        Check(candidate.playerName == "Legacy", "retired setter cannot reach loaded file");
        previousDialogue = dialogue;
    }
}
