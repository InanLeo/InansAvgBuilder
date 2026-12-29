using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    internal enum ReplayScope { All, Direct, Earlier }

    // Filtering only narrows the physical source list. The caller supplies the
    // current route decision. An unavailable entry never acquires a fallback.
    internal static class ScreenplayRows
    {
        internal static IEnumerable<Beat> Select(IEnumerable<Beat> rows, string query, ReplayScope scope,
            Func<int, ReplayScope?> route)
        {
            foreach (var beat in rows)
            {
                if (query.Length != 0 && beat.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (scope == ReplayScope.All || route(beat.Index) == scope) yield return beat;
            }
        }

        internal static int Adjacent(IEnumerable<int> indices, int selected, int step)
        {
            int previous = selected;
            foreach (int index in indices)
            {
                if (step > 0 && index > selected) return index;
                if (step < 0 && index >= selected) break;
                if (step < 0) previous = index;
            }
            return previous;
        }
    }

    public sealed partial class NarrativeWorkbenchWindow
    {
        private readonly List<(int index, string prefix, string text, Color color, int call)> visible = new();
        private WorkbenchScript listed;
        private string listedSearch;
        private int listedView;
        private ReplayScope replayScope, listedScope;
        private static readonly Color Added = new(0.19f, 0.62f, 0.34f, 0.23f);
        private static readonly Color Removed = new(0.86f, 0.26f, 0.22f, 0.22f);

        private static GUIContent Tip(string label, string help) => new(label, help);
        private static bool Tool(Rect r, string title, string tip = "") =>
            GUI.Button(r, Tip(title, tip), EditorStyles.toolbarButton);

        private static void Header(Rect area, string title)
        {
            GUI.Box(new Rect(area.x, area.y, area.width, Bar), GUIContent.none, EditorStyles.toolbar);
            GUI.Label(new Rect(area.x + 6, area.y, area.width - 12, Bar), title, EditorStyles.boldLabel);
        }

        private void DrawToolbar(float width)
        {
            GUILayout.BeginArea(new Rect(0, 0, width, Bar), EditorStyles.toolbar);
            GUILayout.BeginHorizontal();
            showBrowser = GUILayout.Toggle(showBrowser, Tip("剧本", "显示剧本目录"), EditorStyles.toolbarButton, GUILayout.Width(44));
            showGraph = GUILayout.Toggle(showGraph, Tip("流程", "中栏较窄时自动收起，可关闭剧本目录以展开"), EditorStyles.toolbarButton, GUILayout.Width(44));
            if (GUILayout.Button(Tip("刷新", "重新检查资源、注册与片段映射"), EditorStyles.toolbarButton))
                Queue(RefreshCatalog);
            GUILayout.Space(6);
            GUILayout.Label(Tip(Path.GetFileNameWithoutExtension(draft.SourcePath), draft.SourcePath),
                EditorStyles.boldLabel, GUILayout.MinWidth(60), GUILayout.MaxWidth(225));
            string alt = catalog.Alternate(draft.SourcePath);
            using (new EditorGUI.DisabledScope(alt == null))
                if (GUILayout.Button(Tip(WorkbenchCatalog.Locale(draft.SourcePath) == "en" ? "中文原稿" : "英文原稿",
                        "打开语言版本并独立定位，不按行号匹配译文"), EditorStyles.toolbarButton, GUILayout.Width(70)))
                    Queue(() => Navigate(alt));
            if (!WorkbenchExchange.IsReceiver && GUILayout.Button(Tip("工作稿", "导入外部中文稿、分角和试读本地场景。"),
                EditorStyles.toolbarButton, GUILayout.Width(54))) Queue(() => WorkbenchSceneWindow.ShowScene(this));
            if (!WorkbenchExchange.IsReceiver && GUILayout.Button("音频库", EditorStyles.toolbarButton, GUILayout.Width(54)))
                Queue(() => WorkbenchAudioBankWindow.Open());
            if (!WorkbenchExchange.IsReceiver && WorkbenchLocaleChapter.Scope(WorkbenchCatalog.Key(draft.SourcePath)) != null &&
                GUILayout.Button(Tip("章节交翻", "统一本章对白与选项的交翻、双语预演和注册预检。"),
                    EditorStyles.toolbarButton, GUILayout.Width(70))) Queue(OpenChapterTranslation);
            GUILayout.FlexibleSpace();
            if (WorkbenchExchange.IsReceiver && GUILayout.Button(Tip("接收试演", "核对创作工程发来的改动与版本，确认后进入游戏"),
                EditorStyles.toolbarButton, GUILayout.Width(72))) Queue(ChoosePreview);
            if (stale && draft.Changed && GUILayout.Button(Tip("另存补丁", "仅保存已应用到草稿的改动、原文及版本信息，供人工核对"),
                EditorStyles.toolbarButton, GUILayout.Width(72))) Queue(SaveConflict);
            bool sequence = GUILayout.Toggle(continuous,
                Tip("连演", "切换单条与连续演出 · 选择演出轨中的指令，在相邻对白之间并行预演。"),
                EditorStyles.toolbarButton, GUILayout.Width(49));
            if (sequence != continuous) Queue(() => SetContinuous(sequence));
            GUI.SetNextControlName("JumpLine");
            jump = EditorGUILayout.IntField(jump, EditorStyles.toolbarTextField, GUILayout.Width(46));
            if (focusLine) { EditorGUI.FocusTextInControl("JumpLine"); focusLine = false; }
            if (GUILayout.Button(Tip("跳行", "Ctrl+G 输入行号，从 1 开始"), EditorStyles.toolbarButton, GUILayout.Width(42)) ||
                (GUI.GetNameOfFocusedControl() == "JumpLine" && Event.current.type == EventType.KeyDown &&
                 Event.current.keyCode == KeyCode.Return))
                Queue(() => { SwitchView(Screenplay); search = ""; Go(jump - 1); });
            if (GUILayout.Button("检查差异", EditorStyles.toolbarButton, GUILayout.Width(69))) Queue(Review);
            using (new EditorGUI.DisabledScope(stale || pending || !draft.Changed || script.Blocked))
                if (GUILayout.Button(Tip("导出副本", "先检查差异，再创建独立文件。不会覆盖原稿。"),
                        EditorStyles.toolbarButton, GUILayout.Width(70))) Queue(ExportCopy);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private WorkbenchSpriteReferences references;
        private Vector2 referencesScroll;

        internal WorkbenchSpriteReferences FindSpriteReferences(bool original)
        {
            if (pending || stale || AdjustingPlate || ActiveCue?.Operation != "setsprite")
                throw new InvalidOperationException("请先确认当前输入，再选择一条已应用的立绘指令。");
            var cue = ActiveCue;
            if (original)
            {
                if (string.IsNullOrEmpty(Current.Row.spriteProof))
                    throw new InvalidDataException("当前行没有已核验的立绘改动。");
                WorkbenchSpriteReview.VerifyTracked(script);
                var prior = catalog.Commands.Project(WorkbenchCatalog.Key(draft.SourcePath),
                    Current.Row.sourceLine, Current.Row.original).ElementAtOrDefault(ordinal - 1);
                if (prior == null) throw new InvalidDataException("未能定位原稿指令。");
                cue = new Cue(prior, Current.Row.original);
            }
            var actor = new WorkbenchStage(script, selected, ordinal).Actors.FirstOrDefault(a => a.Name == cue.Receiver);
            string key = cue.Get<string>("sprite");
            if (actor?.Config?.sprites == null || string.IsNullOrEmpty(key) ||
                !actor.Config.sprites.TryGetValue(key, out var sprite) || !sprite)
                throw new InvalidDataException("无法确认当前角色的立绘。");
            var result = new WorkbenchSpriteReferences(script, sprite);
            references = result;
            showBrowser = true;
            referencesScroll = Vector2.zero;
            status = $"仅统计九份已映射剧本的静态立绘指令 · {key} · {result.Count} 处，待核对 {result.Unknown} 处。";
            return result;
        }

        internal void VisitSprite(WorkbenchSpriteReferences.Hit hit)
        {
            if (references == null) throw new InvalidOperationException("请重新查找立绘引用。");
            if (hit.Path != draft.SourcePath && (hasUnsavedChanges || ScriptScope.Length > 0))
                throw new InvalidOperationException("已保留当前输入和试调。请先处理草稿，再跨剧本定位。");
            var destination = references.Bind(script, hit, pending || stale || AdjustingPlate);
            Adopt(destination, hit.Line - 1);
            SelectCommand(hit.Order);
            status = $"已定位第 {hit.Line} 行 · 指令 {hit.Order} · {hit.Actor} 图层 {hit.Layer}。";
        }

        private void DrawSpriteReferences(Rect area)
        {
            var result = references;
            bool valid = !pending && !stale && result.Current(draft);
            Header(area, "立绘引用  " + result.Count);
            if (Tool(new Rect(area.xMax - 48, area.y, 48, Bar), "目录", "返回剧本目录"))
                Queue(() => references = null);
            GUI.Label(new Rect(area.x + 5, area.y + Bar, area.width - 10, Bar),
                Tip(result.Name, result.Name + "\n" + result.Id), EditorStyles.boldLabel);
            string label = valid ? $"草稿 +{result.Added}  −{result.Removed}    待核对 {result.Unknown}" : "引用已过期，请重新查找";
            GUI.Label(new Rect(area.x + 5, area.y + Bar * 2, area.width - 10, Bar),
                Tip(label, "按九份已映射剧本的静态 SetSprite 指令统计。待核对项和已移除项不计入引用数。"));
            Rect list = new(area.x, area.y + Bar * 3, area.width, Mathf.Max(1, area.height - Bar * 3));
            const int height = 40;
            referencesScroll = GUI.BeginScrollView(list, referencesScroll,
                new Rect(0, 0, list.width - 16, result.Hits.Length * height));
            for (int i = 0; i < result.Hits.Length; ++i)
            {
                var hit = result.Hits[i];
                Rect row = new(0, i * height, list.width - 16, height);
                if (row.yMax < referencesScroll.y || row.y > referencesScroll.y + list.height) continue;
                bool current = draft.SourcePath == hit.Path && selected + 1 == hit.Line && ordinal == hit.Order;
                bool blocked = !valid || !hit.Known || hit.Removed || (hit.Path != draft.SourcePath && draft.Changed);
                string mark = hit.Removed ? "− " : hit.Added ? "+ " : hit.Known ? "" : "? ";
                string reason = hit.Reason ?? (hit.Removed ? "草稿已移除此处引用" :
                    blocked ? "请先处理当前草稿或更新查询" : $"原第 {hit.Declaration} 行创建 · 第 {hit.Column} 列");
                string tip = $"{hit.Path}\n{hit.Raw}\n{reason}";
                if (current || i % 2 == 1) EditorGUI.DrawRect(row, current ? SelectionColor : Stripe);
                using (new EditorGUI.DisabledScope(blocked))
                {
                    GUI.Label(new Rect(6, row.y, row.width - 8, 19),
                        Tip($"{mark}{hit.Language}  {hit.Line} · 指令 {hit.Order}  {Path.GetFileNameWithoutExtension(hit.Path)}", tip));
                    GUI.Label(new Rect(7, row.y + 18, row.width - 9, 19),
                        Tip($"{hit.Actor} · 图层 {hit.Layer} · {hit.Key}", tip), EditorStyles.miniLabel);
                    if (GUI.Button(row, Tip("", tip), GUIStyle.none)) Queue(() => VisitSprite(hit));
                }
            }
            GUI.EndScrollView();
        }

        private void DrawBrowser(Rect r)
        {
            if (references != null) { DrawSpriteReferences(r); return; }
            Header(r, "剧本目录  " + catalog.Paths.Length);
            if (Tool(new Rect(r.xMax - 46, r.y, 45, Bar), "起点", "读取 VisualNovelSO 的起始剧本") &&
                !string.IsNullOrEmpty(catalog.StartingPath)) Queue(() => Navigate(catalog.StartingPath));
            filter = EditorGUI.TextField(new Rect(r.x + 5, r.y + Bar + 3, r.width - 10, 19),
                filter, EditorStyles.toolbarSearchField);
            Rect list = new(r.x, r.y + Bar + 26, r.width, r.height - Bar - 26);
            string[] paths = catalog.Paths.Where(p => WorkbenchCatalog.Key(p)
                .IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            filesScroll = GUI.BeginScrollView(list, filesScroll, new Rect(0, 0, list.width - 16, paths.Length * 37));
            for (int i = 0; i < paths.Length; i++)
            {
                string path = paths[i];
                Rect row = new(0, i * 37, list.width - 16, 37);
                if (row.yMax < filesScroll.y || row.y > filesScroll.y + list.height) continue;
                bool active = path == draft.SourcePath;
                if (active || i % 2 == 1) EditorGUI.DrawRect(row, active ? SelectionColor : Stripe);
                string key = WorkbenchCatalog.Key(path);
                string folder = key.Substring(0, Math.Max(0, key.LastIndexOf('/')));
                string group = folder == "Dialogue Files" ? "主目录" : folder.Replace("Dialogue Files/", "");
                string edition = WorkbenchCatalog.Locale(path) == "en" ? "英文" :
                    catalog.Alternate(path) != null ? "中文" : "单稿";
                GUI.Label(new Rect(7, row.y, row.width - 10, 20), Tip(Path.GetFileNameWithoutExtension(path), path),
                    active ? EditorStyles.boldLabel : EditorStyles.label);
                GUI.Label(new Rect(8, row.y + 18, row.width - 10, 17),
                    (path == catalog.StartingPath ? "起点 · " : "") + edition + "   " + group, EditorStyles.miniLabel);
                var e = Event.current;
                if (!row.Contains(e.mousePosition)) continue;
                if (e.type == EventType.MouseDown && e.button == 0 && !active)
                { Queue(() => Navigate(path)); e.Use(); }
                else if (e.type == EventType.ContextClick)
                {
                    var menu = new GenericMenu();
                    menu.AddItem(new GUIContent("打开原稿"), false, () => Queue(() => Navigate(path)));
                    menu.AddItem(new GUIContent("在项目中定位"), false,
                        () => EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<TextAsset>(path)));
                    menu.AddItem(new GUIContent("复制资源键"), false, () => EditorGUIUtility.systemCopyBuffer = key);
                    menu.ShowAsContext();
                    e.Use();
                }
            }
            GUI.EndScrollView();
        }

        // A route label and filter membership are one decision. Never derive
        // availability from translated UI text, a prior result or a row number.
        private readonly Dictionary<int, (GUIContent hint, ReplayScope? scope)> routeHints = new();
        private (WorkbenchScript script, int revision, ulong imported, bool blocked) hintSource;

        private void SyncRouteHints()
        {
            var source = (script, draft.Revision, WorkbenchImports.Revision, pending || stale || AdjustingPlate);
            if (source == hintSource) return;
            hintSource = source;
            routeHints.Clear();
            if (replayScope != ReplayScope.All) listed = null;
        }

        internal GUIContent RouteHint(int index) => RouteRow(index).hint;

        private (GUIContent hint, ReplayScope? scope) RouteRow(int index)
        {
            if (!WorkbenchExchange.PairedProject)
                return (Tip(script.Beats[index].Label, WorkbenchExchange.LocalOnly), null);
            SyncRouteHints();
            if (routeHints.TryGetValue(index, out var cached)) return cached;
            GUIContent hint;
            ReplayScope? scope = null;
            var beat = script.Beats[index];
            int checkpoint = WorkbenchCheckpoint.Handoff(script, index);
            string kind = beat.Label + "·";
            if (hintSource.blocked || script.Revision != draft.Revision)
                hint = Tip(kind + "待核", AdjustingPlate ? PlateScope : "请先处理输入、原稿冲突或草稿版本。");
            else if (checkpoint != 0)
                hint = draft.Changed ? Tip(kind + "受限", "隔离检查点仅支持已核对的原稿。")
                    : Tip(kind + "检查", $"独立核验工程 · 第 {checkpoint} 行接手，仍须校验版本和实际分支。");
            else
            {
                string reason = WorkbenchGameRoute.Selection(script, index, false, out var plan);
                if (reason != null) hint = Tip(kind + "受限", reason);
                else
                {
                    scope = plan.line == plan.selected ? ReplayScope.Direct : ReplayScope.Earlier;
                    hint = Tip(kind + (scope == ReplayScope.Direct ? "回放" : "前停"), WorkbenchGameRoute.EntryHint(plan));
                }
            }
            return routeHints[index] = (hint, scope);
        }

        private bool HasRouteLabel(Beat beat) => beat.Kind == BeatKind.Speech ||
            WorkbenchGameRoute.Handoff(script, beat.Index) != beat.Index;

        internal IEnumerable<Beat> ScreenplayMatches(string query, ReplayScope scope) =>
            ScreenplayRows.Select(script.Beats, query, scope,
                i => HasRouteLabel(script.Beats[i]) ? RouteRow(i).scope : null);

        private void StepRow(int step)
        {
            if (view != Screenplay || (search.Length == 0 && replayScope == ReplayScope.All))
            {
                Go(selected + step);
                return;
            }
            ListRows();
            int target = ScreenplayRows.Adjacent(visible.Select(row => row.index), selected, step);
            if (target != selected) Go(target);
        }

        private void ListRows()
        {
            if (replayScope != ReplayScope.All) SyncRouteHints();
            if (script == listed && view == listedView && listedSearch == search && replayScope == listedScope) return;
            listedScope = replayScope;
            listed = script;
            listedView = view;
            listedSearch = search;
            visible.Clear();
            if (view == Screenplay)
            {
                foreach (var beat in ScreenplayMatches(search, replayScope))
                    visible.Add((beat.Index, beat.Label, beat.Summary, default, 0));
                return;
            }
            if (view == Problems)
            {
                foreach (var issue in script.Issues.OrderByDescending(i => i.Blocking))
                    visible.Add((issue.Index, issue.Blocking ? "错误" : "提示", issue.Message, issue.Blocking ? Removed : default, issue.Ordinal));
                return;
            }
            foreach (Beat beat in script.Beats)
            {
                if (view == Diff)
                {
                    if (!beat.Row.Changed) continue;
                    if (beat.Row.sourceLine != 0)
                        visible.Add((beat.Index, "− 原 " + beat.Row.sourceLine, beat.Row.original, Removed, 0));
                    visible.Add((beat.Index, "+ 草稿", beat.Text, Added, 0));
                }
                else if (view == Cues)
                {
                    foreach (var cue in beat.Cues.Where(InTrack))
                    {
                        string category = cue.Media ? "画面" : cue.Effect ? "效果" : cue.Operation == "wait" ? "等待" :
                            cue.Audio || cue.Operation.StartsWith("stop", StringComparison.Ordinal) ? "声音" : "角色";
                        visible.Add((beat.Index, category, (cue.Call.ExplicitWait ? "等待 · " : "") +
                            CueFields.Label(cue) + "    " + cue.Call.Raw.Trim(), default, cue.Call.Ordinal));
                    }
                }
            }
        }

        private void DrawRows(Rect area)
        {
            GUI.BeginGroup(area);
            GUI.Box(new Rect(0, 0, area.width, Bar), GUIContent.none, EditorStyles.toolbar);
            int mode = GUI.Toolbar(new Rect(0, 0, Mathf.Min(300, area.width - 8), Bar), view,
                new[] { "分镜", "演出轨", "差异", "问题 " + script.Issues.Count }, EditorStyles.toolbarButton);
            if (mode != view) SwitchView(mode);
            float y = Bar;
            if (view == Screenplay)
            {
                Rect find = new(5, Bar + 3, area.width - 150, 19);
                GUI.SetNextControlName("SearchLines");
                string next = EditorGUI.TextField(find, search, EditorStyles.toolbarSearchField);
                if (focusSearch) { EditorGUI.FocusTextInControl("SearchLines"); focusSearch = false; }
                if (next != search) { search = next; rowsScroll = Vector2.zero; }
                void Scope(int offset, ReplayScope option, string title, string hint)
                {
                    bool active = replayScope == option;
                    if (GUI.Toggle(new Rect(find.xMax + offset, find.y, 46, 19), active,
                        Tip(title, hint), EditorStyles.toolbarButton) == active) return;
                    replayScope = active ? ReplayScope.All : option;
                    rowsScroll = Vector2.zero;
                    revealRow = true;
                    GUI.FocusControl(null);
                }
                if (WorkbenchExchange.PairedProject)
                {
                    Scope(4, ReplayScope.Direct, "回放", "只看可请求在本行接手的对白。仍须在隔离工程核验。↑↓ 逐项定位。");
                    Scope(50, ReplayScope.Earlier, "前停", "只看需要先在前一处接手的目标。接手后仍须确认并观察。");
                }
                else GUI.Label(new Rect(find.xMax + 5, find.y, 91, 19), Tip("本地创作", WorkbenchExchange.LocalOnly),
                    EditorStyles.centeredGreyMiniLabel);
                if (Tool(new Rect(find.xMax + 96, find.y, 46, 19), "全部", "清除文字和回放筛选并定位所选行"))
                { search = ""; replayScope = ReplayScope.All; revealRow = true; }
                y += 25;
            }
            else
            {
                string hint = view == Diff ? "− 原稿   + 草稿    仅副本 · 正式写入未开放" :
                    view == Cues ? "Alt+↑↓ 逐条演出    单击编辑    双击定位分镜    蓝线为当前行末尾" : "错误会阻止导出，旧稿问题保留供核对";
                if (view == Diff && !WorkbenchExchange.IsReceiver)
                {
                    using (new EditorGUI.DisabledScope(stale || pending || !draft.Changed || script.Blocked || AdjustingPlate))
                        if (Tool(new Rect(4, y, 72, Bar), "保存草稿", "逐项核验后保存本机草稿，不会写入原稿或送审。"))
                            Queue(() => ShowLocalDraft(false));
                    using (new EditorGUI.DisabledScope(stale || pending || AdjustingPlate))
                        if (Tool(new Rect(76, y, 72, Bar), "恢复草稿", "从同一原稿核对本机草稿，确认后可整体撤销。"))
                            Queue(() => ShowLocalDraft(true));
                    using (new EditorGUI.DisabledScope(stale || pending || !draft.Changed || script.Blocked || AdjustingPlate ||
                        CheckingBranches || !string.IsNullOrEmpty(sentTicket)))
                        if (Tool(new Rect(148, y, 90, Bar), "副本试应用",
                            "仅限已核对的主线坐标与立绘。逐项确认后在本机副本切换剧本与映射，复读并回滚。不会写入原稿或送审。"))
                            Queue(ShowApplyTrial);
                    y += Bar;
                    using (new EditorGUI.DisabledScope(stale || pending || AdjustingPlate || CheckingBranches ||
                        !string.IsNullOrEmpty(sentTicket) || WorkbenchGameRoute.Busy))
                    {
                        using (new EditorGUI.DisabledScope(!draft.Changed || script.Blocked))
                            if (Tool(new Rect(4, y, 105, Bar), "应用到新副本", "核对全部坐标、立绘与映射后，保留可撤回的本机版本。不会写入正式资源。"))
                                Queue(() => ShowCopy(false));
                        if (Tool(new Rect(109, y, 92, Bar), "副本记录", "重开本机副本，逐项核对后撤回或重做。当前编辑区不参与切换。"))
                            Queue(() => ShowCopy(true));
                    }
                    if (area.width >= 530)
                        GUI.Label(new Rect(208, y, area.width - 300, Bar), "本机缓存 · 正式写入关闭", EditorStyles.miniLabel);
                }
                else GUI.Label(new Rect(6, y, area.width - (view == Diff ? 96 : 12), Bar), hint, EditorStyles.miniLabel);
                if (view == Diff && Tool(new Rect(area.width - 84, y, 80, Bar), CheckingBranches ? "分支核对" : "整版预检",
                    CheckingBranches ? "核对逻辑字段、结果正文及原稿路径。不执行条件、不代选或写入已读。" :
                    "核对单段对白或开场分段正文、角色坐标及现有立绘键，检查双语剧本与整版映射。只读，不送审。"))
                    Queue(ShowPreflight);
                y += Bar;
            }
            ListRows();
            if (view == Screenplay && replayScope != ReplayScope.All && area.width >= 340)
                GUI.Label(new Rect(area.width - 40, 0, 40, Bar),
                    Tip($"{visible.Count} 项", "筛选结果数量，不代表已试演或已通过核验。"), EditorStyles.centeredGreyMiniLabel);
            var body = new Rect(0, y, area.width, area.height - y);
            if (visible.Count == 0)
            {
                string empty = view == Diff ? "草稿与原稿一致。" : view == Problems ? "未发现已知问题。" :
                    replayScope == ReplayScope.All ? "没有匹配行。" :
                    hintSource.blocked || script.Revision != draft.Revision ? "输入或版本待核，已暂停筛选。" :
                    search.Length != 0 ? "没有匹配入口，请检查筛选文字。" :
                    "无此类入口。切至“全部”查看各行限制。";
                GUI.Label(new Rect(10, y + 7, area.width - 20, Bar), empty, EditorStyles.centeredGreyMiniLabel);
            }
            if (revealRow)
            {
                int index = visible.FindIndex(v => v.index == selected && (v.call == 0 || ordinal == 0 || v.call == ordinal));
                if (index < 0 && view == Cues) index = visible.FindLastIndex(v => v.index < selected);
                float topY = index * Line;
                if (index >= 0 && (topY < rowsScroll.y || topY + Line > rowsScroll.y + body.height))
                    rowsScroll.y = Mathf.Max(0, topY - body.height * 0.37f);
                revealRow = false;
            }
            float w = body.width - 16;
            rowsScroll = GUI.BeginScrollView(body, rowsScroll, new Rect(0, 0, w, visible.Count * Line));
            int from = Mathf.Max(0, Mathf.FloorToInt(rowsScroll.y / Line));
            for (int i = from; i < visible.Count && i <= from + body.height / Line + 1; i++)
            {
                var item = visible[i];
                var beat = script.Beats[item.index];
                Rect row = new(0, i * Line, w, Line);
                if (i % 2 == 1) EditorGUI.DrawRect(row, Stripe);
                if (item.color.a > 0) EditorGUI.DrawRect(row, item.color);
                if (item.index == selected && (item.call == 0 || item.call == ordinal))
                {
                    if (view == Diff) EditorGUI.DrawRect(new Rect(3, row.y, 2, Line), Accent);
                    else EditorGUI.DrawRect(row, SelectionColor);
                }
                if (view == Cues && item.index <= selected && (i + 1 == visible.Count || visible[i + 1].index > selected))
                    EditorGUI.DrawRect(new Rect(0, row.yMax - 2, w, 2), Accent);
                if (beat.Row.Changed) EditorGUI.DrawRect(new Rect(0, row.y, 3, Line), Changed);
                GUI.Label(new Rect(6, row.y, 36, Line), (item.index + 1).ToString(), EditorStyles.miniLabel);
                bool showRoute = view == Screenplay && HasRouteLabel(beat);
                if (showRoute) GUI.Label(new Rect(43, row.y, 59, Line), RouteHint(beat.Index), EditorStyles.miniBoldLabel);
                else GUI.Label(new Rect(43, row.y, 59, Line), item.prefix, EditorStyles.miniBoldLabel);
                float x = 102;
                if (view == Screenplay)
                {
                    x += Mathf.Min(beat.Arms.Count, 4) * 10;
                    if (!string.IsNullOrEmpty(beat.Speaker))
                    {
                        float speakerWidth = Mathf.Min(128, w * 0.21f);
                        GUI.Label(new Rect(x, row.y, speakerWidth - 3, Line),
                            Tip(beat.Speaker, beat.Parsed.speakerData.rawData), EditorStyles.boldLabel);
                        x += speakerWidth;
                    }
                }
                FitLabel(new Rect(x, row.y, w - x - 3, Line), item.text, EditorStyles.label);
                Event e = Event.current;
                if (!row.Contains(e.mousePosition)) continue;
                if (e.type == EventType.MouseDown && e.button == 0)
                {
                    bool linked = e.clickCount == 2;
                    Queue(() =>
                    {
                        if (linked) { search = ""; SwitchView(Screenplay); }
                        if (item.call > 0) FocusCommand(item.index, item.call);
                        else Go(item.index);
                    });
                    e.Use();
                }
                else if (e.type == EventType.ContextClick) { RowMenu(item.index); e.Use(); }
            }
            GUI.EndScrollView();
            GUI.EndGroup();
        }

        private void RowMenu(int row, int number = 0)
        {
            var beat = script.Beats[row];
            var menu = new GenericMenu();
            foreach (var cue in beat.Cues.Where(c => (number == 0 || c.Call.Ordinal == number) && CueFields.CanEdit(catalog, c)))
            {
                int position = cue.Call.Ordinal;
                menu.AddItem(new GUIContent($"编辑指令/{position}   {CueFields.Label(cue)}   {cue.Name}"), false,
                    () => Queue(() => FocusCommand(row, position)));
            }
            menu.AddItem(new GUIContent("定位分镜"), false, () => Queue(() =>
                { search = ""; SwitchView(Screenplay); Go(row); }));
            menu.AddItem(new GUIContent("编辑原文"), false, () => Queue(() =>
                { if (LeaveProposal()) { SelectRow(row); inspector = Raw; } }));
            menu.AddItem(new GUIContent("在此行前添加指令"), false, () => Queue(() =>
                { if (LeaveProposal()) { SelectRow(row); inspector = Insert; } }));
            menu.AddItem(new GUIContent("复制此行"), false, () => EditorGUIUtility.systemCopyBuffer = beat.Text);
            if (beat.Target != null)
                menu.AddItem(new GUIContent("打开目标章节"), false, () => Queue(() => Navigate(beat.Target)));
            if (beat.Row.Changed)
                menu.AddItem(new GUIContent("还原此行"), false, () => Queue(() => Revert(row)));
            menu.ShowAsContext();
        }

        private float inspectorWidth;
        private GUIStyle linkStyle;

        private Rect WrappedRect(GUIContent label, GUIStyle style)
        {
            float height = Mathf.Max(EditorGUIUtility.singleLineHeight,
                Mathf.Ceil(style.CalcHeight(label, inspectorWidth - 6)));
            return GUILayoutUtility.GetRect(inspectorWidth, height, GUILayout.ExpandWidth(false));
        }

        private void InspectorText(string body)
        {
            var text = Tip(body, body);
            var style = EditorStyles.wordWrappedLabel;
            GUI.Label(WrappedRect(text, style), text, style);
        }

        private void DrawInspector(Rect r)
        {
            GUILayout.BeginArea(r);
            if (markerHits != null)
            {
                pickerScroll = EditorGUILayout.BeginScrollView(pickerScroll);
                GUILayout.BeginVertical(GUILayout.Width(r.width - 21));
                DrawCallSelector();
                EditorGUILayout.LabelField("按数字键选择，Esc 返回", EditorStyles.miniLabel);
                GUILayout.EndVertical();
                EditorGUILayout.EndScrollView();
                GUILayout.EndArea();
                return;
            }
            int mode = GUILayout.Toolbar(inspector, new[] { "属性", "插入", "原文", "舞台" }, EditorStyles.toolbarButton);
            if (mode != inspector) Queue(() => SwitchInspector(mode));
            inspectorWidth = Mathf.Floor(r.width - Mathf.Max(14, GUI.skin.verticalScrollbar.fixedWidth) - 9);
            inspectorScroll.x = 0;
            inspectorScroll = GUILayout.BeginScrollView(inspectorScroll, false, true, GUIStyle.none, GUI.skin.verticalScrollbar);
            GUILayout.BeginVertical(GUILayout.Width(inspectorWidth), GUILayout.MaxWidth(inspectorWidth));
            bool outside = view == Screenplay && (replayScope != ReplayScope.All || search.Length > 0) &&
                !visible.Exists(row => row.index == selected);
            EditorGUILayout.LabelField($"第 {selected + 1} 行  /  {Current.Label}" + (outside ? " · 筛选外" : "") +
                (pending ? "  ·  输入待应用" : Current.Row.Changed ? "  ·  已修改" : ""), EditorStyles.boldLabel);
            DrawConflictPatch();
            if (selected != 0 && draft.SourceProblem != null)
                EditorGUILayout.HelpBox(draft.SourceProblem, MessageType.Warning);
            foreach (var issue in script.Issues.Where(i => i.Index == selected))
            {
                EditorGUILayout.HelpBox(issue.Message, issue.Blocking ? MessageType.Error : MessageType.Warning);
                if (issue.StopLine > 0 && !pending &&
                    GUILayout.Button($"查看第 {issue.StopLine} 行 · 停止指令 {issue.StopOrdinal}"))
                    Queue(() => FocusCommand(issue.StopLine - 1, issue.StopOrdinal));
                if (issue.Earlier == 0 || pending) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button($"查看指令 {issue.Earlier}")) Queue(() => FocusCommand(issue.Index, issue.Earlier));
                    if (GUILayout.Button($"查看覆盖指令 {issue.Ordinal}")) Queue(() => FocusCommand(issue.Index, issue.Ordinal));
                }
            }
            if (Current.Arms.Count > 0)
                EditorGUILayout.HelpBox("按选中分支预览，不求值或提交选择。", MessageType.None);
            else if (stage.Notes.FirstOrDefault()?.StartsWith("未执行分支条件") == true)
                EditorGUILayout.HelpBox(stage.Notes[0], MessageType.None);
            if (inspector == Properties)
            {
                LayoutInspector();
                DrawCallSelector();
                if (!WorkbenchExchange.IsReceiver && ActiveCue?.Operation == "setlayermedia" && Current.Cues.Count == 1 &&
                    GUILayout.Button(Tip("在工作稿制作此槽占位", "从当前中文稿快照打开镜头，不改原稿。")))
                    Queue(() => WorkbenchSceneWindow.ShowScene(this, selected + 1));
            }
            if (inspector == Layers) DrawLayerList();
            else
            {
                float oldWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = Mathf.Min(105, r.width * 0.34f);
                if (ReadOnlyFlow && inspector != Insert) EditorGUILayout.HelpBox(FlowReason, MessageType.Info);
                using (new EditorGUI.DisabledScope(!draft.CanEdit || stale || (ReadOnlyFlow && inspector != Insert)))
                {
                    EditorGUI.BeginChangeCheck();
                    if (inspector == Raw)
                        raw = EditorGUILayout.TextArea(raw, EditorStyles.textArea, GUILayout.MinHeight(105));
                    else if (inspector == Insert)
                    {
                        cueTree ??= Watch(cueFields);
                        cueTree.Draw(false);
                    }
                    else if (EditCue)
                    {
                        editTree ??= Watch(editFields);
                        editTree.Draw(false);
                    }
                    else if (fields.Logical != null) DrawLogicFields();
                    else if (fields.Available && ordinal == 0)
                    {
                        lineTree ??= Watch(fields);
                        lineTree.Draw(false);
                        if (fields.Parts != null) DrawSpokenParts();
                    }
                    if (EditorGUI.EndChangeCheck()) RecordInput();
                    if (CueForm || inspector == Raw || (fields.Available && ordinal == 0))
                    {
                        if (draft.Changed && WorkbenchCatalog.Key(draft.SourcePath) == WorkbenchGameRoute.Key &&
                            (inspector == Insert || !Current.Row.Changed))
                        {
                            bool pair = inspector != Insert && draft.Rows.Count > 75 && draft.Rows.Count(r => r.Changed) == 1 &&
                                ((selected == 70 && draft.Rows[75].Changed) || (selected == 75 && draft.Rows[70].Changed));
                            EditorGUILayout.HelpBox(pair ? "可联合试演第 71 行对白与第 76 行横坐标。请保留纵坐标和时序。" :
                                "继续编辑可保留并导出全部改动，但组合超出当前游戏试演范围。", pair ? MessageType.Info : MessageType.Warning);
                        }
                        if (reviewMessage != null) EditorGUILayout.HelpBox(reviewMessage, MessageType.Warning);
                        GUILayout.BeginHorizontal();
                        if (reviewMessage != null)
                        {
                            if (GUILayout.Button("保留同层覆盖并应用")) Queue(ConfirmWrites);
                        }
                        else if (GUILayout.Button(inspector == Insert ? "插入到此行之前" : "应用到草稿"))
                            Queue(() => Apply(inspector));
                        if (GUILayout.Button("重置输入", GUILayout.Width(72))) Queue(() =>
                        { int keep = ordinal; SelectRow(selected); SelectCommand(keep); });
                        GUILayout.EndHorizontal();
                    }
                }
                using (new EditorGUI.DisabledScope(!draft.CanEdit || stale))
                    if (Current.Row.Changed && GUILayout.Button("还原此行")) Queue(() => Revert(selected));
                EditorGUIUtility.labelWidth = oldWidth;
                if (CueForm) DrawCommandInfo();
                DrawMix();
                if (inspector == Properties) DrawEvidence();
                if (inspector == Insert)
                {
                    EditorGUILayout.HelpBox("连演从本段第一条指令起预演。遮罩使用项目转场材质。叠图按游戏秒渐变。", MessageType.None);
                }
            }
            GUILayout.Space(6);
            EditorGUILayout.LabelField("当前草稿行", EditorStyles.boldLabel);
            InspectorText(Current.Text);
            if (Current.Row.Changed && Current.Row.sourceLine != 0)
                EditorGUILayout.HelpBox("原稿\n" + Current.Row.original, MessageType.None);
            if (!stale && script.Reading is { Reviewed: not null } reading)
            {
                if (script.Temporary?.Lines is { } projected && selected < projected.Length &&
                    Current.Row.Changed && projected[selected] != Current.Row.text)
                    EditorGUILayout.HelpBox($"草稿临时读取 · 第 {selected + 1} 行（未写盘、未试演）\n" +
                        projected[selected], MessageType.Warning);
                int original = Current.Row.sourceLine;
                if (original > 0 && original <= reading.ImportedLines.Length &&
                    Current.Row.original != reading.ImportedLines[original - 1])
                    EditorGUILayout.HelpBox($"现行游戏读取的原稿 · 第 {original} 行\n" +
                        reading.ImportedLines[original - 1], MessageType.Warning);
            }
            if (Current.Target != null && GUILayout.Button("打开目标章节")) Queue(() => Navigate(Current.Target));
            if (File.Exists(draft.SavedDraftPath) && GUILayout.Button(Tip("显示上次本机草稿（.gfdraft）", draft.SavedDraftPath)))
                EditorUtility.RevealInFinder(draft.SavedDraftPath);
            if (File.Exists(draft.LastExport) && GUILayout.Button(Tip("在文件夹中显示上次剧本副本（.txt）", draft.LastExport)))
                EditorUtility.RevealInFinder(draft.LastExport);
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        internal void VisitLogic(WorkbenchScript owner, int index)
        {
            if (owner != script || index < 0 || index >= script.Beats.Count || owner.Revision != draft.Revision ||
                stale || pending || AdjustingPlate || !draft.Current)
                throw new InvalidOperationException("当前输入、原稿或引用发生变化，请先检查草稿。");
            search = "";
            inspector = Properties;
            SwitchView(Screenplay);
            SelectRow(index);
        }

        private void DrawLogicLinks()
        {
            var block = script.Flow.Containing(selected);
            if (block == null && !Current.Text.Contains(VariableStore.VARIABLE_ID)) return;
            var snapshot = script;
            void Link(int index, string label, string help)
            {
                linkStyle ??= new GUIStyle(EditorStyles.miniButton)
                {
                    fixedHeight = 0, wordWrap = true, alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(6, 5, 3, 3)
                };
                var content = Tip(label, help);
                using (new EditorGUI.DisabledScope(index == selected || pending || stale || AdjustingPlate))
                    if (GUI.Button(WrappedRect(content, linkStyle), content, linkStyle))
                        Queue(() => VisitLogic(snapshot, index));
            }
            if (block != null)
            {
                EditorGUILayout.LabelField("分支原文 · 不预测结果", EditorStyles.boldLabel);
                if (Current.Kind != BeatKind.Condition && CheckingBranches && !stale && !draft.Changed && catalog.MapIssue == null &&
                    WorkbenchBranchReview.MissingResult(block, index => catalog.SingleUnit(draft, index)) is string missing)
                    EditorGUILayout.HelpBox(missing, MessageType.Warning);
                foreach (var link in WorkbenchLogic.Targets(script.Beats, block))
                    Link(link.Target, link.Label, link.Label + "\n只定位剧本原文，不触发选择或跳转游戏。");
            }
            var logic = script.Logic;
            var keys = logic.Names(selected);
            if (block != null) keys = keys.Concat(logic.Names(block.Header)).Distinct(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                var sites = logic.References(key);
                EditorGUILayout.LabelField(Tip(key + " · " + sites.Count + " 处" +
                        (sites.Any(u => u.Assignment) ? "" : " · 未核实直接赋值"),
                    "仅列出本稿同拼写的位置，不推断当前值、执行顺序或初始化状态。"), EditorStyles.boldLabel);
                foreach (var use in sites)
                {
                    string raw = script.Beats[use.Index].Text;
                    Link(use.Index, $"第 {use.Index + 1} 行 · {use.Role}  {raw.Trim()}",
                        $"第 {use.Index + 1} 行第 {use.Column} 列 · {use.Raw}\n{raw}");
                }
            }
            if (logic.Uncertain(selected))
                EditorGUILayout.HelpBox("变量拼写无法安全关联。请检查原文，不按名称前缀推断。", MessageType.Warning);
        }

        private void DrawEvidence()
        {
            foreach (var cue in Current.Cues.Where(c => ordinal == 0 || c.Call.Ordinal == ordinal))
            {
                string origin = $"{cue.Source.Resource} · 第 {cue.Source.Line} 行 · 指令 {cue.Source.Order}\n{cue.Source.Text}";
                EditorGUILayout.LabelField(Tip($"第 {cue.Call.Column} 列   ·   行内 {cue.Call.Ordinal}   ·   " +
                    (cue.Blocking ? "等待返回" : "发出指令"), origin));
                EditorGUILayout.LabelField(cue.Call.Raw.Trim(), EditorStyles.wordWrappedLabel);
                if (!cue.Supported)
                {
                    EditorGUILayout.HelpBox("无法可靠投影，保留原文。", MessageType.None);
                    continue;
                }
                if (cue.Asset) using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("引用资源", cue.Asset, typeof(UnityEngine.Object), false);
                if (cue.Media)
                    EditorGUILayout.LabelField($"图层 {cue.Layer}   " + (cue.Immediate ? "立即" : $"速度 × {cue.Speed:0.###}"));
#if GOLDFISH_PRESENTATION_KIT
                if (cue.Media) DrawPresentation(cue);
#endif
                if (cue.Audio) EditorGUILayout.LabelField($"音量 {cue.Amount:0.##}   " + (cue.Loop ? "循环" : "单次"));
            }
            if (Current.Kind == BeatKind.Speech)
            {
                int n = 0;
                foreach (var segment in Current.Parsed.dialoguesData.segments)
                {
                    EditorGUILayout.LabelField($"片段 {++n}  ·  {segment.signalDelay:0.##} 秒  ·  × {segment.speechSpeed:0.##}",
                        EditorStyles.miniLabel);
                    InspectorText(segment.dialogues);
                }
            }
            DrawLogicLinks();
            if (!ReadOnlyFlow && !fields.Available && !EditCue && GUILayout.Button("按原文编辑")) Queue(() => SwitchInspector(Raw));
            GUILayout.Space(4);
            if (Current.Kind == BeatKind.Speech || WorkbenchGameRoute.Handoff(script, selected) != selected) DrawGamePreview();
            EditorGUILayout.LabelField("来源与片段", EditorStyles.boldLabel);
            string key = WorkbenchCatalog.Key(draft.SourcePath);
            EditorGUILayout.LabelField(string.IsNullOrEmpty(key) ? "独立副本 · " + Path.GetFileName(draft.SourcePath) : key,
                EditorStyles.wordWrappedLabel);
            if (script.Version != null) EditorGUILayout.LabelField(Tip("原稿版本  " + script.Version.Substring(0, 12), script.Version));
            if (!stale && script.Reading is { Reviewed: not null } reading)
            {
                string original = reading.Reviewed.ExecutionVersion, game = reading.Observed.ExecutionVersion;
                EditorGUILayout.LabelField(Tip("核验原稿 · " + draft.EncodingLabel + "  " + original.Substring(0, 12), original));
                EditorGUILayout.LabelField(Tip("现行游戏 · Unity 导入  " + game.Substring(0, 12), game));
                if (draft.Changed)
                    EditorGUILayout.LabelField("以上仅对应原稿。草稿未核验，隔离试演仍用 Unity 导入。", EditorStyles.wordWrappedLabel);
            }
            EditorGUILayout.HelpBox(stale ? "源文件冲突，原有片段标识暂不显示。" : catalog.MapIssue ?? (draft.Changed ? "草稿版本尚未映射，导出不生成新标识。" :
                catalog.Binding(draft, selected) ?? "本行无已核验片段标识。"), MessageType.None);
        }

        internal void BeginCheckpoint()
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            PauseTimeline();
            WorkbenchCheckpoint.Start(script, selected, pending || stale);
        }

        private void DrawSpokenParts()
        {
            var parts = fields.Parts;
            if (fields.InputKey != parts.Origin || fields.Spoken?.Length != parts.Count)
            {
                EditorGUILayout.HelpBox("正文输入已失效，请放弃输入后重新选择。", MessageType.Warning);
                return;
            }
            EditorGUILayout.LabelField(WorkbenchExchange.PairedProject
                ? $"保留原有等待和语速。仅改一段可请求试演，读完第 {parts.Count} 段后接手。"
                : $"共 {parts.Count} 段，保留原有等待和语速。",
                EditorStyles.wordWrappedMiniLabel);
            for (int i = 0; i < parts.Count; ++i)
            {
                EditorGUILayout.LabelField(parts.Label(i), EditorStyles.miniBoldLabel);
                using (new EditorGUI.DisabledScope(!parts.Writable(i)))
                    fields.Spoken[i] = EditorGUILayout.TextArea(fields.Spoken[i], EditorStyles.textArea,
                        GUILayout.MinHeight(EditorGUIUtility.singleLineHeight * 2));
            }
        }

        private void DrawGamePreview()
        {
            string scope = ScriptScope;
            if (scope.Length != 0) EditorGUILayout.HelpBox(scope, MessageType.None);
            if (!WorkbenchExchange.PairedProject)
            {
                EditorGUILayout.HelpBox(WorkbenchExchange.LocalOnly, MessageType.None);
                return;
            }
            int checkpoint = WorkbenchCheckpoint.Handoff(script, selected);
            if (checkpoint != 0)
            {
                if (layoutCue?.preset > 0)
                {
                    EditorGUILayout.HelpBox("检查点尚不携带本句布局，当前仅预演舞台。", MessageType.Info);
                    return;
                }
                EditorGUILayout.HelpBox(WorkbenchCheckpoint.RecordedBranch
                    ? $"第 {checkpoint} 行第 1 段 · 恢复已选分支\n仅使用已核对的隔离试演记录。不会重新选择或重复结算。"
                    : checkpoint == selected + 1
                    ? $"隔离检查点核验 · 第 {selected + 1} 行第 1 段\n仅限已核对的演出样本和原稿。不会回放此前完整章节。"
                    : $"目标第 {selected + 1} 行 · 第 {checkpoint} 行接手\n需在游戏中选择。将按实际条件继续，可能进入另一分支。",
                    MessageType.Info);
                using (new EditorGUI.DisabledScope(stale || pending || draft.Changed || EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("在游戏中预览此处 · 已核验检查点"))
                        Queue(() =>
                        {
                            try { BeginCheckpoint(); }
                            catch (Exception ex) { status = "检查点无法使用 · " + ex.Message; }
                        });
                return;
            }
            int entry = WorkbenchGameRoute.Handoff(script, selected);
            string reason = WorkbenchGameRoute.Selection(script, selected, pending || stale, out var route);
            bool receiver = WorkbenchExchange.IsReceiver;
            if (AdjustingPlate) reason = PlateScope;
            if (!string.IsNullOrEmpty(layoutFileIssue) || layoutIssue != null && WorkbenchDialogueLayout.At(draft, Current.Row.sourceLine) != null)
                reason = "请先核对本地对白布局。";
            if (englishLayout) reason = "本句英文仅用于舞台预演。请切回中文主稿，再从这里试玩。";
            if (reason == null && receiver) reason = WorkbenchGameRoute.Isolation();
            if (reason == null)
            {
                string label = draft.Changed ? "隔离草稿" : "原稿隔离副本";
                EditorGUILayout.LabelField(label + $"  ·  选中第 {selected + 1} 行", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(WorkbenchGameRoute.EntryHint(route), EditorStyles.wordWrappedLabel);
            }
            else reason = $"第 {selected + 1} 行暂不可试演 · " + reason;
            using (new EditorGUI.DisabledScope(reason != null))
                if (GUILayout.Button(Tip("在游戏中预览此处", "从主菜单开始新游戏，逐段推进。到达核验片段后交还输入。")))
                    Queue(() =>
                    {
                        try
                        {
                            if (receiver) BeginGamePreview();
                            else SendPreview(true);
                        }
                        catch (Exception ex) { status = "试演无法启动 · " + ex.Message; }
                    });
            if (!receiver)
            {
                DrawTransfer();
                if (reason == null) reason = "由本地独立工程接收，在该工程的游戏视图中接手。不会启动或切换编辑器。";
            }
            string sourceMode = draft.Changed
                ? "隔离草稿 · " + (entry == 70 && script.Beats.Count > 75 && script.Beats[75].Row.Changed
                    ? script.Beats[70].Row.Changed ? "第 71 行对白与第 76 行移动" : "第 76 行移动预演" : "当前对白预演") + " · 不继承已读。禁止存档。\n" : "原稿隔离副本 · 不记录进度。\n";
            EditorGUILayout.HelpBox(reason ?? sourceMode + $"从主菜单回放中文开场至第 {route.line} 行，第 {route.segment} 段。到达后在游戏视图接管。",
                MessageType.None);
            if (WorkbenchGameRoute.HasResult && GUILayout.Button("核对上次试演版本"))
                Queue(() => status = WorkbenchGameRoute.ReviewResult(script, selected, pending || stale) ??
                    "当前版本与上次接手时一致 · " + WorkbenchGameRoute.Status);
            if (!string.IsNullOrEmpty(WorkbenchTrialStore.Notice))
                EditorGUILayout.HelpBox(WorkbenchTrialStore.Notice, MessageType.Info);
            if (!WorkbenchGameRoute.Busy && WorkbenchGameRoute.Status.StartsWith("试演已停止", StringComparison.Ordinal))
                EditorGUILayout.HelpBox(WorkbenchGameRoute.Status, MessageType.Warning);
        }

        internal void BeginGamePreview()
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            PauseTimeline();
            WorkbenchGameRoute.Start(script, selected, pending || stale);
        }

        private void DrawLayerList()
        {
            EditorGUILayout.LabelField("画面与角色 · 目标状态", EditorStyles.boldLabel);
            foreach (var image in stage.Images)
                if (GUILayout.Button($"{image.Cue.Panel}  /  {image.Cue.Layer}   {image.Cue.Key}", EditorStyles.miniButton))
                    Queue(() => Go(image.Line));
            foreach (var actor in stage.Actors)
            {
                EditorGUILayout.LabelField(actor.Name, actor.Framing(), EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"位置 {actor.Position.x:0.###}, {actor.Position.y:0.###}    缩放 {actor.Scale:0.##}    顺序 {actor.Priority}");
                for (int i = 0; i < actor.Layers.Count; i++)
                {
                    var sprite = actor.Layers[i].Sprite;
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Label("图层 " + i, EditorStyles.miniLabel, GUILayout.Width(52));
                    if (sprite)
                    {
                        var label = Tip(sprite.name, "在项目中定位 · " + AssetDatabase.GetAssetPath(sprite));
                        if (GUILayout.Button(label, EditorStyles.objectField)) EditorGUIUtility.PingObject(sprite);
                    }
                    else GUILayout.Label("空", EditorStyles.miniLabel);
                    EditorGUILayout.EndHorizontal();
                }
                if (GUILayout.Button("设置位置或表情")) Queue(() => PrepareActor(actor.Name));
            }
            foreach (var pair in stage.Tracks)
                FitLabel(EditorGUILayout.GetControlRect(), $"声音通道 {pair.Key}  ·  {pair.Value.Key}", EditorStyles.label);
            EditorGUILayout.LabelField("回忆叠图", stage.Memory ? "显示" : "隐藏");
            EditorGUILayout.LabelField("显像管效果", stage.Crt ? "开启 · 未渲染" : "关闭");
            foreach (string note in stage.Notes.Distinct()) EditorGUILayout.HelpBox(note, MessageType.Warning);
        }

        private void DrawMix()
        {
            if (timeline?.Mix is not { Sounds: { Count: > 0 } } mix || !timeline.Active) return;
            GUILayout.Space(4);
            EditorGUILayout.LabelField("静音预演  ·  音量与播放位置", EditorStyles.boldLabel);
            float t = timeline.Seconds;
            foreach (var voice in mix.Sounds)
            {
                if (voice.Start > t || voice.Stop + voice.Release < t) continue;
                float level = voice.Level(t), at = voice.Position(t);
                string position = at < 0 ? "前段相位未知" : $"{at:0.00} / {voice.Clip.length:0.00} 秒";
                FitLabel(EditorGUILayout.GetControlRect(), voice.Bus + "   " + voice.Cue.Key, EditorStyles.label);
                var box = EditorGUILayout.GetControlRect(false, 36);
                EditorGUI.DrawRect(box, Stripe);
                var envelope = voice.Overview();
                if (envelope != null)
                {
                    float step = box.width / envelope.Length;
                    for (int i = 0; i < envelope.Length; ++i)
                    {
                        float height = Mathf.Clamp01(envelope[i]) * (box.height - 7);
                        EditorGUI.DrawRect(new Rect(box.x + step * i, box.center.y - height / 2 - 2, step, height), Accent);
                    }
                    GUI.Label(box, Tip("", "导入音频的峰值概览。橙线为源位置，底部绿色为通道音量。"));
                }
                else GUI.Label(box, "当前导入设置未提供峰值", EditorStyles.centeredGreyMiniLabel);
                if (at >= 0)
                    EditorGUI.DrawRect(new Rect(box.x + box.width * (at / voice.Clip.length), box.y, 2, box.height - 4), Changed);
                EditorGUI.DrawRect(new Rect(box.x, box.yMax - 4, box.width * level, 4), new Color(0.34f, 0.71f, 0.41f));
                FitLabel(EditorGUILayout.GetControlRect(), $"{position}    × {voice.Pitch:0.##}    {level:P0}" +
                    (t >= voice.Stop ? "    淡出" : voice.Cue.Loop ? "    循环" : ""), EditorStyles.miniLabel);
            }
        }

        private void PrepareActor(string name)
        {
            if (!LeaveProposal()) return;
            SelectRow(selected);
            inspector = Insert;
            cueFields.Actor = name;
            cueFields.Choose("setposition");
            cueFields.Position = stage.Actors.First(a => a.Name == name).Position;
        }
    }
}
