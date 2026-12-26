#if UNITY_EDITOR
// Copy into the disposable Assets root only after the player build.
using System;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class PreferenceTransitionTrial
{
    private const string Key = "Goldfish.PreferenceTransitionDeadline";
    private static FileStream held;
    private static byte[] original;
    private static int warnings, phase;
    static PreferenceTransitionTrial() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Application.companyName != "P0Isolation" ||
            Application.productName != "GoldfishP6aCore0444" ||
            Directory.Exists(Path.Combine(project, ".git")) || File.Exists(Path.Combine(project, ".git")) ||
            VN_Configuration.filePath != YuriJourney.Profile + "gameData/vnconfig.cfg" ||
            Directory.Exists(FilePaths.root) || Directory.Exists(YuriJourney.Profile + "Appdata"))
            throw new InvalidOperationException("仅允许空白隔离副本。");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Key, (float)EditorApplication.timeSinceStartup + 75);
        EditorApplication.EnterPlaymode();
    }

    private static void Observe(string message, string trace, LogType type)
    {
        if (type == LogType.Warning && message.StartsWith("无法保存偏好设置", StringComparison.Ordinal)) warnings++;
    }

    private static void End(int result)
    {
        held?.Dispose();
        held = null;
        Application.logMessageReceived -= Observe;
        SessionState.EraseFloat(Key);
        Debug.Log($"P8CONFIG phase={phase} warnings={warnings} exit={result}");
        EditorApplication.Exit(result);
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Key, 0);
        if (deadline <= 0) return;
        if (EditorApplication.timeSinceStartup > deadline) { End(8); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < 25 || Time.realtimeSinceStartup < 3f) return;
        try
        {
            string path = VN_Configuration.filePath;
            if (phase == 0)
            {
                if (!MainMenu.instance || VN_Configuration.activeConfig == null) return;
                VN_Configuration.activeConfig.Save();
                original = File.ReadAllBytes(path);
                if (original.Length == 0) throw new IOException("Empty configuration.");
                held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                // The shared writer must still report write failures to other clients.
                bool denied = false;
                try { FileManager.Save(path, "unexpected"); }
                catch (IOException) { denied = true; }
                if (!denied || !original.SequenceEqual(File.ReadAllBytes(path)))
                    throw new IOException("The shared write denial was not preserved.");
                Debug.Log("P8CONFIG initialWrite=True sharedWriterThrew=True");
                Application.logMessageReceived += Observe;
                phase = 1;
                MainMenu.instance.ClickStartNewGame();
                return;
            }
            if (phase == 1)
            {
                if (SceneManager.GetActiveScene().name != "Game Scene" || !DialogueSystem.instance ||
                    !DialogueSystem.instance.prormpt.isShowing) return;
                if (warnings != 1 || !original.SequenceEqual(File.ReadAllBytes(path)))
                    throw new IOException("Unexpected game entry.");
                Debug.Log("P8CONFIG lockedNewGame=True");
                phase = 2;
                VNMenuManager.instance.Home();
                return;
            }
            if (SceneManager.GetActiveScene().name != "Main Menu" || !MainMenu.instance || DialogueSystem.instance) return;
            if (warnings != 2 || !original.SequenceEqual(File.ReadAllBytes(path)) || Directory.Exists(FilePaths.gameSaves))
                throw new IOException("Unexpected return to menu.");
            held.Dispose();
            held = null;
            VN_Configuration.activeConfig.dialogueTextSpeed = 0.65f;
            VN_Configuration.activeConfig.Save();
            if (!Mathf.Approximately(FileManager.Load<VN_Configuration>(path).dialogueTextSpeed, 0.65f))
                throw new IOException("Writable configuration did not recover.");
            Debug.Log("P8CONFIG lockedHome=True preserved=True retry=True");
            phase = 3;
            End(0);
        }
        catch (Exception e) { Debug.LogException(e); End(4); }
    }
}
#endif
