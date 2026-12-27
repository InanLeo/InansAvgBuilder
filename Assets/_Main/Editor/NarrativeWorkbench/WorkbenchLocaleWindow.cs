using System;
using System.IO;
using System.Linq;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
#if DIRECTOR_LEGACY_LOCALE_CHECKS
    public sealed partial class NarrativeWorkbenchWindow
    {
        internal void OpenLocalization()
        {
            // Retained only for the historical two-row test fixture. The
            // chapter window owns every interactive translation and review.
            Require(Application.isBatchMode && Environment.GetCommandLineArgs().Contains("-localeCase"),
                "请使用原中文剧本的「章节交翻」。");
            var owner = draft;
            WorkbenchYuriExcerpt Capture()
            {
                Require(this && owner && draft == owner && !pending && !stale && !AdjustingPlate && script != null,
                    "请保留同一份中文草稿，先处理输入、试调或原稿冲突。");
                return WorkbenchYuriExcerpt.Capture(script);
            }
            WorkbenchLocaleWindow.Open(Capture, line => Queue(() =>
            {
                if (!owner || owner != draft || pending || stale) return;
                search = "";
                SwitchView(Screenplay);
                Go(line - 1);
                Focus();
            }));
        }
    }

    internal sealed partial class WorkbenchLocaleWindow : EditorWindow
#else
    // Keep the two Odin field definitions. The previous two-row window is
    // compiled only alongside its historical test, never for an author.
    internal static class WorkbenchLocaleWindow
