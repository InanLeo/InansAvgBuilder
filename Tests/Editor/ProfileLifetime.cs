// Copy into Assets/Editor in a disposable project only. Run with -batchmode -executeMethod ProfileLifetime.Begin.
using System;
using System.IO;
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;

[InitializeOnLoad]
public static class ProfileLifetime
{
    private const string Timer = "Goldfish.ProfileLifetime.Deadline";
    private static int step, failures, checks;
    private static int Page => int.Parse(Environment.GetCommandLineArgs().Single(x => x.StartsWith("-fixturePage")).Substring(12));
    private static double next;
    private static bool Cold => Environment.GetCommandLineArgs().Contains("-verifyProfile");
    private static int Slot => (Page - 1) * 8 + 1;
    private const string First = "ProfileLifetime.menu";
    private const string Second = "ProfileLifetime.game";
    private static AudioManager audio;
    private static ConfigMenu priorConfig;
    private static CharacterManager actors;
    private static GraphicPanelManager panels;
    private static Camera camera;
    private static byte[] slotBytes;

    static ProfileLifetime()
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

        if (!Cold && (File.Exists(GalleryConfig.filePath) || File.Exists(FilePaths.gameSaves + Slot + ".vns") ||
            File.Exists(FilePaths.gameSaves + Slot + ".jpg")))
            throw new IOException("Use a disposable profile without a gallery and an empty fixture slot.");

        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 100);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok)
            failures++;
        Debug.Log($"P2d step={step} {(ok ? "PASS" : "FAIL")} {message}");
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Debug.Log($"P2d exit={code} step={step} checks={checks} failures={failures}");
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
            bool menu = step == 0 || step == 3 || step == 5 || step == 7;
            if (menu && (MainMenu.instance == null || SceneManager.GetActiveScene().name != MainMenu.MAIN_MENU_SCENE))
                return;
            if (!menu && (dialogue == null || !dialogue.prormpt.isShowing))
                return;

            if (step == 0)
                audio = AudioManager.instance;
            Check(audio != null && ReferenceEquals(audio, AudioManager.instance) && Single(audio), "one continuous audio service");
            Check(Single(ConfigMenu.instance) && Single(VNMenuManager.instance) && Single(SaveAndLoadMenu.instance),
                "one set of menu services");
            if (step != 0 && step != 2)
                Check(priorConfig == null, "previous settings panel destroyed");
            priorConfig = ConfigMenu.instance;

            if (menu)
            {
                Check(Single(MainMenu.instance) && VNManager.instance == null && VNGameSave.activeFile == null,
                    "menu has no active session");
                Check(actors == null && panels == null && camera == null, "old stage destroyed");
                if (step == 0 && !Cold)
                    SetProfile(false);
                else
                    VerifyProfile(true, true);

                if (Cold || step == 7)
                {
                    if (!Cold)
                        Check(slotBytes.SequenceEqual(File.ReadAllBytes(FilePaths.gameSaves + Slot + ".vns")), "slot unchanged");
                    Finish(failures == 0 ? 0 : 2);
                    return;
                }
                if (step == 3)
                    SelectSlot();
                else
                    MainMenu.instance.ClickStartNewGame();
            }
            else
            {
                actors = CharacterManager.instance;
                panels = GraphicPanelManager.instance;
                camera = VNManager.instance.mainCamera;
                Check(Single(actors) && Single(panels) && Single(VNManager.instance) && camera != null, "one live stage");
                Check(dialogue.conversationManager.conversationProgress == 2 &&
                    (step == 1 || step == 6 ? VNGameSave.activeFile.newGame : VNGameSave.activeFile.slotNumber == Slot &&
                    VNGameSave.activeFile.playerName == "Profile"), "opening and file identity");
                VerifyProfile(step != 1, step != 2);
                if (step == 1)
                {
                    WriteSlot(dialogue);
                    SetProfile(true);
                    SelectSlot();
                }
                else
                    VNMenuManager.instance.Home();
            }
            step++;
            next = now + 3;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Finish(4);
        }
    }

    private static bool Single<T>(T owner) where T : MonoBehaviour =>
        owner != null && UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .SequenceEqual(new[] { owner });

    private static void SetProfile(bool game)
    {
        var settings = ConfigMenu.instance;
        settings.ui.architectspeed.value = game ? 0.61f : 0.53f;
        settings.ui.autoreadSpeed.value = game ? 0.62f : 0.67f;
        settings.ui.SFXVolume.value = 0.43f;
        if (!VN_Configuration.activeConfig.skipUnreadText)
            settings.SetSkipUnread();
        string key = game ? Second : First;
        GalleryConfig.UnlockImage(key);
        GalleryConfig.UnlockImage(key);
        VerifyProfile(game, false);
    }

    private static bool Matches(VN_Configuration config, float speed, float auto) =>
        Mathf.Approximately(config.dialogueTextSpeed, speed) && Mathf.Approximately(config.dialogueAutoReadSpeed, auto) &&
        Mathf.Approximately(config.sfxVolume, 0.43f) && config.skipUnreadText;

    private static void VerifyProfile(bool game, bool persisted)
    {
        float speed = game ? 0.61f : 0.53f;
        float auto = game ? 0.62f : 0.67f;
        Check(Matches(VN_Configuration.activeConfig, speed, auto), "live preferences");
        var ui = ConfigMenu.instance.ui;
        Check(Mathf.Approximately(ui.architectspeed.value, speed) && Mathf.Approximately(ui.autoreadSpeed.value, auto)
            && Mathf.Approximately(ui.SFXVolume.value, 0.43f), "settings sliders");
        var dialogue = DialogueSystem.instance;
        if (dialogue != null)
        {
            Check(Mathf.Approximately(dialogue.conversationManager.architect.speedMultiplier, speed), "applied text speed");
            // The legacy quick-read timer uses a separate multiplier. Loading preferences must not retime it.
            Check(Mathf.Approximately(dialogue.autoReader.speed, 1f), "unchanged quick-read multiplier");
        }
        if (persisted)
            Check(Matches(FileManager.Load<VN_Configuration>(VN_Configuration.filePath, VN_Configuration.ENCRYPT),
                speed, auto), "preferences on disk");
        var keys = game ? new[] { First, Second } : new[] { First };
        Check(keys.All(GalleryConfig.ImageIsUnlocked) && GalleryConfig.activeConfig.unlockedImages.SequenceEqual(keys),
            "unique gallery entries");
        Check(FileManager.Load<GalleryConfig>(GalleryConfig.filePath, GalleryConfig.ENCRYPT).unlockedImages.SequenceEqual(keys),
            "gallery on disk");
    }

    private static void WriteSlot(DialogueSystem dialogue)
    {
        var current = dialogue.conversationManager.GetConversationQueue().First();
        var data = new VN_ConversationData { conversation = current.GetLines(), progress = current.GetProgress() };
        var file = new VNGameSave
        {
            newGame = false,
            slotNumber = Slot,
            timestamp = "ProfileLifetime",
            playerName = "Profile",
            activeState = HistoryState.Capture(),
            historyLogs = Array.Empty<HistoryState>(),
            activeConversations = new[] { JsonUtility.ToJson(data) },
            variables = Array.Empty<VN_VariableData>()
        };
        if (File.Exists(file.filePath) || File.Exists(file.screenshotPath))
            throw new IOException("Fixture slot occupied.");
        FileManager.Save(file.filePath, JsonUtility.ToJson(file), VNGameSave.ENCRYPT);
        slotBytes = File.ReadAllBytes(file.filePath);
    }

    private static void SelectSlot()
    {
        VNMenuManager.instance.OpenLoadPage();
        var menu = SaveAndLoadMenu.instance;
        menu.PopulateSaveSlotForPage(Page);
        var slot = menu.saveSlots[0];
        Check(slot.fileNumber == Slot && slot.loadButton.gameObject.activeSelf, "load button");
        slot.loadButton.onClick.Invoke();
    }
}
