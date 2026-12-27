using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // A local receipt binds one private pair to the only draft from which its
    // two possible byte states can be reconstructed. HEAD is still the sole
    // activation pointer. Neither state is an approval of the production pair.
    internal sealed class WorkbenchCopyRecord
    {
        private const string Schema = "goldfish-director-stage-copy/1";
        private static readonly UTF8Encoding Utf8 = new(false, true);
        internal readonly string Id, Baseline, FileName;
        internal readonly WorkbenchDraftRecord Draft;

        private WorkbenchCopyRecord(string id, string baseline, string file, WorkbenchDraftRecord draft)
        {
            Id = id;
            Baseline = baseline;
            FileName = file;
            Draft = draft;
        }

        private static string DirectoryFor(string source, bool create)
        {
            string folder = Path.GetFullPath("Library");
            foreach (string part in new[] { "", "GoldfishWorkbench", "PairTrials", "History",
                WorkbenchExchange.Hash(Utf8.GetBytes(source)) })
            {
                folder = Path.Combine(folder, part);
                if (create && part != "") Directory.CreateDirectory(folder);
                Require(Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0,
                    "当前剧本没有可用的本机副本目录。");
            }
            return folder;
        }

        internal static string[] List(string source) =>
            Directory.GetFiles(DirectoryFor(source, false), "*.gfpair")
                .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();

        internal static WorkbenchCopyRecord Create(string source, WorkbenchPair store, WorkbenchDraftRecord record)
        {
            string folder = DirectoryFor(source, true);
            string header = string.Join("\n", Schema, store.Id, store.Revision, record.Id) + "\n";
            byte[] bytes = Utf8.GetBytes(header).Concat(record.ForCopy()).ToArray();
            string temp = Path.Combine(folder, store.Id + ".part");
            string file = Path.Combine(folder, WorkbenchExchange.Hash(bytes) + ".gfpair");
            WorkbenchLocaleJournal.Create(temp, bytes);
            Require(WorkbenchLocaleJournal.Read(temp).SequenceEqual(bytes), "未能完整保存副本核对依据。");
            File.Move(temp, file);
            return Read(source, file);
        }

        internal static WorkbenchCopyRecord Read(string source, string file)
        {
            string path = Path.GetFullPath(file);
            Require(Path.GetDirectoryName(path) == DirectoryFor(source, false) &&
                Path.GetExtension(path) == ".gfpair", "请从当前剧本的副本记录里选择。");
            byte[] bytes = WorkbenchLocaleJournal.Read(path);
            Require(WorkbenchExchange.Hash(bytes) == Path.GetFileNameWithoutExtension(path),
                "副本记录在保存后发生变化，已停止切换。");
            string[] fields = Utf8.GetString(bytes).Split(new[] { '\n' }, 5);
            Require(fields.Length == 5 && fields[0] == Schema && fields[2].Length <= 512 &&
                Guid.TryParseExact(fields[1], "N", out _), "副本来源或版本无效。");
            var draft = WorkbenchDraftRecord.FromCopy(source, Utf8.GetBytes(fields[4]));
            Require(draft.Id == fields[3], "副本中的原始改动已变化。");
            return new WorkbenchCopyRecord(fields[1], fields[2], path, draft);
        }
    }

    internal sealed partial class WorkbenchApplyTrial
    {
        internal const string Note = "仅切换 Library 里的独立剧本与映射副本，可重开、撤回或重做。清除缓存将删除副本。\n" +
            "当前编辑草稿、正式资源、试演许可和已读记录均不变。最后一页核对映射。";

        internal sealed class Copy
        {
            internal readonly string FileName, Token, Prior;
            internal readonly bool Applied;
            internal readonly string State, Action;

            internal Copy(WorkbenchCopyRecord record, string token, string prior, bool applied)
            {
                FileName = record?.FileName;
                Token = token;
                Prior = prior;
                Applied = applied;
                Action = record == null ? "应用到新副本" : applied ? "撤回副本应用" :
                    token == record.Baseline ? "应用到此副本" : "重做副本应用";
                State = record == null ? "新建本机副本 · 原版 → 候选" :
                    $"副本 {record.Id.Substring(0, 10)} · 当前版本 {token.Substring(0, 8)} · " +
                    (applied ? "候选 → 原版" : "原版 → 候选") + "\n仅复核该副本保存时的改动，当前编辑区不参与切换。";
            }

            internal void Match(Copy live) =>
                Require(live.FileName == FileName && live.Token == Token && live.Prior == Prior && live.Applied == Applied,
                    "副本或回退目标已变化，未执行本次操作。请重新查看记录。");
        }

        // A fresh token is allocated even for undo or redo. A caretaker must
        // prove the exact lineage instead of inferring direction from a filename.
        internal Copy InspectCopy(WorkbenchCopyRecord record)
        {
            if (record == null) return new Copy(null, null, null, false);
            var pair = WorkbenchPair.Resume(record.Id);
            string token = pair.Revision;
            string cursor = token, prior = null;
            int depth = 0;
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            while (cursor != record.Baseline)
            {
                Require(cursor.Length <= 512 && seen.Add(cursor), "副本回退链异常。");
                cursor = pair.Prior(cursor);
                prior ??= cursor;
                depth++;
            }
            bool applied = depth % 2 != 0;
            void VerifyEdition(string expected, WorkbenchPair.Edition reference)
            {
                var actual = pair.ReopenCopy(expected);
                Require(actual.Key == reference.Key && actual.Bundle == null &&
                    actual.Manifest.SequenceEqual(reference.Manifest) && actual.Script.SequenceEqual(reference.Script),
                    "剧本与映射未成对，或回退目标已变化。");
            }
            VerifyEdition(record.Baseline, review.Original);
            if (prior != null && prior != record.Baseline) VerifyEdition(prior, applied ? review.Original : review.Candidate);
            Verify(pair.Id, token, applied ? review.Candidate : review.Original);
            return new Copy(record, token, prior, applied);
        }

        internal WorkbenchDifference Pages(WorkbenchDifference diff, Copy state)
        {
            string header = review.Original.Key + "|" + WorkbenchCatalog.Locale("Assets/_Main/Resources/" + review.Original.Key + ".txt") + "|";
            return diff.CopyTransition(state.State, state.Applied,
                header + review.Original.SourceVersion, header + review.Candidate.SourceVersion,
                review.Original.ManifestVersion, review.Candidate.ManifestVersion);
        }

        internal WorkbenchCopyRecord SwitchCopy(string source, WorkbenchCopyRecord record, WorkbenchDraftRecord draft,
            Copy opening, Action recheck)
        {
            Require(!review.Approved && review.Moved == 0 && recheck != null, "请重新核对副本改动。");
            recheck();
            opening.Match(InspectCopy(record));
            review.Approve();
            if (record == null)
            {
                var seed = WorkbenchPair.Seed(review.Original);
                record = WorkbenchCopyRecord.Create(source, seed, draft);
                opening = InspectCopy(record);
                Require(!opening.Applied && opening.Prior == null, "新副本已被修改。");
            }

            var pair = WorkbenchPair.Resume(record.Id);
            void Validate()
            {
                recheck();
                draft.Verify(WorkbenchCopyRecord.Read(source, record.FileName).Draft);
            }
            void Before()
            {
                Validate();
                opening.Match(InspectCopy(record));
            }

            string changed = null;
            try
            {
                changed = opening.Applied
                    ? pair.UndoCopy(opening.Token, opening.Prior, Before)
                    : pair.TryCandidate(review, opening.Token, Before);
                var current = InspectCopy(record);
                Require(current.Token == changed && current.Applied != opening.Applied && current.Prior == opening.Token,
                    "切换后副本复读不符。");
                Validate();
                return record;
            }
            catch (Exception failure)
            {
                if (changed != null && pair.Revision == changed)
                {
                    // Compensate only our own completed switch, with the exact
                    // pre-switch bytes. Never overwrite a subsequent writer.
                    string restored = pair.Undo(changed, opening.Token);
                    Verify(pair.Id, restored, opening.Applied ? review.Candidate : review.Original);
                }
                throw new InvalidDataException($"副本 {record.Id.Substring(0, 10)} 未通过核验，原稿未写入。\n{failure.Message}", failure);
            }
        }
    }
}
