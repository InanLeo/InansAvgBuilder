// Compile as a console entry beside the game sources, using Unity's existing Mono runtime.
// No scene, application paths, JSON serializer or existing data are required.
using System;
using System.IO;
using System.Linq;
using System.Globalization;
using VISUALNOVEL;
using DIALOGUE.LogicalLines;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;

internal static class SlotStorageContracts
{
    static int checks;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(label);
        checks++;
    }

    static void Branches()
    {
        const int offset = 71;
        string[] nested = { "prefix", "if (true)", "{", "choice", "{", "-one", "if (false)", "{",
            "no", "}", "else", "{", "yes", "}", "-two", "other", "}", "}", "after" };
        var outer = ReadBlock(nested, 1, false, offset);
        Check(outer.endingIndex - offset == 17 && outer.lines.SequenceEqual(nested.Skip(3).Take(14)),
            "nested block retains inner braces");
        var branch = ReadBlock(outer.lines, 0, true, offset + 3);
        Check(branch.endingIndex == offset + 16, "nested return is physical");
        var options = LL_Choice.ProjectOptions(branch).ToArray();
        Check(options.Length == 2 && options[0].marker == offset + 5 && options[1].marker == offset + 14,
            "option markers include parent offset");
        Check(options[0].body.SequenceEqual(Enumerable.Range(3, 8)) && options[1].body.SequenceEqual(new[] { 12 }),
            "child-to-parent mapping stays local");
        var first = options[0].body.Select(i => outer.lines[i]).ToList();
        var positive = ReadBlock(first, 0, false, offset + 6);
        int next = positive.endingIndex - (offset + 6) + 1;
        Check(first[next] == "else" && positive.lines.Single() == "no", "relative else index");
        var negative = ReadBlock(first, next, false, offset + 6);
        Check(negative.lines.Single() == "yes" && negative.endingIndex - (offset + 6) + 1 == first.Count,
            "nested else returns once at parent end");

        var fixture = FileManager.ReadLines(File.ReadAllText("Assets/_Main/Resources/Dialogue Files/testing/Load2.txt"), true);
        int start = fixture.FindIndex(line => line.StartsWith("choice "));
        var block = ReadBlock(fixture, start, true);
        var actions = LL_Choice.ProjectOptions(block).ToArray();
        Check(actions.Length == 2 && actions[0].title == "Raelin" && actions[1].title == "Stella", "Load2 choices");
        foreach (var action in actions)
            Check(fixture[action.body.Single()].Trim() == "$" + action.title + ".love += 10", "Load2 child isolation");
        int test = fixture.FindIndex(block.endingIndex + 1, line => line.StartsWith("if "));
        var yes = ReadBlock(fixture, test, false);
        var no = ReadBlock(fixture, yes.endingIndex + 1, false);
        Check(yes.lines.Single().Contains("Raelin is higher") && no.lines.Single().Contains("Stella is higher"),
            "Load2 conditional arms");
    }

    static void Main()
    {
        Branches();
        var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Slots-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(folder)) throw new IOException("Occupied path.");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "99.vns"), backup = path + ".bak";
        string json = "{\"playerName\":\"侑里 007\",\"slotNumber\":99}";
        byte[] first = FileManager.EncodeSlot(json), second = FileManager.EncodeSlot(json);
        Check(!first.SequenceEqual(second), "revision must differ");
        FileManager.PublishSlotFile(path, first, backup, staged =>
        {
            Check(!File.Exists(path) && FileManager.ReadSlot(staged) == json, "verify before create");
        });
        Check(FileManager.ReadSlot(path) == json && !File.Exists(backup), "first write");
        bool refused = false;
        try
        {
            FileManager.PublishSlotFile(path, second, backup, staged =>
            {
                Check(File.ReadAllBytes(path).SequenceEqual(first), "old data visible while staging");
                throw new IOException("Injected cancellation");
            });
        }
        catch (IOException) { refused = true; }
        Check(refused && File.ReadAllBytes(path).SequenceEqual(first) && Directory.GetFiles(folder).Length == 1,
            "interrupted save retains previous revision");
        refused = false;
        using (var read = File.OpenRead(path))
        {
            try { FileManager.PublishSlotFile(path, second, backup); }
            catch (IOException) { refused = true; }
        }
        Check(refused && File.ReadAllBytes(path).SequenceEqual(first), "occupied target");
        FileManager.PublishSlotFile(path, second, backup);
        Check(File.ReadAllBytes(path).SequenceEqual(second) && File.ReadAllBytes(backup).SequenceEqual(first), "backup");
        var third = FileManager.EncodeSlot(json + " ");
        FileManager.PublishSlotFile(path, third, backup);
        Check(File.ReadAllBytes(backup).SequenceEqual(second), "backup rotates");
        var probe = Path.Combine(folder, "bad.vns");
        void Reject(byte[] data)
        {
            File.WriteAllBytes(probe, data);
            bool failed = false;
            try { FileManager.ReadSlot(probe); }
            catch (Exception e) when (e is IOException || e is ArgumentException) { failed = true; }
            Check(failed, "accepted damage");
        }
        for (int i = 0; i < third.Length; i++)
        {
            Reject(third.Take(i).ToArray());
            var damaged = (byte[])third.Clone();
            damaged[i] ^= 1;
            Reject(damaged);
        }
        foreach (string culture in new[] { "en-US", "zh-CN", "fr-FR" })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            foreach (object scalar in new object[] { "007", "true", false, 42, 0.023f, 1.91d })
            {
                var record = new VN_VariableData();
                record.Write(scalar);
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                Check(record.TryRead(out object actual) && scalar.Equals(actual), "scalar type/value");
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            }
        }
        Check(!new VN_VariableData { type = "Single", value = "NaN" }.TryRead(out _), "non-finite");
        Check(!new VN_VariableData { type = "Future", value = "42" }.TryRead(out _), "unsupported type");
        Check(new VN_VariableData { value = "42" }.TryRead(out var legacy) && legacy.Equals(42), "legacy inference");
        foreach (string owned in new[] { path, backup, probe }) File.Delete(owned);
        Directory.Delete(folder);
        Console.WriteLine($"S1 storage checks={checks}");
    }
}
