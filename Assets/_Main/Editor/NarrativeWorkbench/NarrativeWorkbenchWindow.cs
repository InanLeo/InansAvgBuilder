using System;
using System.IO;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow : EditorWindow
    {
        private const string ToolName = "Goldfish Director";
        private const float Bar = 21, Gap = 5, Line = 22;
        private const int Screenplay = 0, Cues = 1, Diff = 2, Problems = 3;
        private const int Properties = 0, Insert = 1, Raw = 2, Layers = 3;
        private static readonly Color Accent = new(0.24f, 0.56f, 0.82f);
        private static readonly Color Changed = new(0.85f, 0.61f, 0.24f);
        private static readonly Color SelectionColor = new(0.18f, 0.43f, 0.71f, 0.53f);
        private static Color Divider => EditorGUIUtility.isProSkin ? new Color(0.1f, 0.1f, 0.1f) : Color.gray;
        private static Color Stripe => new(0f, 0f, 0f, EditorGUIUtility.isProSkin ? 0.11f : 0.05f);

        [SerializeField] private WorkbenchDraft draft;
        [SerializeField] private int selected, view, inspector;
        [SerializeField] private float left = 211, right = 327, top = 0.54f, graphFraction = 0.41f;
        [SerializeField] private bool showBrowser = true, showGraph = true;
        [SerializeField] private string filter = "", search = "";
        private WorkbenchCatalog catalog;
        private WorkbenchScript script;
        private WorkbenchStage stage;
        private LineFields fields;
        private CueFields cueFields;
        private PropertyTree lineTree, cueTree;
        private string raw, status = "";
        [SerializeField] private string proposal;
        private bool pending, stale, recenter, revealRow, focusSearch, focusLine;
        private int jump;
        private Vector2 filesScroll, rowsScroll, inspectorScroll;
        private Action nextLayout;
        [NonSerialized] private WorkbenchReviewWindow reviewWindow;
        private Beat Current => script.Beats[selected];

        // Older Editor scripts execute this exact menu path.
        [MenuItem("工具/金鱼综合征/叙事工作台", false, 1001)]
        private static void OpenLegacy() => Open();

        [MenuItem("Tools/" + ToolName)]
        private static void OpenTools() => Open();

        [MenuItem("工具/金鱼综合征/" + ToolName)]
        public static void Open()
        {
            bool existing = HasOpenInstances<NarrativeWorkbenchWindow>();
            Type dock = !existing && !Application.isBatchMode && WorkbenchExchange.IsReceiver
                ? WorkbenchGameRoute.GameViewType : null;
            var window = dock == null ? GetWindow<NarrativeWorkbenchWindow>() :
                GetWindow<NarrativeWorkbenchWindow>(ToolName, true, dock);
            window.Show();
            if (!window.receiverCompact && !Application.isBatchMode)
            {
                Rect main = EditorGUIUtility.GetMainWindowPosition();
                var size = existing ? Vector2.Max(window.position.size, EditorMinimum) :
                    new Vector2(Mathf.Clamp(main.width - 48, 790, 1440), Mathf.Clamp(main.height - 80, 490, 875));
                WorkbenchWindowPlacement.Reveal(window, main, size);
            }
        }

        private void OnEnable()
        {
            titleContent = new GUIContent(ToolName);
            minSize = receiverCompact ? StripMinimum : EditorMinimum;
            if (!Application.isBatchMode && WorkbenchExchange.IsReceiver)
            {
                EditorApplication.playModeStateChanged += ReceiverMode;
                if (!EditorApplication.isPlayingOrWillChangePlaymode && receiverCompact)
                    EditorApplication.delayCall += () => { if (this && !EditorApplication.isPlayingOrWillChangePlaymode) RestoreReceiver(); };
            }
            saveChangesMessage = "当前改动尚未保存。此处“保存”只导出文本副本。如需恢复编辑，请返回差异页选择“保存草稿”。";
            RestoreTracking();
            Undo.undoRedoPerformed += AfterUndo;
            EditorApplication.update += AdvanceTimeline;
        }

        private void OnDisable()
        {
            if (reviewWindow) reviewWindow.Close();
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
            plates?.Dispose();
#endif
            EditorApplication.playModeStateChanged -= ReceiverMode;
            Undo.undoRedoPerformed -= AfterUndo;
            EditorApplication.update -= AdvanceTimeline;
            CancelDrag();
            ResetPreview();
            DisposeTrees();
            script = null;
            catalog = null;
            references = null;
            nextLayout = null;
        }

        private void OnDestroy()
        {
            if (draft) DestroyImmediate(draft);
        }

        private void OnFocus()
        {
            if (englishLayout && layoutRow != null && script != null && draft) ReadEnglishLayout();
        }

        private void OnProjectChange()
        {
            catalog?.InvalidateBindings();
            hintSource = default;
            attemptedScript = reportedScript = null;
            if (!draft) return;
            try { stale = !draft.Current; }
            catch (IOException) { stale = true; }
            if (stale) status = "源文件已变化，当前草稿仍保留。请重新核对后再打开。";
            Repaint();
        }

        private void OnLostFocus()
        {
            StopLayoutDrag();
            layoutFrame = null;
            CancelDrag();
            PauseTimeline();
        }

        private void DisposeTrees()
        {
            lineTree?.Dispose();
            editTree?.Dispose();
            editTree = null;
            cueTree?.Dispose();
            lineTree = cueTree = null;
        }

        private void Queue(Action action)
        {
            nextLayout = action;
            Repaint();
        }

        private void AfterUndo()
        {
            SyncLayoutUndo();
            if (draft && script != null && draft.Revision != script.Revision)
                Queue(() =>
                {
                    status = pending ? "草稿已撤销或重做，未应用的输入已重置。" : "";
                    Rebuild(selected);
                });
        }

        private void UpdateDirty()
        {
            hasUnsavedChanges = pending || (draft && draft.Changed);
            if (!pending && draft && draft.Changed && script != null && draft.SavedDraftMatches(script))
            {
                hasUnsavedChanges = false;
                return;
            }
            if (!pending && draft && draft.Changed && File.Exists(draft.LastExport))
            {
                try { hasUnsavedChanges = !File.ReadAllBytes(draft.LastExport).SequenceEqual(draft.Encode()); }
                catch (IOException) { hasUnsavedChanges = true; }
            }
        }

        private bool LeaveProposal()
        {
            if (!pending) return true;
            if (!EditorUtility.DisplayDialog("尚未应用的输入", "放弃属性栏中尚未应用到草稿的输入？",
                    "放弃输入", "返回编辑")) return false;
            pending = false;
            proposal = null;
            UpdateDirty();
            return true;
        }

        private void Navigate(string path)
        {
            if (!LeaveProposal()) return;
            UpdateDirty();
            if (hasUnsavedChanges && !EditorUtility.DisplayDialog("切换剧本", "此操作将放弃尚未保存或导出的草稿。",
                "放弃草稿并打开", "返回检查")) return;
            OpenPath(path);
        }

        internal void OpenPath(string path)
        {
            catalog ??= new WorkbenchCatalog();
            if (path.StartsWith("Assets/", StringComparison.Ordinal)) catalog.InvalidateBindings();
            var candidate = WorkbenchDraft.Open(path);
            WorkbenchScript incoming;
            try { incoming = new WorkbenchScript(candidate, catalog); }
            catch { DestroyImmediate(candidate); throw; }
            references = null;
            Adopt(incoming, Math.Max(0, incoming.Beats.FindIndex(b => b.Kind == BeatKind.Speech)));
        }

        private void Adopt(WorkbenchScript incoming, int index)
        {
            if (draft && draft != incoming.Draft) DestroyImmediate(draft);
            catalog = incoming.Catalog;
            draft = incoming.Draft;
            OpenLayouts();
            conflictPatch = null;
            script = incoming;
            pending = stale = false;
            view = Screenplay;
            inspector = Properties;
            search = status = "";
            replayScope = ReplayScope.All;
            rowsScroll = Vector2.zero;
            SelectRow(index);
        }

        internal WorkbenchScript Script => script;
        internal WorkbenchStage Stage => stage;

        private void Rebuild(int index)
        {
            script = new WorkbenchScript(draft, catalog);
            SelectRow(index);
        }

        internal void SelectRow(int index)
        {
            selected = Mathf.Clamp(index, 0, script.Beats.Count - 1);
            jump = selected + 1;
            SelectLayout();
            settled = stage = new WorkbenchStage(script, selected);
            CancelDrag();
            DisposeTrees();
            raw = Current.Text;
            fields = new LineFields(script, Current);
            cueFields = new CueFields(catalog, new WorkbenchStage(script, selected, 0), null, selected + 1);
            SelectCommand(Current.Kind == BeatKind.Wait || !fields.Available ? 1 : 0);
            inspectorScroll = Vector2.zero;
            pending = false;
            proposal = null;
            if (Event.current != null) GUI.FocusControl(null);
            recenter = revealRow = true;
            UpdateDirty();
            Repaint();
        }

        private void Go(int index)
        {
            if (index == selected) { recenter = revealRow = true; return; }
            if (LeaveProposal()) SelectRow(index);
        }

        private void RefreshCatalog()
        {
            if (!LeaveProposal()) return;
            catalog = new WorkbenchCatalog();
            if (draft)
            {
                stale = !draft.Current;
                Rebuild(selected);
                status = stale ? "原稿已改变，当前草稿仅供核对。" : "已刷新资源与指令。";
            }
        }

        private string reviewText, reviewMessage;

        private void InspectWrites(string text)
        {
            reviewText = reviewMessage = null;
            if (text == null || text == Current.Text) return;
            var added = WorkbenchSpriteWrite.Added(script, Current, text);
            if (added.Count == 0) return;
            reviewText = text;
            reviewMessage = string.Join("\n", added.Select(write => write.Message));
        }

        internal void ConfirmWrites()
        {
            string text = reviewText, message = reviewMessage;
            if (text == null || stale || !draft.Current || script.Revision != draft.Revision)
                throw new InvalidOperationException("覆盖确认已失效，请重新检查原稿与输入。");
            int keep = ordinal;
            string input = inspector == Raw ? raw : CommandFields.Build(draft.SourcePath);
            InspectWrites(input);
            if (input != text || message != reviewMessage)
                throw new InvalidOperationException("指令或覆盖目标已变化，请重新检查。");
            CommitRow(text, false);
            SelectCommand(keep);
        }

        private bool Mutate(string text, bool insert, string spriteProof = null)
        {
            if (insert) ValidateInsertion(text);
            else
            {
                InspectWrites(text);
                if (reviewMessage != null)
                {
                    status = "同一行对角色同层立绘写入了不同内容。请在右侧确认或修改。";
                    inspectorScroll = Vector2.zero;
                    return false;
                }
            }
            CommitRow(text, insert, spriteProof);
            return true;
        }

        private void CommitRow(string text, bool insert, string spriteProof = null, string logicProof = null)
        {
            draft.Edit(selected, text, insert, spriteProof, logicProof);
            pending = false;
            Rebuild(selected + (insert ? 1 : 0));
            if (view != Cues) view = Screenplay;
            status = insert ? "已在所选行前插入指令。可撤销或检查差异。" : "已应用到草稿。原稿保持不变。";
        }

        internal void EditDialogue(string value)
        {
            if (Current.Kind != BeatKind.Speech || !fields.Available || pending || stale)
                throw new InvalidOperationException("当前对白不可编辑。");
            fields.SetBody(value);
            Apply(Properties);
        }

        private string FlowReason => LogicIssue() ?? WorkbenchLogic.Reason;
        internal bool ReadOnlyFlow => LogicIssue() != null;

        private void Apply(int tab)
        {
            if (WorkbenchLogic.Locked(Current.Kind) && tab != Insert)
            {
                if (tab != Properties || ReadOnlyFlow) throw new InvalidOperationException(FlowReason);
                ApplyLogic();
                return;
            }
            if (tab == Insert || (tab == Properties && EditCue)) ApplyCommand();
            else Mutate(tab == Raw ? raw : fields.Build(), false);
        }

        internal void Revert(int index)
        {
            if (!LeaveProposal()) return;
            draft.Revert(index);
            Rebuild(index);
        }

        private const string PlateScope = "独立试调未写入剧本，不参与试演或送审。请先关闭“启用试调”。";
        // The private record can survive a selection change. Every later script
        // result must remain distinct even when its original inspector is gone.
        private string ScriptScope
        {
            get
            {
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
                if (draft && !string.IsNullOrEmpty(draft.plateTrial)) return "仅核对剧本，不含独立试调。 ";
#endif
                return "";
            }
        }

        private bool AdjustingPlate
        {
            get
            {
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
                return plates?.Current == true && plates.Draft.Enabled;
#else
                return false;
#endif
            }
        }

        internal void Review()
        {
            if (AdjustingPlate) { status = PlateScope; return; }
            if (pending) { status = "请先应用或放弃属性栏输入。"; return; }
            RefreshCatalog();
            SwitchView(Diff);
            if (!stale) status = script.Blocked ? "改动存在错误，请检查问题列表。" : "请核对差异。导出只会创建新副本。";
        }

        private bool CheckingBranches => draft && WorkbenchCatalog.Key(draft.SourcePath) == WorkbenchBranchReview.Resource;

        private WorkbenchDifference ReadDifferences()
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            if (view != Diff) throw new InvalidOperationException("请先打开差异页核对草稿。");
            return WorkbenchReviewArchive.InspectChanges(script, pending || stale, ScriptScope);
        }

        internal string InspectChanges() => ReadDifferences().Report;

        private WorkbenchDifference.Review BeginReview()
        {
            var original = draft;
            var owner = script;
            return new WorkbenchDifference.Review(ReadDifferences(), () =>
                this && original && original == draft && owner == script ? ReadDifferences() : null);
        }

        internal bool ConfirmDifferences(Func<string, string, string, bool> show) => BeginReview().Confirm(show);

        private void ShowPreflight()
        {
            if (reviewWindow) reviewWindow.Close();
            var owner = script;
            reviewWindow = CreateInstance<WorkbenchReviewWindow>();
            reviewWindow.Open(position, CheckingBranches ? "分支核对" : "整版预检", BeginReview,
                () => ShowNotification(new GUIContent("已核对本次差异，未写入或送审。")),
                line => Queue(() =>
                {
                    VisitLogic(owner, line - 1);
                    status = $"已退出核对，定位到草稿第 {line} 行。";
                }));
        }

        private void ExportCopy()
        {
            if (AdjustingPlate) { status = PlateScope; return; }
            if (pending || view != Diff) { Review(); return; }
            if (script.Blocked || stale) { status = "存在错误或原稿冲突，无法导出。"; return; }
            if (!EditorUtility.DisplayDialog("导出剧本副本",
                ScriptScope + "只写入 Library/GoldfishWorkbench/Exports 下的新文件。新版本需要重新审核片段映射，现有原稿和标识不会改变。",
                "导出副本", "取消")) return;
            string path = draft.Export(new WorkbenchCatalog());
            hasUnsavedChanges = false;
            status = "副本已导出 · " + Path.GetFileName(path);
        }

        public override void SaveChanges()
        {
            if (pending || view != Diff)
            {
                Review();
                ShowNotification(new GUIContent("请先应用输入并检查差异。"));
                return;
            }
            ExportCopy();
            if (!hasUnsavedChanges) base.SaveChanges();
        }

        private void SwitchView(int mode)
        {
            replayScope = ReplayScope.All;
            view = mode;
            rowsScroll = Vector2.zero;
            revealRow = mode is Screenplay or Cues;
        }

        private void SwitchInspector(int mode)
        {
            if (inspector == mode || !LeaveProposal()) return;
            if (inspector != Layers) SelectRow(selected);
            inspector = mode;
            if (mode == Insert) ResetPreview();
            inspectorScroll = Vector2.zero;
        }

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                // Entering Play can switch this branch between Layout and Repaint.
                // Do not consume the authoring window's previous layout groups.
                bool busy = WorkbenchGameRoute.Busy;
                bool reached = WorkbenchGameRoute.Reached;
                string report = busy || reached ? WorkbenchGameRoute.Status : "运行或编译期间暂停编辑与预览。";
                if (receiverCompact) { ReceiverStrip(report, busy, reached); return; }
                float width = Mathf.Max(1, position.width - 12);
                float height = Mathf.Max(36, EditorStyles.helpBox.CalcHeight(new GUIContent(report), Mathf.Max(1, width - 40)));
                EditorGUI.HelpBox(new Rect(6, 6, width, height), report, MessageType.Info);
                var actionRect = new Rect(6, height + 10, width, EditorGUIUtility.singleLineHeight + 4);
                if (busy && !WorkbenchGameRoute.HandedOff)
                {
                    string ticket = WorkbenchGameRoute.CurrentRequest;
                    if (GUI.Button(actionRect, "停止游戏试演")) WorkbenchGameRoute.Cancel(ticket);
                }
                else if (WorkbenchGameRoute.HandedOff && EditorApplication.isPlaying && GUI.Button(actionRect, "结束试演并返回草稿"))
                    EditorApplication.ExitPlaymode();
                if (!string.IsNullOrEmpty(receiverRequest) && (busy || reached))
                {
                    actionRect.y += actionRect.height + 4;
                    if (GUI.Button(actionRect, "显示游戏视图")) RevealGame();
                }
                return;
            }
            if (Event.current.type == EventType.Layout)
            {
                try
                {
                    if (invalidatePreview) ClearComposition();
                    catalog ??= new WorkbenchCatalog();
                    if (script == null)
                    {
                        if (draft)
                        {
                            string input = proposal;
                            int restore = ordinal;
                            Rebuild(selected);
                            SelectCommand(restore);
                            if (!string.IsNullOrEmpty(input))
                            {
                                if (inspector == Raw) raw = input.Substring(1);
                                else JsonUtility.FromJsonOverwrite(input, CueForm ? (object)CommandFields : fields);
                                if (CueForm) previewAt = EditorApplication.timeSinceStartup + 0.1;
                                proposal = input;
                                pending = true;
                                UpdateDirty();
                            }
                        }
                        else if (catalog.Paths.Length > 0) OpenPath(catalog.Paths[0]);
                    }
                    var action = nextLayout;
                    nextLayout = null;
                    action?.Invoke();
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
                    CheckPlate();
#endif
                    UpdateReport();
                }
                catch (Exception e) when (e is not ExitGUIException)
                {
                    status = e is InvalidOperationException or InvalidDataException ? e.Message :
                        "无法完成操作，请检查源文件、参数或资源。详见控制台。";
                    if (e is not (InvalidOperationException or InvalidDataException)) Debug.LogException(e);
                }
            }
            if (script == null)
            {
                EditorGUILayout.HelpBox(string.IsNullOrEmpty(status) ? "未发现可用的剧情资源。" : status, MessageType.Warning);
                if (GUILayout.Button("重新扫描资源")) catalog = null;
                return;
            }

            HandleKeys();
            float w = position.width, h = position.height;
            DrawToolbar(w);
            float body = h - 2 * Bar;
            left = Mathf.Clamp(left, 150, Mathf.Min(420, w - 610));
            float x = showBrowser ? left + Gap : 0;
            right = Mathf.Clamp(right, 258, Mathf.Min(550, w - x - 350));
            float center = w - right - x - Gap;
            if (showBrowser)
            {
                DrawBrowser(new Rect(0, Bar, left, body));
                Split(new Rect(left, Bar, Gap, body), true, d => left += d);
            }
            Split(new Rect(w - right - Gap, Bar, Gap, body), true, d => right -= d);
            top = Mathf.Clamp(top, 160 / body, 1 - 145 / body);
            float upper = Mathf.Floor(body * top);
            float timelineHeight = TimelineHeight(upper);
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
            bool singlePlate = plates?.Current == true && plates.Active?.Output != null;
            if (singlePlate) timelineHeight = Bar;
