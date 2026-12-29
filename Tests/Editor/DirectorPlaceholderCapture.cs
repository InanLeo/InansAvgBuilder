using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // Opt-in batch evidence only. No working manuscript is opened in a window or saved.
    [InitializeOnLoad]
    internal static class DirectorPlaceholderCapture
    {
        private const string Key = "Director.H01.Capture";
        private static Texture2D board;
        private static int frame;
        private static bool requested;

        static DirectorPlaceholderCapture()
        {
            if (!Application.isBatchMode || SessionState.GetString(Key, "") == "") return;
            WorkbenchLocalPreview.Observe += Observe;
            WorkbenchLocalPreview.Closed += () =>
            {
                string path = SessionState.GetString(Key, "");
                SessionState.EraseString(Key);
                bool ok = File.Exists(path) && new FileInfo(path).Length > 0;
                Debug.Log($"H01_CAPTURE {ok} {path}");
                EditorApplication.delayCall += () => EditorApplication.Exit(ok ? 0 : 2);
            };
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode && board) UnityEngine.Object.Destroy(board);
            };
        }

        internal static void Run()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) throw new InvalidOperationException();
            var source = File.ReadAllLines("Assets/_Main/Editor/NarrativeWorkbench/WorkbenchH01.txt")
                .Select(s => new WorkbenchShotIndex.Source(s.Split('\t'))).Single(x => x.CueId == "A03-11");
            var doc = JsonUtility.FromJson<WorkbenchManuscript>(File.ReadAllText("GoldfishDirector/Scenes/" + source.Scene + ".json"));
            doc.Validate();
            var row = doc.lines.Single(r => r.id == source.LineId);
            if (WorkbenchShotIndex.Resolve(doc.id, row) == null || row.actor != "" || row.body != row.raw)
                throw new InvalidOperationException("Unexpected source");
            string path = Path.GetFullPath("Library/DirectorH01-" + Guid.NewGuid().ToString("N") + ".png");
            SessionState.SetString(Key, path);
            SessionState.SetString(Key + ".description", source.Content);
            SessionState.SetString(Key + ".text", row.body);
            WorkbenchLocalPreview.Start(new List<string> { WorkbenchSceneImport.Speech(row, new WorkbenchCatalog(), true) }, "placeholder");
        }

        private static void Observe(DialogueSystem game)
        {
            if (WorkbenchLocalPreview.Mode != "placeholder" || FilePaths.DirectorRoot == null || Time.realtimeSinceStartup > 75)
                throw new InvalidOperationException("Capture not ready");
            var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0, true);
            if (!board)
            {
                board = WorkbenchSceneMedia.Board(new WorkbenchManuscript.Card
                    { width = 1920, height = 1080, purpose = SessionState.GetString(Key + ".description", "") }, 1920);
                layer.SetTexture(board, filePath: "Director/QA/Placeholder", immediate: true);
                frame = Time.frameCount;
                return;
            }
            if (Time.frameCount < frame + 8 || !game.prormpt.isShowing || game.conversationManager.architect.isBuilding) return;
            if (game.conversationManager.architect.currentText != SessionState.GetString(Key + ".text", "") ||
                layer.currentGraphic.renderer.material.GetTexture("_MainTex") != board)
                throw new InvalidOperationException("Capture drift");
            var path = SessionState.GetString(Key, "");
            if (!requested) { requested = true; ScreenCapture.CaptureScreenshot(path); }
            else if (File.Exists(path) && new FileInfo(path).Length > 0) WorkbenchLocalPreview.Stop();
        }
    }
}
