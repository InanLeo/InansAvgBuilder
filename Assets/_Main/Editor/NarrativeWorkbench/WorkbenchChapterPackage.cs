using System;
using System.IO;
using System.Linq;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // Data-only review handoff. Never deserialize an incoming package or use
    // a destination, draft path or registration instruction supplied by it.
    internal static partial class WorkbenchLocaleJournal
    {
        private const int PackageLimit = 16 * 1024 * 1024;

        private static byte[] BuildPackage(string folder, string scope, string expected)
        {
            var table = WorkbenchLocaleAdmission.Rebuild(scope, expected, out var live);
            var pin = WorkbenchTableRelease.Load(folder, expected);
            return AssemblePackage(folder, scope, pin, table, live);
        }

        private static byte[] AssemblePackage(string folder, string scope, WorkbenchTableRelease pin,
            WorkbenchLocaleSet table, IWorkbenchLocaleSource live)
        {
            pin.Verify(table, pin.Snapshot, pin.Inputs);
            Require(live is WorkbenchLocaleChapter && table.HasChapterIdentity && table.Scope == scope,
                "核验包需要完整章节身份。");
            var chapter = (WorkbenchLocaleChapter)live;
            Require(chapter.Store == scope && chapter.DraftId == pin.Draft &&
                chapter.Items.Count == table.rows.Length && chapter.Version == table.edition,
                "中文来源、草稿或条目数与候选不符。");
            byte[] draft = null;
            if (pin.Draft != WorkbenchTableRelease.Empty)
            {
                string source = "Assets/_Main/Resources/" + table.document + ".txt";
                draft = Read(Path.Combine(WorkbenchDraftRecord.Location(source), pin.Draft + ".gfdraft"), 4 * 1024 * 1024);
            }
            return EncodePackage(pin, table, chapter,
                Read(Path.Combine(folder, pin.Snapshot + ".gflocale")), draft);
        }

        // This encoder can be checked without Unity. Its caller owns loading,
        // scene isolation, stable identity, approval and source reconstruction.
        internal static byte[] EncodePackage(WorkbenchTableRelease pin, WorkbenchLocaleSet table,
            WorkbenchLocaleChapter chapter, byte[] snapshot, byte[] draft)
        {
            pin.Verify(table, pin.Snapshot, pin.Inputs);
            Require(chapter.Store == table.Scope && table.HasChapterIdentity && chapter.Version == table.edition &&
                (pin.Draft == WorkbenchTableRelease.Empty) == (draft == null) && snapshot != null,
                "章节、草稿或译表与核验包登记不符。");
            chapter.ValidateTable(table);
            using var data = new MemoryStream();
            using (var output = new BinaryWriter(data, Utf8, true))
            {
                void Include(byte[] bytes, string id)
                {
                    Require(WorkbenchExchange.Hash(bytes) == id, "候选文件与保存版本不一致。");
                    output.Write(id);
                    output.Write(bytes.Length);
                    output.Write(bytes);
                }

                output.Write("goldfish-director-chapter-review/1");
                output.Write(table.Scope);
                output.Write(table.document);
                output.Write(table.edition);
                output.Write(WorkbenchTableTarget.Name(table));
                output.Write("zh-Hans");
                output.Write("en");
                output.Write(WorkbenchTableTarget.Groups.Length);
                foreach (string group in WorkbenchTableTarget.Groups) output.Write(group);
                Include(pin.Bytes, pin.Id);
                Include(snapshot, pin.Snapshot);
                output.Write(draft != null);
                if (draft != null) Include(draft, pin.Draft);

                // Binding and projection are regenerated from the reviewed
                // source. No inferred translation or guessed English branch.
                output.Write(chapter.Items.Count);
                for (int i = 0; i < chapter.Items.Count; ++i)
                {
                    var item = chapter.Items[i];
                    output.Write(table.rows[i].key);
                    output.Write(item.Line);
                    output.Write(item.Route ?? "");
                    output.Write(WorkbenchExchange.Hash(Utf8.GetBytes(chapter.ProjectLine(table, i))));
                }
                output.Write(chapter.Excluded.Count);
                foreach (var item in chapter.Excluded)
                {
                    output.Write(item.line);
                    output.Write(item.reason);
                }
            }
            Require(data.Length <= PackageLimit, "章节核验包过大，未写入。");
            return data.ToArray();
        }

        internal static string ChapterPackage(string scope, string expected, Action guard, string verifyPath = null)
        {
            guard();
            string folder = Folder(scope: scope);
            using var writer = Lock(folder);
            var bytes = BuildPackage(folder, scope, expected);
            void Recheck()
            {
                guard();
                Require(WorkbenchTableRelease.Head(folder) == expected, "注册候选已被撤回或替换。");
                var release = WorkbenchTableRelease.Load(folder, expected);
                CheckRoot(release.Snapshot, folder);
                Require(WorkbenchTableTarget.Capture(Load(folder, release.Snapshot).sidecar) == release.Inputs,
                    "工程依赖已变化，请重新预检。");
            }

            string path = verifyPath;
            if (path == null)
            {
                Recheck();
                path = WorkbenchTableRelease.PackagePath(folder, scope, expected);
                if (!File.Exists(path))
                {
                    string staged = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".package-part");
                    Create(staged, bytes);
                    Require(Read(staged, PackageLimit).SequenceEqual(bytes), "核验包暂存回读失败。");
                    Recheck();
                    File.Move(staged, path);
                }
            }
            Require(Read(path, PackageLimit).SequenceEqual(bytes),
                "核验包与本机当前章节、审核、草稿或工程版本不符。未导入或覆盖。");
            Recheck();
            return path;
        }
    }
}
