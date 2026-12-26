#if UNITY_EDITOR
// Reopen either the historical stale control or the four private proof fixtures.
using System;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VISUALNOVEL;

[InitializeOnLoad]
public static class SlotPreviewCold
{
    private const string Deadline = "Goldfish.SlotPreviewCold.Deadline";
    private static bool requested;
    private static int VerifiedPage => int.Parse(Environment.GetCommandLineArgs()
        .SingleOrDefault(x => x.StartsWith("-verifiedPage", StringComparison.Ordinal))?.Substring(13) ?? "0");
    private static int Page => VerifiedPage == 0 ? 9 : VerifiedPage;
    private static int First => 8 * (Page - 1) + 1;
    static SlotPreviewCold() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (Page < 5 || Page > 10 || !Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            Application.productName != "GoldfishP6aCore0444" || !SlotPreview.Enabled ||
            FilePaths.root != YuriJourney.Profile + "gameData/" ||
            Path.GetFullPath(FilePaths.gameSaves).Replace('\\', '/') != YuriJourney.Profile + "Appdata/Save Files/")
            throw new InvalidOperationException("请仅在隔离副本中运行缩略图测试。");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Deadline, (float)EditorApplication.timeSinceStartup + 80f);
        EditorApplication.EnterPlaymode();
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Deadline);
        Debug.Log("PREVIEW cold exit=" + code);
        EditorApplication.Exit(code);
    }

    private static void Tick()
    {
        float end = SessionState.GetFloat(Deadline, 0);
        if (end <= 0) return;
        if (EditorApplication.timeSinceStartup > end) { Finish(3); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < 20) return;
        try
        {
            if (!requested)
            {
                if (!MainMenu.instance || Time.realtimeSinceStartup < 2f) return;
                VNMenuManager.instance.OpenLoadPage();
                var page = SaveAndLoadMenu.instance;
                page.PopulateSaveSlotForPage(Page);
                string[] labels = { "A-new", "B-new", "C-valid", "D-interrupted" };
                for (int i = 0; i < (VerifiedPage == 0 ? 2 : labels.Length); i++)
                {
                    var s = page.saveSlots[i];
                    var record = VNGameSave.Read(s.filePath);
                    var tex = s.PreviewImage.texture;
                    bool empty = tex == page.emptyFileImage;
                    bool bound = VerifiedPage == 0
                        ? !empty && (i == 0 || (tex.width == 67 && tex.height == 39))
                        : empty == (i != 2);
                    if (s.fileNumber != First + i || record?.playerName != labels[i] ||
                        VNGameSave.activeFile != null || s.date.text != record.timestamp || !s.loadButton.gameObject.activeSelf ||
                        !s.loadButton.interactable || !bound)
                        throw new InvalidDataException("Unexpected fixture binding.");
                    Debug.Log($"PREVIEW cold slot={s.fileNumber} name={record.playerName} placeholder={empty} image={tex.width}x{tex.height} load=True");
                }
                requested = true;
                page.saveSlots[1].loadButton.onClick.Invoke();
                return;
            }
            if (SceneManager.GetActiveScene().name != "Game Scene" || !DialogueSystem.instance ||
                !DialogueSystem.instance.prormpt.isShowing) return;
            var live = VNGameSave.activeFile;
            int progress = DialogueSystem.instance.conversationManager.conversationProgress;
            bool correct = live?.slotNumber == First + 1 && live.playerName == "B-new" && progress == 2;
            Debug.Log($"PREVIEW cold loadedB={correct} progress={progress}");
            Finish(correct ? 0 : 2);
        }
        catch (Exception e) { Debug.LogException(e); Finish(4); }
    }
}
#endif
