using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Goldfish.Narrative.Editor
{
    // One detached rehearsal. No destination, pointer or approval passes from
    // this operation into the project, an export, a receipt or another run.
    internal sealed partial class WorkbenchApplyTrial
    {
        private readonly WorkbenchReview review;
        private readonly SortedDictionary<string, byte[]> inputs;
        private readonly string inventory;

        internal WorkbenchApplyTrial(WorkbenchReview review, SortedDictionary<string, byte[]> inputs, string inventory)
        {
            this.review = review;
            this.inputs = inputs;
            this.inventory = inventory;
        }

        private void Verify(string id, string token, WorkbenchPair.Edition expected)
        {
            var store = WorkbenchPair.Resume(id);
            var current = store.Current;
            if (store.Revision != token || current.Key != expected.Key || current.Bundle != null ||
                !expected.Script.SequenceEqual(current.Script) || !expected.Manifest.SequenceEqual(current.Manifest))
                throw new InvalidDataException("复读的副本版本、剧本或映射与核对时不一致。");
            WorkbenchImportedEdition.CheckProposedDocuments(inputs, inventory, current);
            if (store.Revision != token) throw new InvalidDataException("复读期间副本已变化。");
        }

        internal string Run(Action recheck)
        {
            if (review.Moved != 0 || review.Approved || recheck == null ||
                !inputs[review.Original.Key].SequenceEqual(review.Original.Script) ||
                !inputs[DIALOGUE.DialogueSegmentMap.Resource].SequenceEqual(review.Original.Manifest))
                throw new InvalidOperationException("请重新核对整版演出改动。");
            review.Approve();
            var store = WorkbenchPair.Seed(review.Original);
            try
            {
                string baseline = store.Revision;
                Verify(store.Id, baseline, review.Original);
                string applied = store.TryCandidate(review, baseline, recheck);
                try
                {
                    Verify(store.Id, applied, review.Candidate);
                }
                finally
                {
                    // Never undo somebody else's write or accept a substituted
                    // backup. A failed rollback leaves only this private fixture.
                    string restored = WorkbenchPair.Resume(store.Id).Undo(applied, baseline);
                    Verify(store.Id, restored, review.Original);
                }
                recheck();
                return store.Id;
            }
            catch (Exception error)
            {
                throw new InvalidDataException($"试应用或回滚未通过 · 独立副本 {store.Id} 已保留。原稿未写入。\n{error.Message}", error);
            }
        }
    }
}
