using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Ticket = Goldfish.Narrative.Editor.WorkbenchExchange.Ticket;

namespace Goldfish.Narrative.Editor
{
    internal static class ReceiverPlacement
    {
        // Unity screen-space rectangles, including negative monitor origins.
        // Prefer a free corner. For a maximized game tab keep the dialogue
        // and lower input area clear. Never undock or maximize another pane.
        internal static bool TryCompact(Rect director, Rect game, Rect main, bool docked, bool maximized, out Rect result)
        {
            result = default;
            if (docked || maximized || !director.Overlaps(game) || main.width < 368 || main.height < 185 ||
                game.width <= 0 || game.height <= 0) return false;
            float left = main.xMin + 12, right = main.xMax - 356;
            float top = main.yMin + 84, bottom = main.yMax - 72;
            result = new Rect(left, top, 344, 50);
            var clear = new Rect(game.xMin - 8, game.yMin - 8, game.width + 16, game.height + 52);
            foreach (var rect in new[] { result, new Rect(right, top, 344, 50),
                         new Rect(left, bottom, 344, 50), new Rect(right, bottom, 344, 50) })
                if (!clear.Overlaps(rect)) { result = rect; break; }
            return true;
        }
    }

    public sealed partial class NarrativeWorkbenchWindow
    {
        // Only a confirmed interactive receive can activate this path.
        // Preserve the existing document and floating window across reload.
        [SerializeField] private string receiverRequest;
        [SerializeField] private bool receiverCompact;
        [SerializeField] private Rect receiverBounds;
        private static readonly Vector2 EditorMinimum = new(790, 490);
        private static readonly Vector2 StripMinimum = new(320, 48);

        private void ReceiverMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode || state == PlayModeStateChange.ExitingPlayMode)
            {
                receiverRequest = null;
                RestoreReceiver();
            }
            else if (state == PlayModeStateChange.EnteredPlayMode && !string.IsNullOrEmpty(receiverRequest))
            {
                string id = receiverRequest;
                EditorApplication.delayCall += () =>
                {
                    if (!this || receiverRequest != id || !EditorApplication.isPlaying ||
                        WorkbenchGameRoute.CurrentRequest != id) return;
                    RevealGame();
                };
            }
        }

        private void RestoreReceiver()
        {
            if (!receiverCompact) return;
            receiverCompact = false;
            if (!docked && !maximized && receiverBounds.width > 0) position = receiverBounds;
            minSize = EditorMinimum;
            Repaint();
        }

        private void RevealGame()
        {
            if (!EditorApplication.isFocused || !EditorApplication.isPlaying || Application.isBatchMode ||
                !WorkbenchExchange.IsReceiver) return;
            try
            {
                var game = WorkbenchGameRoute.GameView(true);
                if (!game) return;
                if (game.docked) game.ShowTab();
                PositionReceiver(game.position, EditorGUIUtility.GetMainWindowPosition());
                game.Focus();
            }
            catch (Exception error)
            {
                RestoreReceiver();
                Debug.LogWarning("Goldfish Director could not reveal the Game View. " + error.Message);
            }
        }

        private void PositionReceiver(Rect game, Rect main)
        {
            if (receiverCompact || !ReceiverPlacement.TryCompact(position, game, main, docked, maximized, out var strip)) return;
            receiverBounds = position;
            receiverCompact = true;
            minSize = StripMinimum;
            position = strip;
        }

        private void ReceiverStrip(string report, bool busy, bool reached)
        {
            GUI.Label(new Rect(4, 1, position.width - 8, 20), new GUIContent(report, report), EditorStyles.miniLabel);
            float width = (position.width - 12) / 3;
            if (GUI.Button(new Rect(4, 22, width, 22), "显示游戏")) RevealGame();
            if (GUI.Button(new Rect(6 + width, 22, width, 22), "展开接收窗")) RestoreReceiver();
            using (new EditorGUI.DisabledScope(!busy && !reached))
            {
                if (GUI.Button(new Rect(8 + 2 * width, 22, width, 22), "结束试演"))
                {
                    if (WorkbenchGameRoute.HandedOff && EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
                    else if (busy) WorkbenchGameRoute.Cancel(receiverRequest);
                }
            }
        }

        private string sentTicket;
        internal Ticket TrackedTicket => string.IsNullOrEmpty(sentTicket) ? null : JsonUtility.FromJson<Ticket>(sentTicket);

#if GOLDFISH_DIRECTOR_ENGLISH
        internal static void RefreshEnglishTracking()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<NarrativeWorkbenchWindow>())
            {
                window.RestoreTracking();
                window.Repaint();
            }
        }