#endif
            Split(new Rect(x, Bar + upper, center, Gap), false, d => top += d / body);
            upper -= timelineHeight;
            var ruler = new Rect(x, Bar + upper, center, timelineHeight);
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
            if (singlePlate)
            {
                TimeRuler = default;
                GUI.Box(ruler, GUIContent.none, EditorStyles.toolbar);
                FitLabel(new Rect(ruler.x + 6, ruler.y, ruler.width - 12, Bar),
                    "演出时间轴已暂停    ·    在属性栏拖动相位，查看独立单层", EditorStyles.miniLabel);
            }
            else
#endif
                DrawTimeline(ruler);
            bool graph = showGraph && center >= 445;
            float graphWidth = 0;
            if (graph)
            {
                graphFraction = Mathf.Clamp(graphFraction, 165 / center, 1 - 240 / center);
                graphWidth = Mathf.Floor(center * graphFraction);
                if (!chapterMode && script.Flow.Fork(selected) != null)
                    graphWidth = Mathf.Min(center - 210, Mathf.Max(225, graphWidth));
                DrawGraph(new Rect(x, Bar, graphWidth, upper));
                Split(new Rect(x + graphWidth, Bar, Gap, upper), true, d => graphFraction += d / center);
                graphWidth += Gap;
            }
            var stageArea = new Rect(x + graphWidth, Bar, center - graphWidth, upper);
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
            if (!DrawPlateStage(stageArea))