#endif
    {
        [Serializable]
        internal sealed class Fields
        {
            [LabelText("英文译文"), TextArea(2, 5)] public string Text;
            [LabelText("翻译备注")] public string Note;
        }

        [Serializable]
        internal sealed class Rhythm
        {
            [LabelText("英文单独等待")] public bool Override;
            [ShowIf(nameof(Override)), LabelText("第 82 行 · 秒")] public float Seconds;
        }

#if DIRECTOR_LEGACY_LOCALE_CHECKS
        private Func<WorkbenchYuriExcerpt> capture;
        private Action<int> locate;
        private WorkbenchYuriExcerpt source;
        private WorkbenchLocaleSet saved, synced;
        private WorkbenchLocaleCsv.Review incoming;
        private string version, redo, message = "", output, englishWait;
        private bool canRevert, error, draftPreview;
        private int page;
        private Vector2 scroll;
        private Action next;
        private readonly Fields[] fields = new Fields[2];
        private readonly bool[] approved = new bool[2];
        private readonly PropertyTree[] trees = new PropertyTree[2];
        private PropertyTree timeTree;
        private Rhythm rhythm;
        private bool NeedSync => saved == null || saved.edition != source.Edition;
        private static readonly string[] Tabs = { "中文与译文", "交翻与回导", "双语预演" };

        internal static void Open(Func<WorkbenchYuriExcerpt> read, Action<int> go)
        {
            if (HasOpenInstances<WorkbenchLocaleWindow>())
            {
                var prior = GetWindow<WorkbenchLocaleWindow>();
                if (prior.hasUnsavedChanges || prior.incoming != null)
                {
                    prior.Focus();
                    prior.message = "保留了未提交的译文或回导，请先处理当前页面。";
                    return;
                }
            }
            var current = read();
            var window = GetWindow<WorkbenchLocaleWindow>();
            window.titleContent = new GUIContent("Goldfish Director · 本地化");
            window.minSize = new Vector2(530, 400);
            window.capture = read;
            window.locate = go;
            window.redo = null;
            window.next = null;
            window.source = null;
            window.Perform(() => window.Refresh(current));
            window.Show();
        }

        private void Release()
        {
            foreach (var tree in trees) tree?.Dispose();
            timeTree?.Dispose();
        }

        private void OnDisable() => Release();

        private void Refresh(WorkbenchYuriExcerpt current)
        {
            var previous = WorkbenchLocaleJournal.Current(out string id, out bool reversible);
            var proposed = WorkbenchLocaleSet.Propose(current, previous);
            Release();
            source = current;
            saved = previous;
            synced = proposed;
            draftPreview = false;
            englishWait = current.Wait(proposed.Timing);
            version = id;
            canRevert = reversible;
            incoming = null;
            page = 0;
            scroll = Vector2.zero;
            for (int i = 0; i < Links.Length; i++)
            {
                var row = synced.rows[i];
                fields[i] = new Fields { Text = row.English, Note = row.note };
                approved[i] = row.Approved;
                trees[i] = PropertyTree.Create(fields[i]);
            }
            rhythm = new Rhythm { Override = synced.useWait, Seconds = synced.waitSeconds };
            timeTree = PropertyTree.Create(rhythm);
            hasUnsavedChanges = false;
            saveChangesMessage = "当前英文输入尚未写入试点表。放弃只会丢弃本次输入。";
            message = NeedSync ? "请先核对中文投影。生成只更新本机试点，不保存中文剧本。" :
                "译文已载入。英文旧稿只供参考，正式游戏与已读不变。";
        }

        private bool Editing => synced != null && (rhythm.Override != synced.useWait ||
            rhythm.Override && rhythm.Seconds != synced.waitSeconds || Enumerable.Range(0, Links.Length).Any(i =>
                fields[i].Text != synced.rows[i].English || fields[i].Note != synced.rows[i].note ||
                approved[i] != synced.rows[i].Approved));

        private void Fresh()
        {
            Require(capture != null && source != null && capture().Edition == source.Edition,
                "中文草稿已变动，本次输入仍保留。请重新核对后再继续。");
        }

        private void ApplicationReview()
        {
            var offered = saved;
            void Guard()
            {
                Require(this && offered != null && saved == offered && incoming == null,
                    "来源窗口、批次或核对内容已变化，请重新打开预检。");
                CheckSaved();
            }
            Guard();
            WorkbenchTableReview.Open(position, offered, version, 0, source.DraftId, Guard, Commit, i => locate(Links[i].line));
        }

        private void CheckSaved()
        {
            Fresh();
            Require(!NeedSync && !Editing, "请先确认中文更新并保存英文输入。");
            WorkbenchLocaleJournal.Check(version);
        }

        private void Commit(WorkbenchLocaleSet change)
        {
            change.Match(source);
            Fresh();
            WorkbenchLocaleJournal.Save(version, change, Fresh);
            redo = null;
            Refresh(source);
            message = "已更新独立的双语试点表，保存后已回读。两个剧本原稿均未写入。";
        }

        private void SaveInput()
        {
            Require(!NeedSync && Editing && incoming == null, "请先核对中文投影或处理回导。");
            var proposal = saved.Copy();
            for (int i = 0; i < Links.Length; i++)
            {
                var entry = proposal.rows[i];
                if (fields[i].Text == entry.English && fields[i].Note == entry.note && approved[i] == entry.Approved) continue;
                source.EnglishRow(i, fields[i].Text);
                entry.Translate(fields[i].Text, fields[i].Note, approved[i]);
            }
            proposal.useWait = rhythm.Override;
            if (rhythm.Override) proposal.waitSeconds = rhythm.Seconds;
            Commit(proposal);
        }

        public override void SaveChanges()
        {
            if (Editing) Perform(SaveInput);
            if (!Editing) base.SaveChanges();
        }

        private void Perform(Action action)
        {
            try { error = false; action(); }
            catch (Exception e) when (e is not ExitGUIException)
            {
                error = true;
                message = e is InvalidDataException or InvalidOperationException ? e.Message :
                    "本地化操作未完成，请核对文件权限、表结构及版本。";
                if (e is not (InvalidDataException or InvalidOperationException)) Debug.LogException(e);
            }
            Repaint();
        }

        private void Click(string label, Action action, bool enabled = true)
        {
            using (new EditorGUI.DisabledScope(!enabled))
                if (GUILayout.Button(label)) { next = action; Repaint(); }
        }

        private static void Text(string label, string value) =>
            EditorGUILayout.LabelField(label + "    " + value, EditorStyles.wordWrappedLabel);

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout && next != null)
            {
                var action = next;
                next = null;
                GUI.FocusControl(null);
                Perform(action);
            }
            if (source == null || capture == null)
            {
                EditorGUILayout.HelpBox(error ? message : "请从中文侑里剧本重新打开本地化。", MessageType.Warning);
                return;
            }
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label("侑里 71–91   ·   简中 → 英文    " + source.Edition.Substring(0, 10), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(Editing || incoming != null))
            {
                if (GUILayout.Button("刷新中文", EditorStyles.toolbarButton)) next = () => Refresh(capture());
                using (new EditorGUI.DisabledScope(!canRevert))
                    if (GUILayout.Button("撤销整批", EditorStyles.toolbarButton)) next = () => Restore(false);
                using (new EditorGUI.DisabledScope(redo == null))
                    if (GUILayout.Button("重做整批", EditorStyles.toolbarButton)) next = () => Restore(true);
            }
            EditorGUILayout.EndHorizontal();
            using (new EditorGUI.DisabledScope(incoming != null || Editing || NeedSync))
                page = GUILayout.Toolbar(page, Tabs);
            EditorGUILayout.HelpBox(message, error ? MessageType.Warning : MessageType.Info);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (page == 0) Author();
            else if (page == 1) Exchange();
            else Preview();
            EditorGUILayout.EndScrollView();
            if (output != null)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.SelectableLabel(output, EditorStyles.textField, GUILayout.Height(19));
                if (GUILayout.Button("显示副本", GUILayout.Width(78))) EditorUtility.RevealInFinder(output);
                EditorGUILayout.EndHorizontal();
            }
            hasUnsavedChanges = Editing;
        }

        private void Restore(bool forward)
        {
            Fresh();
            Require(!Editing && incoming == null, "请先处理未提交的输入。");
            redo = WorkbenchLocaleJournal.Revert(version, forward ? redo : null, Fresh);
            Refresh(source);
            message = (forward ? "已重做整批。" : "已撤销上次整批更新。") + (NeedSync ? "中文投影与当前草稿不同，请核对。" : "");
        }

        private void Author()
        {
            Text("共享移动 · 76", source.Movement);
            Text("旧表参考", "原有对白表把两句合在同一项。下方分句来自英文剧本，不自动采用。");
            for (int i = 0; i < Links.Length; i++)
            {
                var row = synced.rows[i];
                int index = i, line = Links[i].line;
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label("第 " + line + " 行  ·  Yuri  ·  " + row.Status, EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                Click("定位中文", () => { Fresh(); locate(line); });
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.SelectableLabel(row.key, EditorStyles.miniLabel, GUILayout.Height(18));
                if (saved != null && saved.rows[i].Chinese != row.Chinese) Text("上次原文", saved.rows[i].Chinese);
                Text("当前中文", row.Chinese);
                Text("英文旧稿", source.Reference[i]);
                if (NeedSync)
                {
                    Text("保留的译文", row.English.Length == 0 ? "尚无" : row.English);
                    continue;
                }
                string before = fields[i].Text;
                trees[i].Draw(false);
                if (before != fields[i].Text) approved[i] = false;
                EditorGUILayout.BeginHorizontal();
                approved[i] = EditorGUILayout.ToggleLeft("已核对当前中文与译文", approved[i]);
                Click("引用旧稿 · 待核对", () =>
                {
                    fields[index].Text = source.Reference[index];
                    approved[index] = false;
                });
                EditorGUILayout.EndHorizontal();
            }
            if (NeedSync)
            {
                Text("变动", saved == null ? "新增 2 个标识，不导入旧表。" :
                    $"更新 {synced.rows.Where((r, i) => r.sourceVersion != saved.rows[i].sourceVersion).Count()} 句，标识不变。仅移动不会触发重译。");
                Click("确认并生成 / 更新本地化", () => Commit(synced));
                return;
            }
            Text("共享等待 · 82", source.Wait(null));
            timeTree.Draw(false);
            EditorGUILayout.BeginHorizontal();
            Click("保存译文与节奏", SaveInput, Editing);
            Click("放弃输入并重新读取", () => Refresh(capture()), Editing);
            EditorGUILayout.EndHorizontal();
        }

        private void Exchange()
        {
            if (incoming == null)
            {
                Text("表格交接", "仅修改 English 和备注。请保留全部表头并另存为UTF-8 BOM 格式的 CSV。增量表排除已核对项。");
                EditorGUILayout.BeginHorizontal();
                Click("导出全部", () => Export(false));
                Click("导出增量", () => Export(true));
                Click("应用预检", ApplicationReview);
                Click("导入翻译表…", () =>
                {
                    string path = EditorUtility.OpenFilePanel("选择英文翻译表", "", "csv");
                    if (string.IsNullOrEmpty(path)) return;
                    CheckSaved();
                    incoming = WorkbenchLocaleJournal.Review(path, source, saved);
                    message = "仅勾选要采用的条目。原文变动或同时修改默认保留当前译文，采用后仍待核对。";
                    scroll = Vector2.zero;
                });
                EditorGUILayout.EndHorizontal();
                return;
            }
            foreach (var item in incoming.Rows)
            {
                string location = item.Index < 0 ? "未识别" : $"第 {Links[item.Index].line} 行";
                Text(location, item.Key);
                if (item.Original != null)
                {
                    Text("交翻中文", item.Original);
                    Text("当前中文", item.Current);
                    Text("交翻英文", item.Prior);
                    Text("当前英文", item.Local);
                    if (item.Note != item.LocalNote || item.Note != item.PriorNote)
                        Text("备注 · 交翻 / 当前 / 回传", $"{item.PriorNote} / {item.LocalNote} / {item.Note}");
                }
                Text("回传英文", item.Returned);
                using (new EditorGUI.DisabledScope(!item.Valid))
                    item.Selected = EditorGUILayout.ToggleLeft("采用回传  ·  " + item.Reason, item.Selected);
            }
            EditorGUILayout.BeginHorizontal();
            Click("导入勾选项", () => { CheckSaved(); Commit(incoming.Merge()); }, incoming.Rows.Any(r => r.Selected));
            Click("取消并保留当前", () => { incoming = null; message = "已取消，译文未改变。"; });
            EditorGUILayout.EndHorizontal();
        }

        private void Export(bool incremental)
        {
            CheckSaved();
            output = WorkbenchLocaleJournal.Export(version, saved, incremental);
            message = "已导出 UTF-8 BOM 交翻表。本机留有独立核对依据。";
        }

        private void Preview()
        {
            Text("静态预演", "显示本次候选的正文与共享演出。静态预演不代表实机结果或发布许可。");
            for (int i = 0; i < Links.Length; i++)
            {
                if (i == 1)
                {
                    Text("76  ·  两种语言", source.Movement);
                    Text("82  ·  中文 / 英文", source.Wait(null) + "   /   " + englishWait);
                }
                Text($"{Links[i].line}  ·  中文", saved.rows[i].Chinese);
                Text("英文 · " + saved.rows[i].Status, saved.rows[i].English);
            }
            bool pending = saved.rows.Any(r => !r.Approved);
            if (pending) draftPreview = EditorGUILayout.ToggleLeft("创作试读 · 明确保留未核对译文，不作为验收", draftPreview);
            Click("生成英文候选副本", () =>
            {
                CheckSaved();
                output = WorkbenchLocaleJournal.Candidate(version, source.Candidate(saved, draftPreview), pending);
                message = "已生成独立英文候选。当前游戏仍使用原有资源。";
            }, (!pending || draftPreview) && saved.rows.All(r => r.English.Length > 0));
        }
#endif
    }
}