#endif

        internal void RestoreTracking()
        {
            reportTicket = null;
            try
            {
                var ticket = WorkbenchExchange.Tracked();
                sentTicket = ticket == null ? null : JsonUtility.ToJson(ticket);
                transferCheck = 0;
            }
            catch (Exception ex) { status = "无法恢复待处理请求 · " + ex.Message; }
        }

        internal void WithdrawPreview()
        {
            WorkbenchExchange.Withdraw(TrackedTicket);
            sentTicket = null;
            reportTicket = null;
            status = "已撤回，草稿保留。";
        }

        internal void EndTracking(bool ask)
        {
            if (ask && !EditorUtility.DisplayDialog("结束跟踪", "保留本地草稿和已完成的试演记录。待接收请求请先撤回。",
                "结束跟踪", "取消")) return;
            WorkbenchExchange.EndTracking(TrackedTicket);
            sentTicket = null;
            reportTicket = null;
            status = "已结束跟踪，可发送新请求。";
        }

        private Ticket reportTicket;
        private WorkbenchScript reportedScript, attemptedScript;
        private string report;
        private DateTime reportedWrite;
        private ulong reportedImports;

        // No success string lives in the general status bar. Undo rebuilds the
        // projection. Recheck the original, still-owned request once per matching
        // projection instead of hashing assets on every repaint or scrub.
        internal string TrialReport
        {
            get
            {
                if (reportTicket == null) return null;
                if (reportedScript == script && ReportMatches && reportedImports == WorkbenchImports.Revision && WorkbenchExchange.InTime(reportTicket))
                    return ScriptScope + $"游戏试演 · 第 {reportTicket.selected} 行 · {report}";
                return ScriptScope + $"上次游戏试演 · 第 {reportTicket.selected} 行 · 当前稿未核对";
            }
        }

        private bool ReportMatches => script != null && reportTicket != null && !pending && !stale && !AdjustingPlate &&
            selected + 1 == reportTicket.selected && draft.Revision == script.Revision &&
            WorkbenchCatalog.Key(draft.SourcePath) == reportTicket.source &&
            string.IsNullOrEmpty(layoutFileIssue) && LayoutMatchesReceipt();

        private bool LayoutMatchesReceipt()
        {
            if (layoutCue?.preset > 0)
            {
                var shown = layoutCue.Copy();
                shown.ResetEnglish();
                return reportTicket.layout == JsonUtility.ToJson(shown);
            }
            return string.IsNullOrEmpty(reportTicket.layout);
        }

        private WorkbenchExchange.Transfer transfer;
        private double transferCheck;
        private const string Sent = "请求已发送。请在独立工程点击「接收试演」。";

        private void OnInspectorUpdate()
        {
            if (!string.IsNullOrEmpty(sentTicket) && EditorApplication.timeSinceStartup >= transferCheck) Repaint();
        }

        private void UpdateReport()
        {
            // Change IMGUI controls only during Layout. Refresh even if the
            // inspector is idle and the other Editor has just claimed a request.
            if (!string.IsNullOrEmpty(sentTicket) && EditorApplication.timeSinceStartup >= transferCheck)
            {
                transferCheck = EditorApplication.timeSinceStartup + .5;
                transfer = WorkbenchExchange.Transfer.Missing;
                transfer = WorkbenchExchange.Progress(TrackedTicket);
                if (transfer != WorkbenchExchange.Transfer.Waiting && status == Sent) status = "";
            }
            if (!ReportMatches) return;
            if (reportedScript == script && (reportedImports != WorkbenchImports.Revision ||
                File.GetLastWriteTimeUtc(draft.SourcePath) != reportedWrite))
                reportedScript = attemptedScript = null;
            if (attemptedScript == script) return;
            attemptedScript = script;
            reportedScript = null;
            if (draft.Revision != reportTicket.revision || !WorkbenchExchange.InTime(reportTicket)) return;
            try { ReceivePreview(); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                // An old result remains a historical pointer. The explicit check
                // surfaces the precise cause without spamming each editor update.
            }
        }

        internal string StatusLine
        {
            get
            {
                if (AdjustingPlate) return PlateScope;
                string observation = TrialReport;
                if (observation == null) return ScriptScope + status;
                return string.IsNullOrEmpty(status) ? observation : observation + "     " + status;
            }
        }

        private void DrawStatus(Rect rect)
        {
            string text = StatusLine;
            if (string.IsNullOrEmpty(text))
                text = "↑↓ 逐行    Alt+↑↓ 演出    Ctrl+I 插入    Ctrl+Enter 应用    Ctrl+F 搜索    Ctrl+G 跳行    F 定位    Ctrl+Z 撤销";
            if (reportTicket == null || pending || stale || WorkbenchCatalog.Key(draft.SourcePath) != reportTicket.source)
                GUI.Label(rect, Tip(text, text), EditorStyles.miniLabel);
            else if (GUI.Button(rect, Tip(text, text + "\n单击定位上次游戏试演的选中行。"), EditorStyles.miniLabel))
            {
                int line = reportTicket.selected;
                Queue(() =>
                {
                    SwitchView(Screenplay);
                    search = "";
                    if (line is 29 or 73 or 76 or 81) FocusCommand(line - 1, 1);
                    else { inspector = Properties; SelectRow(line - 1); }
                });
            }
        }

        internal Ticket SendPreview(bool ask)
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            PauseTimeline();
            var job = WorkbenchExchange.Prepare(script, selected, pending || stale);
            if (ask && !EditorUtility.DisplayDialog("发送至本地独立试演工程", ScriptScope + job.Summary +
                "\n\n仅传递上述改动。请手动切换到独立工程，在 " + ToolName + " 中点击「接收试演」。",
                "发送请求", "返回修改")) return null;
            WorkbenchExchange.Send(job, script, selected, pending || stale);
            sentTicket = JsonUtility.ToJson(job);
            reportTicket = null;
            status = Sent;
            transferCheck = 0;
            return job;
        }

        internal WorkbenchExchange.Receipt ReceivePreview()
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            var ticket = JsonUtility.FromJson<Ticket>(sentTicket);
            reportedScript = null;
            attemptedScript = ReportMatches ? script : null;
            var result = WorkbenchExchange.ReadResult(ticket, script, selected, pending || stale);
            reportedWrite = File.GetLastWriteTimeUtc(draft.SourcePath);
            reportedImports = WorkbenchImports.Revision;
            reportTicket = ticket;
            transferCheck = 0;
            attemptedScript = reportedScript = script;
            report = result.Summary;
            status = "";
            return result;
        }

        private string reviewId, reviewRequest;

        internal string ReviewPath => reviewId != null && reportTicket?.id == reviewRequest
            ? WorkbenchReviewArchive.Location(reviewId) : null;

        internal WorkbenchReviewArchive InspectArchive()
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            if (!ReportMatches || reportedScript != script)
                throw new InvalidOperationException("请先核对当前草稿的试演结果。");
            SwitchView(Diff);
            return WorkbenchReviewArchive.Prepare(reportTicket, script, selected, pending || stale);
        }

        internal void SaveArchive(WorkbenchReviewArchive archive)
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            if (view != Diff || !ReportMatches || reportedScript != script)
                throw new InvalidOperationException("请先重新核对当前试演与差异。");
            reviewId = archive.Export(TrackedTicket, script, selected, pending || stale);
            reviewRequest = reportTicket.id;
            status = "已导出送审包 · " + ReviewPath;
        }

        private void ConfirmArchive()
        {
            var archive = InspectArchive();
            if (EditorUtility.DisplayDialog("核对整版送审内容", ScriptScope + archive.Summary, "导出新送审包", "返回差异"))
                SaveArchive(archive);
        }

        private void DrawTransfer()
        {
            if (string.IsNullOrEmpty(sentTicket)) return;
            var ticket = JsonUtility.FromJson<Ticket>(sentTicket);
            EditorGUILayout.LabelField(Tip($"请求 {ticket.id.Substring(0, 8)}   ·   版本 {ticket.candidate.Substring(0, 12)}",
                ticket.Summary), EditorStyles.boldLabel);
            switch (transfer)
            {
                case WorkbenchExchange.Transfer.Waiting:
                    EditorGUILayout.HelpBox("待接收 · 请在独立工程的 " + ToolName + " 中点击「接收试演」。", MessageType.None);
                    if (GUILayout.Button("撤回待接收请求")) Queue(WithdrawPreview);
                    return;
                case WorkbenchExchange.Transfer.Accepted:
                    EditorGUILayout.HelpBox("独立工程已接收 · 请在游戏视图接手。提前中止或观察完毕后，在独立工程停止运行，再回到这里核对。", MessageType.Info);
                    return;
                case WorkbenchExchange.Transfer.Returned:
                    if (ticket.Scene)
                    {
                        EditorGUILayout.HelpBox("请在「场景稿」打开本次文件核对选段结果。", MessageType.Info);
                        break;
                    }
#if GOLDFISH_DIRECTOR_ENGLISH
                    if (ticket.English)
                    {
                        EditorGUILayout.HelpBox("英文回执已返回。请在原中文剧本的「章节交翻 → 双语预演」核对，结束跟踪后不能再核对。", MessageType.Info);
                        break;
                    }
#endif
                    if (GUILayout.Button("核对试演结果")) Queue(() => ReceivePreview());
                    EditorGUILayout.HelpBox(TrialReport ?? "回执已返回，尚未核对当前稿。", MessageType.Info);
                    if (ReportMatches && reportedScript == script && WorkbenchReviewArchive.Eligible(ticket) &&
                        GUILayout.Button(Tip("核对并导出送审包", "核验第 76 行横坐标、全量剧本和映射，仅写入本地 Library。")))
                        Queue(ConfirmArchive);
                    string path = ReviewPath;
                    if (path != null && File.Exists(path) && GUILayout.Button(Tip("显示本次送审包", path)))
                        Queue(() => EditorUtility.RevealInFinder(path));
                    break;
                case WorkbenchExchange.Transfer.Expired:
                    EditorGUILayout.HelpBox("请求已过期。若独立工程仍在运行，请先在该工程停止试演。", MessageType.Warning);
                    break;
                default:
                    EditorGUILayout.HelpBox("未找到试演请求。请核对独立工程和本地记录。", MessageType.Warning);
                    break;
            }
            if (GUILayout.Button("结束跟踪")) Queue(() => EndTracking(true));
        }

        private void ChoosePreview()
        {
            var ids = WorkbenchExchange.Pending();
            if (ids.Length < 2)
            {
                AcceptPreview(ids.Length == 0 ? null : WorkbenchExchange.Inspect(ids[0]), true);
                return;
            }
            var menu = new GenericMenu();
            menu.AddDisabledItem(new GUIContent("请核对创作端的请求编号"));
            foreach (string id in ids)
                menu.AddItem(new GUIContent("请求 " + WorkbenchExchange.DisplayId(ids, id), id), false,
                    () => Queue(() => AcceptPreview(WorkbenchExchange.Inspect(id), true)));
            menu.ShowAsContext();
        }

        internal void AcceptPreview(Ticket ticket, bool ask)
        {
            if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
            if (pending || stale || draft.Changed)
                throw new InvalidOperationException("请先处理独立工程中的草稿或冲突，再接收另一份试演。");
            if (ticket == null) throw new InvalidOperationException("尚无有效请求，请从创作工程的 " + ToolName + " 发送。");
            if (ask && !EditorUtility.DisplayDialog("核对来源与完整改动", (ticket.Scene ? "" : ScriptScope) + ticket.Summary +
                "\n\n从主菜单回放，接手后由你在游戏视图操作。遮挡画面的接收浮窗会临时收起，退出后恢复。试演不保存进度。",
                "确认并进入游戏", "返回")) return;
            PauseTimeline();
            receiverRequest = ask && !Application.isBatchMode && WorkbenchExchange.IsReceiver ? ticket.id : null;
            try { WorkbenchExchange.Accept(ticket); }
            catch { receiverRequest = null; throw; }
        }

        // File evidence belongs to this open document, outside its Undo history.
        [SerializeField] private string conflictPatch;
        internal string ConflictPatch => File.Exists(conflictPatch) ? conflictPatch : null;

        internal void SaveConflict()
        {
            conflictPatch = draft.ExportConflict();
            status = "已另存冲突补丁 · " + conflictPatch;
            inspectorScroll = Vector2.zero;
            Debug.Log(ToolName + " 冲突补丁 · " + conflictPatch);
        }

        private void DrawConflictPatch()
        {
            if (string.IsNullOrEmpty(conflictPatch)) return;
            string path = ConflictPatch;
            if (path == null)
            {
                EditorGUILayout.HelpBox("上次冲突补丁已移走或不存在。需要时请重新另存。", MessageType.Warning);
                return;
            }
            if (GUILayout.Button(Tip("在文件夹中显示上次冲突补丁（.json）", path)))
                EditorUtility.RevealInFinder(path);
            EditorGUILayout.SelectableLabel(path, EditorStyles.textField, GUILayout.Height(EditorGUIUtility.singleLineHeight));
        }
    }
}
