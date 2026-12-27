using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchSceneImport;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchSceneWindow : EditorWindow
    {
        private const int Block = 40;
        [SerializeField] private WorkbenchSceneDraft draft;
        [SerializeField] private string saved, before;
        [SerializeField] private bool persisted;
        private NarrativeWorkbenchWindow owner;
        private WorkbenchCatalog catalog;
        private WorkbenchManuscript Doc => draft.Value;
        private int first = 1, last = 1, cursor = 1, lead, partner = 1, page, pickPage, insertAfter;
        private bool onlyEmpty = true, read, showImport, journalStale;
        private string notice = "", pasted = "", summary = "";
        private Mode mode;
        private WorkbenchSceneImport review;
        private Vector2 rowsScroll, sideScroll, previewScroll;
        private string[] diff;
        private int diffPage;
        internal WorkbenchSceneDraft Draft => draft;

        internal static WorkbenchSceneWindow ShowScene(NarrativeWorkbenchWindow parent, int focus = 0)
        {
            Require(!WorkbenchExchange.IsReceiver && !EditorApplication.isPlayingOrWillChangePlaymode, "请从创作工程打开场景稿。");
            var window = GetWindow<WorkbenchSceneWindow>();
            window.owner = parent;
            window.catalog = parent.Script.Catalog;
            window.Show();
            if (!Application.isBatchMode)
                WorkbenchWindowPlacement.Reveal(window, parent.position, new Vector2(1080, 690));
            if (focus > 0) window.Act(() => window.LoadChapter(focus));
            return window;
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Goldfish Director · 场景稿");
            minSize = new Vector2(745, 475);
            if (!draft)
            {
                draft = CreateInstance<WorkbenchSceneDraft>();
                draft.hideFlags = HideFlags.HideAndDontSave;
                draft.Begin(new WorkbenchManuscript());
            }
            else
            {
                draft.before = before;
                draft.saved = saved;
                draft.persisted = persisted;
            }
            saveChangesMessage = "是否保存当前场景稿？仅写入本地 GoldfishDirector/Scenes。";
            Undo.undoRedoPerformed += Rebuild;
            Rebuild();
        }

        private void OnDisable()
        {
            if (draft) { before = draft.before; saved = draft.saved; persisted = draft.persisted; }
            Undo.undoRedoPerformed -= Rebuild;
            ReleaseImages();
        }
        private void OnDestroy() { if (draft) DestroyImmediate(draft); }
        private void Act(Action action)
        {
            try { action(); }
            catch (Exception e) { notice = e.Message; }
            Repaint();
        }

        internal void LoadChapter(int line)
        {
            Require(owner && owner.Script != null, "请在 Director 打开中文章节。");
            if (!CanLeave()) return;
            var scene = WorkbenchManuscript.From(owner.Script);
            draft.Begin(scene);
            Reset(line);
            notice = "已建立中文章节独立快照。章节、布局及译表原文件保留不动。";
        }

        private bool CanLeave() => !hasUnsavedChanges || EditorUtility.DisplayDialog("当前场景稿有未保存修改",
            "切换会丢失场景稿内的未保存修改和撤销记录。", "放弃并切换", "留在当前稿");
        private void Reset(int n)
        {
            showImport = false;
            review = null;
            first = last = cursor = Math.Max(1, n);
            page = (cursor - 1) / Block;
            Rebuild();
        }

        private void Rebuild()
        {
            if (!draft) return;
            draft.Refresh();
            ReleaseImages();
            diff = null;
            read = false;
            var rows = Doc.lines;
            int max = Math.Max(1, rows.Count);
            first = Mathf.Clamp(first, 1, max);
            last = Mathf.Clamp(last, first, max);
            cursor = Mathf.Clamp(cursor, 1, max);
            page = Mathf.Clamp(page, 0, (max - 1) / Block);
            hasUnsavedChanges = draft.Dirty;
            summary = $"{rows.Count} 行  ·  未分角 {rows.Count(x => x.Speech && x.actor == "")}  ·  原文待核 {rows.Count(x => x.kind == "原文")}";
            journalStale = false;
            if (Doc.document != "" && WorkbenchLocaleChapter.Scope(Doc.document) is string scope)
            {
                try
                {
                    WorkbenchLocaleJournal.Check(Doc.journal, scope);
                    if (!string.IsNullOrEmpty(Doc.pilot)) WorkbenchLocaleJournal.Check(Doc.pilot);
                }
                catch { journalStale = true; summary += "  ·  译表已变化，所有译键只供历史核对"; }
            }
            Repaint();
        }
        public override void SaveChanges()
        {
            string path = draft.Save();
            notice = "已保存 · " + Path.GetFileName(path);
            base.SaveChanges();
            Rebuild();
        }
        private void OpenLocal(GenericMenu menu)
        {
            foreach (string path in Directory.GetFiles(WorkbenchSceneDraft.Folder(), "scene.*.json").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                string label = Path.GetFileName(path);
                try
                {
                    var saved = JsonUtility.FromJson<WorkbenchManuscript>(System.Text.Encoding.UTF8.GetString(
                        WorkbenchLocaleJournal.Read(path, WorkbenchManuscript.Bytes)));
                    label = saved.title.Replace('/', '·') + "  " + saved.id.Substring(6, 8);
                }
                catch { /* Leave broken files visible and let Open report the exact failure. */ }
                menu.AddItem(new GUIContent(label), false, () => Act(() =>
                {
                    if (!CanLeave()) return;
                    draft.Open(path); Reset(1); notice = "已打开本地场景稿";
                }));
            }
            if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("尚无本地场景稿"));
            menu.ShowAsContext();
        }

        private void OnGUI()
        {
            if (!draft || WorkbenchExchange.IsReceiver || EditorApplication.isPlayingOrWillChangePlaymode) return;
            catalog ??= new WorkbenchCatalog();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (Bar("新建") && CanLeave()) { draft.Begin(new WorkbenchManuscript()); Reset(1); }
                if (Bar("从当前章建立")) Act(() => LoadChapter(1));
                if (Bar("打开")) Act(() => OpenLocal(new GenericMenu()));
                if (Bar("保存")) Act(SaveChanges);
                if (Bar("导入长稿"))
                {
                    showImport = true;
                    mode = Doc.lines.Count == 0 ? Mode.Create : Mode.Insert;
                    insertAfter = Doc.lines.Count == 0 ? 0 : cursor;
                    review = null;
                }
                if (Bar("差异")) { diff = draft.Changes().ToArray(); diffPage = 0; }
                if (Bar("撤销")) Undo.PerformUndo();
                if (Bar("重做")) Undo.PerformRedo();
                GUILayout.FlexibleSpace();
                GUILayout.Label(summary, EditorStyles.miniLabel);
            }
            if (showImport) ImportPanel();
            else if (diff != null) Changes();
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(position.width * .5f))) ListPanel();
                    using (var scroll = new EditorGUILayout.ScrollViewScope(sideScroll, false, false))
                    {
                        sideScroll = scroll.scrollPosition;
                        if (Doc.lines.Count > 0) Detail();
                        else EditorGUILayout.HelpBox("导入 TXT、剪贴板长稿或从当前中文章建立独立快照。可保留未分角行和待核原文。", MessageType.Info);
                    }
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label(new GUIContent(notice, notice), EditorStyles.helpBox);
        }

        private static bool Bar(string label) => GUILayout.Button(label, EditorStyles.toolbarButton);
        private static void Pager(ref int value, int count)
        {
            int max = Math.Max(1, (count + Block - 1) / Block);
            using var group = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button("上一组")) value--;
            value = EditorGUILayout.DelayedIntField(value + 1, GUILayout.Width(48)) - 1;
            GUILayout.Label("/ " + max);
            if (GUILayout.Button("下一组")) value++;
            value = Mathf.Clamp(value, 0, max - 1);
        }

        private void Changes()
        {
            if (GUILayout.Button($"返回场景稿 · {diff.Length} 项差异（自打开、导入前或上次保存）")) { diff = null; return; }
            Pager(ref diffPage, diff.Length);
            using var scroll = new EditorGUILayout.ScrollViewScope(previewScroll);
            previewScroll = scroll.scrollPosition;
            foreach (string text in diff.Skip(diffPage * Block).Take(Block)) GUILayout.Label(text, EditorStyles.wordWrappedLabel);
        }

        private void ImportPanel()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("返回场景稿")) { review = null; showImport = false; return; }
                if (review == null)
                {
                    mode = (Mode)GUILayout.Toolbar((int)mode, new[] { "空稿新建", "插入", "保守对照" });
                    if (mode == Mode.Insert)
                    {
                        GUILayout.Label("插入至行后（0 为文首）");
                        insertAfter = EditorGUILayout.IntField(insertAfter, GUILayout.Width(48));
                    }
                }
                else if (GUILayout.Button("重新选择来源")) review = null;
            }
            if (review == null)
            {
                void Read(string text)
                {
                    review = new WorkbenchSceneImport(draft, catalog, text, mode, insertAfter);
                    pickPage = 0;
                    notice = "先核对分组。对照不删除缺行、不重排旧稿，原文待核行不会执行。";
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("读取 TXT")) Act(() =>
                    {
                        string path = EditorUtility.OpenFilePanel("导入中文长稿", "", "txt");
                        if (path != "") Read(FileText(path));
                    });
                    if (GUILayout.Button("直接读取剪贴板")) Act(() => Read(EditorGUIUtility.systemCopyBuffer));
                    if (GUILayout.Button("核对下方文本")) Act(() => Read(pasted));
                }
                pasted = EditorGUILayout.TextArea(pasted, GUILayout.ExpandHeight(true));
                return;
            }
            var list = review.Items;
            if (review.Kind == Mode.Compare)
                EditorGUILayout.HelpBox($"有 {review.OriginalsRetained} 句原对白缺少唯一对应，完整保留原位。逐项勾选改句，未勾选不改。", MessageType.None);
            Pager(ref pickPage, list.Count);
            var batch = list.Skip(pickPage * Block).Take(Block).ToArray();
            int count = list.Count(x => x.Pick && x.Eligible);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{list.Count} 行 · 已选 {count} · 保留原稿 {list.Count(x => x.Conflict)}");
                if (GUILayout.Button("勾选本组可用行")) foreach (var x in batch.Where(x => x.Eligible)) x.Pick = true;
                if (GUILayout.Button("清空本组")) foreach (var x in batch) x.Pick = false;
                if (GUILayout.Button("确认本组")) Confirm(pickPage * Block, batch.Length);
                if (GUILayout.Button("确认全部已选")) Confirm(0, list.Count);
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(previewScroll);
            previewScroll = scroll.scrollPosition;
            int number = pickPage * Block;
            foreach (var p in batch)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                using (new EditorGUI.DisabledScope(!p.Eligible))
                    p.Pick = GUILayout.Toggle(p.Pick, $"{++number}  {p.Label}", GUILayout.Width(108));
                GUILayout.Label(p.Detail, GUILayout.Width(222));
                string old = p.Prior == null ? "" : $"原 {p.Target + 1}  {p.Prior.Render}  →  ";
                GUILayout.Label(old + p.Incoming.raw, EditorStyles.wordWrappedLabel);
            }
        }

        private void Confirm(int start, int count) => Act(() =>
        {
            int n = review.Apply(draft, start, count);
            Rebuild();
            notice = $"已确认 {n} 行，原章节未写入。";
            if (!review.Items.Any(x => x.Eligible || x.Conflict)) { review = null; showImport = false; }
        });

        private void ListPanel()
        {
            string title = EditorGUILayout.DelayedTextField(Doc.title);
            if (title != Doc.title) Act(() => { draft.Change("场景命名", v => v.title = title); Rebuild(); });
            Pager(ref page, Doc.lines.Count);
            using var scroll = new EditorGUILayout.ScrollViewScope(rowsScroll);
            rowsScroll = scroll.scrollPosition;
            for (int i = page * Block; i < Math.Min(Doc.lines.Count, (page + 1) * Block); i++)
            {
                var row = Doc.lines[i];
                var text = new GUIContent($"{i + 1,4}   {row.Label}    {(row.Speech ? row.body : row.raw)}", row.raw + "\n" + row.Review);
                if (GUILayout.Toggle(cursor == i + 1, text, "MenuItem") != (cursor == i + 1))
                {
                    if (Event.current.shift) { first = Math.Min(cursor, i + 1); last = Math.Max(cursor, i + 1); }
                    else first = last = i + 1;
                    cursor = i + 1;
                    next = null;
                    replaceAll = false;
                    read = false;
                    GUI.FocusControl(null);
                }
            }
        }

        private void Detail()
        {
            var row = Doc.lines[cursor - 1];
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("选段");
                first = Mathf.Clamp(EditorGUILayout.IntField(first, GUILayout.Width(57)), 1, Doc.lines.Count);
                GUILayout.Label("至");
                last = Mathf.Clamp(EditorGUILayout.IntField(last, GUILayout.Width(57)), first, Doc.lines.Count);
                if (GUILayout.Button("全选")) { first = 1; last = Doc.lines.Count; }
                if (GUILayout.Button("复制选段")) Act(() =>
                {
                    draft.Change("复制选段并分配新身份", v => v.lines.InsertRange(last, v.lines.GetRange(first - 1,
                        last - first + 1).Select(x => x.Duplicate()).ToList()));
                    Rebuild();
                });
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                lead = EditorGUILayout.Popup(lead, catalog.Speakers);
                partner = EditorGUILayout.Popup(partner, catalog.Speakers);
                onlyEmpty = GUILayout.Toggle(onlyEmpty, "仅未分角");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                void Set(string a, string b) => Act(() =>
                {
                    int n = Assign(draft, first, last, a, b, onlyEmpty && a != "");
                    Rebuild(); notice = $"已处理 {n} 句，注释、画面和未识别行保留。";
                });
                if (GUILayout.Button("指定首位")) Set(catalog.Speakers[lead], null);
                if (GUILayout.Button("双人轮换")) Set(catalog.Speakers[lead], catalog.Speakers[partner]);
                if (GUILayout.Button("清除分角")) Set("", null);
            }
            GUILayout.Label($"第 {cursor} 行  ·  {row.Label}  {row.Review}", EditorStyles.boldLabel);
            GUILayout.Label(row.raw, EditorStyles.wordWrappedLabel);
            if (row.Speech)
            {
                if (row.origin.Length > 0 && row.sourceVersion.Length > 0 && journalStale)
                    EditorGUILayout.HelpBox("本句仅显示快照中的译文状态。请在当前章节重新核对。", MessageType.Warning);
                string text = EditorGUILayout.DelayedTextField(row.body);
                if (text != row.body) Act(() =>
                {
                    new WorkbenchLocaleProtection(row.body).Validate(text);
                    draft.Change("修改场景对白", v => v.lines[cursor - 1].body = text); Rebuild();
                });
                EditorGUILayout.SelectableLabel(row.key, EditorStyles.miniLabel, GUILayout.Height(17));
            }
            else if (row.kind == "原文")
            {
                EditorGUILayout.HelpBox("保留原始标注，不带入游戏。核对后可填写纯对白，原文仍会保留。", MessageType.Warning);
                string body = EditorGUILayout.DelayedTextField("确认为未分角正文", "");
                if (body != "") Act(() =>
                {
                    WorkbenchManuscript.CheckBody(body);
                    draft.Change("核对原始标注为对白", v =>
                    {
                        var pick = v.lines[cursor - 1];
                        pick.body = body;
                        pick.kind = "对白";
                        pick.key = WorkbenchLocaleSet.New("gf.dlg.");
                    });
                    Rebuild();
                });
            }
            DrawSlot(row);
            if (GUILayout.Button(read ? "退出临时试读" : "选段临时旁白试读（未分角）"))
            {
                read = !read; cursor = first; page = (cursor - 1) / Block;
                row = Doc.lines[cursor - 1];
            }
            if (read)
            {
                try { GUILayout.Label(row.Speech ? Speech(row, catalog, true) : row.raw, EditorStyles.wordWrappedLabel); }
                catch (Exception e) { EditorGUILayout.HelpBox(e.Message, MessageType.Warning); }
                if (GUILayout.Button("下一行") && cursor < last) { cursor++; page = (cursor - 1) / Block; }
            }
            DrawRehearsal();
        }

        partial void DrawSlot(WorkbenchManuscript.Line row);
        partial void DrawRehearsal();
        partial void ReleaseImages();
    }
}
