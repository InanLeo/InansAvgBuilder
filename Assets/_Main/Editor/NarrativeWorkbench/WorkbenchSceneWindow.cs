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
        [SerializeField] private NarrativeWorkbenchWindow owner;
        private WorkbenchCatalog catalog;
        private WorkbenchManuscript Doc => draft.Value;
        [SerializeField] private int first = 1, last = 1, cursor = 1, lead, partner = 1, page, pickPage, insertAfter;
        private bool onlyEmpty = true, showImport, journalStale;
        private string notice = "", pasted = "", summary = "";
        private Mode mode;
        private WorkbenchSceneImport review;
        private Vector2 rowsScroll, sideScroll, previewScroll;
        private string[] diff;
        private int diffPage;
        internal WorkbenchSceneDraft Draft => draft;

        internal static WorkbenchSceneWindow ShowScene(NarrativeWorkbenchWindow parent, int focus = 0)
        {
            Require(!WorkbenchExchange.IsReceiver && !EditorApplication.isPlayingOrWillChangePlaymode, "请从创作工程打开中文工作稿。");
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
            titleContent = new GUIContent("Goldfish Director · 中文工作稿");
            minSize = new Vector2(745, 380);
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
            saveChangesMessage = "是否保存当前中文工作稿？仅写入本地 GoldfishDirector/Scenes。";
            Undo.undoRedoPerformed += Rebuild;
            Rebuild();
        }

        private void OnDisable()
        {
            if (draft) { before = draft.before; saved = draft.saved; persisted = draft.persisted; }
            Undo.undoRedoPerformed -= Rebuild;
            StopReading();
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
            LoadScript(owner.Script, line);
        }

        private void LoadScript(WorkbenchScript script, int line)
        {
            string key = WorkbenchCatalog.Key(script.Draft.SourcePath);
            Require(WorkbenchLocaleChapter.Scope(key) != null, "请选择支持的中文章。");
            bool current = Doc.document == key && !string.IsNullOrEmpty(Doc.baseline);
            if (!current)
            {
                if (!CanLeave()) return;
                string found = null;
                foreach (string path in Directory.GetFiles(WorkbenchSceneDraft.Folder(), "scene.*.json"))
                {
                    var existing = JsonUtility.FromJson<WorkbenchManuscript>(System.Text.Encoding.UTF8.GetString(
                        WorkbenchLocaleJournal.Read(path, WorkbenchManuscript.Bytes)));
                    if (existing.document != key || string.IsNullOrEmpty(existing.baseline)) continue;
                    Require(found == null, "本章有多份旧稿，请从「打开」选择。");
                    found = path;
                }
                if (found != null) draft.Open(found);
                else draft.Begin(WorkbenchManuscript.From(script));
                current = found != null;
            }
            int original = script.Beats[Mathf.Clamp(line - 1, 0, script.Beats.Count - 1)].Row.sourceLine;
            int target = original > 0 ? Doc.lines.FindIndex(x => x.original == original) + 1 : line;
            Reset(target);
            notice = !current ? "已打开源章。原文件保留不动。" :
                script.Draft.Changed ? "已定位已有工作稿。剧本栏另有改动，未覆盖工作稿，请逐项核对。" : "已定位已有工作稿。";
        }

        private bool CanLeave() => !hasUnsavedChanges || EditorUtility.DisplayDialog("当前中文工作稿有未保存修改",
            "切换会丢失中文工作稿内的未保存修改和撤销记录。", "放弃并切换", "留在当前稿");
        private void Reset(int n)
        {
            artSelection = artAnchor = null;
            correcting = null;
            showImport = false;
            notice = "";
            saveError = null;
            filter = 0;
            originalMode = false;
            sideScroll = previewScroll = Vector2.zero;
            firstPendingName = "";
            next = null;
            replaceAll = false;
            review = null;
            first = last = cursor = Math.Max(1, n);
            page = (cursor - 1) / Block;
            Rebuild();
        }

        private void Rebuild()
        {
            if (!draft) return;
            draft.Refresh();
            merge = null;
            publication = null;
            ReleaseImages();
            diff = null;
            shotIndex = null;
            scoreIssue = null;
            focusedEvent = null;
            batchPlan = null;
            StopReading();
            follow = true;
            notice = "";
            revisionLabel = WorkbenchExchange.Hash(System.Text.Encoding.UTF8.GetBytes(draft.Revision)).Substring(0, 8);
            var rows = Doc.lines;
            int max = Math.Max(1, rows.Count);
            first = Mathf.Clamp(first, 1, max);
            last = Mathf.Clamp(last, first, max);
            cursor = Mathf.Clamp(cursor, 1, max);
            page = Mathf.Clamp(page, 0, (max - 1) / Block);
            hasUnsavedChanges = draft.Dirty && (draft.persisted || string.IsNullOrEmpty(Doc.baseline) || draft.Revision != draft.before);
            CountRoles();
            if (rows.Count == 0 || !Visible(rows[cursor - 1])) filter = 0;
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
            try { draft.Save(); shelf = null; saveError = null; }
            catch (Exception error)
            {
                saveError = draft.Revision;
                notice = "保存未完成 · " + error.Message;
                throw;
            }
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
                    draft.Open(path); Reset(1); notice = "已打开本地中文工作稿";
                }));
            }
            if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("尚无本地中文工作稿"));
            menu.ShowAsContext();
        }

        private string SaveStatus => saveError == draft.Revision ? "保存未完成 · 保留当前修改" :
            hasUnsavedChanges ? "工作稿 · 有未保存修改" : draft.persisted ? "工作稿 · 已保存" :
            !string.IsNullOrEmpty(Doc.baseline) ? "源章浏览 · 未修改" : "新工作稿 · 未修改";

        private void OnGUI()
        {
            if (WorkbenchLocalPreview.Active && WorkbenchLocalPreview.Mode is "score" or "sceneAudio" or "art" or "draft")
            {
                if (GUILayout.Button("停止预演并返回工作稿", GUILayout.Height(36))) WorkbenchLocalPreview.Stop();
                return;
            }
            if (!draft || WorkbenchExchange.IsReceiver || EditorApplication.isPlayingOrWillChangePlaymode) return;
            catalog ??= new WorkbenchCatalog();
            if (rawRows != null) { DrawRawRange(); return; }
            if (stageCursor >= 0) { DrawReading(true); return; }
            if (batchPlan != null) { DrawBatch(); return; }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (Bar("新建") && CanLeave()) { draft.Begin(new WorkbenchManuscript()); Reset(1); }
                if (owner && Bar("从当前章建立")) Act(() => LoadChapter(1));
                if (Bar("打开")) Act(() => OpenLocal(new GenericMenu()));
                if (Bar("保存")) Act(SaveChanges);
                if (Bar("插入一行")) Act(() => BeginInsert(true));
                if (Bar("粘贴／导入")) Act(() => BeginInsert(false));
                if (Bar("差异")) { publication = null; diff = draft.Changes().ToArray(); diffPage = 0; }
                if (Bar("撤销")) Undo.PerformUndo();
                if (Bar("重做")) Undo.PerformRedo();
                GUILayout.FlexibleSpace();
                if (position.width >= 1160) GUILayout.Label(summary, EditorStyles.miniLabel);
                if (Bar("音频库")) WorkbenchAudioBankWindow.Open();
            }
            if (!showImport && WorkingTools()) return;
            string status = $"{Doc.title}  ·  修订 {revisionLabel}  ·  {SaveStatus}";
            GUILayout.Label(new GUIContent(status + "      " + Capability(), status + "\n" + summary + "\n" + Capability()), EditorStyles.miniLabel);
            if (showImport) ImportPanel();
            else if (diff != null) Changes();
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawWorkspace();
                }
            }
            if (!string.IsNullOrEmpty(notice)) GUILayout.Label(new GUIContent(notice, notice), EditorStyles.helpBox, GUILayout.MaxHeight(38));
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
            if (GUILayout.Button($"返回中文工作稿 · {diff.Length} 项差异（自打开、导入前或上次保存）")) { diff = null; return; }
            ConfirmPublication();
            Pager(ref diffPage, diff.Length);
            using var scroll = new EditorGUILayout.ScrollViewScope(previewScroll);
            previewScroll = scroll.scrollPosition;
            foreach (string text in diff.Skip(diffPage * Block).Take(Block)) GUILayout.Label(text, EditorStyles.wordWrappedLabel);
        }

        private void ImportPanel()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("返回中文工作稿")) { correcting = null; review = null; showImport = false; return; }
                if (review == null)
                {
                    mode = (Mode)GUILayout.Toolbar((int)mode, new[] { "空稿新建", "插入", "保守对照" });
                    if (mode == Mode.Insert)
                    {
                        GUILayout.Label("插入至行后（0 为文首）");
                        insertAfter = EditorGUILayout.IntField(insertAfter, GUILayout.Width(48));
                    }
                }
                else if (GUILayout.Button("重新选择来源")) { correcting = null; review = null; }
            }
            if (review != null && correcting != null) { CorrectionPanel(); return; }
            if (review == null)
            {
                void Read(string text, string source = "文本")
                {
                    review = new WorkbenchSceneImport(draft, catalog, text, mode, insertAfter, source);
                    correcting = null;
                    rawImport = false;
                    pickPage = 0;
                    notice = "先核对分组。对照不删除缺行、不重排旧稿，原文待核行不会执行。";
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("读取 TXT")) Act(() =>
                    {
                        string path = EditorUtility.OpenFilePanel("导入中文长稿", "", "txt");
                        if (path != "") Read(FileText(path), Path.GetFileName(path));
                    });
                    if (GUILayout.Button("直接读取剪贴板")) Act(() => Read(EditorGUIUtility.systemCopyBuffer));
                    if (GUILayout.Button("核对下方文本")) Act(() => Read(pasted));
                }
                pasted = EditorGUILayout.TextArea(pasted, GUILayout.ExpandHeight(true));
                return;
            }
            var list = review.Items;
            GUILayout.Label($"目标 · {Doc.title}    " + (review.Kind == Mode.Compare ? "对照修改，保留未匹配行" :
                review.Kind == Mode.Create ? "空稿新建" : $"插入稿 {insertAfter} 行后") + "    仅写工作稿，原文件不变", EditorStyles.boldLabel);
            if (review.Kind == Mode.Compare)
                EditorGUILayout.HelpBox($"有 {review.OriginalsRetained} 句原对白缺少唯一对应，完整保留原位。逐项勾选改句，未勾选不改。", MessageType.None);
            var picked = list.Where(p => p.Pick && p.Eligible).Select(p => p.Incoming).ToList();
            var unresolved = picked.Where(r => r.kind == "原文").ToArray();
            string groups = string.Join(" · ", unresolved.GroupBy(RawPrefix).Select(g => $"{g.Key} {g.Count()}"));
            GUILayout.Label($"已选 {picked.Count} · 可试读 {picked.Count(x => x.Speech)} · 原文待核 {unresolved.Length} · 空行 {picked.Count(x => x.kind == "空行")} · 其他 {picked.Count(x => x.kind is "画面" or "注释")}   {groups}", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button(rawImport ? "返回全部行" : "查看待核原文")) { rawImport = !rawImport; previewScroll = Vector2.zero; pickPage = 0; }
            if (!rawImport) Pager(ref pickPage, list.Count);
            var batch = list.Skip(pickPage * Block).Take(Block).ToArray();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"共 {list.Count} 行 · 对照冲突 {list.Count(x => x.Conflict)}");
                using (new EditorGUI.DisabledScope(rawImport))
                {
                    if (GUILayout.Button("勾选本组可用行")) foreach (var x in batch.Where(x => x.Eligible)) x.Pick = true;
                    if (GUILayout.Button("清空本组")) foreach (var x in batch) x.Pick = false;
                    if (GUILayout.Button("确认本组")) Confirm(pickPage * Block, batch.Length);
                }
                if (GUILayout.Button($"确认已选 {picked.Count} 行")) Confirm(0, list.Count);
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(previewScroll);
            previewScroll = scroll.scrollPosition;
            int number = rawImport ? 0 : pickPage * Block;
            foreach (var p in rawImport ? list.AsEnumerable() : batch)
            {
                number++;
                if (rawImport && p.Incoming.kind != "原文") continue;
                using var row = new EditorGUILayout.HorizontalScope();
                using (new EditorGUI.DisabledScope(!p.Eligible))
                    p.Pick = GUILayout.Toggle(p.Pick, $"{number}  {p.Label}", GUILayout.Width(108));
                if (p.Eligible && (p.Incoming.Speech || p.Incoming.kind == "原文") && GUILayout.Button("修正", GUILayout.Width(48)))
                    EditProposal(p);
                GUILayout.Label(p.Detail, GUILayout.Width(158));
                string old = p.Prior == null ? "" : $"原 {p.Target + 1}  {p.Prior.Render}  →  ";
                GUILayout.Label(old + p.Incoming.raw + (p.Detail.StartsWith("手动修正") ? "  →  " + p.Incoming.Render : ""), EditorStyles.wordWrappedLabel);
            }
        }

        private void Confirm(int start, int count) => Act(() =>
        {
            var chosen = review.Items.Skip(start).Take(count).FirstOrDefault(x => x.Eligible && x.Pick);
            int n = review.Apply(draft, start, count);
            Rebuild();
            Jump(Doc.lines.FindIndex(x => x.id == (chosen.Prior ?? chosen.Incoming).id));
            notice = $"已确认 {n} 行，原章节未写入。";
            if (!review.Items.Any(x => x.Eligible || x.Conflict)) { review = null; showImport = false; }
        });

        private void ListPanel()
        {
            string title = EditorGUILayout.DelayedTextField(Doc.title);
            if (title != Doc.title) Act(() => { draft.Change("场景命名", v => v.title = title); Rebuild(); });
            DrawRows();
        }

        private void Detail()
        {
            var row = Doc.lines[cursor - 1];
            if (row.Speech)
            {
                GUILayout.Label(RoleLabel(row) + " · 中文正文", EditorStyles.boldLabel);
                GUI.SetNextControlName(row.id);
                string text = EditorGUILayout.DelayedTextField(row.body);
                if (text != row.body) Act(() =>
                {
                    WorkbenchManuscript.CheckBody(text);
                    new WorkbenchLocaleProtection(row.body).Validate(text);
                    draft.Change("修改场景对白", v => v.lines[cursor - 1].body = text);
                    Rebuild();
                });
                GUILayout.Label(row.body, EditorStyles.wordWrappedLabel);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("选段");
                first = Mathf.Clamp(EditorGUILayout.IntField(first, GUILayout.Width(57)), 1, Doc.lines.Count);
                GUILayout.Label("至");
                last = Mathf.Clamp(EditorGUILayout.IntField(last, GUILayout.Width(57)), first, Doc.lines.Count);
                if (GUILayout.Button("全选")) { first = 1; last = Doc.lines.Count; }
                if (GUILayout.Button("复制选段")) Act(() =>
                {
                    draft.Change("复制选段并分配新身份", v => v.CopyRange(first, last));
                    Rebuild();
                });
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                lead = EditorGUILayout.Popup(lead, catalog.Speakers);
                partner = EditorGUILayout.Popup(partner, catalog.Speakers);
                onlyEmpty = GUILayout.Toggle(onlyEmpty, "仅新增空角色");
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
            CastTools();
            GUILayout.Label($"{Index.Positions[cursor - 1]}  ·  {RoleLabel(row)}  {row.Review}", EditorStyles.boldLabel);
            if (row.slots.Length == 0 || (details = EditorGUILayout.Foldout(details, "原始命令（转场以当前槽为准）")))
                GUILayout.Label(row.raw, EditorStyles.wordWrappedLabel);
            if (row.Speech)
            {
                if (row.origin.Length > 0 && row.sourceVersion.Length > 0 && journalStale)
                    EditorGUILayout.HelpBox("本句仅显示快照中的译文状态。请在当前章节重新核对。", MessageType.Warning);
                EditorGUILayout.SelectableLabel(row.key, EditorStyles.miniLabel, GUILayout.Height(17));
            }
            else if (row.kind == "原文")
            {
                GUILayout.Label(row.raw, EditorStyles.wordWrappedLabel);
                EditorGUILayout.HelpBox("保留原文 · 此处不执行指令。只在核对后填写纯对白。", MessageType.Info);
                string body = EditorGUILayout.DelayedTextField("确认为旁白／内心正文", "");
                if (body != "") Act(() =>
                {
                    WorkbenchManuscript.CheckBody(body);
                    draft.Change("核对原始标注为对白", v =>
                    {
                        var pick = v.lines[cursor - 1];
                        pick.body = body;
                        pick.kind = "对白";
                        pick.narrationConfirmed = true;
                        pick.key = WorkbenchLocaleSet.New("gf.dlg.");
                    });
                    Rebuild();
                });
            }
            DrawSlot(row);
            DrawRehearsal();
        }

        partial void DrawSlot(WorkbenchManuscript.Line row);
        partial void DrawRehearsal();
        partial void ReleaseImages();
    }
}
