using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using VISUALNOVEL;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal static class WorkbenchLocalPreview
    {
        private const string Key = "Goldfish.Director.Preview";
        private static bool entered, started, leaving;
        private static double deadline;
        internal static event Action<DialogueSystem> Observe;
        internal static event Action Closed;
        internal static bool Active => FilePaths.DirectorRoot != null;

        // A restored EditorWindow can reference this type during deserialization.
        // Never read editor session state in a static initializer.
        [InitializeOnLoadMethod]
        private static void Connect()
        {
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.delayCall += Recover;
        }

        private static void Recover()
        {
            if (!Active) return;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying)
                Cleanup();
            else if (EditorApplication.isPlaying && !leaving && VNManager.DirectorPreview == null)
                Stop();
        }

        internal static List<string> Select(WorkbenchManuscript doc, int number)
        {
            Require(doc.document == "Dialogue Files/Yuri event DEMO" && number >= 1 && number <= doc.lines.Count,
                "当前支持由侑里开场建立的中文工作稿。");
            var bytes = File.ReadAllBytes(WorkbenchWorkingCopy.PathFor(doc));
            DialogueSourceEdition.ReadAuthoring(doc.document, "zh-Hans", bytes, WorkbenchCatalog.AuthoringManifest);
            Require(WorkbenchExchange.Hash(bytes) == doc.baseline, "来源已改变，请核对原稿。");
            var rows = WorkbenchDraft.Decode(bytes, out _, out _).Replace("\r\n", "\n").Split('\n');
            var result = new List<string>();
            var catalog = new WorkbenchCatalog();
            int original = 0;
            for (int i = 0; i < doc.lines.Count; i++)
            {
                var row = doc.lines[i];
                if (row.original > 91)
                {
                    Require(i >= number, "请选择第 91 行之前的对白。");
                    break;
                }
                Require(row.original == 0 || row.original == ++original, "上文顺序已变化。");
                string raw = row.original == 0 ? "" : rows[original - 1];
                WorkbenchAudioScore.Emit(result, row, false, i + 1 < number);
                if (row.Speech)
                {
                    if (row.original > 0)
                    {
                        int a = raw.IndexOf('"'), b = raw.LastIndexOf('"');
                        Require(a >= 0 && b > a && raw.TrimEnd().EndsWith("\""), "不能将指令当作对白。");
                        new WorkbenchLocaleProtection(raw.Substring(a + 1, b - a - 1)).Validate(row.body);
                    }
                    if (i + 1 < number)
                    {
                        WorkbenchAudioScore.Emit(result, row, true, true);
                        continue;
                    }
                    var line = WorkbenchSceneImport.Speech(row, catalog, true);
                    Require(!line.Contains('\n') && !line.Contains('\r'), "不能插入多行。");
                    result.Add(line);
                }
                else
                {
                    Require(i + 1 != number, "请选择可试读的对白。");
                    Require(row.original > 0 && !WorkbenchWorkingCopy.Edited(row, raw), "请先核对新增或改动的演出。");
                    if (!(i + 1 < number && (raw.Contains('"') && DialogueParser.Parse(raw).hasDialogue ||
                        raw.Trim() == "next()" || raw.StartsWith("wait("))) && raw.Trim().Length > 0) result.Add(raw);
                }
                WorkbenchAudioScore.Emit(result, row, true, i + 1 < number);
            }
            Require(original >= doc.lines[number - 1].original && doc.lines[number - 1].Speech && result.Count > 0,
                "请选择侑里开场至原第 91 行的对白。");
            return result;
        }

        internal static void Start(List<string> lines, string mode, BankSound audition = null)
        {
            Require(!Active && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
                !EditorApplication.isUpdating && !EditorSettings.enterPlayModeOptionsEnabled &&
                !WorkbenchExchange.IsReceiver && !WorkbenchGameRoute.Busy, "请在空闲的正常编辑模式启动预览。");
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
                Require(!EditorSceneManager.GetSceneAt(i).isDirty, "请先处理场景中的未保存改动。");
            var menu = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Main Menu.unity");
            Require(menu && lines.Count > 0, "缺少启动场景或试读内容。");
            string id = Guid.NewGuid().ToString("N");
            var dir = Directory.CreateDirectory("Library/DirectorPreview");
            Require((dir.Attributes & FileAttributes.ReparsePoint) == 0 && !Directory.Exists(Path.Combine(dir.FullName, id)),
                "预览目录不可用。");
            Directory.CreateDirectory(Path.Combine(dir.FullName, id));
            SessionState.SetString(Key + ".previous", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetString(Key + ".lines", string.Join("\n", lines));
            SessionState.SetString(Key + ".mode", mode);
            SessionState.SetString(Key + ".sound", audition == null ? "" : JsonUtility.ToJson(audition));
            SessionState.SetString(Key, id);
            try
            {
                EditorSceneManager.playModeStartScene = menu;
                EditorApplication.EnterPlaymode();
                EditorApplication.delayCall += CheckLaunch;
            }
            catch { Cleanup(); throw; }
        }

        private static void CheckLaunch()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying && Active)
                Cleanup();
        }

        internal static string Mode => SessionState.GetString(Key + ".mode", "");
        private static void Changed(PlayModeStateChange state)
        {
            if (!Active) return;
            if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                leaving = true;
                AudioListener.volume = SessionState.GetFloat(Key + ".volume", 1);
            }
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            SessionState.SetFloat(Key + ".volume", AudioListener.volume);
            deadline = EditorApplication.timeSinceStartup + 60;
            entered = started = leaving = false;
            VNManager.DirectorPreview = () =>
            {
                if (!entered || started) return null;
                started = true;
                if (Mode is "score" or "bank" or "sceneAudio")
                {
                    AudioManager.instance.TryGetChannel(1)?.StopTrack(true);
                    AudioListener.volume = SessionState.GetFloat(Key + ".volume", 1);
                }
                return new Conversation(SessionState.GetString(Key + ".lines", "").Split('\n').ToList());
            };
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || leaving) return;
            try
            {
                if (!started && EditorApplication.timeSinceStartup > deadline)
                {
                    string phase = entered ? "等待游戏场景接收对白" : !MainMenu.instance ? "等待主菜单" :
                        !LocalizationSettings.InitializationOperation.IsDone ? "等待本地化" :
                        LocalizationSettings.SelectedLocale?.Identifier.Code != "zh-Hans" ? "等待中文" : "等待首帧";
                    string focus = Application.isFocused ? "有焦点" : "无焦点";
                    throw new TimeoutException($"试读启动超时 · {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} · 帧 {Time.frameCount} · {phase} · {focus}");
                }
                if (!entered)
                {
                    if (Mode != "listen") AudioListener.volume = 0;
                    if (!MainMenu.instance || !LocalizationSettings.InitializationOperation.IsDone ||
                        LocalizationSettings.SelectedLocale?.Identifier.Code != "zh-Hans" || Time.frameCount < 5) return;
                    entered = true;
                    if (Mode is "score" or "bank" or "sceneAudio") AudioManager.instance.TryGetChannel(1)?.StopTrack(true);
                    MainMenu.instance.ContinueGame();
                    return;
                }
                var game = DialogueSystem.instance;
                if (!started) return;
                if (!game || !game.isRunningConversation) { Stop(); return; }
                WorkbenchArtPreview.Tick(game);
                Observe?.Invoke(game);
            }
            catch (Exception error) { Debug.LogException(error); Stop(); }
        }

        internal static void Stop()
        {
            if (!Active || leaving) return;
            leaving = true;
            EditorApplication.ExitPlaymode();
        }

        private static void Cleanup()
        {
            EditorApplication.delayCall -= CheckLaunch;
            WorkbenchArtPreview.Clear();
            EditorApplication.update -= Tick;
            VNManager.DirectorPreview = null;
            var previous = SessionState.GetString(Key + ".previous", "");
            if (AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == "Assets/Scenes/Main Menu.unity")
                EditorSceneManager.playModeStartScene = previous == "" ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
            var path = FilePaths.DirectorRoot;
            SessionState.EraseFloat(Key + ".volume");
            foreach (var suffix in new[] { "", ".previous", ".lines", ".mode", ".sound" }) SessionState.EraseString(Key + suffix);
            try
            {
                if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                {
                    foreach (var file in new[] { "vnconfig.cfg", "gallery.vng" }) File.Delete(Path.Combine(path, file));
                    if (!Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
                }
            }
            finally { Closed?.Invoke(); }
        }

        [MenuItem("工具/金鱼综合征/结束本次试读")]
        private static void End() => Stop();
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        partial void DeliveryTools()
        {
            using (new EditorGUI.DisabledScope(!GameEligible))
                if (Bar("Game View 预览")) Act(() =>
                {
                    var shot = CurrentShot(cursor - 1);
                    if (showArt && shot?.Image && Doc.annotations.Any(n => n.Covers(Doc, Index, shot, cursor - 1)))
                        WorkbenchArtPreview.Start(Doc, Index, shot, cursor - 1, catalog, true);
                    else WorkbenchLocalPreview.Start(WorkbenchLocalPreview.Select(Doc, cursor), "draft");
                });
            PublicationTools();
        }
        partial void PublicationTools();
    }
}
