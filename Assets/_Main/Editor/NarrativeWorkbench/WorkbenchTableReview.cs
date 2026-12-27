using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // The author reviews the frozen table, never a partially edited Odin buffer.
    internal sealed partial class WorkbenchTableReview : EditorWindow
    {
        private WorkbenchLocaleSet model, prior;
        [NonSerialized] private WorkbenchLocaleSet openedFrom;
        private static readonly Vector2 DesiredSize = new(820, 650);
        private string snapshot, previous, inputs, master, message;
        private WorkbenchTableRelease active;
        private Action check;
        private Action<WorkbenchLocaleSet> apply;
        private Action<int> locate;
        private Action<string> translate;
        private bool[] selected;
        private bool acknowledged, onlyPending, onlyChanged, onlyMissing;
        private string package;
        private WorkbenchReviewWindow approval;
        private int excluded;
        private Vector2 list;
        private Action queued;

        internal static void Open(Rect parent, WorkbenchLocaleSet value, string version, int omitted, string draft, Action verify,
            Action<WorkbenchLocaleSet> approve, Action<int> go, Action<string> edit = null)
        {
            verify();
            foreach (var open in Resources.FindObjectsOfTypeAll<WorkbenchTableReview>())
            {
                // A saved dock layout can bring back yesterday's empty shell.
                // Its delegates cannot be recovered across a domain reload.
                if (open.check == null || open.model == null ||
                    open.openedFrom != value && !open.approval && !open.selected.Any(item => item))
                {
                    open.Close();
                    continue;
                }
                if (open.openedFrom != value)
                    open.message = "请先处理上一份预检中已勾选的项目或未完成的核对，再切换章节。";
                WorkbenchWindowPlacement.Reveal(open, parent, DesiredSize);
                if (open.approval) open.approval.Reveal(open.position);
                return;
            }
            var original = WorkbenchLocaleJournal.Released(value.Scope, out var last);
            if (last != null) WorkbenchLocaleJournal.CheckPrevious(last, value);
            string target = null, warning = null;
            try
            {
                Require(draft != null, "请先保存可恢复的中文草稿并刷新本表。此处仍可核对译文。");
                target = WorkbenchTableTarget.Capture(value);
            }
            catch (Exception error) when (error is InvalidDataException or IOException or InvalidOperationException or UnauthorizedAccessException)
            { warning = WorkbenchReviewText.Problem(error); }
            var w = CreateInstance<WorkbenchTableReview>();
            w.openedFrom = value;
            w.titleContent = new GUIContent("Goldfish Director · 应用预检");
            w.minSize = new Vector2(580, 360);
            w.model = value.Copy();
            w.prior = last;
            w.snapshot = version;
            w.previous = original?.Id ?? WorkbenchTableRelease.Empty;
            w.active = original;
            w.excluded = omitted;
            w.inputs = target;
            w.master = draft;
            w.message = warning;
            w.check = verify;
            w.apply = approve;
            w.locate = go;
            w.translate = edit;
            w.selected = new bool[value.rows.Length];
            WorkbenchWindowPlacement.Reveal(w, parent, DesiredSize, true);
        }

        private void EditTranslation(int index)
        {
            check();
            Require(translate != null && !approval && !selected.Any(v => v) &&
                index >= 0 && index < model.rows.Length && !model.rows[index].Approved,
                "请先完成候选核对或保存已勾选的项目。");
            translate(model.rows[index].key);
            Close();
        }

        private bool Visible(int i)
        {
            var row = model.rows[i];
            if (onlyMissing && !string.IsNullOrWhiteSpace(row.English)) return false;
            return (!onlyPending || !row.Approved) && (!onlyChanged || Changed(i));
        }

        private void Confirm(bool back)
        {
            if (approval) { approval.Reveal(position); return; }
            string owner = previous;
            void Guard()
            {
                Require(this && model != null && check != null && previous == owner,
                    "候选窗口或上版记录已变化，请重新打开应用预检。");
                check();
                Require(inputs != null && !selected.Any(b => b) && acknowledged,
                    "请先保存勾选项，再确认核对范围。");
            }
            Guard();
            approval = CreateInstance<WorkbenchReviewWindow>();
            approval.Open(position, back ? "逐项核对候选回退" : "逐项核对注册候选",
                () => WorkbenchLocaleJournal.ReviewPin(model.Scope, snapshot, owner, inputs, master, back, Guard),
                () =>
                {
                    active = WorkbenchLocaleJournal.Released(model.Scope, out prior);
                    previous = active?.Id ?? WorkbenchTableRelease.Empty;
                    package = null;
                    acknowledged = false;
                    message = !back ? "已保存整章核验包并切换本机候选。尚未注册到工程。" :
                        active == null ? "已撤回首版候选。译文、审核和历史包保留。" :
                        CurrentCandidate ? "已恢复上版候选，与当前译表一致。" :
                        "已恢复上版历史候选。当前工作稿未变化，不能用历史包登记当前内容。";
                    Repaint();
                }, null);
        }

        private bool CurrentCandidate => active != null && active.Snapshot == snapshot &&
            active.Inputs == inputs && active.Draft == master;

        private void Package(bool verify)
        {
            check();
            Require(CurrentCandidate && !selected.Any(b => b), "请先固定完整章节的当前候选。");
            string path = verify ? EditorUtility.OpenFilePanel("核验本机候选包", "", "gfchapter") : null;
            if (verify && string.IsNullOrEmpty(path)) return;
            package = null;
            package = WorkbenchLocaleJournal.ChapterPackage(model.Scope, active.Id, check, path);
            message = (verify ? "核验包与本机候选逐字节一致" : "本机核验包已完整复读") +
                $" · {model.rows.Length} 项。仅供交接复核，未导入或注册资源。";
        }

        private WorkbenchLocaleSet.Row Previous(int index)
        {
            if (prior == null) return null;
            var current = model.rows[index];
            if (index < prior.rows.Length && prior.rows[index].key == current.key) return prior.rows[index];
            return prior.rows.SingleOrDefault(r => r.key == current.key);
        }

        private bool Changed(int i) => WorkbenchTableTransition.Changed(Previous(i), model.rows[i]);

        private static void Value(string label, string text) =>
            EditorGUILayout.LabelField(label + "    " + text, EditorStyles.wordWrappedLabel);

        private void OnGUI()
        {
            if (model == null || check == null)
            {
                EditorGUILayout.HelpBox("请关闭此页，再从已保存的章节表打开应用预检。", MessageType.Info);
                return;
            }
            if (Event.current.type == EventType.Layout && queued != null)
            {
                var run = queued;
                queued = null;
                try { run(); }
                catch (Exception e) when (e is not ExitGUIException)
                {
                    message = WorkbenchReviewText.Problem(e);
                    if (e is not (InvalidDataException or InvalidOperationException)) Debug.LogException(e);
                }
                if (!this) return;
            }

            int count = selected.Count(v => v);
            int missing = model.rows.Count(r => string.IsNullOrWhiteSpace(r.English));
            int pending = model.rows.Count(r => !r.Approved) - missing;
            bool same = CurrentCandidate;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label($"{model.rows.Length} 项 · 缺译 {missing} · 待核对 {pending} · 范围外 {excluded}");
                GUILayout.FlexibleSpace();
                EditorGUI.BeginChangeCheck();
                onlyMissing = GUILayout.Toggle(onlyMissing, "仅缺译", EditorStyles.toolbarButton);
                onlyPending = GUILayout.Toggle(onlyPending, "仅待办", EditorStyles.toolbarButton);
                onlyChanged = GUILayout.Toggle(onlyChanged, "仅与上版不同", EditorStyles.toolbarButton);
                if (EditorGUI.EndChangeCheck()) list = Vector2.zero;
            }
            Value(WorkbenchTableTarget.Name(model), $"草稿 {snapshot.Substring(0, 10)} · " +
                (active == null ? "无注册候选" : $"候选 {active.Id.Substring(0, 10)} · " + (same ? "当前版本" : "与当前预检不同")));
            if (active != null) EditorGUILayout.SelectableLabel(active.Id, EditorStyles.miniLabel, GUILayout.Height(18));
            Value("预检范围", "简中与英文字符串表、共享键、三个寻址分组。仅包含本表，不替换旧表、中文主稿或默认运行。");
            if (model.Chapter && excluded != 0) Value("范围外", "未纳入部分保留原状，详见章节交翻中的未纳入清单。");
            if (!model.Chapter || model.Unified) Value("英文第 82 行", model.Timing?.ToString("0.###") + (model.useWait ? " 秒 · 只保留在候选快照" : "沿用原稿"));
            if (same)
            {
                using var tools = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                using var blocked = new EditorGUI.DisabledScope(count != 0);
                if (GUILayout.Button("复核本机核验包", EditorStyles.toolbarButton)) queued = () => Package(false);
                if (GUILayout.Button("核验已有包", EditorStyles.toolbarButton)) queued = () => Package(true);
                if (package != null && GUILayout.Button("显示文件", EditorStyles.toolbarButton))
                    queued = () => EditorUtility.RevealInFinder(package);
                GUILayout.FlexibleSpace();
                GUILayout.Label("仅核对同一工程版本，不导入", EditorStyles.miniLabel);
            }
            if (message != null) EditorGUILayout.HelpBox(message, MessageType.Info);
            if (missing + pending > 0)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                GUILayout.Label("整章需全部核对。缺译和待核对项不能跳过。", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUI.DisabledScope(approval || count > 0))
                    if (translate != null && missing > 0 && GUILayout.Button("补首条缺译", GUILayout.Width(95)))
                        queued = () => EditTranslation(Array.FindIndex(model.rows, r => string.IsNullOrWhiteSpace(r.English)));
                if (GUILayout.Button("定位首个待办", GUILayout.Width(110)))
                {
                    int first = Array.FindIndex(model.rows, r => !r.Approved);
                    queued = () => { check(); locate(first); };
                }
            }
            using (var scroll = new EditorGUILayout.ScrollViewScope(list))
            {
                list = scroll.scrollPosition;
                for (int i = 0; i < model.rows.Length; i++)
                {
                    var row = model.rows[i];
                    if (!Visible(i)) continue;
                    int index = i;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(row.Approved || row.English.Length == 0))
                            selected[i] = EditorGUILayout.ToggleLeft("核对", selected[i], GUILayout.Width(56));
                        int line = model.Chapter ? row.originalLine : Links[i].line;
                        if (GUILayout.Button($"原第 {line} 行", EditorStyles.miniButton, GUILayout.Width(89)))
                            queued = () => { check(); locate(index); };
                        GUILayout.Label(new GUIContent($"{row.speaker ?? "侑里"} · {row.Status}", row.key));
                        using (new EditorGUI.DisabledScope(approval || count > 0))
                            if (translate != null && !row.Approved &&
                                GUILayout.Button(row.English.Length == 0 ? "补译此条" : "编辑此条", EditorStyles.miniButton, GUILayout.Width(80)))
                                queued = () => EditTranslation(index);
                    }
                    if (Changed(i) && Previous(i) is WorkbenchLocaleSet.Row old)
                    {
                        if (old.Chinese != row.Chinese) Value("上版中文", old.Chinese);
                        if (old.English != row.English) Value("上版英文", old.English);
                        if (old.note != row.note) Value("上版备注", old.note);
                    }
                    Value("中文", row.Chinese);
                    Value("英文", row.English == "" ? "缺译" : row.English);
                    if (row.note != "") Value("备注", row.note);
                }
            }
            acknowledged = EditorGUILayout.ToggleLeft("接下来核对整章差异（不受筛选影响）。仅切换本机候选，不写正式资源。", acknowledged);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(count == 0))
                    if (GUILayout.Button($"保存核对  {count} 项")) queued = () =>
                    {
                        check();
                        apply(WorkbenchTableRelease.Approve(model, selected));
                        Close();
                    };
                using (new EditorGUI.DisabledScope(count != 0 || inputs == null || !acknowledged))
                {
                    using (new EditorGUI.DisabledScope(same || pending + missing > 0))
                        if (GUILayout.Button("核对并生成候选…")) queued = () => Confirm(false);
                    using (new EditorGUI.DisabledScope(active == null))
                        if (GUILayout.Button("核对并回退…")) queued = () => Confirm(true);
                }
                if (GUILayout.Button("关闭", GUILayout.Width(65))) queued = Close;
            }
        }
    }
}
