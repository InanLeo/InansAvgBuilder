using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow
    {
        private void ShowApplyTrial()
        {
            if (reviewWindow) reviewWindow.Close();
            var owner = script;
            reviewWindow = CreateInstance<WorkbenchReviewWindow>();
            reviewWindow.Open(position, "副本试应用与回滚", () => ApplyTrialReview(id =>
            {
                // A point-in-time observation. Never persist it on a mutable
                // draft or turn it into a gameplay receipt or a publication gate.
                ShowNotification(new GUIContent($"副本 {id.Substring(0, 8)} 已试应用并回滚 · 原版复读一致"));
            }), Repaint, line => Queue(() => VisitLogic(owner, line - 1)));
        }

        internal WorkbenchDifference.Review ApplyTrialReview(Action<string> completed)
        {
            var original = draft;
            var owner = script;
            int revision = original.Revision;
            WorkbenchApplyTrial plan = null;
            void CheckOwner()
            {
                if (!this || !original || original != draft || owner != script || revision != draft.Revision ||
                    view != Diff || pending || stale || AdjustingPlate || !string.IsNullOrEmpty(sentTicket))
                    throw new InvalidOperationException("请先结束跟踪、关闭试调并重新核对差异页与草稿版本。");
            }
            WorkbenchDifference Capture()
            {
                CheckOwner();
                return WorkbenchReviewArchive.InspectChanges(script, false, ScriptScope, true, out plan);
            }
            var opening = Capture();
            return new WorkbenchDifference.Review(opening, Capture, "试应用并回滚", () =>
            {
                string id = plan.Run(() =>
                {
                    CheckOwner();
                    if (ReadDifferences().Evidence != opening.Evidence)
                        throw new InvalidDataException("导入、剧本、角色或立绘依据已变化，请重新核对。");
                });
                completed(id);
            });
        }

        private void ShowCopy(bool history)
        {
            if (reviewWindow) reviewWindow.Close();
            string file = null;
            if (history)
            {
                string[] records = WorkbenchCopyRecord.List(draft.SourcePath);
                if (records.Length == 0) throw new InvalidDataException("当前剧本还没有本机副本。");
                if (records.Length > 1)
                {
                    var menu = new GenericMenu();
                    var owner = draft;
                    foreach (string item in records)
                    {
                        string label = Path.GetFileNameWithoutExtension(item);
                        if (label.Length != 64) continue;
                        string stamp = File.GetLastWriteTime(item).ToString("yyyy-MM-dd HH:mm:ss");
                        menu.AddItem(new GUIContent($"{stamp}  ·  {label.Substring(0, 12)}"), false,
                            () => Queue(() => { if (draft == owner) ReviewCopy(item); }));
                    }
                    menu.ShowAsContext();
                    return;
                }
                file = records[0];
            }
            ReviewCopy(file);
        }

        private void ReviewCopy(string file)
        {
            var owner = script;
            reviewWindow = CreateInstance<WorkbenchReviewWindow>();
            reviewWindow.Open(position, file == null ? "应用到本机副本" : "复核本机副本",
                () => CopyReview(file, (record, applied) =>
                {
                    string action = applied ? "已应用" : "已撤回";
                    status = $"副本记录 {Path.GetFileNameWithoutExtension(record.FileName).Substring(0, 12)} " +
                        $"{action}并复读 · 可从「副本记录」{(applied ? "撤回" : "重做")}。原稿和编辑区不变。";
                    ShowNotification(new GUIContent(status));
                }), Repaint, line => Queue(() => VisitLogic(owner, line - 1)));
        }

        internal WorkbenchDifference.Review CopyReview(string file, Action<WorkbenchCopyRecord, bool> completed)
        {
            var original = draft;
            var owner = script;
            int revision = original.Revision;
            string source = original.SourcePath;
            WorkbenchApplyTrial.Copy opened = null;
            WorkbenchDraftRecord frozen = null;
            void CheckOwner()
            {
                if (!this || !original || draft != original || owner != script || revision != draft.Revision ||
                    !draft.Current || script.Revision != revision || view != Diff || stale || pending || AdjustingPlate ||
                    CheckingBranches || WorkbenchGameRoute.Busy || WorkbenchExchange.IsReceiver ||
                    !string.IsNullOrEmpty(sentTicket) || WorkbenchExchange.Tracked() != null)
                    throw new InvalidOperationException("请先结束试演与跟踪，再核对当前剧本、版本与未应用的输入。");
            }

            WorkbenchDifference Inspect(bool commit)
            {
                CheckOwner();
                WorkbenchDraft clean = null, restored = null;
                try
                {
                    WorkbenchCopyRecord record = null;
                    var proposed = owner;
                    if (file != null)
                    {
                        record = WorkbenchCopyRecord.Read(source, file);
                        clean = WorkbenchDraft.Open(source);
                        restored = clean.PreviewRecord(record.Draft);
                        proposed = new WorkbenchScript(restored, new WorkbenchCatalog());
                    }

                    var diff = WorkbenchReviewArchive.InspectChanges(proposed, false, ScriptScope, true,
                        out var plan, WorkbenchApplyTrial.Note);
                    var snapshot = WorkbenchDraftRecord.Capture(proposed, diff);
                    record?.Draft.Verify(snapshot);
                    frozen?.Verify(snapshot);
                    frozen = snapshot;
                    var state = plan.InspectCopy(record);
                    opened?.Match(state);
                    opened = state;
                    var pages = plan.Pages(diff, state);
                    if (!commit) return pages;
                    void Verify()
                    {
                        CheckOwner();
                        var fresh = WorkbenchReviewArchive.InspectChanges(proposed, false);
                        frozen.Verify(WorkbenchDraftRecord.Capture(proposed, fresh));
                    }
                    var result = plan.SwitchCopy(source, record, frozen, state, Verify);
                    completed(result, !state.Applied);
                    return pages;
                }
                finally
                {
                    if (restored) DestroyImmediate(restored);
                    if (clean) DestroyImmediate(clean);
                }
            }
            var opening = Inspect(false);
            return new WorkbenchDifference.Review(opening, () => Inspect(false), opened.Action, () => Inspect(true));
        }

        private void ShowLocalDraft(bool restore)
        {
            if (reviewWindow) reviewWindow.Close();
            string path = null;
            if (restore)
            {
                if (draft.Changed || pending || stale)
                    throw new InvalidOperationException("恢复需要未改动的原稿。请先保存当前草稿，再重新打开原稿。");
                string directory = WorkbenchDraftRecord.Location(draft.SourcePath);
                string[] versions = Directory.GetFiles(directory, "*.gfdraft");
                if (versions.Length == 0) throw new InvalidDataException("当前剧本没有已保存的本机草稿。");
                path = versions.Length == 1 ? versions[0] :
                    EditorUtility.OpenFilePanel("选择当前剧本的本机草稿", directory, "gfdraft");
                if (string.IsNullOrEmpty(path)) return;
            }
            var owner = script;
            reviewWindow = CreateInstance<WorkbenchReviewWindow>();
            reviewWindow.Open(position, restore ? "恢复本机草稿" : "保存本机草稿", () => LocalDraftReview(path),
                Repaint, line => Queue(() => VisitLogic(owner, line - 1)));
        }

        // The current window stays untouched until the final page. The capture
        // and recheck use the exact review path for both branches and the edition.
        internal WorkbenchDifference.Review LocalDraftReview(string path)
        {
            bool restore = path != null;
            var original = draft;
            var owner = script;
            int revision = draft.Revision;
            string action = restore ? "恢复到草稿" : "保存本机草稿";
            string note = restore
                ? "仅将下列改动恢复到当前草稿，可整体撤销。不会恢复试演回执或审批。\n"
                : "仅保存下列剧本改动到本机 Library 缓存。清除缓存会删除草稿，请另行导出需要保留的副本。\n";
            WorkbenchDraftRecord record = null;
            int first = -1;

            WorkbenchDifference Inspect()
            {
                if (!this || !original || draft != original || script != owner || view != Diff ||
                    draft.Revision != revision || script.Revision != revision || stale || pending ||
                    !draft.Current || !draft.CanEdit || draft.Changed == restore)
                    throw new InvalidOperationException("请在差异页重新核对原稿版本、当前草稿和未应用的输入。");
                if (AdjustingPlate) throw new InvalidOperationException(PlateScope);
                if (restore && !string.IsNullOrEmpty(sentTicket))
                    throw new InvalidOperationException("请先完成试演并结束跟踪，再恢复本机草稿。");
                string scope = note + ScriptScope;
                if (!restore)
                {
                    var diff = WorkbenchReviewArchive.InspectChanges(script, false, scope);
                    var snapshot = WorkbenchDraftRecord.Capture(script, diff);
                    record?.Verify(snapshot);
                    record = snapshot;
                    return diff;
                }

                var saved = WorkbenchDraftRecord.Read(draft.SourcePath, path);
                record?.Verify(saved);
                var copy = draft.PreviewRecord(saved);
                try
                {
                    var candidate = new WorkbenchScript(copy, new WorkbenchCatalog());
                    var diff = WorkbenchReviewArchive.InspectChanges(candidate, false,
                        $"本机草稿 {saved.ShortId}\n" + scope);
                    saved.Verify(WorkbenchDraftRecord.Capture(candidate, diff));
                    record = saved;
                    first = candidate.Beats.FindIndex(b => b.Row.Changed);
                    return diff;
                }
                finally { DestroyImmediate(copy); }
            }

            var opening = Inspect();
            return new WorkbenchDifference.Review(opening, Inspect, action, () =>
            {
                if (restore)
                {
                    record.Verify(WorkbenchDraftRecord.Read(draft.SourcePath, path));
                    draft.RestoreRecord(record, path, opening.Evidence);
                    catalog = new WorkbenchCatalog();
                    search = "";
                    Rebuild(first);
                    status = $"已恢复本机草稿 {record.ShortId} · 可整体撤销 · 未写入原稿。";
                }
                else
                {
                    string output = record.Save(draft.SourcePath, () => Inspect());
                    draft.MarkRecord(output, opening.Evidence);
                    status = $"已保存本机草稿 {record.ShortId} · 未写入原稿。";
                }
                UpdateDirty();
                ShowNotification(new GUIContent(status));
            });
        }
    }
}