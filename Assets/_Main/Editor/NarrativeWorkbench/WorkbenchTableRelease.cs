using System;
using System.IO;
using System.Linq;
using System.Text;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // A release pin references the immutable author snapshot, never CURRENT.
    // Review revisions and production candidates have separate history.
    internal sealed class WorkbenchTableRelease
    {
        internal const string Empty = "-";
        internal readonly string Parent, Snapshot, Inputs, Target, Id, Draft;
        internal readonly int Count;
        private readonly byte[] data;
        internal byte[] Bytes => data.ToArray();
        private const string Header = "goldfish-table-candidate/1";
        private static readonly UTF8Encoding Encoder = new(false, true);

        private WorkbenchTableRelease(string parent, string snapshot, string inputs, string target, int count, string draft)
        {
            Parent = CheckId(parent, true);
            Snapshot = CheckId(snapshot);
            Inputs = CheckId(inputs);
            Target = CheckId(target);
            Require(count is > 0 and <= WorkbenchLocaleChapter.Limit, "候选条目数不符。");
            Count = count;
            Draft = CheckId(draft, true);
            data = Encoder.GetBytes(string.Join("\n", Header, Parent, Snapshot, Inputs, Target, count.ToString(System.Globalization.CultureInfo.InvariantCulture), Draft));
            Id = WorkbenchExchange.Hash(data);
        }

        internal static string CheckId(string id, bool optional = false)
        {
            Require((optional && id == Empty) || id?.Length == 64 && id.All(Uri.IsHexDigit) && id == id.ToUpperInvariant(),
                "注册候选版本无效，请保留现有文件。");
            return id;
        }

        // Include values as well as keys. A valid locale snapshot cannot be
        // rebound to a different address, owner, Unity ID or reviewed version.
        internal static string Fingerprint(WorkbenchLocaleSet set)
        {
            set.Validate();
            Require(set.rows.All(r => r.tableId != 0) &&
                set.rows.Select(r => r.tableId).Distinct().Count() == set.rows.Length,
                "表项编号缺失或重复，禁止重新分配。");
            using var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, Encoder, true))
            {
                w.Write(Header);
                if (set.schema == WorkbenchLocaleChapter.Schema)
                {
                    w.Write(set.schema);
                    w.Write(set.importedPilot ?? "");
                }
                w.Write(set.Scope);
                w.Write(set.document);
                w.Write(set.carrierVersion);
                w.Write(set.edition);
                w.Write(set.registry);
                w.Write(set.useWait);
                if (set.useWait) w.Write(set.waitSeconds);
                w.Write(set.rows.Length);
                foreach (var row in set.rows)
                {
                    w.Write(row.key);
                    w.Write(row.tableId);
                    w.Write(row.from);
                    w.Write(row.to);
                    w.Write(row.originalLine);
                    w.Write(row.speaker ?? "");
                    w.Write(row.sourceVersion);
                    w.Write(row.targetVersion);
                    w.Write(row.reviewedSource);
                    w.Write(row.Chinese);
                    w.Write(row.English);
                    w.Write(row.note);
                }
            }
            return WorkbenchExchange.Hash(bytes.ToArray());
        }

        internal static WorkbenchLocaleSet Approve(WorkbenchLocaleSet source, bool[] flags)
        {
            Require(flags?.Length == source.rows.Length && flags.Any(b => b), "请先逐条核对并勾选。");
            var next = source.Copy();
            for (int i = 0; i < flags.Length; i++)
            {
                if (!flags[i]) continue;
                var r = next.rows[i];
                Require(!r.Approved && !string.IsNullOrWhiteSpace(r.English), "不能核对缺译或已核对条目。");
                r.Translate(r.English, r.note, true);
            }
            return next;
        }

        internal static WorkbenchTableRelease Plan(string parent, string snapshot, string inputs, WorkbenchLocaleSet set, string draft = Empty)
        {
            string target = Fingerprint(set);
            Require(set.rows.All(r => r.Approved && !string.IsNullOrWhiteSpace(r.English)),
                "存在缺译或未核对条目，不能只提交其中一部分。");
            return new WorkbenchTableRelease(parent, snapshot, inputs, target, set.rows.Length, draft);
        }

        internal void Verify(WorkbenchLocaleSet current, string snapshot, string inputs)
        {
            Require(Id == Plan(Parent, snapshot, inputs, current, Draft).Id, "原稿、译文、审核、包版本或注册资源已变化。请重新预检。");
        }

        // Called with the scope's exclusive writer held for all mutations.
        internal static string Head(string folder)
        {
            string file = Path.Combine(folder, "CANDIDATE");
            if (File.Exists(file)) return CheckId(Encoder.GetString(WorkbenchLocaleJournal.Read(file, 64)), true);
            Require(!Directory.EnumerateFiles(folder, "*.release").Any(),
                "存在注册记录但指针缺失，请先恢复，不能视作从未发布。");
            return Empty;
        }

        internal static WorkbenchTableRelease Load(string folder, string id)
        {
            byte[] bytes = WorkbenchLocaleJournal.Read(Path.Combine(folder, CheckId(id) + ".release"), 512);
            string[] fields = Encoder.GetString(bytes).Split('\n');
            Require(WorkbenchExchange.Hash(bytes) == id && fields.Length == 7 && fields[0] == Header, "候选记录损坏。");
            if (!int.TryParse(fields[5], out int count)) throw new InvalidDataException("候选数量损坏。");
            var result = new WorkbenchTableRelease(fields[1], fields[2], fields[3], fields[4], count, fields[6]);
            Require(result.Id == id && result.Parent != id, "候选记录指向错误。");
            return result;
        }

        // File.Replace retains one unique prior pointer for every switch,
        // including a rollback to exactly the same immutable release. Bind the
        // confirmation to this history as well as the current content.
        internal static string History(string folder)
        {
            var entries = Directory.EnumerateFiles(folder)
                .Where(f => Path.GetExtension(f) is ".prior" or ".rejected")
                .Select(f => Path.GetFileName(f) + "|" + CheckId(Encoder.GetString(WorkbenchLocaleJournal.Read(f, 64)), true))
                .OrderBy(s => s, StringComparer.Ordinal);
            return WorkbenchExchange.Hash(Encoder.GetBytes(Head(folder) + "\n" + string.Join("\n", entries)));
        }

        internal static string PackagePath(string folder, string scope, string id)
        {
            Require(!string.IsNullOrEmpty(scope) && scope.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9'),
                "章节交接目录无效。");
            return Path.Combine(folder, scope + "." + CheckId(id) + ".gfchapter");
        }

        private static void Preserve(string path, byte[] bytes, int limit, string reason)
        {
            Require(bytes.Length > 0 && bytes.Length <= limit && !Directory.Exists(path), reason);
            if (!File.Exists(path))
            {
                string stage = path + "." + Guid.NewGuid().ToString("N") + ".part";
                WorkbenchLocaleJournal.Create(stage, bytes);
                Require(WorkbenchLocaleJournal.Read(stage, limit).SequenceEqual(bytes), reason);
                File.Move(stage, path);
            }
            Require(WorkbenchLocaleJournal.Read(path, limit).SequenceEqual(bytes), reason);
        }

        internal static void Switch(string folder, string expected, WorkbenchTableRelease next, Action verify,
            Action<string> readback, string history = null, string scope = null, byte[] package = null)
        {
            Require(Head(folder) == expected, "其他提交已更改注册候选，请重新打开。");
            string target = next?.Id ?? Empty;
            Require(target != expected && (next?.Parent == expected ||
                expected != Empty && Load(folder, expected).Parent == target), "必须提交新版或回到直接上版。");
            Require(history == null ? package == null && scope == null :
                History(folder) == history && (next == null) == (package == null),
                "审批页已失效，或缺少整章核验包。");
            string packet = package == null ? null : PackagePath(folder, scope, target);
            void CheckArtifacts()
            {
                if (next == null) return;
                Load(folder, target);
                if (packet != null)
                    Require(WorkbenchLocaleJournal.Read(packet, 16 * 1024 * 1024).SequenceEqual(package),
                        "整章核验包已变化，未允许继续使用。请保留原包重新预检。");
            }
            string path = Path.Combine(folder, "CANDIDATE");
            string file = Path.Combine(folder, Guid.NewGuid().ToString("N"));
            // A first-run crash may leave a prepared object but never a lost
            // previous pointer. Seed an explicit inactive state first.
            verify();
            if (!File.Exists(path)) WorkbenchLocaleJournal.Create(path, Encoder.GetBytes(Empty));
            if (next != null)
            {
                string objectPath = Path.Combine(folder, target + ".release");
                Preserve(objectPath, next.data, 512, "同名候选内容不同，请保留原文件。");
                if (packet != null)
                    Preserve(packet, package, 16 * 1024 * 1024, "同名核验包内容不同，未覆盖。请先核对快照与包版本。");
            }
            WorkbenchLocaleJournal.Create(file + ".next", Encoder.GetBytes(target));
            verify();
            CheckArtifacts();
            Require((history == null || History(folder) == history) && Head(folder) == expected &&
                Encoder.GetString(WorkbenchLocaleJournal.Read(file + ".next", 64)) == target,
                "切换前发现版本冲突。");
            File.Replace(file + ".next", path, file + ".prior");
            try
            {
                Require(Head(folder) == target, "候选指针回读失败。");
                CheckArtifacts();
                readback(target);
                CheckArtifacts();
                Require(Head(folder) == target, "复核期间出现了其他注册候选，已停止。");
            }
            catch (Exception error)
            {
                // Never roll another writer back on a late conflict.
                if (Head(folder) != target || Encoder.GetString(WorkbenchLocaleJournal.Read(file + ".prior", 64)) != expected)
                    throw new InvalidDataException("切换后发现并发改动，未覆盖新版本。请保留文件重新打开核对。", error);
                File.Replace(file + ".prior", path, file + ".rejected");
                Require(Head(folder) == expected, "未能核对回退后的指针，请保留全部候选记录。");
                throw new InvalidDataException("切换后核验失败，已恢复原候选。\n" + error.Message, error);
            }
        }
    }
}
