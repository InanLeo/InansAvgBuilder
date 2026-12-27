using System;
using System.IO;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow
    {
        internal void OpenChapterTranslation()
        {
            var owner = draft;
            WorkbenchLocaleChapter Read()
            {
                Require(this && owner && draft == owner && !pending && !stale && !AdjustingPlate && script != null,
                    "请保留同一份原稿，先处理草稿输入、试调或来源冲突。");
                return WorkbenchLocaleChapter.Capture(script);
            }

            WorkbenchYuriExcerpt ReadCarrier()
            {
                Require(this && owner && draft == owner && !pending && !stale && !AdjustingPlate && script != null,
                    "中文草稿已切换，请重新打开章节。");
                return WorkbenchYuriExcerpt.Capture(script);
            }

            WorkbenchChapterWindow.Open(Read, selected + 1, line => Queue(() =>
            {
                if (!owner || draft != owner || pending || stale) return;
                search = "";
                SwitchView(Screenplay);
                Go(line - 1);
                Focus();
            }), ReadCarrier, position);
        }
    }

    // One Odin edit buffer for the selected translation. The list never
    // reconstructs source rows or allocates a property tree per line.
    internal sealed partial class WorkbenchChapterWindow : EditorWindow
    {
        private Func<WorkbenchLocaleChapter> capture;
        private Action<int> locate;
        private WorkbenchLocaleChapter source;
        private WorkbenchLocaleSet saved, proposed;
        private WorkbenchLocaleCsv.Review review;
        private int existingFilter;
        private static readonly string[] ExistingFilters = { "全部", "可补入", "已有译文", "中文未配对", "多段或标记", "中文未纳入", "英文独立保留" };
        private WorkbenchLocaleWindow.Fields input;
        private PropertyTree tree;
        private bool ack, reversible, error, exclusions;
        private string version, redo, message = "", output, search = "";
        private int selected, returned, filter;
        private Vector2 list, detail;
        private Action queued;
        private static readonly string[] Filters = { "全部", "待核对", "本次中文变动", "选择与输入", "带标记", "缺译", "有译文待核对" };
        private Func<WorkbenchYuriExcerpt> captureCarrier;
        private WorkbenchYuriExcerpt carrier;
        private WorkbenchLocaleSet.Row[] before;
        private WorkbenchLocaleWindow.Rhythm rhythm;
        private PropertyTree rhythmTree;
        private bool preview, unreviewedCopy;
        private string trialIssue;
        private bool Join => source.NeedsUnion(saved);
        private bool Sync => saved == null || saved.edition != source.Version || Join;
        private bool TimingChanged => preview && carrier != null && rhythm != null &&
            (rhythm.Override != proposed.useWait || rhythm.Override && rhythm.Seconds != proposed.waitSeconds);
        private WorkbenchLocaleSet.Row Entry => proposed.rows[selected];
        private bool Editing => source != null && input != null &&
            (Entry.English != input.Text || Entry.note != input.Note || Entry.Approved != ack || TimingChanged);

        internal static void Open(Func<WorkbenchLocaleChapter> read, int line, Action<int> go,
            Func<WorkbenchYuriExcerpt> readCarrier = null, Rect parent = default)
        {
            var window = GetWindow<WorkbenchChapterWindow>();
            var size = new Vector2(1050, 800);
            window.titleContent = new GUIContent("Goldfish Director · 章节交翻");
            window.minSize = new Vector2(690, 420);
            if (window.Editing || window.review != null)
            {
                WorkbenchWindowPlacement.Reveal(window, parent, size);
                window.message = "保留了上一章输入。请先保存、放弃输入或退出回导核对。";
                return;
            }
            window.capture = read;
            window.captureCarrier = readCarrier;
            window.preview = false;
            window.locate = go;
            window.queued = null;
            window.source = null;
            window.redo = null;
            window.list = Vector2.zero;
            window.Run(() => window.Refresh(line));
            window.Show();
            WorkbenchWindowPlacement.Reveal(window, parent, size);
        }

        private void OnDisable()
        {
            tree?.Dispose();
            rhythmTree?.Dispose();
        }

        private void Run(Action action)
        {
            try { error = false; action(); }
            catch (Exception e) when (e is not ExitGUIException)
            {
                error = true;
                message = e is InvalidDataException or InvalidOperationException ? e.Message :
                    "未能完成章节交翻，请核对文件权限、表项及导入版本。";
                if (e is not (InvalidDataException or InvalidOperationException)) Debug.LogException(e);
            }
            Repaint();
        }

        private void Select(int index)
        {
            selected = index;
            tree?.Dispose();
            input = new WorkbenchLocaleWindow.Fields { Text = Entry.English, Note = Entry.note };
            tree = PropertyTree.Create(input);
            ack = Entry.Approved;
            ProjectSelection();
            detail = Vector2.zero;
            hasUnsavedChanges = false;
        }

        private void Refresh(int line)
        {
            var current = capture();
            var old = WorkbenchLocaleJournal.Current(out var id, out bool undo, current.Store);
            WorkbenchLocaleSet pilot = null;
            string pilotId = "";
            if (current.NeedsUnion(old)) pilot = WorkbenchLocaleJournal.Current(out pilotId, out _);
            var model = current.Propose(old, pilot, pilotId);
            var existing = (old?.rows ?? Array.Empty<WorkbenchLocaleSet.Row>())
                .Concat(pilot?.rows ?? Array.Empty<WorkbenchLocaleSet.Row>()).ToDictionary(row => row.key);
            before = model.rows.Select(row => existing.TryGetValue(row.key, out var prior) ? prior : null).ToArray();
            preview = false;
            carrier = null;
            rhythmTree?.Dispose();
            rhythmTree = null;
            rhythm = null;
            source = current;
            version = id;
            saved = old;
            reversible = undo;
            proposed = model;
            review = null;
            exclusions = false;
            search = "";
            output = null;
            filter = 0;
            Select(Math.Max(0, source.Items.FindIndex(i => i.Line == line)));
            list = new Vector2(0, Mathf.Max(0, selected - 3) * 22);
            saveChangesMessage = "本条译文尚未写入章节表。放弃仅丢弃输入。";
            int changed = proposed.rows.Where((r, i) => before[i] == null || r.sourceVersion != before[i].sourceVersion).Count();
            int created = before.Count(r => r == null);
            message = Join && existing.Count > 0 ?
                $"合并预览 · 保留 {existing.Count} 个标识和审核依据，新建 {created} 个。试点 {pilot?.rows.Length ?? 0} 项，原文变动 {changed - created} 项。旧表只读保留。" :
                saved == null ? $"将分配 {created} 个新标识。英文初始为空，不自动对齐旧稿。" :
                Sync ? $"本次更新 {changed} 条原文。标识与译文保留，旧译需核对。" :
                "章节表已读取。双语预演仅核对所选范围，应用预检核对整张表。";
        }

        private void ConfirmSource()
        {
            Require(!Editing && Sync && review == null, "请先确认中文来源。");
            if (Join && before.Any(r => r != null) && !EditorUtility.DisplayDialog("确认合并章节身份",
                $"将已有 {before.Count(r => r != null)} 项并入 {proposed.rows.Length} 项章节表。保留旧快照、键、编号、备注及审核依据。\n" +
                "合并后从章节表继续交翻。撤销整批只能回退合并后的编辑。不会迁移旧试演回执或注册许可。",
                "确认合并", "取消")) return;
            Commit(proposed);
        }

        private void Fresh()
        {
            var live = capture();
            Require(live.Document == source.Document && live.Version == source.Version && live.DraftId == source.DraftId &&
                live.Items.Select(i => (i.Origin, i.Speaker, i.Text, i.Line))
                    .SequenceEqual(source.Items.Select(i => (i.Origin, i.Speaker, i.Text, i.Line))),
                "草稿、角色或分支已变化，输入已保留。请重新读取后核对。");
        }

        private void ApplicationReview()
        {
            var offered = saved;
            void Guard()
            {
                Require(this && offered != null && saved == offered && review == null,
                    "来源窗口、批次或核对内容已变化，请重新打开预检。");
                CheckSaved();
            }
            Guard();
            WorkbenchTableReview.Open(position, offered, version, source.Excluded.Count, source.DraftId, Guard, Commit,
                i => locate(source.Items[i].Line), EditReviewedKey);
        }

        private void EditReviewedKey(string key)
        {
            CheckSaved();
            int index = Array.FindIndex(proposed.rows, row => row.key == key);
            Require(index >= 0 && proposed.rows.Count(r => r.key == key) == 1 &&
                saved.rows[index].key == key && !saved.rows[index].Approved,
                "译文条目已变化，请重新打开预检。");
            preview = exclusions = false;
            filter = 0;
            search = key;
            list = Vector2.zero;
            Select(index);
            message = $"已按键定位第 {source.Items[index].Line} 行 · {Entry.Status}。保存本条后清除搜索可查看整章。";
            Focus();
            Repaint();
        }

        private void CheckSaved()
        {
            Require(!Editing && !Sync, "请先保存本条译文或核对中文来源。");
            Fresh();
            WorkbenchLocaleJournal.Check(version, source.Store);
        }

        private void Commit(WorkbenchLocaleSet change) => Commit(change, null);

        private void Commit(WorkbenchLocaleSet change, Action verifyOriginal)
        {
            source.ValidateTable(change);
            Fresh();
            WorkbenchLocaleJournal.Save(version, change, () =>
            {
                Fresh();
                verifyOriginal?.Invoke();
            });
            redo = null;
            Refresh(source.Items[selected].Line);
            message = "章节表已保存并回读。可撤销本批，原稿与现有英文文件保持不变。";
        }

        private void SaveEntry()
        {
            Require(Editing && !Sync && review == null, "没有可以保存的译文输入。");
            var row = proposed.Copy();
            if (TimingChanged)
            {
                row.useWait = rhythm.Override;
                if (row.useWait) row.waitSeconds = rhythm.Seconds;
                carrier.Wait(row.Timing);
                Commit(row);
                OpenPreview();
                return;
            }
            source.ValidateTranslation(selected, input.Text);
            row.rows[selected].Translate(input.Text, input.Note, ack);
            Commit(row);
        }

        public override void SaveChanges()
        {
            if (Editing) Run(SaveEntry);
            if (!Editing) base.SaveChanges();
        }

        private void Restore(bool forward)
        {
            Require(!Editing && review == null, "请先结束当前核对。");
            Fresh();
            redo = WorkbenchLocaleJournal.Revert(version, forward ? redo : null, Fresh, source.Store);
            Refresh(source.Items[selected].Line);
            message = (forward ? "已重做整批。" : "已撤销整批。") + (Sync ? "请核对当前草稿与上次原文。" : "");
        }

        private void Export(bool incremental)
        {
            CheckSaved();
            output = WorkbenchLocaleJournal.Export(version, saved, incremental);
            message = "已导出 UTF-8 BOM 表格。请仅改 English 和备注，另存同格式副本。";
        }

        private void Import()
        {
            string path = EditorUtility.OpenFilePanel("选择译者回传的英文表格", "", "csv");
            if (string.IsNullOrEmpty(path)) return;
            CheckSaved();
            review = WorkbenchLocaleJournal.Review(path, source, saved);
            returned = Math.Max(0, review.Rows.FindIndex(i => i.Conflict || !i.Valid));
            message = "默认仅采用无冲突改动。请核对所有勾选项。导入后仍需人工核对。";
            list = new Vector2(0, Mathf.Max(0, returned - 3) * 22);
            detail = Vector2.zero;
        }

        private const int PageSize = 8;
        private int groupPage, groupFilter;
        private WorkbenchLocaleCsv.Association expanded;
        private static readonly string[] GroupFilters = { "可核对", "全部对照", "仅看已选" };

        private void CompareGroups()
        {
            CheckSaved();
            Require(review?.FromEnglish == true && review.Groups == null, "请先打开已有英文核对。");
            using var fields = new WorkbenchChapterFields(saved);
            var found = fields.Existing(source, true);
            CheckSaved();
            review = found;
            groupPage = 0;
            groupFilter = found.Groups.Any(CanChoose) ? 0 : 1;
            expanded = null;
            list = Vector2.zero;
            message = $"未确认建议 · {found.Groups.Count(r => r.Eligible)} 条可逐条核对，初始均未选。仅补入空译文，" +
                "不改变目标、已读标识或试演资格。重复句及数字、语气或演出有差异的建议须逐条勾选。分段、标记和已有译文见全部对照。";
        }

        private static bool CanChoose(WorkbenchLocaleCsv.Association r) => r.Block == null && r.Choices.Count > 0;

        private void DrawGroups()
        {
            var entries = review.Groups;
            int count = entries.Count(r => r.Selected);
            var visible = review.Confirming || groupFilter == 2 ? entries.Where(r => r.Selected).ToArray() :
                groupFilter == 0 ? entries.Where(CanChoose).ToArray() : entries;
            int pages = Mathf.Max(1, (visible.Length + PageSize - 1) / PageSize);
            groupPage = Mathf.Clamp(groupPage, 0, pages - 1);
            var page = review.Confirming ? visible : visible.Skip(groupPage * PageSize).Take(PageSize).ToArray();
            void GoPage(int index)
            {
                groupPage = index;
                expanded = null;
                list = Vector2.zero;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (review.Confirming)
                {
                    Click("返回修改", () => { review.ResumeSelection(); GoPage(groupPage); message = "未确认建议 · 请核对全部勾选项，改配后须重新勾选。"; });
                    Click($"确认补入 {count} 条 · 待核对", AcceptReview, count > 0);
                }
                else
                {
                    int pick = EditorGUILayout.Popup(groupFilter, GroupFilters, GUILayout.Width(110));
                    if (pick != groupFilter) queued = () => { groupFilter = pick; GoPage(0); };
                    Click("上一组", () => GoPage(groupPage - 1), groupPage > 0);
                    GUILayout.Label($"{groupPage + 1}/{pages}", GUILayout.Width(55));
                    Click("下一组", () => GoPage(groupPage + 1), groupPage + 1 < pages);
                    Click($"复核已选 {count} 条", () =>
                    {
                        CheckSaved();
                        review.PreviewSelection();
                        list = Vector2.zero;
                        expanded = null;
                        message = "以下是本批全部勾选的原稿和英文。确认只补入对白正文，不采纳指令，不批准译文。";
                    }, count > 0);
                }
                Click("取消引用", CancelReview);
            }
            if (!review.Confirming)
            {
                using var nav = new EditorGUILayout.HorizontalScope();
                Click("勾选本组同序同语气项", () => review.SelectGroup(page),
                    page.Any(r => r.Eligible && r.GroupSafe && r.English == r.Suggested && !r.Selected));
                Click("取消本组勾选", () => { foreach (var row in page) row.Selected = false; }, page.Any(r => r.Selected));
                GUILayout.FlexibleSpace();
                GUILayout.Label($"当前分类 {visible.Length} · 跨组已选 {count}");
            }
            EditorGUILayout.HelpBox(message, error ? MessageType.Warning : MessageType.Info);
            using var area = new EditorGUILayout.ScrollViewScope(list);
            list = area.scrollPosition;
            if (page.Length == 0) Text("当前分类", "暂无条目，请切换分类。");
            foreach (var item in page) DrawAssociation(item);
        }

        private void DrawAssociation(WorkbenchLocaleCsv.Association item)
        {
            var zh = item.Chinese;
            var en = item.English;
            bool changed = en != item.Suggested;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (!review.Confirming)
                {
                    using var disabled = new EditorGUI.DisabledScope(!item.Eligible);
                    bool take = GUILayout.Toggle(item.Selected, "采用", GUILayout.Width(55));
                    if (take != item.Selected) queued = () => item.Selected = take;
                }
                GUILayout.Label($"中 {zh.Line}  →  英 {en?.Line.ToString() ?? "未选"}    {zh.Speaker}");
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(expanded == item ? "收起" : review.Confirming ? "查看演出与来源" : "演出与改配",
                    EditorStyles.toolbarButton)) queued = () => expanded = expanded == item ? null : item;
            }
            Text("中文", zh.Raw);
            Text("英文", en?.Raw ?? "无同序建议。可以按说话人改配。");
            if (item.Local != "") Text("保留译文", item.Local);
            string status = item.Block ?? en?.Block ?? (review.Confirming ? "补入空译文" :
                changed ? "手动改配 · 未确认" : item.GroupSafe && item.Eligible ? "未确认建议" : "逐条核对");
            Text(status, review.Confirming ? "保留原指令和语言节奏" : changed ? "请对照原稿和上下文后重新勾选。" : item.Reason);
            if (expanded != item) return;
            if (!review.Confirming && CanChoose(item))
            {
                using var row = new EditorGUILayout.HorizontalScope();
                int choice = -1;
                string[] labels = new string[item.Choices.Count + 1];
                labels[0] = item.Suggested == null ? "取消改配" : $"原建议 · 英 {item.Suggested.Line}";
                for (int i = 0; i < item.Choices.Count; i++)
                {
                    var option = item.Choices[i];
                    if (option == en && changed) choice = i;
                    labels[i + 1] = $"英 {option.Line}  {option.Body.Substring(0, Math.Min(54, option.Body.Length))}";
                }
                GUILayout.Label("改配同一说话人", GUILayout.Width(102));
                int pick = EditorGUILayout.Popup(choice + 1, labels);
                if (pick != choice + 1) queued = () => item.Choose(pick == 0 ? item.Suggested : item.Choices[pick - 1]);
            }
            Text("章节键", item.Key);
            Text("中文来源", item.Origin);
            Text("英文来源", en?.Unit ?? "无唯一单段标识");
            Text("中文演出与相邻对白", "\n" + zh.Context);
            if (en != null) Text("英文演出与相邻对白", "\n" + en.Context);
            Click($"定位中文第 {zh.Line} 行", () => { Fresh(); locate(zh.Line); });
        }

        private void InspectEnglish()
        {
            CheckSaved();
            Require(review == null && !preview && !exclusions, "请先返回章节条目。");
            using var bindings = new WorkbenchChapterFields(saved);
            var incoming = bindings.Existing(source);
            CheckSaved();
            existingFilter = returned = 0;
            list = detail = Vector2.zero;
            output = null;
            review = incoming;
            int Count(WorkbenchLocaleCsv.Origin kind) => incoming.Rows.Count(r => r.Kind == kind);
            int matched = Count(WorkbenchLocaleCsv.Origin.Empty) + Count(WorkbenchLocaleCsv.Origin.Retained);
            message = $"可补入 {Count(WorkbenchLocaleCsv.Origin.Empty)} · 已有译文 {Count(WorkbenchLocaleCsv.Origin.Retained)} · " +
                $"中文未配对 {Count(WorkbenchLocaleCsv.Origin.Unbound)} · 多段或标记 {Count(WorkbenchLocaleCsv.Origin.Protected)} · " +
                $"中文未纳入 {Count(WorkbenchLocaleCsv.Origin.Excluded)} · 英文独立保留 {Count(WorkbenchLocaleCsv.Origin.EnglishOnly)}\n" +
                (matched == 0 ? "未找到可安全引用的双语正文。可直接对照两份原稿。" :
                    "只补入勾选的空译文，全部标为待核对。保留原文、演出指令和各语言节奏。") +
                " 切换到分组核对只查看未配对建议，不会同时采用本页项目。";
        }

        private void AcceptReview()
        {
            CheckSaved();
            var batch = review;
            Require(batch != null, "请先核对本批条目。");
            int count = batch.Groups?.Count(r => r.Selected) ?? batch.Rows.Count(r => r.Selected);
            Commit(batch.Merge(), batch.VerifyOriginal);
            if (batch.FromEnglish) message = $"已补入 {count} 条旧英文正文 · 待核对。其他条目不变，可撤销整批。";
        }

        private void CancelReview()
        {
            message = review.FromEnglish ? "已取消引用，原稿和章节表均未改变。" : "已取消回导。";
            review = null;
            expanded = null;
            list = detail = Vector2.zero;
        }

        private void Click(string text, Action action, bool enabled = true)
        {
            using (new EditorGUI.DisabledScope(!enabled))
                if (GUILayout.Button(text)) { queued = action; Repaint(); }
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout && queued != null)
            {
                var operation = queued;
                queued = null;
                GUI.FocusControl(null);
                Run(operation);
            }
            if (source == null || capture == null)
            {
                EditorGUILayout.HelpBox(error ? message : "请从当前剧本重新打开章节交翻。", MessageType.Warning);
                return;
            }
            bool idle = !Editing && review == null;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label($"{Path.GetFileName(source.Document)}    {source.Items.Count} 项    缺译 {proposed.rows.Count(r => r.English.Length == 0)}    有译待核 {proposed.rows.Count(r => !r.Approved && r.English.Length != 0)}");
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!idle))
                {
                    if (GUILayout.Button("刷新原稿", EditorStyles.toolbarButton)) queued = () => Refresh(source.Items[selected].Line);
                    using (new EditorGUI.DisabledScope(!reversible))
                        if (GUILayout.Button("撤销整批", EditorStyles.toolbarButton)) queued = () => Restore(false);
                    using (new EditorGUI.DisabledScope(redo == null))
                        if (GUILayout.Button("重做整批", EditorStyles.toolbarButton)) queued = () => Restore(true);
                }
            }
            if (review?.Groups != null) { DrawGroups(); return; }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (review != null)
                {
                    int count = review.Rows.Count(r => r.Selected);
                    if (review.FromEnglish)
                    {
                        Click("分组核对未配对…", CompareGroups);
                        int next = EditorGUILayout.Popup(existingFilter, ExistingFilters, GUILayout.Width(126));
                        if (next != existingFilter)
                        {
                            existingFilter = next;
                            returned = review.Rows.FindIndex(MatchesReview);
                            list = detail = Vector2.zero;
                        }
                    }
                    int total = review.FromEnglish ? review.Rows.Count(r => r.Valid) : review.Rows.Count;
                    Click($"采用勾选项  {count}/{total}", AcceptReview, count > 0);
                    Click(review.FromEnglish ? "取消引用" : "取消回导", CancelReview);
                }
                else
                {
                    if (preview) Click("返回编辑", () => { preview = false; detail = Vector2.zero; }, idle);
                    else Click(exclusions ? "返回条目" : $"未纳入  {source.Excluded.Count}", () =>
                    {
                        exclusions = !exclusions;
                        list = Vector2.zero;
                    }, idle && source.Excluded.Count != 0);
                    if (Sync) Click(Join && before.Any(r => r != null) ? "核对并合并旧表" :
                        saved == null ? "确认并生成章节表" : "确认更新中文投影", ConfirmSource);
                    else if (preview) Click("应用预检", ApplicationReview, idle);
                    else
                    {
                        Click("导出全部", () => Export(false), idle);
                        Click("导出增量", () => Export(true), idle);
                        Click("回导核对…", Import, idle);
                        if (source.Document != WorkbenchBranchReview.Resource)
                            Click("引用已有英文…", InspectEnglish, idle && !exclusions);
                        Click("双语预演", OpenPreview, idle);
                        Click("应用预检", ApplicationReview, idle);
                    }
                }
            }
            EditorGUILayout.HelpBox(message, error ? MessageType.Warning : MessageType.Info);
            if (source.Document == WorkbenchBranchReview.Resource)
                EditorGUILayout.LabelField("单语逻辑样本 · 原稿登记为简中，正文含英语。仅核对字段，不推断跨语言跳转。", EditorStyles.miniLabel);
            if (exclusions && review == null) DrawExclusions();
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Clamp(position.width * .44f, 295, 530))))
                        DrawList();
                    using (var area = new EditorGUILayout.ScrollViewScope(detail))
                    {
                        detail = area.scrollPosition;
                        if (review != null) DrawReturned();
                        else if (preview) DrawPreview();
                        else DrawEntry();
                    }
                }
            }
            if (output != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.SelectableLabel(output, EditorStyles.textField, GUILayout.Height(19));
                    if (GUILayout.Button("显示副本", GUILayout.Width(80))) EditorUtility.RevealInFinder(output);
                }
            }
            hasUnsavedChanges = Editing;
        }

        private void DrawExclusions()
        {
            using var area = new EditorGUILayout.ScrollViewScope(list);
            list = area.scrollPosition;
            foreach (var item in source.Excluded)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button($"{item.line}  ·  定位", GUILayout.Width(95))) queued = () => { Fresh(); locate(item.line); };
                Text("", item.reason);
            }
        }

        private bool MatchesReview(WorkbenchLocaleCsv.Incoming row) =>
            !review.FromEnglish || existingFilter == 0 || (int)row.Kind == existingFilter;

        private void DrawList()
        {
            if (review == null)
            {
                using var toolbar = new EditorGUILayout.HorizontalScope();
                EditorGUI.BeginChangeCheck();
                search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
                filter = EditorGUILayout.Popup(filter, Filters, GUILayout.Width(105));
                if (EditorGUI.EndChangeCheck()) list = Vector2.zero;
            }
            using var area = new EditorGUILayout.ScrollViewScope(list);
            list = area.scrollPosition;
            for (int i = 0; i < (review == null ? source.Items.Count : review.Rows.Count); i++)
            {
                int index = i;
                if (review != null)
                {
                    var row = review.Rows[i];
                    if (!MatchesReview(row)) continue;
                    using var action = new EditorGUILayout.HorizontalScope();
                    using (new EditorGUI.DisabledScope(!row.Valid))
                        row.Selected = GUILayout.Toggle(row.Selected, GUIContent.none, GUILayout.Width(19));
                    string title = row.Index >= 0 ? source.Items[row.Index].Line.ToString() : "未知";
                    if (review.FromEnglish)
                        title = (row.SourceLine > 0 ? "中 " + row.SourceLine : "") +
                            (row.EnglishLine > 0 ? (row.SourceLine > 0 ? " → " : "") + "英 " + row.EnglishLine : "");
                    if (ListButton(i == returned, title + "  " + row.Reason)) queued = () =>
                    {
                        returned = index;
                        detail = Vector2.zero;
                    };
                    continue;
                }
                var r = proposed.rows[i];
                var item = source.Items[i];
                if (filter == 5 && r.English.Length != 0 || filter == 6 && (r.English.Length == 0 || r.Approved) ||
                    filter == 1 && r.Approved || filter == 2 && r.sourceVersion == before[i]?.sourceVersion ||
                    filter == 3 && item.Field == null || filter == 4 && string.IsNullOrEmpty(item.Protection?.Controls)) continue;
                string label = $"{item.Line}  {r.Status}  {item.Speaker}  {r.Chinese}";
                if (search.Length != 0 && (label + " " + r.key + " " + r.English).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                using (new EditorGUI.DisabledScope(Editing))
                    if (ListButton(i == selected, label)) queued = () => Select(index);
            }
        }

        private static bool ListButton(bool chosen, string text)
        {
            var row = EditorGUILayout.GetControlRect(false, 20);
            if (chosen) EditorGUI.DrawRect(row, new Color(.20f, .43f, .69f, .45f));
            return GUI.Button(row, new GUIContent(text, text), EditorStyles.label);
        }

        private static void Text(string label, string value) =>
            EditorGUILayout.LabelField(label + "    " + (value ?? ""), EditorStyles.wordWrappedLabel);

        private void DrawEntry()
        {
            var item = source.Items[selected];
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"第 {item.Line} 行 · {item.Speaker}", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                Click("定位原稿", () => { Fresh(); locate(item.Line); }, !Editing);
            }
            EditorGUILayout.SelectableLabel(Entry.key, EditorStyles.miniLabel, GUILayout.Height(18));
            Text("来源", item.Route == "root" ? "主线" : item.Route);
            if (before[selected] != null && before[selected].Chinese != Entry.Chinese) Text("上次原文", before[selected].Chinese);
            Text("当前原文", Entry.Chinese);
            if (!string.IsNullOrEmpty(Entry.referenceUnit)) Text("英文稿引用 · 仅正文来源", Entry.referenceUnit);
            if (item.Protection?.Controls is string markers && markers.Length > 0) Text("保留标记与顺序", markers);
            if (Sync)
            {
                Text("保留译文", Entry.English == "" ? "尚无" : Entry.English);
                return;
            }
            string previous = input.Text;
            tree.Draw(false);
            if (input.Text != previous) ack = false;
            if (captureCarrier != null && Entry.to != "")
            {
                int match = Array.FindIndex(Links, link => link.to == Entry.to);
                if (match >= 0) Click("引用旧英文稿 · 待核对", () =>
                {
                    CheckSaved();
                    input.Text = captureCarrier().Reference[match];
                    ack = false;
                }, !Editing);
            }
            ack = EditorGUILayout.ToggleLeft("已核对当前原文、译文与标记", ack);
            using var actions = new EditorGUILayout.HorizontalScope();
            Click("保存本条", SaveEntry, Editing);
            Click("放弃输入", () => Select(selected), Editing);
        }

        private string projection, reviewedWait;
        private WorkbenchLocaleSet.Row[] bound;

        private void ProjectSelection()
        {
            if (!preview) return;
#if GOLDFISH_DIRECTOR_ENGLISH
            ProjectChapterField();
#endif
            projection = "";
            if (Entry.English == "") return;
            try { projection = source.ProjectLine(saved, selected); }
            catch (InvalidDataException e) { projection = "无法投影 · " + e.Message; }
        }

        private void OpenPreview()
        {
            CheckSaved();
            source.ValidateTable(saved);
            message = $"章节 {version.Substring(0, 12)} · 按已保存版本预演。缺译不回填，未核对内容只能静态对照。";
            preview = true;
            unreviewedCopy = false;
            exclusions = false;
            detail = Vector2.zero;
            ProjectSelection();
            trialIssue = null;
            carrier = null;
            rhythmTree?.Dispose();
            rhythmTree = null;
            rhythm = null;
            if (!saved.Unified || captureCarrier == null) return;
            try
            {
                var current = captureCarrier();
                current.Projection(saved);
                reviewedWait = current.Wait(saved.Timing);
                bound = BoundRows(saved);
                carrier = current;
                rhythm = new WorkbenchLocaleWindow.Rhythm { Override = saved.useWait, Seconds = saved.waitSeconds };
                rhythmTree = PropertyTree.Create(rhythm);
            }
            catch (InvalidDataException e) { trialIssue = e.Message; }
        }

        private void ExportClip()
        {
            CheckSaved();
            var latest = captureCarrier();
            var clip = latest.Projection(saved);
            bool draftOnly = clip.rows.Any(r => !r.Approved);
            var bytes = latest.Candidate(clip, draftOnly && unreviewedCopy);
            CheckSaved();
            output = WorkbenchLocaleJournal.Candidate(version, bytes, draftOnly, source.Store);
            message = draftOnly ? "已导出未核对的英文试读副本。禁止用于实机核对或注册。" :
                "已导出两条核对译文与对应演出的英文副本。其余仍是旧英文稿，不能用于正式注册。";
        }

        private void DrawPreview()
        {
            var item = source.Items[selected];
            Text($"原第 {item.OriginalLine} 行 · {item.Speaker}", Entry.Status);
            Text("来源", item.Route == "root" ? "主线" : item.Route);
            Text("中文", Entry.Chinese);
            Text("英文", Entry.English == "" ? "缺译" : Entry.English);
            if (!string.IsNullOrEmpty(projection)) Text("英文源行投影 · 只读", projection);
            Click("定位中文原稿", () => { CheckSaved(); locate(item.Line); }, !Editing);
#if GOLDFISH_DIRECTOR_ENGLISH
            DrawChapterField();
#endif
            if (!saved.Unified)
            {
#if !GOLDFISH_DIRECTOR_ENGLISH
                Text("实机范围", "此处仅核对文字、标记和分支来源。英文游戏试演须使用已核验的独立配对工程。");
#endif
                return;
            }
            if (carrier == null)
            {
                Text("仅静态对照", trialIssue ?? "该版本不能生成英文演出。");
                return;
            }
            Text("受控英文片段", $"仅含下列 {Links.Length}/{saved.rows.Length} 条译文及共享演出。其余沿用旧英文稿，不代表所选行能直接进入游戏。");
            bool ready = !Editing;
            foreach (var row in bound)
            {
                ready &= row.Approved;
                int index = Array.FindIndex(saved.rows, r => r.key == row.key);
                using var line = new EditorGUILayout.HorizontalScope();
                Click($"第 {row.originalLine} 行", () => { Select(index); list = new Vector2(0, Mathf.Max(0, index - 3) * 22); }, !Editing);
                Text(row.Status, row.English == "" ? "缺译" : row.English);
            }
            Text("共享移动", carrier.Movement);
            Text("已保存的英文等待", reviewedWait);
            rhythmTree.Draw(false);
            if (TimingChanged)
            {
                using var edit = new EditorGUILayout.HorizontalScope();
                Click("保存英文节奏", SaveEntry);
                Click("放弃节奏输入", () => { rhythm.Override = saved.useWait; rhythm.Seconds = saved.waitSeconds; });
                return;
            }
            bool translated = bound.All(row => !string.IsNullOrWhiteSpace(row.English));
            if (!ready && translated)
                unreviewedCopy = EditorGUILayout.ToggleLeft("仅导出未核对的试读副本，不用于游戏或注册", unreviewedCopy);
            Click(ready ? "生成已核对片段的英文副本" : "生成未核对试读副本", ExportClip,
                ready || translated && unreviewedCopy && !Editing);
            if (!ready) Text("尚未准入", "请先核对片段内的全部译文。其他条目不参与本次试演。");
#if GOLDFISH_DIRECTOR_ENGLISH
            if (source.DraftId == null) Text("游戏试演", "请先在剧本窗口保存中文草稿，再刷新章节。");
            EnglishControls(ready && source.DraftId != null);
#else
            Text("游戏试演", "仅核验过的独立配对工程可接收英文请求。此处不启动游戏。");
#endif
        }

        private void DrawReturned()
        {
            if (returned < 0) { Text("当前分类", "没有对应的条目。"); return; }
            var row = review.Rows[returned];
            if (review.FromEnglish)
            {
                Text(row.Reason, row.Key);
                if (row.SourceLine > 0)
                {
                    Click($"定位中文第 {row.SourceLine} 行", () => { Fresh(); locate(row.SourceLine); });
                    Text("中文", row.Current);
                }
                if (row.Index >= 0)
                {
                    Text("来源", saved.rows[row.Index].from);
                    Text("当前译文", row.Local.Length == 0 ? "空" : row.Local);
                    if (row.Note.Length != 0) Text("保留备注", row.Note);
                }
                if (row.EnglishLine > 0)
                {
                    Text($"英文原稿第 {row.EnglishLine} 行", row.EnglishSource);
                    if (row.Unit != null) Text("英文片段", row.Unit);
                }
                if (row.Valid)
                {
                    Text("仅引用正文", row.Returned);
                    row.Selected = EditorGUILayout.ToggleLeft("补入空译文并标为待核对", row.Selected);
                }
                return;
            }
            Text(row.Reason, row.Key);
            if (row.Index >= 0)
            {
                var item = source.Items[row.Index];
                Click($"定位第 {item.Line} 行 · {item.Speaker}", () => { Fresh(); locate(item.Line); });
                Text("交翻原文", row.Original);
                Text("当前原文", row.Current);
                Text("交翻英文", row.Prior);
                Text("当前英文", row.Local);
                if (row.PriorNote != row.Note || row.LocalNote != row.Note)
                    Text("备注 · 交翻 / 当前 / 回传", $"{row.PriorNote} / {row.LocalNote} / {row.Note}");
            }
            Text("回传英文", row.Returned);
            using (new EditorGUI.DisabledScope(!row.Valid))
                row.Selected = EditorGUILayout.ToggleLeft("采用回传并标为待核对", row.Selected);
        }
    }
}
