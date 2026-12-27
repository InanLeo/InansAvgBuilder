using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // A preview is a projection of one immutable chapter. It never owns a
    // second translation, grants read credit or moves the registration pointer.
    internal sealed class WorkbenchChapterCandidate
    {
        internal readonly string Id, Snapshot, Draft;
        internal readonly int Total;
        private readonly string[] keys;
        internal int Count => keys.Length;

        internal WorkbenchChapterCandidate(WorkbenchLocaleSet chapter, string snapshot, string inputs,
            string draft, IEnumerable<string> orderedKeys)
        {
            Require(chapter?.HasChapterIdentity == true,
                "请先确认完整章节身份，不能沿用未合并的试点表。");
            Snapshot = WorkbenchTableRelease.CheckId(snapshot);
            Draft = WorkbenchTableRelease.CheckId(draft, true);
            string table = WorkbenchTableRelease.Fingerprint(chapter);
            var owners = chapter.rows.ToDictionary(r => r.key, StringComparer.Ordinal);
            Total = owners.Count;
            keys = orderedKeys.ToArray();
            Require(keys.Length > 0 && keys.Distinct().Count() == keys.Length && keys.All(k =>
                k != null && owners.TryGetValue(k, out var row) && row.Approved && !string.IsNullOrWhiteSpace(row.English)),
                "预演范围必须由本章已核对的不同标识组成。");
            using var data = new MemoryStream();
            using (var w = new BinaryWriter(data, new UTF8Encoding(false, true), true))
            {
                w.Write("goldfish-chapter-preview/1");
                w.Write(chapter.Scope);
                w.Write(Snapshot);
                w.Write(Draft);
                w.Write(WorkbenchTableRelease.CheckId(inputs));
                w.Write(table);
                w.Write(keys.Length);
                foreach (string key in keys) w.Write(key);
            }
            Id = WorkbenchExchange.Hash(data.ToArray());
        }

        internal void Verify(WorkbenchLocaleSet chapter, string snapshot, string inputs, IEnumerable<string> expected)
        {
            Require(new WorkbenchChapterCandidate(chapter, snapshot, inputs, Draft, expected).Id == Id,
                "章节、预演范围、审核或依赖已改变，请重新核对。");
        }
    }
}
