using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DIALOGUE;

// Standalone Mono check compiled beside the runtime sources. Uses a fresh sibling of the test executable.
internal static class GalleryStorageContracts
{
    private static int count;

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        count++;
    }

    private static void Catalog()
    {
        var lines = new List<string> { "fixture" };
        var zh = new DialogueOrigin("Dialogue Files/F", "zh-Hans", "v1", lines);
        var en = new DialogueOrigin("Dialogue Files/F_eng", "en", "v1", lines);
        var a = new GalleryCatalog.Entry { id = "cg.1", fullImage = "Graphics/Gallery/001",
            chinese = "Graphics/Z", english = "Graphics/E", chapter = zh.ResourceKey };
        var b = new GalleryCatalog.Entry { id = "cg.2", fullImage = "Graphics/Gallery/002",
            chinese = "Graphics/B", english = "Graphics/B", chapter = zh.ResourceKey };
        Check(GalleryCatalog.TryRead(new[] { b, a }, out var items) && items[0].id == "cg.2", "catalog order");
        Check(a.Matches(zh, "Graphics/Z", "Cinematic", 0) && a.Matches(en, "Graphics/E", "Cinematic", 0), "paired registration");
        Check(!a.Matches(en, "Graphics/Z", "Cinematic", 0) && !a.Matches(zh, "Graphics/z", "Cinematic", 0), "exact path");
        Check(!a.Matches(zh, "Graphics/Z", "Background", 0) && !a.Matches(zh, "Graphics/Z", "Cinematic", 1), "exact panel");
        Check(!a.Matches(null, "Graphics/Z", "Cinematic", 0), "no origin");
        b.english = a.english;
        Check(!GalleryCatalog.TryRead(new[] { a, b }, out _), "ambiguous translation");
        b.english = "Graphics/B";
        b.id = a.id;
        Check(!GalleryCatalog.TryRead(new[] { a, b }, out _), "duplicate id");
        a.chinese = "Graphics/Renamed";
        Check(a.Matches(zh, a.chinese, "Cinematic", 0) && a.id == "cg.1", "renamed");
    }

    public static void Main(string[] args)
    {
        var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Gallery-" + Guid.Parse(args[0]).ToString("N"));
        string path = Path.Combine(root, "gallery.vng");
        var store = new GalleryStore(path);
        if (args.Length > 1)
        {
            Check(!store.Failed && store.Current.unlockedImages.SequenceEqual(new[] { "001", "retired", "cg.open" }), "cold set");
            Check(store.Current.newImages.Count == 0, "cold viewed");
            Console.WriteLine("Cold gallery " + count);
            return;
        }
        if (Directory.Exists(root)) throw new Exception("Occupied scratch path.");
        Catalog();
        Directory.CreateDirectory(root);
        Check(!store.Failed && !File.Exists(path), "empty read");
        string old = "{\"unlockedImages\":[\"001\",\"001\",\"retired\"]}";
        File.WriteAllText(path, old);
        Check(!store.Commit(new GalleryConfig()) && File.ReadAllText(path) == old, "race on create");
        store = new GalleryStore(path);
        var next = store.Current;
        Check(next.unlockedImages.SequenceEqual(new[] { "001", "retired" }) && next.newImages.Count == 0, "legacy");
        next.unlockedImages.Add("cg.open");
        next.newImages.Add("cg.open");
        Check(store.Commit(next) && File.ReadAllText(path + ".bak") == old, "publish and preserve");
        var first = File.ReadAllBytes(path);
        var stale = new GalleryStore(path);
        var viewed = stale.Current;
        Check(viewed.newImages.Single() == "cg.open", "persist new");
        viewed.newImages.Clear();
        Check(store.Commit(viewed) && File.ReadAllBytes(path + ".bak").SequenceEqual(first), "persist viewed");
        var second = File.ReadAllBytes(path);
        Check(!stale.Commit(next) && File.ReadAllBytes(path).SequenceEqual(second), "stale write");
        using (File.Open(path + ".lock", FileMode.CreateNew, FileAccess.Write, FileShare.None))
            Check(!store.Commit(next) && File.ReadAllBytes(path).SequenceEqual(second), "writer contention");
        File.Delete(path + ".lock");
        File.WriteAllBytes(path + ".orphan.tmp", first);
        Check(new GalleryStore(path).Current.newImages.Count == 0, "ignored orphan");
        string other = Path.Combine(root, "damaged.vng");
        File.WriteAllBytes(other + ".bak", first);
        var backup = new GalleryStore(other);
        Check(backup.Failed && !backup.Commit(next) && !File.Exists(other), "backup alone");
        Action<byte[]> reject = bytes =>
        {
            File.WriteAllBytes(other, bytes);
            var broken = new GalleryStore(other);
            Check(broken.Failed && broken.Current.unlockedImages.Count == 0 && !broken.Commit(next) &&
                bytes.SequenceEqual(File.ReadAllBytes(other)) && first.SequenceEqual(File.ReadAllBytes(other + ".bak")), "bad input");
        };
        foreach (string sample in new[] { "{}", "[]", "null", "{\"unlockedImages\":null}", "{\"unlockedImages\":[7]}",
            "{\"unlockedImages\":[\" \"]}", "{\"unlockedImages\":[],\"version\":9}", "{\"unlockedImages\":[],\"unlockedImages\":[]}", old + "{}" })
            reject(System.Text.Encoding.UTF8.GetBytes(sample));
        for (int i = 0; i < first.Length; i++) reject(first.Take(i).ToArray());
        var changed = first.ToArray();
        changed[Array.IndexOf(changed, (byte)'c', 40)] ^= 1;
        reject(changed);
        File.WriteAllBytes(other, first);
        File.WriteAllText(other + ".bak", "invalid");
        var badPrior = new GalleryStore(other);
        Check(!badPrior.Commit(viewed) && first.SequenceEqual(File.ReadAllBytes(other)) &&
            badPrior.Current.newImages.Count == 1 && File.ReadAllText(other + ".bak") == "invalid", "failed replace rollback");
        var blocked = new GalleryStore(Path.Combine(other, "gallery.vng"));
        Check(!blocked.Commit(next) && blocked.Failed && blocked.Current.unlockedImages.Count == 0, "not writable");
        Check(!Directory.EnumerateFiles(root, "*.tmp").Except(new[]{ path + ".orphan.tmp" }).Any(), "owned temp cleanup");
        Console.WriteLine("Gallery storage " + count);
    }
}
