// Disposable Editor copy only. Seed page 7 with ProfileLifetime, then run twice (second with -ledgerCold).
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VISUALNOVEL;

[InitializeOnLoad]
public static class ReadLedgerContracts
{
    private const string Timer = "Goldfish.ReadLedger.Deadline";
    private const string Root = "Logs/ReadLedgerChecks";
    private const string Leaf = "Profile/read-ledger.dat";
    private const string Key = "Dialogue Files/Yuri event DEMO";
    private static string Primary => Path.Combine(FilePaths.runtimePath, Leaf);
    private static bool Cold => Environment.GetCommandLineArgs().Contains("-ledgerCold");
    private static int step, checks;
    private static double next;
    private static DialogueSegmentMap map;
    private static Sample first, second, english;
    private static ReadLedger ledger;

    // Observations are detached fixtures. No live segment completion is inferred by the probe.
    private sealed class Sample
    {
        public readonly Conversation Active;
        public readonly DialogueSegmentSource? Source;

        public Sample(string key, string locale, int row, TextAsset asset = null)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            asset ??= Resources.Load<TextAsset>(key);
            var lines = asset.text.Replace("\r\n", "\n").Split('\n').ToList();
            Active = new Conversation(lines, row - 1);
            var origin = Activator.CreateInstance(typeof(DialogueOrigin), flags, null,
                new object[] { key, locale, DialogueSegmentMap.Version(asset), lines }, null);
            typeof(Conversation).GetMethod("SetOrigin", flags).Invoke(Active, new[] { origin });
            Source = (DialogueSegmentSource?)typeof(Conversation).GetMethod("SegmentSource", flags)
                .Invoke(Active, new object[] { row - 1, 1 });
        }

