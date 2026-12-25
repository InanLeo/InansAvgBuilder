// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod SceneLifetime.Begin.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using COMMANDS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;

[InitializeOnLoad]
public static class SceneLifetime
{
    private const string Timer = "Goldfish.SceneLifetime.Deadline";
    private static int games, failures, checks;
    private static bool starting;
    private static double next;
    private static AudioManager audio;
    private static DialogueSystem retired;
    private static CommandManager commands;
    private static CoroutineWrapper wait;
    private static AutoReader reader;
    private static int lateCalls, terminations;

    static SceneLifetime()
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
        Debug.Log($"P2c game={games} {(ok ? "PASS" : "FAIL")} {message}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Debug.Log($"P2c exit={code} games={games} checks={checks} failures={failures}");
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
            if (!starting && SceneManager.GetActiveScene().name == MainMenu.MAIN_MENU_SCENE && MainMenu.instance != null)
            {
                if (games == 0)
                    audio = AudioManager.instance;
                CheckAudio();
                if (games > 0)
                    VerifyReturn();
                if (games == 3)
                {
                    Finish(failures == 0 ? 0 : 2);
                    return;
                }
                starting = true;
                MainMenu.instance.ClickStartNewGame();
                next = now + 2;
                return;
            }

            var dialogue = DialogueSystem.instance;
            if (!starting || SceneManager.GetActiveScene().name != "Game Scene" || dialogue == null || !dialogue.prormpt.isShowing)
                return;

            games++;
            CheckAudio();
            Check(ReferenceEquals(MainMenu.instance, null), "menu owner released");
            Check(dialogue.conversationManager.conversationProgress == 2 && HistoryManager.instance.history.Count == 0,
                "fresh opening");
            Check(Listeners(dialogue, "onClear") == 1 && Listeners(dialogue, "onUserPrompt_Next") == 1, "one live binding each");
            if (games > 1)
            {
                // The previous managed publisher can outlive its Unity object.
                lateCalls = 0;
                retired.OnSystemPrompt_next();
                Check(lateCalls == 0 && dialogue.conversationManager.conversationProgress == 2, "no late prompt callback");
            }
            retired = dialogue;
            reader = dialogue.autoReader;
            if (games == 3)
            {
                reader.Enable();
                Check(reader.isOn, "Auto pending");
            }
            else
            {
                dialogue.OnSystemPrompt_Clear();
                HistoryManager.instance.GoBack();
                Check(HistoryManager.instance.isViewHistory && Listeners(dialogue, "onUserPrompt_Next") == 2,
                    "history navigation subscribed");
            }
            dialogue.onUserPrompt_Next += CountLateCall;
            commands = CommandManager.instance;
            wait = commands.Execute("wait", "60");
            commands.AddTerminationActionToCurrentProcess(() => terminations++);
            Check(!wait.isDone && Processes() > 0, "command pending");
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

    private static void CountLateCall() => lateCalls++;

    private static int Processes() =>
        ((System.Collections.ICollection)typeof(CommandManager).GetField("activeProcess",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(commands)).Count;

    private static int Listeners(DialogueSystem publisher, string field) =>
        ((Delegate)typeof(DialogueSystem).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(publisher))?.GetInvocationList().Length ?? 0;

    private static void CheckAudio()
    {
        Check(audio != null && ReferenceEquals(AudioManager.instance, audio) &&
            UnityEngine.Object.FindObjectsByType<AudioManager>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1,
            "single persistent audio service");
    }

    private static void VerifyReturn()
    {
        Check(retired == null && reader == null && commands == null, "native scene objects destroyed");
        Check(ReferenceEquals(DialogueSystem.instance, null), "dialogue owner released");
        Check(ReferenceEquals(HistoryManager.instance, null), "history owner released");
        Check(ReferenceEquals(CommandManager.instance, null), "command owner released");
        Check(ReferenceEquals(AutoReader.instance, null), "Auto owner released");
        Check(Listeners(retired, "onClear") == 0, "history detached");
        Check(Listeners(retired, "onUserPrompt_Next") == 0, "prompt detached");
        Check(!retired.isRunningConversation && retired.conversationManager.conversationProgress == -1, "conversation released");
        Check(!reader.isOn, "Auto released");
        Check(wait.isDone, "pending wait released");
        Check(Processes() == 0, "pending commands removed");
        Check(terminations == 0, "no command completion during teardown");
    }
}