#endif
                DrawStage(stageArea);
            upper += timelineHeight;
            DrawRows(new Rect(x, Bar + upper + Gap, center, body - upper - Gap));
            DrawInspector(new Rect(w - right, Bar, right, body));
            GUI.Box(new Rect(0, h - Bar, w, Bar), GUIContent.none, EditorStyles.toolbar);
            DrawStatus(new Rect(7, h - Bar, w - 220, Bar));
            GUI.Label(new Rect(w - 211, h - Bar, 210, Bar),
                $"{draft.EncodingLabel}    第 {selected + 1} / {script.Beats.Count} 行    {(stale ? "源文件冲突" : "原稿只读")}",
                EditorStyles.miniLabel);
        }

        private void HandleKeys()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.Escape)
            {
                if (movingLayout != null)
                {
                    StopLayoutDrag();
                    layoutFrame = null;
                    Repaint();
                    e.Use();
                    return;
                }
                if (markerHits != null) { Queue(CancelPicker); e.Use(); return; }
                CancelDrag();
                PauseTimeline();
                timeline?.ReturnToRow();
                GUI.FocusControl(null);
                Repaint();
                e.Use();
                return;
            }
            if (markerHits != null)
            {
                int index = (int)e.keyCode - (int)KeyCode.Alpha1;
                if (index >= 0 && index < Mathf.Min(9, markerHits.Length) && !e.control && !e.command && !e.alt)
                {
                    var hit = markerHits[index];
                    Queue(() => PickMarker(hit, markerTime));
                    e.Use();
                }
                return;
            }
            if (e.control || e.command)
            {
                if (e.keyCode == KeyCode.F) { focusSearch = true; if (view != Screenplay) SwitchView(Screenplay); }
                else if (e.keyCode == KeyCode.G) focusLine = true;
                else if (e.keyCode == KeyCode.S) Queue(Review);
                else if (e.keyCode == KeyCode.Return && pending) Queue(() => Apply(inspector));
                else if (e.keyCode == KeyCode.I && !EditorGUIUtility.editingTextField) Queue(BeginInsert);
                else return;
            }
            else if (EditorGUIUtility.editingTextField || GUIUtility.hotControl != 0) return;
