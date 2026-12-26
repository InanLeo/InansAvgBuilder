#if UNITY_EDITOR && P7_SCRATCH_WORKER
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DIALOGUE;
using VISUALNOVEL;
using Store = VISUALNOVEL.ResumeScratchStore;

// Standalone Mono only. Each phase receives the same fresh directory, never the prior process's state.
public static class ResumeFileContracts
{
    private static int checks;
    private static void Check(bool value, string label)
    {
        if (!value) throw new InvalidDataException(label);
        checks++;
    }

    private static string Digest(string text)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
    }

    private static string Memory(string json) =>
        Digest(json) + "\n" + json.Length.ToString("D8", CultureInfo.InvariantCulture) + "\n" + json;

    public static int Main(string[] args)
    {
        string phase = args[0], root = args[1];
        var token = Guid.ParseExact(args[2], "N");
        int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(phase == "write" ? "fr-FR" : "zh-CN");
        const string locale = "zh-Hans";
        var rows = new List<string> { "input \"Name\"", "SetPlayerName(<input>)" };
        var source = new Conversation(rows);
        source.SetOrigin(new DialogueOrigin("Tests/Memory", locale, "unit-test", rows));
        var next = new ResumeAddress(source.Origin, "zh-Hans:test/input/assign@1", 2);
        var values = new Dictionary<string, object>
        {
            ["name"] = "007", ["flag"] = false, ["tiny"] = float.Epsilon, ["score"] = 1,
            ["pi"] = Math.PI, ["text"] = "鱼\n\t\U0001F41F"
        };
        var rule = new ResumeRule(null, source, StoryRunner.Wait.TextInput, 0, next,
            Array.Empty<ResumeAddress>(), values.ToDictionary(k => k.Key, k => k.Value.GetType()), null,
            "zh-Hans:test/input/name@1", "Name");
        var catalog = new ResumeCatalog(locale, rule);
        ResumeCandidate Version(int n) => new ResumeCandidate(rule.Boundary, null,
            new Dictionary<string, object>(values) { ["score"] = n });
        string approved = Digest(string.Join("\n", rows));
        string stamp = approved;
        Store Make(Action<Store.Checkpoint, string> probe = null) => new Store(root, token, catalog, _ => stamp, probe);
        var store = Make();
        string main = Path.Combine(root, "001.p7");
        string backup = Path.Combine(root, "001.previous.p7");
        string marker = Path.Combine(root, "owner-" + args[2] + ".lock");
        string Expect(int n, bool previous = false)
        {
            Check(store.TryPrepare(1, previous, out var actual, out var id, out var issue), "read " + issue);
            Check(actual.Variables.All(p => p.Value.Equals(Version(n).Variables[p.Key])) &&
                ResumeMemory.Encode(actual) == ResumeMemory.Encode(Version(n)), "typed memory mismatch");
            Check(id == Digest(File.ReadAllText(previous ? backup : main)), "wrong revision");
            return id;
        }
        void Reject(Store target, int slot, string reason = null)
        {
            Check(!target.TryPrepare(slot, false, out var data, out var id, out var error) &&
                data == null && id == null && error != null && (reason == null || error == reason),
                $"read slot {slot} expected {reason}, got {error}");
        }
        string Write(int n, string expected)
        {
            Check(store.TryWrite(1, Version(n), expected, out var id, out var issue), "write " + issue);
            Check(id == Expect(n), "written revision");
            return id;
        }
        if (phase == "write")
        {
            Reject(store, 1, "missing-file");
            Write(1, null);
            Check(!File.Exists(backup), "phantom backup");
        }
        else if (phase == "interrupt")
        {
            string first = Expect(1);
            var worker = Make((at, _) =>
            {
                if (at != Store.Checkpoint.Verified) return;
                Console.WriteLine($"P7 files phase={phase} pid={pid} checks={checks} verified before replace");
                Environment.Exit(73); // Terminate this standalone test process before publication.
            });
            worker.TryWrite(1, Version(2), first, out _, out _);
            throw new InvalidDataException("missed interruption");
        }
        else if (phase == "recover")
        {
            string first = Expect(1);
            var orphan = Directory.GetFiles(root, "*.tmp").Single();
            Check(File.ReadAllText(orphan).EndsWith(ResumeMemory.Encode(Version(2)), StringComparison.Ordinal) &&
                !File.Exists(backup), "interrupted file became current");
            string second = Write(2, first);
            Check(Expect(1, true) == first, "previous differs");
            void Fail(Store target, string expected, string reason, ResumeCandidate candidate)
            {
                Check(!target.TryWrite(1, candidate, expected, out var id, out var issue) &&
                    id == null && issue == reason, $"write expected {reason}, got {issue}");
                stamp = approved;
                Check(Digest(File.ReadAllText(main)) == second && Digest(File.ReadAllText(backup)) == first,
                    "published slot or backup changed on failure");
                Check(Directory.GetFiles(root, "*.tmp").Single() == orphan, "temporary file leak");
            }
            Fail(store, null, "stale-revision", Version(3));
            Fail(store, first, "stale-revision", Version(3));
            Fail(store, second, "missing-candidate", null);
            Fail(store, second, "bad-type", new ResumeCandidate(rule.Boundary, null,
                new Dictionary<string, object>(values) { ["name"] = 7 }));
            foreach (Store.Checkpoint point in Enum.GetValues(typeof(Store.Checkpoint)))
                Fail(Make((at, _) => { if (at == point) throw new IOException("injected"); }),
                    second, "storage-failed", Version(3));
            Fail(Make((at, path) => { if (at == Store.Checkpoint.TempClosed) File.WriteAllText(path, "truncated"); }),
                second, "verification-failed", Version(3));
            Fail(Make((at, path) => { if (at == Store.Checkpoint.Verified) File.AppendAllText(path, "!"); }),
                second, "changed-file", Version(3));
            Fail(Make((at, _) => { if (at == Store.Checkpoint.Verified) stamp = Digest("now stale"); }),
                second, "stale-dependencies", Version(3));
            foreach (int invalidated in new[] { 1, 2 })
            {
                bool changed = false;
                var separate = new Store(root, token, catalog,
                    c => changed && (int)c.Variables["score"] == invalidated ? Digest("asset replaced") : approved,
                    (at, _) => changed = at == Store.Checkpoint.Verified);
                Fail(separate, second, "stale-dependencies", Version(3));
            }
            using (var held = File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Reject(store, 1, "storage-failed");
                Fail(store, second, "storage-failed", Version(3));
            }
            using (var held = File.Open(main, FileMode.Open, FileAccess.Read, FileShare.Read))
                Fail(store, second, "storage-failed", Version(3));
            using (var held = File.Open(backup, FileMode.Open, FileAccess.Read, FileShare.Read))
                Fail(store, second, "storage-failed", Version(3));
            stamp = null;
            Reject(store, 1, "missing-dependencies");
            stamp = Digest("new source");
            Reject(store, 1, "stale-dependencies");
            stamp = approved;
            Reject(new Store(root, token, new ResumeCatalog("en", rule), _ => approved), 1, "locale-mismatch");
            Reject(new Store(root, token, new ResumeCatalog(locale, rule, rule), _ => approved), 1, "ambiguous-id");

            void Unsafe(string path, Guid owner)
            {
                try { new Store(path, owner, catalog, _ => approved); }
                catch (ArgumentException) { checks++; return; }
                catch (InvalidDataException) { checks++; return; }
                throw new InvalidDataException("unsafe root accepted");
            }
            Unsafe(root, Guid.NewGuid());
            Unsafe(Path.GetFileName(root), token);
            Unsafe(Path.Combine(root, "..", Path.GetFileName(root)), token);
            var other = Guid.NewGuid();
            string absent = Path.Combine(root, "P7Scratch-" + other.ToString("N"));
            Directory.CreateDirectory(absent);
            Unsafe(absent, other);
            foreach (int invalid in new[] { -1, 1000, int.MaxValue })
            {
                Reject(store, invalid, "invalid-slot");
                Check(!store.TryWrite(invalid, Version(3), null, out _, out var problem) &&
                    problem == "invalid-slot", "unbounded slot");
            }
            Directory.CreateDirectory(Path.Combine(root, "099.p7"));
            Reject(store, 99, "unsafe-file");

            int slot = 10;
            string memory = ResumeMemory.Encode(Version(1));
            string json = memory.Substring(74);
            byte[] Wrap(string inner, int version = 1)
            {
                string body = "Goldfish-P7-scratch/" + version + "|" + slot.ToString("D3") + "|" + stamp + "\n" + inner;
                return Encoding.UTF8.GetBytes(Digest(body) + "\n" + body);
            }
            void Bad(byte[] bytes, string issue = null)
            {
                string path = Path.Combine(root, slot.ToString("D3") + ".p7");
                using (var output = File.Open(path, FileMode.CreateNew)) output.Write(bytes, 0, bytes.Length);
                Reject(store, slot, issue);
                Check(!store.TryWrite(slot, Version(3), Digest(File.ReadAllText(path)), out _, out _) &&
                    File.ReadAllBytes(path).SequenceEqual(bytes), "damaged file replaced");
                slot++;
            }
            Bad(File.ReadAllBytes(main), "wrong-slot");
            Bad(Array.Empty<byte>(), "truncated");
            Bad(new byte[4194305], "oversized");
            Bad(new byte[] { 0xC3, 0x28 });
            Bad(Encoding.UTF8.GetBytes("{\"conversation\":[]}"), "bad-header");
            Bad(Wrap(memory, 2), "unsupported-container");
            Bad(Wrap(memory.Substring(0, memory.Length - 1)));
            Bad(Wrap(memory.Replace("007", "008")), "corrupt");
            Bad(Wrap(Memory(json.Replace("\"schema\":1", "\"schema\":2"))), "future-schema");
            Bad(Wrap(Memory(json.Replace("\"schema\":1", "\"schema\":0"))), "unsupported-schema");
            Bad(Wrap(Memory(json.Replace("unit-test", "new-edition"))), "unmapped-edition");
            Bad(Wrap(Memory(json.Replace("Tests/Memory", "Tests/Other"))));
            Bad(Wrap(Memory(json.Replace("\"name\":\"name\",\"type\":\"string\"", "\"name\":\"name\",\"type\":\"int\""))), "bad-type");
            Bad(Wrap(Memory(json.Insert(1, "\"unexpected\":true,"))), "noncanonical");
            var corrupt = Wrap(memory);
            corrupt[0] ^= 1;
            Bad(corrupt, "corrupt");
            Check(Expect(2) == second && Expect(1, true) == first, "unrelated slots changed");
            Write(3, second);
        }
        else if (phase == "reopen")
        {
            Expect(3);
            Expect(2, true);
            Check(store.TryWrite(5, Version(1), null, out var rev, out _) &&
                store.TryWrite(5, Version(2), rev, out _, out _), "recovery fixture");
            File.WriteAllText(Path.Combine(root, "005.p7"), "broken");
            Reject(store, 5, "bad-header");
            Check(!store.TryWrite(5, Version(3), Digest("broken"), out _, out var issue) &&
                issue == "bad-header" && File.ReadAllText(Path.Combine(root, "005.p7")) == "broken",
                "unreadable current replaced");
            Check(store.TryPrepare(5, true, out var old, out var id, out _) && id == rev &&
                ResumeMemory.Encode(old) == ResumeMemory.Encode(Version(1)), "explicit backup");
        }
        else throw new ArgumentException("unknown phase");
        Console.WriteLine($"P7 files phase={phase} pid={pid} checks={checks}");
        return 0;
    }
}
#endif
