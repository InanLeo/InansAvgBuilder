using System;
using System.IO;
using System.Linq;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Source reconstruction for both the private registration check and a
    // Core-owned rehearsal grant. This class cannot run the game.
    internal static class WorkbenchLocaleAdmission
    {
        internal static string DraftId(WorkbenchScript script)
        {
            var draft = script.Draft;
            if (!draft.Changed) return WorkbenchTableRelease.Empty;
            if (!draft.SavedDraftMatches(script)) return null;
            return Path.GetFileNameWithoutExtension(draft.SavedDraftPath);
        }

        internal static IWorkbenchLocaleSource Restore(WorkbenchTableRelease release, WorkbenchLocaleSet set) =>
            Restore(release.Draft, set);

        internal static IWorkbenchLocaleSource Restore(string draftId, WorkbenchLocaleSet set)
        {
            WorkbenchTableRelease.CheckId(draftId, true);
            string path = "Assets/_Main/Resources/" + set.document + ".txt";
            Require(set.document == Original || set.Chapter && WorkbenchLocaleChapter.Scope(set.document) != null,
                "该原稿未获准使用本机注册候选。");
            var clean = WorkbenchDraft.Open(path);
            WorkbenchDraft draft = null;
            try
            {
                WorkbenchDraftRecord record = null;
                if (draftId != WorkbenchTableRelease.Empty)
                {
                    string file = Path.Combine(WorkbenchDraftRecord.Location(path), draftId + ".gfdraft");
                    record = WorkbenchDraftRecord.Read(path, file);
                    draft = clean.PreviewRecord(record);
                }
                var script = new WorkbenchScript(draft ? draft : clean, new WorkbenchCatalog());
                Require(WorkbenchExchange.Hash(script.Draft.Encode()) == set.edition,
                    "中文版本无法从原稿及保存的草稿精确恢复。");
                if (record != null)
                    record.Verify(WorkbenchDraftRecord.Capture(script, WorkbenchReviewArchive.InspectChanges(script, false)));
                IWorkbenchLocaleSource source = set.Chapter ? WorkbenchLocaleChapter.Capture(script) : Capture(script);
                source.ValidateTable(set);
                return source;
            }
            finally
            {
                if (draft) Object.DestroyImmediate(draft);
                Object.DestroyImmediate(clean);
            }
        }

        internal static WorkbenchLocaleSet Rebuild(string scope, string expected, out IWorkbenchLocaleSource source)
        {
            var release = WorkbenchLocaleJournal.Released(scope, out var set);
            Require(release != null && release.Id == expected, "注册候选已变化或已撤回。");
            Require(set.HasChapterIdentity, "注册要求完整的章节身份，请先合并旧表。");
            WorkbenchLocaleJournal.Check(release.Snapshot, scope);
            release.Verify(set, release.Snapshot, WorkbenchTableTarget.Capture(set));
            source = Restore(release, set);
            Require(WorkbenchLocaleJournal.Released(scope, out _)?.Id == expected, "核验期间候选已变更。");
            WorkbenchLocaleJournal.Check(release.Snapshot, scope);
            return set;
        }
    }
}