#if GOLDFISH_PRESENTATION_KIT && GOLDFISH_PLATE_SANDBOX
            else if (plates?.Active != null && e.keyCode is KeyCode.Space or KeyCode.Home or KeyCode.End) return;
#endif
            else if (timeline?.Available == true && e.keyCode is KeyCode.Space or KeyCode.Home or KeyCode.End)
            {
                if (e.keyCode == KeyCode.Space) timeline.Toggle(EditorApplication.timeSinceStartup);
                else timeline.Seek(e.keyCode == KeyCode.Home ? 0 : timeline.Duration);
                Repaint();
            }
            else if (e.alt && !e.shift && e.keyCode is KeyCode.LeftBracket or KeyCode.RightBracket)
            {
                if (inspector != Properties || Current.Kind != BeatKind.Condition || !draft.CanEdit || stale ||
                    ReadOnlyFlow || AdjustingPlate || script.Revision != draft.Revision ||
                    !fields.StepOperator(e.keyCode == KeyCode.RightBracket ? 1 : -1)) return;
                RecordInput();
            }
            else if (e.alt && e.keyCode is KeyCode.UpArrow or KeyCode.DownArrow)
            {
                int step = e.keyCode == KeyCode.DownArrow ? 1 : -1;
                Queue(() => MoveCue(step));
            }
            else if (e.keyCode == KeyCode.DownArrow) Queue(() => StepRow(1));
            else if (e.keyCode == KeyCode.UpArrow) Queue(() => StepRow(-1));
            else if (e.keyCode == KeyCode.F) recenter = true;
            else return;
            e.Use();
        }

        private void Split(Rect rect, bool horizontal, Action<float> resize)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            EditorGUI.DrawRect(rect, GUIUtility.hotControl == id ? Accent : Divider);
            EditorGUIUtility.AddCursorRect(rect, horizontal ? MouseCursor.ResizeHorizontal : MouseCursor.ResizeVertical);
            Event e = Event.current;
            if (e.type == EventType.MouseDown && rect.Contains(e.mousePosition) && e.button == 0)
            { GUIUtility.hotControl = id; e.Use(); }
            if (GUIUtility.hotControl != id) return;
            if (e.type == EventType.MouseDrag) { resize(horizontal ? e.delta.x : e.delta.y); e.Use(); Repaint(); }
            if (e.type == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); }
        }
    }
}
