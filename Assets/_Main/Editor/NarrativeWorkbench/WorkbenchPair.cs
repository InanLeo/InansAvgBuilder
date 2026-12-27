using System;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Fixture storage only. A reader takes one immutable edition via one HEAD.
    // Unity's two independently imported production files do not provide this contract.
    internal sealed partial class WorkbenchPair
    {
        internal sealed class Edition
        {
            public readonly string Key;
            public readonly byte[] Script, Manifest;
            public readonly DialogueSegmentMap Map;
            public readonly string SourceVersion, ManifestVersion;

            internal readonly WorkbenchImportedEdition.Bundle Bundle;

            public Edition(string key, byte[] script, byte[] manifest, WorkbenchImportedEdition.Bundle bundle = null)
            {
                Key = key;
                Script = (byte[])script.Clone();
                Manifest = (byte[])manifest.Clone();
                Bundle = bundle;
                if (bundle != null)
                {
                    if (!bundle.Resolve(key).bytes.SequenceEqual(Script) || !bundle.Table.bytes.SequenceEqual(Manifest))
                        throw new InvalidDataException("导入资源与副本不一致。");
                    SourceVersion = DialogueSegmentMap.Version(bundle.Resolve(key));
                    ManifestVersion = DialogueSegmentMap.Version(bundle.Table);
                    Map = bundle.Map;
                    return;
                }
                using var body = new Asset(Script);
                using var table = new Asset(Manifest);
                SourceVersion = DialogueSegmentMap.Version(body.Value);
                ManifestVersion = DialogueSegmentMap.Version(table.Value);
                var found = false;
                TextAsset Resolve(string resource)
                {
                    if (resource == Key) { found = true; return body.Value; }
                    return Imported(resource);
                }
                if (!DialogueSegmentMap.TryCreate(table.Value.text, Resolve, out var map, out int line) || !found)
                    throw new InvalidDataException($"剧本与全量映射不匹配（映射第 {line} 行）。");
                Map = map;
            }
        }

        internal sealed class Asset : IDisposable
        {
            public readonly TextAsset Value;
            public Asset(byte[] bytes)
            {
                Value = new TextAsset(new ReadOnlySpan<byte>(bytes)) { hideFlags = HideFlags.HideAndDontSave };
                if (!Value.bytes.SequenceEqual(bytes))
                {
                    Dispose();
                    throw new InvalidDataException("临时文本的字节不一致。");
                }
            }
            public void Dispose() => Object.DestroyImmediate(Value);
        }

        internal static TextAsset Imported(string key)
        {
            var asset = Resources.Load<TextAsset>(key);
            string path = AssetDatabase.GetAssetPath(asset);
            if (!asset || WorkbenchCatalog.Key(path) != key || !File.ReadAllBytes(path).SequenceEqual(asset.bytes))
                throw new InvalidDataException("磁盘原稿与导入版本不符，请核对资源 · " + key);
            return asset;
        }

        internal enum Interrupt { None, AfterScript, AfterManifest, BeforeSwap }
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private readonly string root;
        private string Head => Path.Combine(root, "HEAD");
        internal string Id { get; }

        // No constructor accepts a destination path. Even the tests can only name a GUID.
        private WorkbenchPair(string id, bool create)
        {
            Id = CheckId(id);
            root = Path.GetFullPath("Library");
            if (!Directory.Exists(root)) throw new IOException("找不到工程缓存目录。");
            CheckDirectory(root);
            foreach (string name in new[] { "GoldfishWorkbench", "PairTrials", Id })
            {
                root = Path.Combine(root, name);
                if (create)
                {
                    if (name == Id && Directory.Exists(root)) throw new IOException("副本标识冲突。");
                    Directory.CreateDirectory(root);
                }
                CheckDirectory(root);
            }
        }

        private static void CheckDirectory(string directory)
        {
            if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("试提交目录缺失或包含链接。");
        }

        private static string CheckId(string id) => Guid.TryParseExact(id, "N", out var parsed) &&
            parsed.ToString("N") == id ? id : throw new InvalidDataException("副本版本标识无效。");

        private static string NewId() => Guid.NewGuid().ToString("N");

        private static byte[] ReadFile(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("拒绝读取链接文件。");
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length > 16 * 1024 * 1024) throw new InvalidDataException("试提交文件超出限制。");
            using var bytes = new MemoryStream();
            file.CopyTo(bytes);
            return bytes.ToArray();
        }

        private static void CreateFile(string path, byte[] value)
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(value, 0, value.Length);
            file.Flush(true);
        }

        private string Pointer => Utf8.GetString(ReadFile(Head));
        internal string Revision => Pointer;
        internal Edition Current => Read(Pointer);
        internal static WorkbenchPair Resume(string id) => new(id, false);

        internal string Prior(string token)
        {
            if (File.Exists(Approval)) throw new InvalidDataException("不能切换导入审核版本。");
            return Utf8.GetString(ReadFile(Marker(token, ".previous")));
        }

        internal Edition ReopenCopy(string token)
        {
            if (File.Exists(Approval)) throw new InvalidDataException("只能读取本机独立版本。");
            return Read(token);
        }

        private string Approval => Path.Combine(root, "APPROVAL");

        private WorkbenchImportedEdition Inspect()
        {
            return WorkbenchImportedEdition.Reopen(Utf8.GetString(ReadFile(Approval)));
        }

        private Edition Read(string pointer)
        {
            string[] info = pointer.Split('|');
            bool imported = File.Exists(Approval);
            if (info.Length != (imported ? 5 : 4) || !info[1].StartsWith("Dialogue Files/", StringComparison.Ordinal) ||
                info[1].Contains("..") || info[1].Contains('\\')) throw new InvalidDataException("副本指针格式错误。");
            string version = Path.Combine(root, CheckId(info[0]));
            CheckDirectory(version);
            byte[] script = ReadFile(Path.Combine(version, "script.txt")), map = ReadFile(Path.Combine(version, "map.txt"));
            var bundle = imported ? Inspect().Load(info[0], info[1], script, map) : null;
            if (bundle != null && (bundle.Version != info[4] ||
                Utf8.GetString(ReadFile(Path.Combine(version, "imports.txt"))) != bundle.Proof))
                throw new InvalidDataException("已导入的资源版本或核验依据发生变化。");
            var pair = new Edition(info[1], script, map, bundle);
            if (info[2] != pair.SourceVersion || info[3] != pair.ManifestVersion)
                throw new InvalidDataException("副本内容在核验后已变化。");
            return pair;
        }

        internal static WorkbenchPair Seed(Edition original)
        {
            var store = new WorkbenchPair(NewId(), true);
            string pointer = store.WriteEdition(original, Interrupt.None);
            CreateFile(store.Head, Utf8.GetBytes(pointer));
            return store;
        }

        internal static WorkbenchPair SeedImported(WorkbenchReview review)
        {
            if (!review.Approved || review.Imported == null)
                throw new InvalidOperationException("请先核验整版资源与改动。");
            review.Verify(review.Original);
            var store = new WorkbenchPair(NewId(), true);
            CreateFile(store.Approval, Utf8.GetBytes(review.Imported.Proof));
            string pointer = store.WriteEdition(review.Original, Interrupt.None);
            CreateFile(store.Head, Utf8.GetBytes(pointer));
            return store;
        }

        private string WriteEdition(Edition pair, Interrupt stop)
        {
            string id = NewId(), folder = Path.Combine(root, id);
            Directory.CreateDirectory(folder);
            CheckDirectory(folder);
            CreateFile(Path.Combine(folder, "script.txt"), pair.Script);
            if (stop == Interrupt.AfterScript) throw new IOException("已模拟剧本落盘后中断。");
            CreateFile(Path.Combine(folder, "map.txt"), pair.Manifest);
            if (stop == Interrupt.AfterManifest) throw new IOException("已模拟映射落盘后中断。");
            string pointer = string.Join("|", id, pair.Key, pair.SourceVersion, pair.ManifestVersion);
            if (File.Exists(Approval))
            {
                var bundle = Inspect().Stage(id, pair);
                CreateFile(Path.Combine(folder, "imports.txt"), Utf8.GetBytes(bundle.Proof));
                pointer += "|" + bundle.Version;
            }
            Read(pointer);
            return pointer;
        }

        internal string Commit(WorkbenchReview review, string expected, Interrupt stop = Interrupt.None)
        {
            if (!review.Approved) throw new InvalidOperationException("请先核对并确认本次剧本与映射差异。");
            return Swap(expected, review, stop);
        }

        internal string TryCandidate(WorkbenchReview review, string expected, Action validate)
        {
            if (validate == null || !review.Approved || review.Imported != null || File.Exists(Approval))
                throw new InvalidOperationException("只允许核对后的本机副本试应用。");
            return Swap(expected, review, Interrupt.None, validate: validate);
        }

        // The current revision alone does not identify the intended rollback target.
        // Require the exact pre-switch token retained by the reviewer.
        internal string Undo(string expected, string previous) =>
            Swap(expected, null, Interrupt.None, previous);

        internal string UndoCopy(string expected, string previous, Action validate)
        {
            if (validate == null || File.Exists(Approval)) throw new InvalidOperationException("请重新核对本机副本。");
            return Swap(expected, null, Interrupt.None, previous, validate);
        }

        private FileStream LockWriter()
        {
            // Writers serialize. A crash leaves a closed lock file and possibly unreachable
            // candidate folders. Neither one is authoritative. Never scan for the newest pair.
            Resume(Id);
            string path = Path.Combine(root, "writer.lock");
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("试提交锁不是普通文件。");
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        private string Marker(string pointer, string suffix) =>
            Path.Combine(root, CheckId(pointer.Split('|')[0]) + suffix);

        private void VerifyParent(string expected, string previous)
        {
            string path = Marker(expected, ".previous");
            if (!File.Exists(path)) throw new InvalidOperationException("当前副本没有可撤销的版本。");
            if (string.IsNullOrEmpty(previous) || Utf8.GetString(ReadFile(path)) != previous)
                throw new InvalidDataException("撤销目标与核对时的完整原版不一致，副本未切换。");
        }

        private string Swap(string expected, WorkbenchReview review, Interrupt stop, string previous = null,
            Action validate = null)
        {
            using var writer = LockWriter();
            if (Pointer != expected) throw new IOException("副本已变化，请重新核对。");
            var live = Read(expected);
            Edition next;
            if (review == null)
            {
                VerifyParent(expected, previous);
                next = Read(previous);
                if (next.Key != live.Key) throw new InvalidDataException("撤销目标来自其他剧本。");
            }
            else
            {
                review.Verify(live);
                if (live.Bundle != null && (review.Imported == null || review.Imported.Proof != Utf8.GetString(ReadFile(Approval))) ||
                    live.Bundle == null && review.Imported != null)
                    throw new InvalidDataException("试提交依据与当前副本不一致。");
                next = review.Candidate;
            }
            string pointer = WriteEdition(next, stop);
            return Install(expected, pointer, previous, stop, () =>
            {
                validate?.Invoke();
                var current = Read(expected);
                Read(pointer);
                review?.Verify(current);
            });
        }

        // Only the private writer can publish. The bytes File.Replace consumes
        // must still be the bytes we reviewed after potentially slow import checks.
        private string Install(string expected, string pointer, string previous, Interrupt stop, Action validate)
        {
            string pending = Marker(pointer, ".ready");
            string backup = Marker(pointer, ".previous");
            CreateFile(pending, Utf8.GetBytes(pointer));
            if (stop == Interrupt.BeforeSwap) throw new IOException("已模拟切换版本之前中断。");
            if (Pointer != expected) throw new IOException("副本已变化，请重新核对。");
            validate();
            Resume(Id);
            if (previous != null) VerifyParent(expected, previous);
            if (Pointer != expected || Utf8.GetString(ReadFile(pending)) != pointer)
                throw new InvalidDataException("当前副本或待切换版本在核对期间已变化，未执行切换。");
            if (File.Exists(backup) || Directory.Exists(backup))
                throw new InvalidDataException("回滚记录已存在，未覆盖原记录。");

            File.Replace(pending, Head, backup);
            if (Pointer != pointer || Utf8.GetString(ReadFile(backup)) != expected)
                throw new InvalidDataException("切换后版本或回滚记录不符，已保留副本供检查。");
            return pointer;
        }
    }
}
