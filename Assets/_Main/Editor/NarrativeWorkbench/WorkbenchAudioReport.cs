using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal sealed class WorkbenchAudioReport : EditorWindow
    {
        private WorkbenchAudioAudit snapshot;
        private GoldfishAudioBank bank;
        private WorkbenchSceneWindow owner;
        private string sound, message, search = "";
        private int filter;
        private Vector2 scroll;
        private readonly string[] levels = { "全部", "错误", "风险", "延续", "引用", "提示" };

        [MenuItem("工具/金鱼综合征/核查声音")]
        private static void ShowReport() => Open(Saved);

        internal static void Open(GoldfishAudioBank bank, WorkbenchSceneWindow owner = null, string sound = null)
        {
            var window = GetWindow<WorkbenchAudioReport>();
            window.titleContent = new GUIContent("声音核查");
            window.minSize = new Vector2(510, 330);
            window.owner = owner ? owner : HasOpenInstances<WorkbenchSceneWindow>() ? GetWindow<WorkbenchSceneWindow>() : null;
            window.bank = bank;
            window.sound = sound;
            window.filter = 0;
            window.search = "";
            window.Refresh();
            window.Show();
        }

        private void Refresh()
        {
            snapshot = null;
            try
            {
                if (!bank) bank = Saved;
                var next = new WorkbenchAudioAudit(bank);
                next.Scan(owner && owner.Draft ? owner.Draft.Value : null);
                snapshot = next;
                message = $"库 {bank.revision} 版{(bank == Saved ? "" : "（含编辑中修改）")} · 入口双语路线与含声音的工作稿 · 静态快照";
                scroll = Vector2.zero;
            }
            catch (Exception error) { message = "核查未完成 · " + error.Message; }
        }

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || WorkbenchExchange.IsReceiver) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("重新核查", GUILayout.Width(88))) Refresh();
                if (sound != null && GUILayout.Button("取消条目筛选")) sound = null;
                search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            }
            GUILayout.Label(message, EditorStyles.helpBox);
            if (snapshot == null) return;
            var list = snapshot.findings.Where(f => (sound == null || f.sound == sound) &&
                (f.text + f.Location + f.route + f.sound).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            filter = GUILayout.Toolbar(filter, levels.Select((v, i) => v + " " + list.Count(f => i == 0 || f.level == v)).ToArray());
            using var area = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = area.scrollPosition;
            foreach (var f in list.Where(f => filter == 0 || f.level == levels[filter]).OrderBy(f => Array.IndexOf(levels, f.level)))
            {
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent(f.level + "  ·  " + (f.line == 0 ? "音频库" : f.Location), f.path), EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (!string.IsNullOrEmpty(f.sound) && GUILayout.Button("条目", GUILayout.Width(55))) WorkbenchAudioBankWindow.Open(f.sound);
                    if (f.line > 0 && GUILayout.Button("定位", GUILayout.Width(55)))
                    {
                        try
                        {
                            if (f.scene != null) WorkbenchSceneWindow.OpenAudioLine(f);
                            else GetWindow<NarrativeWorkbenchWindow>().SelectAudioLine(f);
                        }
                        catch (Exception e) { message = e.Message; }
                    }
                }
                GUILayout.Label(f.text, EditorStyles.wordWrappedLabel);
                if (!string.IsNullOrEmpty(f.route)) GUILayout.Label(f.route, EditorStyles.wordWrappedMiniLabel);
            }
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        internal static void OpenAudioLine(WorkbenchAudioAudit.Finding f)
        {
            var window = GetWindow<WorkbenchSceneWindow>();
            if (window.Doc.id != f.scene)
            {
                Require(!window.hasUnsavedChanges, "当前工作稿有未保存修改，请先保存再定位其他稿件。");
                window.draft.Open(Path.Combine(WorkbenchSceneDraft.Folder(), f.scene + ".json"));
                window.Reset(1);
            }
            Require(f.version.EndsWith(WorkbenchExchange.Hash(System.Text.Encoding.UTF8.GetBytes(
                JsonUtility.ToJson(window.Doc))).Substring(0, 8)), "工作稿已变化，请重新核查。");
            window.LocateSound(f.line);
        }
    }

    public sealed partial class NarrativeWorkbenchWindow
    {
        internal void SelectAudioLine(WorkbenchAudioAudit.Finding f)
        {
            Require(f.version.EndsWith(WorkbenchExchange.Hash(File.ReadAllBytes(f.path)).Substring(0, 8)), "剧本已变化，请重新核查。");
            if (!draft || draft.SourcePath != f.path) Navigate(f.path);
            if (!draft || draft.SourcePath != f.path || !LeaveProposal()) return;
            Require(!draft.Changed && draft.Current, "剧本栏有其他改动，请先保存并核对原文。");
            SelectRow(f.line - 1);
            Focus();
        }
    }
}
