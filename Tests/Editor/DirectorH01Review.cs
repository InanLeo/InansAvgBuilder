using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Goldfish.Narrative.Editor;
using Newtonsoft.Json;

// Offline, read-only H01 acceptance. Compile with the editor sources, no Unity process.
internal static class H01Review
{
    static void Expect(bool valid, string what)
    {
        if (!valid) throw new Exception(what);
    }

    static void Main()
    {
        var docs = File.ReadAllLines("Assets/_Main/Editor/NarrativeWorkbench/WorkbenchH01.txt")
            .Select(x => x.Split('\t')[0]).Distinct().Select(id => JsonConvert.DeserializeObject<WorkbenchManuscript>(
                File.ReadAllText("GoldfishDirector/Scenes/" + id + ".json"))).ToArray();
        var ids = new HashSet<string>();
        int pending = 0;
        var ranges = new[] { "1-4,5-12", "1-13,14-18,19-28,29-29", "1-2,3-4,5-5,6-10,11-12,13-20", "", "1-7" };
        for (int j = 0; j < docs.Length; j++)
        {
            var doc = docs[j];
            doc.Validate();
            var index = new WorkbenchShotIndex(doc, null);
            var sources = index.Origins.Where(s => s != null).ToList();
            Expect(sources.Count == new[] { 12,29,20,31,7 }[j] && sources.All(s => ids.Add(s.LineId)), doc.title);
            Expect(sources.Select(s => s.Row).SequenceEqual(Enumerable.Range(1,sources.Count)), "Order");
            Expect(doc.lines.Count == new[] {14,33,26,31,8}[j], "Draft count");
            Expect(doc.lines.All(r => r.sounds.Count == 0), "Initial score");
            var shots = index.Shots.Values.OrderBy(s => s.Index).ToList();
            var coverage = string.Join(",", shots.Select(s => index.Origins[s.First].Row + "-" + index.Origins[s.Last].Row));
            Console.WriteLine(doc.title + " " + coverage);
            Expect(coverage == ranges[j], "Coverage");
            foreach (var shot in shots)
            {
                var anchor = index.Origins[shot.First];
                string image = anchor.ImageId;
                Expect(!shot.Uncertain && image != "" && shot.Slot.immediate == anchor.Immediate &&
                    (anchor.Immediate || anchor.Speed == shot.Slot.speed && shot.Slot.speed == 2), "Timing");
                var path = image == "Shot00" ? "Assets/_Main/Resources/Graphics/BG Images/Shot00.png" :
                    "Assets/_Main/Editor/GoldfishDirectorDraftOnly/H01/" + image + ".png";
                Expect(anchor.ImageGuid == shot.Slot.image && File.Exists(path) && File.ReadAllLines(path + ".meta").Contains("guid: " + shot.Slot.image), "Image GUID " + image);
                Console.WriteLine(image + " " + shot.Range + " " + WorkbenchSceneMedia.Describe(shot.Slot));
            }
            int At(int row) => Array.FindIndex(index.Origins,s => s?.Row == row);
            if (j == 0) Expect(At(4) == 4 && At(5) == 6 && doc.lines.Count(r => r.Speech && r.Label == "旁白／内心") == 8, "Hand");
            if (j == 1) Expect(index.Active[At(24)][0] == shots[2] && index.Active[At(29)][0] == shots[3], "Tiger");
            if (j == 2) Expect(At(10) == 13 && At(11) == 15 && doc.lines[At(17)].raw.Contains("吗？。"), "Reveal");
            if (j == 3) Expect(doc.lines.Count(r => r.Speech) == 1 && doc.lines.Count(r => r.kind == "原文") == 26 &&
                doc.lines.Count(r => r.kind == "空行") == 4 && At(31) == 30, "Raw");
            foreach (int n in j == 1 ? new[] {21,23,27} : j == 2 ? new[] {13,19} : Array.Empty<int>())
            {
                var line = doc.lines[At(n)];
                Expect(line.actor == "" && !line.pendingCast, "Blank");
                doc.MarkCast(At(n) + 1, At(n) + 1, true, "");
            }
            pending += doc.lines.Count(r => r.Label.StartsWith("待分角"));
            if (j == 2)
            {
                shots[4].Slot.layer = 1;
                var layered = new WorkbenchShotIndex(doc, null);
                Expect(layered.Shots[shots[3].Index].Last == At(12) && layered.Active[At(11)].Count == 2, "Layer boundary");
                shots[4].Slot.layer = 0;
            }
            if (j == 4)
            {
                Expect(Enumerable.Range(2,4).All(n => doc.lines[At(n)].actor == "DR.Honda") &&
                    index.Origins[At(3)].Paragraph == 43 && index.Origins[At(4)].Paragraph == 44 &&
                    doc.lines[At(3)].raw == doc.lines[At(4)].raw, "Ellipses");
                var a = WorkbenchAudioScore.RehearsalLine(doc, At(3)+1);
                var b = WorkbenchAudioScore.RehearsalLine(doc, At(4)+1);
                Expect(a.Contains("¶43") && b.Contains("¶44") && a.Contains("DR.Honda") && a.Contains("……"), "Rehearsal text");
                var rain = new BankSound { title = "RainyMood", resource = "Audio/Ambience/RainyMood",
                    kind = BankKind.Ambience, loop = true, id = "aud_545e8e2e98da4493998d88d4284227ab" };
                var start = new BankCue { sound = rain.id, kind = rain.kind };
                var stop = new BankCue { sound = rain.id, kind = rain.kind, action = BankAction.Stop, after = true, target = start.id };
                doc.lines[At(3)].sounds.Add(start);
                doc.lines[At(5)].sounds.Add(stop);
                WorkbenchAudioScore.Issue Check(int n) => WorkbenchAudioScore.Check(doc, At(n)+1, At(5)+1, id => id == rain.id ? rain : null);
                Expect(Check(4)?.Start == At(3)+1 && Check(4).Target == start.id && Check(3) == null, "Expansion");
                doc.lines[At(4)].sounds.Add(new BankCue { sound = rain.id, kind = rain.kind });
                Expect(Check(4).Message.Contains("替换"), "Replaced");
                doc.lines[At(3)].sounds.Clear();
                Expect(Check(4).Message.Contains("删除"), "Missing");
                var row = doc.lines[At(3)];
                row.raw += "!";
                Expect(WorkbenchShotIndex.Resolve(doc.id, row) == null, "Stale raw");
            }
        }
        Expect(ids.Count == 99 && pending == 5, "Totals");
        Console.WriteLine("H01_OFFLINE_PASS");
    }
}
