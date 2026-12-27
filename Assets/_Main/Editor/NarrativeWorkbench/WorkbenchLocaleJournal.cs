using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // Project-local author data outside both Assets and the disposable Library.
    // No arbitrary input path is used as a destination or as a table snapshot.
    internal static partial class WorkbenchLocaleJournal
    {
        [Serializable]
        private sealed class Snapshot
        {
            public string parent;
            public WorkbenchLocaleSet sidecar;
            public string chineseTable, englishTable;
        }

        private static readonly UTF8Encoding Utf8 = new(false, true);

        private static void Plain(string path) =>
            Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "试点文件或文件夹是链接，已停止操作。");

        private static string Folder(bool create = false, string scope = "Yuri71")
        {
            Require(scope is "Yuri71" or "YuriChapter" or "HondaChapter" or "NatashaChapter" or "TsumugiChapter" or "Load2Choices",
                "没有此章节的独立交翻目录。");
            string root = Path.GetFullPath(".");
            Plain(root);
            foreach (var part in new[] { "GoldfishDirector", "Localization", scope })
            {
                root = Path.Combine(root, part);
                if (create) Directory.CreateDirectory(root);
                if (Directory.Exists(root)) Plain(root);
                else if (File.Exists(root)) throw new InvalidDataException("本地化目录被占用。");
            }
            return root;
        }

        internal static byte[] Read(string path, int limit = 8 * 1024 * 1024)
        {
            Plain(path);
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Require(input.Length > 0 && input.Length <= limit, "文件大小超出本次试点范围。");
            var bytes = new byte[(int)input.Length];
            using var reader = new BinaryReader(input);
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = reader.Read(bytes, offset, bytes.Length - offset);
                Require(count > 0, "文件读取不完整。");
                offset += count;
            }
            return bytes;
        }

        internal static void Create(string path, byte[] data)
        {
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(data, 0, data.Length);
            output.Flush(true);
        }

        private static string Valid(string version)
        {
            Require(version?.Length == 64 && version.All(Uri.IsHexDigit), "试点快照版本无效。");
            return version;
        }

        private static string Head(string root)
        {
            string path = Path.Combine(root, "CURRENT");
            if (File.Exists(path)) return Valid(Utf8.GetString(Read(path, 64)));
            Require(!Directory.Exists(root) || !Directory.EnumerateFileSystemEntries(root).Any(p =>
                    Path.GetFileName(p) == "CANDIDATE" || Path.GetExtension(p) is ".gflocale" or ".gfchapter" or ".receipt" or ".release" or ".previous"),
                "发现旧快照但缺少当前指针，请保留文件并核对，不能重新分配身份。");
            return "";
        }

        private static Snapshot Load(string root, string id)
        {
            byte[] bytes = Read(Path.Combine(root, Valid(id) + ".gflocale"));
            Require(WorkbenchExchange.Hash(bytes) == id, "快照与保存版本不同，请保留原文件。");
            var snapshot = JsonUtility.FromJson<Snapshot>(Utf8.GetString(bytes));
            Require(snapshot != null && snapshot.parent != null && snapshot.parent != id &&
                snapshot.sidecar?.Scope == Path.GetFileName(root), "无效的本地化快照。");
            if (snapshot.parent != "") Valid(snapshot.parent);
            using var tables = new WorkbenchLocaleTables();
            tables.Read(snapshot.sidecar, snapshot.chineseTable, snapshot.englishTable);
            return snapshot;
        }

        internal static WorkbenchLocaleSet Current(out string version, out bool canRevert, string scope = "Yuri71")
        {
            string folder = Folder(scope: scope);
            version = Head(folder);
            var saved = version == "" ? null : Load(folder, version);
            canRevert = saved != null && saved.parent != "" &&
                (!saved.sidecar.Unified || Load(folder, saved.parent).sidecar.Unified);
            return saved?.sidecar;
        }

        private static FileStream Lock(string root)
        {
            string path = Path.Combine(root, "writer.lock");
            if (File.Exists(path)) Plain(path);
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }

        internal static void Check(string expected, string scope = "Yuri71") => CheckRoot(expected, Folder(scope: scope));

        private static void CheckRoot(string expected, string root)
        {
            Require(Head(root) == expected, "本地化保存版本已改变，请重新打开核对。");
            if (expected != "") Load(root, expected);
        }

        // A joined chapter is the only writer. The two legacy snapshots and
        // their export receipts stay intact for audit and outstanding returns.
        private static void CheckLegacyWriter(string scope)
        {
            if (scope != "Yuri71") return;
            var saved = Current(out _, out _, WorkbenchLocaleChapter.Scope(Original));
            Require(saved?.Unified != true, "试点已并入章节。请到「章节交翻」继续编辑或核对回传。");
        }

        internal static void CheckJoinedRows(WorkbenchLocaleSet old, WorkbenchLocaleSet pilot, WorkbenchLocaleSet current)
        {
            static void Preserved(WorkbenchLocaleSet.Row before, WorkbenchLocaleSet.Row after)
            {
                Require(before.tableId != 0 && before.tableId == after.tableId && before.key == after.key &&
                    before.English == after.English && before.note == after.note &&
                    before.targetVersion == after.targetVersion && before.reviewedSource == after.reviewedSource &&
                    (before.Chinese == after.Chinese ? before.sourceVersion == after.sourceVersion :
                        before.sourceVersion != after.sourceVersion && !after.Approved),
                    "合并不能更换已有键、编号、译文或审核依据。");
            }

            current.Validate();
            Require(current.Unified && (pilot == null) == string.IsNullOrEmpty(current.importedPilot),
                "未找到对应的试点快照。");
            if (old != null)
            {
                CheckPrevious(old, current);
                foreach (var before in old.rows) Preserved(before, current.rows.Single(r => r.from == before.from));
            }
            if (pilot != null)
            {
                pilot.Validate();
                Require(!pilot.Chapter && pilot.Timing == current.Timing, "合并不能改动旧表的英文等待。");
                foreach (var before in pilot.rows)
                    Preserved(before, current.rows.Single(r => r.from == Origin(before.from) && r.to == before.to));
            }
            foreach (var row in current.rows)
            {
                if ((row.to == "" ? old : pilot) != null) continue;
                Require(row.tableId == 0 && row.English == "" && row.note == "" && row.reviewedSource == "",
                    "新标识不能继承未确认的译文、编号或已核对状态。");
            }
        }

        internal static void CheckPrevious(WorkbenchLocaleSet before, WorkbenchLocaleSet current)
        {
            if (!current.Unified || before.schema != WorkbenchLocaleChapter.Previous)
            {
                SameKeys(before, current);
                return;
            }
            before.Validate();
            current.Validate();
            Require(before.document == current.document && before.carrierVersion == current.carrierVersion &&
                before.rows.Select(r => (r.from, r.key, r.tableId, r.originalLine, r.speaker))
                    .SequenceEqual(current.rows.Where(r => r.to == "").Select(r => (r.from, r.key, r.tableId, r.originalLine, r.speaker))),
                "旧章节键、位置或编号与合并范围不符。");
        }

        private static void SameKeys(WorkbenchLocaleSet a, WorkbenchLocaleSet b)
        {
            Require(a.schema == b.schema && a.document == b.document && a.carrierVersion == b.carrierVersion &&
                (a.importedPilot ?? "") == (b.importedPilot ?? "") &&
                a.rows.Select(r => (r.from, r.to, r.key, r.tableId, r.originalLine, r.speaker ?? ""))
                    .SequenceEqual(b.rows.Select(r => (r.from, r.to, r.key, r.tableId, r.originalLine, r.speaker ?? ""))),
                "已有本地化标识或表项编号被替换。");
        }

        private static void Install(string root, string expected, string next, Action validate)
        {
            string head = Path.Combine(root, "CURRENT");
            string ticket = Path.Combine(root, Guid.NewGuid().ToString("N"));
            string ready = ticket + ".ready";
            Create(ready, Utf8.GetBytes(next));
            validate();
            Load(root, next);
            if (expected != "") CheckRoot(expected, root);
            else Require(!File.Exists(head), "初次生成时发现其他本地化版本。");
            Require(Utf8.GetString(Read(ready, 64)) == next, "待保存指针已改变。");
            if (expected == "") File.Move(ready, head);
            else File.Replace(ready, head, ticket + ".previous");
            Require(Head(root) == next, "当前版本读取失败，请核对快照。");
        }

        internal static void Save(string expected, WorkbenchLocaleSet proposal, Action validate)
        {
            proposal.Validate();
            string root = Folder(true, proposal.Scope);
            using var writer = Lock(root);
            CheckLegacyWriter(proposal.Scope);
            CheckRoot(expected, root);
            var model = proposal.Copy();
            var previous = expected == "" ? null : Load(root, expected).sidecar;
            bool joining = model.Unified && previous?.Unified != true;
            using var legacyWriter = joining ? Lock(Folder(true)) : null;
            void CheckJoin()
            {
                if (!joining) return;
                Check(model.importedPilot ?? "");
                Require(WorkbenchExchange.Tracked() == null, "请先结束试演跟踪，再确认合并。");
            }
            if (joining)
            {
                CheckJoin();
                CheckJoinedRows(previous, Current(out _, out _), model);
            }
            else if (previous != null) SameKeys(previous, model);
            using var tables = new WorkbenchLocaleTables();
            var pair = tables.Write(model, expected == "" || joining);
            var snapshot = new Snapshot
            {
                parent = expected, sidecar = model, chineseTable = pair.chinese, englishTable = pair.english
            };
            byte[] bytes = Utf8.GetBytes(JsonUtility.ToJson(snapshot, true));
            Require(bytes.Length <= 8 * 1024 * 1024, "交翻快照过大，已有版本保留。");
            string id = WorkbenchExchange.Hash(bytes);
            string path = Path.Combine(root, id + ".gflocale");
            validate();
            if (!File.Exists(path)) Create(path, bytes);
            var read = Load(root, id);
            Require(read.parent == expected && JsonUtility.ToJson(read.sidecar) == JsonUtility.ToJson(model) &&
                read.sidecar.rows.Select(r => (r.Chinese, r.English)).SequenceEqual(model.rows.Select(r => (r.Chinese, r.English))),
                "保存后读取的标识、正文或译文不一致，已保留旧版。");
            Install(root, expected, id, () => { validate(); CheckJoin(); });
        }

        internal static string Revert(string expected, string redo, Action validate, string scope = "Yuri71")
        {
            string root = Folder(scope: scope);
            using var writer = Lock(root);
            CheckLegacyWriter(scope);
            CheckRoot(expected, root);
            var active = Load(root, expected);
            string destination = redo ?? active.parent;
            Require(destination != "", "初次生成的标识必须保留。");
            var restore = Load(root, destination);
            Require(redo == null || restore.parent == expected, "重做目标不属于当前版本。");
            SameKeys(active.sidecar, restore.sidecar);
            Install(root, expected, destination, validate);
            return redo == null ? expected : null;
        }

        internal static string Export(string expected, WorkbenchLocaleSet set, bool incremental)
        {
            string folder = Folder(scope: set.Scope);
            using var writer = Lock(folder);
            CheckLegacyWriter(set.Scope);
            CheckRoot(expected, folder);
            var actual = Load(folder, expected).sidecar;
            Require(JsonUtility.ToJson(set) == JsonUtility.ToJson(actual) &&
                actual.rows.Select(r => (r.Chinese, r.English)).SequenceEqual(set.rows.Select(r => (r.Chinese, r.English))),
                "当前表已变化，请重新打开后导出。");
            var handoff = new WorkbenchLocaleCsv(actual, incremental);
            string receipt = Path.Combine(folder, handoff.Batch + ".receipt");
            if (!File.Exists(receipt)) Create(receipt, handoff.Baseline);
            Require(Read(receipt).SequenceEqual(handoff.Baseline), "导出依据不符。");
            return Deliver(folder, set.Chapter ? set.Scope + ".en" : "Yuri.en", ".csv", handoff.Handoff);
        }

        internal static WorkbenchLocaleCsv.Review Review(string path, IWorkbenchLocaleSource source, WorkbenchLocaleSet saved)
        {
            Require(string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase), "请选择翻译 CSV 文件。");
            return new WorkbenchLocaleCsv.Review(source, saved, Read(path, WorkbenchLocaleCsv.ByteLimit), id =>
            {
                string baseline = Path.Combine(Folder(scope: saved.Scope), id + ".receipt");
                if (File.Exists(baseline)) return Read(baseline);
                if (!saved.Unified || string.IsNullOrEmpty(saved.importedPilot)) return null;
                string history = Folder();
                string legacy = Path.Combine(history, id + ".receipt");
                if (!File.Exists(legacy)) return null;
                var pilot = Load(history, saved.importedPilot).sidecar;
                var bytes = Read(legacy);
                Require(WorkbenchLocaleCsv.Parse(bytes).All(record => pilot.rows.Any(r => r.key == record[0])),
                    "旧批次含有未合并的标识，不能回导。");
                return bytes;
            });
        }

        internal static string Candidate(string expected, byte[] data, bool unreviewed, string scope = "Yuri71")
        {
            string folder = Folder(scope: scope);
            using var writer = Lock(folder);
            CheckLegacyWriter(scope);
            Check(expected, scope);
            return Deliver(folder, unreviewed ? "Yuri.unreviewed" : "Yuri.candidate", "_eng.txt", data);
        }

        private static string Deliver(string folder, string name, string extension, byte[] data)
        {
            string path = Path.Combine(folder, name + "." + Guid.NewGuid().ToString("N") + extension);
            Create(path, data);
            Require(Read(path).SequenceEqual(data), "导出回读不符。");
            return path;
        }
    }
}
