using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

[Serializable]
public class GalleryConfig
{
    public static GalleryConfig activeConfig;
    public const bool ENCRYPT = false;
    public static string filePath => $"{FilePaths.root}gallery.vng";
    public List<string> unlockedImages = new List<string>();
    public List<string> newImages = new List<string>();

    private static GalleryStore store;
    private static string failedWrite;
    internal static bool Failed => store?.Failed == true || failedWrite == filePath;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        activeConfig = null;
        store = null;
        failedWrite = null;
    }

    public static void Load()
    {
        if (Preview) return;
        store = new GalleryStore(filePath, Debug.LogWarning);
        activeConfig = store.Current;
    }

    private static void EnsureLoaded()
    {
        if (activeConfig == null || store == null || store.Path != filePath) Load();
    }

    private static bool Preview
    {
        get
        {
#if UNITY_EDITOR
            return FilePaths.DirectorRoot != null;
#else
            return false;
#endif
        }
    }

    // Retain the old profile API. A failed write must not publish uncommitted credit.
    public static void Save()
    {
        if (Preview || activeConfig == null) return;
        var requested = activeConfig;
        if (store == null) Load();
        if (store.Path != filePath) return;
        Commit(requested);
    }

    private static void Commit(GalleryConfig value)
    {
        failedWrite = store.Commit(value) ? null : store.Path;
        activeConfig = store.Current;
    }

    public static void Erase()
    {
        if (Preview) return;
        EnsureLoaded();
        Commit(new GalleryConfig());
    }

    public static void UnlockImage(string imageName)
    {
        if (Preview || string.IsNullOrWhiteSpace(imageName)) return;
        EnsureLoaded();
        if (activeConfig.unlockedImages.Contains(imageName)) return;
        var next = activeConfig.Copy();
        next.unlockedImages.Add(imageName);
        next.newImages.Add(imageName);
        Commit(next);
    }

    public static bool ImageIsUnlocked(string imageName)
    {
        if (Preview) return false;
        EnsureLoaded();
        return activeConfig.unlockedImages.Contains(imageName);
    }

    internal static void Viewed(string id)
    {
        if (Preview || !ImageIsUnlocked(id) || !activeConfig.newImages.Contains(id)) return;
        var next = activeConfig.Copy();
        next.newImages.Remove(id);
        Commit(next);
    }

    internal GalleryConfig Copy() => new GalleryConfig
    {
        unlockedImages = unlockedImages.Distinct(StringComparer.Ordinal).ToList(),
        newImages = newImages.Distinct(StringComparer.Ordinal).ToList()
    };
}

// A profile is a single published revision. Never infer unlocks from slots or a lone backup.
internal sealed class GalleryStore
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    internal readonly string Path;
    private string Backup => Path + ".bak";
    private byte[] snapshot;
    private bool readable;
    private GalleryConfig committed = new GalleryConfig();
    internal GalleryConfig Current => committed.Copy();
    internal bool Failed { get; private set; }

    private readonly Action<string> warn;

    internal GalleryStore(string path, Action<string> warn = null)
    {
        this.warn = warn;
        Path = path;
        try
        {
            snapshot = Read(Path);
            if (snapshot != null) committed = Decode(snapshot);
            else if (Read(Backup) != null) throw new InvalidDataException("Missing gallery primary.");
            readable = true;
        }
        catch (Exception e) when (Expected(e)) { Fail(e); }
    }

    private void Fail(Exception e)
    {
        Failed = true;
        warn?.Invoke("Gallery profile unchanged. " + e.Message);
    }

    private static bool Expected(Exception e) => e is IOException || e is InvalidDataException ||
        e is UnauthorizedAccessException || e is System.Security.SecurityException ||
        e is ArgumentException || e is JsonException || e is NotSupportedException;

    private static byte[] Read(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxBytes) throw new InvalidDataException("Oversize gallery.");
            using var reader = new BinaryReader(stream);
            return reader.ReadBytes((int)stream.Length);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static byte[] Encode(GalleryConfig value)
    {
        var data = new JObject
        {
            ["version"] = 1,
            ["unlockedImages"] = new JArray(value.unlockedImages),
            ["newImages"] = new JArray(value.newImages)
        };
        using var hash = SHA256.Create();
        data["checksum"] = Convert.ToBase64String(hash.ComputeHash(Utf8.GetBytes(data.ToString(Formatting.None))));
        return Utf8.GetBytes(data.ToString(Formatting.None));
    }

    private static List<string> Ids(JToken token)
    {
        if (!(token is JArray ids) || ids.Any(t => t.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)t)))
            throw new InvalidDataException("Invalid gallery identifiers.");
        return ids.Values<string>().ToList();
    }

    private static GalleryConfig Decode(byte[] bytes)
    {
        using var reader = new JsonTextReader(new StringReader(Utf8.GetString(bytes).TrimStart('\uFEFF')))
            { DateParseHandling = DateParseHandling.None, MaxDepth = 4 };
        var data = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new InvalidDataException("Trailing gallery data.");
        var value = new GalleryConfig { unlockedImages = Ids(data["unlockedImages"]) };
        if (data.Count == 1) return value.Copy(); // Original unversioned JSON, already viewed.
        value.newImages = Ids(data["newImages"]);
        if (!bytes.SequenceEqual(Encode(value)) || value.newImages.Except(value.unlockedImages).Any())
            throw new InvalidDataException("Unknown or damaged gallery revision.");
        return value.Copy();
    }

    internal bool Commit(GalleryConfig value)
    {
        if (!readable) return false;
        string temp = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            var bytes = Encode(value.Copy());
            if (bytes.Length > MaxBytes) throw new InvalidDataException("Oversize gallery.");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            var staged = Read(temp);
            if (staged == null || !bytes.SequenceEqual(staged)) throw new IOException("Gallery verification failed.");
            var verified = Decode(staged);
            using var writer = new FileStream(Path + ".lock", FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 1, FileOptions.DeleteOnClose);
            var prior = Read(Backup);
            var current = Read(Path);
            if (snapshot == null)
            {
                if (current != null || prior != null) throw new IOException("Gallery already exists.");
                File.Move(temp, Path);
            }
            else
            {
                if (current == null || !snapshot.SequenceEqual(current)) throw new IOException("Gallery changed externally.");
                if (prior != null) Decode(prior);
                File.Replace(temp, Path, Backup);
            }
            created = false;
            committed = verified;
            snapshot = bytes;
            Failed = false;
            return true;
        }
        catch (Exception e) when (Expected(e)) { Fail(e); return false; }
        finally
        {
            if (created)
            {
                try { File.Delete(temp); }
                catch (Exception e) when (Expected(e)) { warn?.Invoke(e.Message); }
            }
        }
    }
}
