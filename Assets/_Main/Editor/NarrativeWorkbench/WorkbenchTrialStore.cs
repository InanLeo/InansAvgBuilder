using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Request = Goldfish.Narrative.Editor.WorkbenchGameRoute.Request;

namespace Goldfish.Narrative.Editor
{
    // Recovery is allowed only after a completed import. Never infer ownership from
    // an asset's name. A crash before the receipt is flushed leaves a retained copy.
    [InitializeOnLoad]
    internal static class WorkbenchTrialStore
    {
        internal const string Prefix = "Assets/__GoldfishTrial_";
        private const string Receipts = "Library/GoldfishWorkbench/TrialOwnership";
        private static readonly UTF8Encoding Utf8 = new(false, true);
        internal static string Notice { get; private set; }

        static WorkbenchTrialStore()
        {
            if (WorkbenchExchange.IsReceiver) EditorApplication.delayCall += OnReady;
        }

        private static void OnReady()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !WorkbenchDraftPlay.Occupied &&
                !WorkbenchGameRoute.Busy && WorkbenchGameRoute.Isolation() == null)
                Recover();
        }

        internal static bool IsTrial(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith(Prefix, StringComparison.Ordinal) ||
                path.Length < Prefix.Length + 32) return false;
            int end = Prefix.Length + 32;
            if (end != path.Length && path[end] != '/') return false;
            string id = path.Substring(Prefix.Length, 32);
            return Guid.TryParseExact(id, "N", out var token) && token.ToString("N") == id;
        }

        private static void CheckFile(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("试演文件或目录含有链接。");
        }

        private static string Receipt(string id)
        {
            _ = WorkbenchDraftPlay.Folder(id);
            if (Application.isPlaying || WorkbenchGameRoute.Isolation() != null)
                throw new IOException("仅可在已核验的独立工程中整理试演记录。");
            foreach (string dir in new[] { "Library", "Library/GoldfishWorkbench", Receipts })
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                CheckFile(dir);
            }
            return Receipts + "/" + id + ".json";
        }

        [Serializable]
        private sealed class Stamp
        {
            public string project, id, source, version, resource, candidate, locale, assetGuid;
            public string[] metadata;
        }

        private static string Digest(string path)
        {
            CheckFile(path);
            using var hash = SHA256.Create();
            using var stream = File.OpenRead(path);
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
        }

#if GOLDFISH_DIRECTOR_ENGLISH
        // Admission, import and retirement must resolve the same reviewed parent.
        // A request or a retained stamp is never used as an arbitrary resource path.
        internal static string EnglishVersion(string source)
        {
            if (source == WorkbenchYuriExcerpt.English) return WorkbenchYuriExcerpt.Carrier;
#if GOLDFISH_DIRECTOR_CHAPTER
            if (source == WorkbenchChapterFields.LaterEnglish)
            {
                var edition = WorkbenchImportedEdition.ReadInventory(out _);
                return WorkbenchExchange.Hash(edition[WorkbenchChapterFields.LaterEnglish]);
            }
#endif
            throw new InvalidDataException("试演原稿不在可核验的英文范围内。");
        }
#endif

        private static Stamp Inspect(string id, string source)
        {
            string parent = WorkbenchDraftPlay.Folder(id);
            string key = WorkbenchDraftPlay.Resource(id);
            string path = parent + "/Resources/" + key + ".txt";
            string[] objects = { parent, parent + "/Resources", parent + "/Resources/Dialogue Files", path };
            for (int i = 0; i < objects.Length - 1; i++)
            {
                CheckFile(objects[i]);
                string next = objects[i + 1];
                foreach (string entry in Directory.EnumerateFileSystemEntries(objects[i]))
                {
                    string item = entry.Replace('\\', '/');
                    if (item != next && item != next + ".meta")
                        throw new IOException("临时目录包含外来内容。");
                }
            }
            var stamp = new Stamp
            {
                project = Path.GetFullPath(Application.dataPath), id = id,
                source = WorkbenchGameRoute.Key, version = WorkbenchGameRoute.Version, locale = WorkbenchGameRoute.Locale,
                resource = key, candidate = Digest(path), assetGuid = AssetDatabase.AssetPathToGUID(path),
                metadata = objects.Select(item => Digest(item + ".meta")).ToArray()
            };
#if GOLDFISH_DIRECTOR_ENGLISH
            if (source != WorkbenchGameRoute.Key)
            {
                stamp.source = source;
                stamp.version = EnglishVersion(source);
                stamp.locale = "en";
            }
#endif
            if (source != stamp.source) throw new InvalidDataException("未能确认试演原稿。");
            if (string.IsNullOrEmpty(stamp.assetGuid) || AssetDatabase.GUIDToAssetPath(stamp.assetGuid) != path)
                throw new IOException("试演资源标识已改变。");
            return stamp;
        }

        internal static void Register(Request plan)
        {
            string path = Receipt(plan.id);
            var stamp = Inspect(plan.id, plan.key);
            if (plan.ActiveKey != stamp.resource || plan.ActiveVersion != stamp.candidate ||
                plan.sourceVersion != stamp.version || plan.key != stamp.source || plan.locale != stamp.locale)
                throw new InvalidDataException("试演资源与本次请求不符。");
            var bytes = Utf8.GetBytes(JsonUtility.ToJson(stamp));
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
            file.Flush(true);
        }

        internal static bool Retire(string id)
        {
            try
            {
                string folder = WorkbenchDraftPlay.Folder(id);
                string path = Receipt(id);
                if (!Directory.Exists(folder) && !File.Exists(folder + ".meta") && !File.Exists(path)) return true;
                if (!File.Exists(path)) throw new IOException("没有可核验的试演记录。");
                CheckFile(path);
                if (new FileInfo(path).Length > 8192 || !Directory.Exists(folder))
                    throw new IOException("试演资源或凭据不完整。");
                string recorded = File.ReadAllText(path, Utf8);
                var saved = JsonUtility.FromJson<Stamp>(recorded);
                if (saved == null || saved.id != id || recorded != JsonUtility.ToJson(Inspect(id, saved.source)))
                    throw new IOException("临时目录、内容或元数据已改变。");
                // Only the verified tree with this GUID, four metadata files and one
                // unchanged text asset qualifies. Never remove a parent's contents.
                if (!AssetDatabase.DeleteAsset(folder) || Directory.Exists(folder) || File.Exists(folder + ".meta"))
                    throw new IOException("临时目录尚未释放。");
                File.Delete(path);
                return true;
            }
            catch (Exception ex)
            {
                Notice = "已保留试演副本 " + id + " · " + (ex is IOException ? ex.Message : "记录核验失败，请检查目录。");
                Debug.LogWarning(Notice);
                return false;
            }
        }

        internal static int Recover()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || WorkbenchDraftPlay.Occupied ||
                WorkbenchGameRoute.Busy || WorkbenchGameRoute.Isolation() != null) return 0;
            Notice = null;
            int count = 0;
            foreach (var path in Directory.GetDirectories("Assets", "__GoldfishTrial_*"))
            {
                string folder = path.Replace('\\', '/');
                if (IsTrial(folder) && Retire(folder.Substring(Prefix.Length))) ++count;
            }
            if (count > 0 && Notice == null) Notice = $"已核验并释放 {count} 个上次未结束的试演副本。";
            return count;
        }
    }
}