        public bool Read(ReadLedger book) => book.HasRead(Active, Source);
        public bool Mark(ReadLedger book) => book.TryMark(Active, Source);
    }

    static ReadLedgerContracts() => EditorApplication.update += Tick;

    public static void Begin()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!Application.isBatchMode || Directory.Exists(Path.Combine(project, ".git")) ||
            File.Exists(Path.Combine(project, ".git")) || Application.companyName != "P0Isolation" ||
            !Application.productName.StartsWith("P4Ledger", StringComparison.Ordinal) ||
            Path.GetFullPath(FilePaths.runtimePath).Replace('\\', '/') != Application.dataPath + "/Appdata/" ||
            FilePaths.root != Application.dataPath + "/gameData/")
            throw new InvalidOperationException("Use an isolated Editor copy with a disposable product identity.");

        if (!Cold && (Directory.Exists(Root) || Directory.Exists(Path.GetDirectoryName(Primary))))
            throw new IOException("Use a fresh disposable ledger fixture.");
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Timer, (float)EditorApplication.timeSinceStartup + 100);
        EditorApplication.EnterPlaymode();
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("FAIL " + message);
        checks++;
        Debug.Log("P4Ledger PASS " + message);
    }

    private static void Finish(int code)
    {
        SessionState.EraseFloat(Timer);
        Debug.Log($"P4Ledger exit={code} cold={Cold} step={step} checks={checks}");
        EditorApplication.Exit(code);
    }

    private static void Tick()
    {
        float deadline = SessionState.GetFloat(Timer, 0);
        if (deadline == 0) return;
        double now = EditorApplication.timeSinceStartup;
        if (now > deadline) { Finish(3); return; }
        if (!EditorApplication.isPlaying || Time.frameCount < 10 || now < next) return;
        try
        {
            if (step == 0)
            {
                if (MainMenu.instance == null) return;
                Check(DialogueSegmentMap.TryCreate(Resources.Load<TextAsset>(DialogueSegmentMap.Resource).text,
                    Resources.Load<TextAsset>, out map, out _), "verified manifest");
                first = new Sample(Key, "zh-Hans", 3);
                second = new Sample(Key, "zh-Hans", 7);
                english = new Sample(Key + "_eng", "en", 3);
                ledger = new ReadLedger(map);
                int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                if (Cold)
                {
                    Check(File.ReadAllText(Root + "/pid") != pid.ToString(), "new Unity process " + pid);
                    VerifyDisk();
                }
                else
                {
                    Directory.CreateDirectory(Root);
                    File.WriteAllText(Root + "/pid", pid.ToString());
                    WriteSlot(65);
                    WriteSlot(66);
                    File.WriteAllText(Root + "/controls", Controls());
                    Check(ledger.Status == ReadLedger.State.Ready && !first.Read(ledger) &&
                        !File.Exists(Primary), "no credit or file from existing saves");
                    ExerciseStorage();
                }
                Select(65);
            }
            else
            {
                var dialogue = DialogueSystem.instance;
                if (dialogue == null || !dialogue.prormpt.isShowing) return;
                int slot = step == 2 ? 66 : 65;
                var active = VNGameSave.activeFile;
                Check(active.slotNumber == slot && active.playerName == "Fixture" + slot &&
                    dialogue.conversationManager.conversationProgress == 2, "loaded " + slot);
                var restored = dialogue.conversationManager.GetConversationQueue().First();
                Check(restored.Origin == null && !ledger.HasRead(restored, first.Source) &&
                    !ledger.TryMark(restored, first.Source), "legacy queue has no binding");
                if (Cold || step == 3)
                {
                    VerifyDisk();
                    Finish(0);
                    return;
                }
                if (step == 1)
                {
                    Check(!first.Read(ledger) && first.Mark(ledger) && !english.Read(ledger), "first synthetic mark");
                    Select(66);
                }
                else
                {
                    Check(first.Read(ledger) && !second.Read(ledger) && second.Mark(ledger), "independent of slot");
                    File.WriteAllText(Root + "/digest", Digest(Primary));
                    Select(65);
                }
            }
            step++;
            next = now + 3;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Finish(4);
        }
    }

    private static void VerifyDisk()
    {
        var disk = new ReadLedger(map);
        Check(first.Read(disk) && second.Read(disk) && !english.Read(disk) &&
            first.Read(ledger) && second.Read(ledger), "profile survives rollback or restart");
        Check(File.ReadAllText(Root + "/digest") == Digest(Primary), "ledger SHA256 " + Digest(Primary));
        Check(File.ReadAllText(Root + "/controls") == Controls(), "slots, preferences and gallery unchanged");
    }

    private static string Digest(string path)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }

    private static string Controls() => string.Join("\n", Directory.GetFiles(FilePaths.gameSaves)
        .Where(x => !x.EndsWith(".meta")).OrderBy(x => x, StringComparer.Ordinal)
        .Concat(new[] { VN_Configuration.filePath, GalleryConfig.filePath }).Select(x => x + " " + Digest(x)));

    private static void WriteSlot(int number)
    {
        var file = FileManager.Load<VNGameSave>(FilePaths.gameSaves + "49.vns", VNGameSave.ENCRYPT);
        file.slotNumber = number;
        file.playerName = "Fixture" + number;
        if (File.Exists(file.filePath) || File.Exists(file.screenshotPath))
            throw new IOException("Fixture slot already occupied.");
        FileManager.Save(file.filePath, JsonUtility.ToJson(file), VNGameSave.ENCRYPT);
    }

    private static void Select(int number)
    {
        VNMenuManager.instance.OpenLoadPage();
        var menu = SaveAndLoadMenu.instance;
        menu.PopulateSaveSlotForPage(9);
        var slot = menu.saveSlots[number - 65];
        Check(slot.fileNumber == number && slot.loadButton.gameObject.activeSelf, "load button " + number);
        slot.loadButton.onClick.Invoke();
    }

    private static void ExerciseStorage()
    {
        string root = Root + "/storage";
        string file = Path.Combine(root, Leaf);
        var book = new ReadLedger(map, root);
        var stale = new ReadLedger(map, root);
        var missing = new Sample(Key, "zh-Hans", 4);
        Check(!missing.Read(book) && !missing.Mark(book) && !book.TryMark(first.Active, null) &&
            !book.TryMark(second.Active, first.Source) && !File.Exists(file), "unmapped or mismatched input");
        Directory.CreateDirectory(root);
        File.WriteAllText(root + "/Profile", "obstruction");
        Check(!first.Mark(book) && !first.Read(book) && File.ReadAllText(root + "/Profile") == "obstruction",
            "first write failure grants nothing");
        File.Delete(root + "/Profile");
        Check(first.Mark(book) && first.Read(book) && !english.Read(book), "retry after obstruction");
        byte[] prior = File.ReadAllBytes(file);
        Check(first.Mark(book) && !File.Exists(file + ".bak") && prior.SequenceEqual(File.ReadAllBytes(file)),
            "idempotent mark does not replace");
        Check(!second.Mark(stale) && prior.SequenceEqual(File.ReadAllBytes(file)), "stale writer rejected");
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            Check(!second.Mark(book) && !second.Read(book), "locked primary refuses commit");
        Check(prior.SequenceEqual(File.ReadAllBytes(file)) &&
            Directory.GetFiles(Path.GetDirectoryName(file), "*.tmp").Length == 0, "failed stage cleaned up");
        File.WriteAllBytes(file + ".abandoned.tmp", Encoding.ASCII.GetBytes("incomplete"));
        Check(first.Read(new ReadLedger(map, root)) && second.Mark(book) &&
            prior.SequenceEqual(File.ReadAllBytes(file + ".bak")), "ignore abandoned stage and retry with backup");
        var both = File.ReadAllBytes(file);
        Check(english.Mark(book) && english.Read(new ReadLedger(map, root)) &&
            both.SequenceEqual(File.ReadAllBytes(file + ".bak")), "rotate previous revision, separate locale");

        string reverse = Root + "/reverse";
        var other = new ReadLedger(map, reverse);
        Check(!first.Read(other) && english.Mark(other) && !first.Read(other) && second.Mark(other) &&
            first.Mark(other) && Digest(file) == Digest(Path.Combine(reverse, Leaf)), "canonical across orders");

        string recovery = Root + "/recovery";
        Directory.CreateDirectory(recovery + "/Profile");
        var target = Path.Combine(recovery, Leaf);
        File.Copy(file + ".bak", target + ".bak");
        var orphan = new ReadLedger(map, recovery);
        Check(!first.Read(orphan) && !english.Mark(orphan) && !File.Exists(target), "backup needs explicit recovery");
        File.WriteAllText(target, "broken");
        var damaged = new ReadLedger(map, recovery);
        Check(!first.Read(damaged) && !first.Mark(damaged) && File.ReadAllText(target) == "broken" &&
            both.SequenceEqual(File.ReadAllBytes(target + ".bak")), "preserve damaged primary and valid backup");
        Directory.CreateDirectory(Root + "/restored/Profile");
        File.Copy(target + ".bak", Path.Combine(Root + "/restored", Leaf));
        var recovered = new ReadLedger(map, Root + "/restored");
        Check(first.Read(recovered) && second.Read(recovered) && !english.Read(recovered), "recover prior revision in clean root");

        string valid = Encoding.ASCII.GetString(both);
        Reject("", "empty");
        Reject(valid.Substring(0, valid.Length - 3), "truncated");
        Reject(valid.Replace("late@1", "late@2"), "checksum mismatch");
        Reject(valid.Replace("goldfish-read|1", "goldfish-read|0"), "unknown", ReadLedger.State.UnsupportedVersion);
        Reject(valid.Replace("goldfish-read|1", "goldfish-read|2"), "future", ReadLedger.State.UnsupportedVersion);
        Reject(valid.Replace("goldfish-read|1", "different|1"), "wrong magic");
        string unit = "zh-Hans:yuri/opening/late@1\n";
        Reject(Signed(unit + unit), "duplicate");
        Reject(Signed(unit + "unknown\n"), "bad unit");
        Reject(Signed(unit + "en:yuri/opening/late@1\n"), "out of order");
        Check(!first.Read(new ReadLedger(null, root)) && !second.Mark(new ReadLedger(null, root)), "unavailable map");
        ExerciseRevision();
    }

    private static string Signed(string rows)
    {
        string body = "goldfish-read|1\n" + rows;
        using var hash = SHA256.Create();
        return body + "sha256|" + BitConverter.ToString(hash.ComputeHash(Encoding.ASCII.GetBytes(body)))
            .Replace("-", "") + "\n";
    }

    private static void Reject(string data, string label, ReadLedger.State expected = ReadLedger.State.InvalidData)
    {
        string root = Root + "/" + label;
        Directory.CreateDirectory(root + "/Profile");
        string file = Path.Combine(root, Leaf);
        var bytes = Encoding.ASCII.GetBytes(data);
        File.WriteAllBytes(file, bytes);
        var book = new ReadLedger(map, root);
        Check(book.Status == expected && !first.Read(book) && !second.Mark(book) &&
            bytes.SequenceEqual(File.ReadAllBytes(file)) && !File.Exists(file + ".bak"), "preserve " + label);
    }

    private static void ExerciseRevision()
    {
        const string key = "Dialogue Files/test";
        const string root = Root + "/revision";
        var split = new TextAsset("\"One\"\n\"Two\"");
        var joined = new TextAsset("\"One and two\"");
        DialogueSegmentMap Parse(TextAsset asset, string rows)
        {
            string header = $"goldfish-segments|1|dialogue-1\n{key}|en|{DialogueSegmentMap.Version(asset)}\n";
            DialogueSegmentMap.TryCreate(header + rows, _ => asset, out var result, out _);
            return result;
        }
        const string rows = "1|1|root|test/part/a@1\n2|1|root|test/part/b@1";
        const string pair = "1|1|root|test/part/a@1,test/part/b@1";
        var a = new Sample(key, "en", 1, split);
        var b = new Sample(key, "en", 2, split);
        var ab = new Sample(key, "en", 1, joined);
        var book = new ReadLedger(Parse(split, rows), root);
        var combined = Parse(joined, pair);
        Check(a.Mark(book) && !ab.Read(new ReadLedger(combined, root)), "partial credit insufficient");
        Check(b.Mark(book) && ab.Read(new ReadLedger(combined, root)), "reviewed regrouping retains both units");
        var revised = new ReadLedger(Parse(split, rows.Replace("a@1", "a@2")), root);
        Check(!a.Read(revised) && b.Read(revised) && a.Mark(revised) && a.Read(new ReadLedger(Parse(split, rows), root)),
            "revision starts unread and retains older keys");
        var conflict = Parse(split, rows.Replace("b@1", "a@1"));
        Check(conflict == null && !a.Mark(new ReadLedger(conflict, root)), "ambiguous map rejected");
        Check(ab.Mark(new ReadLedger(combined, root + "-split")), "combined mark");
        var afterSplit = new ReadLedger(Parse(split, rows), root + "-split");
        Check(a.Read(afterSplit) && b.Read(afterSplit), "verified split recovers both units");
    }
}
