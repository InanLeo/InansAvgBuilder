// Temporarily compile alongside the workbench for an exclusive editor check. Invoke explicitly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEngine;
using UnityEditor;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchSceneWindow
    {
        private static void CheckUX(bool ok, string tag)
        {
            if (!ok) throw new InvalidOperationException(tag);
        }

        public static string CheckAuthorReview()
        {
            var w = CreateInstance<WorkbenchSceneWindow>();
            string temp = null;
            try
            {
                w.catalog = new WorkbenchCatalog();
                var entries = w.DirectoryEntries();
                var counts = new List<string>();
                var rawCounts = new[] { 232, 124, 124, 161 };
                for (int i = 0; i < 4; i++)
                {
                    entries[i].open();
                    int raw = w.Doc.lines.Count(r => r.kind == "原文");
                    CheckUX(raw == rawCounts[i] && w.SaveStatus == "源章浏览 · 未修改" && !w.hasUnsavedChanges, "Browse " + i);
                    counts.Add(raw + "/" + w.rawSummary);
                    w.draft.Change("检查切换保护", doc => doc.title += " QA");
                    w.Rebuild();
                    CheckUX(w.hasUnsavedChanges && w.SaveStatus.Contains("未保存"), "Dirty");
                    Undo.PerformUndo();
                    CheckUX(!w.hasUnsavedChanges && w.SaveStatus == "源章浏览 · 未修改", "Undo browse");
                }
                var ids = new[] { "A01", "A02", "A03", "A05" };
                var narration = new[] { 8, 12, 18, 0 };
                var review = new[] { "", "21,23,27", "13,19", "" };
                for (int i = 0; i < ids.Length; i++)
                {
                    entries.Single(e => e.title.StartsWith(ids[i])).open();
                    CheckUX(w.SaveStatus == "工作稿 · 已保存", "saved");
                    w.SelectFilter(2);
                    CheckUX(w.Doc.lines.Count(w.Visible) == narration[i], ids[i] + " narration " + w.summary);
                    w.SelectFilter(4);
                    var unresolved = w.Doc.lines.Where(w.Visible).ToArray();
                    var matches = string.Join(",", unresolved.Select(r => WorkbenchShotIndex.Resolve(w.Doc.id, r).Row));
                    CheckUX(matches == review[i], ids[i] + " origins " + matches);
                    counts.Add(ids[i] + " " + w.summary);
                    foreach (var r in unresolved)
                    {
                        CheckUX(w.Doc.lines[w.cursor - 1] == r && !w.Confirmed(r) && r.actor == "", "Next unresolved");
                        w.SelectFilter(4);
                    }
                    if (unresolved.Length == 0) continue;
                    int at = w.cursor;
                    string original = w.draft.Revision;
                    w.draft.Change("检查待分角", d => d.MarkCast(at, at, true, "QA"));
                    w.Rebuild();
                    w.SelectFilter(3);
                    CheckUX(w.Doc.lines.Count(w.Visible) == 1 && w.cursor == at, "Pending");
                    w.draft.Change("检查确认旁白", d => d.MarkCast(at, at, false, ""));
                    w.Rebuild();
                    var copy = JsonUtility.FromJson<WorkbenchManuscript>(w.draft.Revision);
                    CheckUX(WorkbenchShotIndex.Classify(copy.id, copy.lines[at - 1], w.catalog) ==
                        WorkbenchShotIndex.Role.Narration && w.Confirmed(w.Doc.lines[at - 1]), "Confirmed");
                    Undo.PerformUndo();
                    Undo.PerformUndo();
                    CheckUX(w.draft.Revision == original && !w.hasUnsavedChanges && !w.Confirmed(w.Doc.lines[at - 1]), "Undo choice");
                    WorkbenchSceneImport.Assign(w.draft, at, at, "Yuri", null, false);
                    w.Rebuild();
                    CheckUX(w.Confirmed(w.Doc.lines[at - 1]), "Manual existing speaker");
                    Undo.PerformUndo();
                    CheckUX(w.draft.Revision == original, "Undo cast");
                    // Save only a disposable scene with a fresh identity, never a reviewed draft.
                    var sample = new WorkbenchManuscript();
                    sample.lines.Add(copy.lines[at - 1]);
                    w.draft.Begin(sample);
                    temp = w.draft.Save();
                    w.draft.Open(temp);
                    CheckUX(w.Doc.lines.Single().narrationConfirmed && !w.draft.Dirty, "Reopen");
                    File.Delete(temp);
                    temp = null;
                    w.Reset(1);
                }
                return string.Join(" | ", counts);
            }
            finally
            {
                if (temp != null) File.Delete(temp);
                DestroyImmediate(w);
            }
        }

        public static string CheckRawRead()
        {
            var w = CreateInstance<WorkbenchSceneWindow>();
            try
            {
                w.catalog = new WorkbenchCatalog();
                w.DirectoryEntries().Single(e => e.title.StartsWith("A04")).open();
                string before = w.draft.Revision;
                w.first = 1;
                w.last = 31;
                w.StartReading();
                CheckUX(w.stageCursor == -1 && w.cursor == 2 && !WorkbenchLocalPreview.Active, "Guarded preview");
                w.OpenRaw(1, 31);
                var rows = w.RawSelection().ToArray();
                CheckUX(rows.Length == 31 && rows.Count(r => r.original == "") == 4 &&
                    rows.Select(r => r.original).SequenceEqual(w.Doc.lines.Select(r => r.raw)) &&
                    rows.Last().original.StartsWith("Father ") && w.rawBack == 2, "Raw order");
                for (int i = 1; i <= 2; i++)
                {
                    w.ChooseGroup(i);
                    var subset = w.RawSelection().ToArray();
                    CheckUX(w.rawGroups[i] == (i == 1 ? "Tsumugi" : "Father") && subset.Length == (i == 1 ? 21 : 5) &&
                        subset.All(r => w.Proposed(r) == null), "No mapping");
                    w.rawChoice = Array.IndexOf(w.catalog.Speakers, "Yuri") + 1;
                    subset[0].include = false;
                    CheckUX(w.Proposed(subset[0]) == null && subset.Skip(1).All(r => w.Proposed(r) == "Yuri　" + r.body), "Exclude");
                    w.ChooseGroup(0);
                }
                string counts = w.rawCounts;
                w.OpenRaw(19, 24);
                CheckUX(w.RawSelection().Count() == 6 && w.rawRows[0].index == 18, "Selection");
                w.StopReading();
                CheckUX(w.draft.Revision == before && !w.hasUnsavedChanges && w.cursor == 2 && !WorkbenchLocalPreview.Active, "Read only");
                return counts;
            }
            finally { DestroyImmediate(w); }
        }

        public static string CheckLabels()
        {
            var w = CreateInstance<WorkbenchSceneWindow>();
            try
            {
                w.catalog = new WorkbenchCatalog();
                w.DirectoryEntries().Single(e => e.title.StartsWith("A03")).open();
                string before = w.draft.Revision;
                var shot = w.Index.Shots[14];
                w.artArea = new Rect(.55f, .326f, .28f, .16f);
                w.artStart = 16;
                w.artEnd = 17;
                w.artText = "原第 11 行才看清五官";
                w.SaveArt(shot, shot.Image);
                var note = w.Doc.annotations.Single();
                foreach (int at in new[] { 14, 16, 17, 19 })
                    CheckUX(note.Covers(w.Doc, w.Index, w.CurrentShot(at - 1), at - 1) == (at == 16 || at == 17), "Visibility");
                for (int side = 0; side <= 4; side++)
                {
                    var box = WorkbenchArtNote.Place(note.area, new Vector2(.12f, .08f), side, new List<Rect>());
                    CheckUX(box.width > 0 && box.yMax <= .72f && (box.yMax <= .2f || box.y >= .55f) &&
                        !box.Overlaps(note.area) && (side != 1 || box.yMax < note.area.y) &&
                        (side != 2 || box.y > note.area.yMax) && (side != 3 || box.xMax < note.area.x) &&
                        (side != 4 || box.x > note.area.xMax), "Placement " + side);
                }
                var fallback = WorkbenchArtNote.Place(note.area, new Vector2(.14f, .08f), 4, new List<Rect>());
                CheckUX(fallback.width > 0 && fallback.xMax <= .981f && !fallback.Overlaps(note.area) &&
                    (fallback.yMax <= .2f || fallback.y >= .55f), "Too wide on right: choose another safe side");
                var marker = WorkbenchArtNote.Marker(new Rect(0, 0, 1, 1), new Vector2(.08f, .12f), 0, new List<Rect>());
                CheckUX(marker.width > 0 && marker.yMax <= .2f, "Full-frame marker");
                shot = w.Index.Shots[14];
                w.SelectNote(note, 15);
                w.artSide = 1;
                w.artArea = WorkbenchArtNote.Drag(1, w.artArea, Vector2.zero, new Vector2(.04f, .02f));
                w.artArea = WorkbenchArtNote.Drag(2, w.artArea, Vector2.zero, new Vector2(.87f, .59f));
                w.SaveArt(shot, shot.Image);
                var moved = w.Doc.annotations.Single();
                CheckUX(moved.side == 1 && moved.id == note.id && moved.area != note.area, "Move");
                Undo.PerformUndo();
                CheckUX(w.Doc.annotations.Single().side == 0 && w.Doc.annotations.Single().area == note.area, "Undo label");
                Undo.PerformUndo();
                CheckUX(w.draft.Revision == before && !w.hasUnsavedChanges, "Restore");
                return "PASS A03 visibility 14/16/17/19, auto and four sides, move, resize, undo";
            }
            finally { DestroyImmediate(w); }
        }

        public static string TestUX(bool play)
        {
            var w = CreateInstance<WorkbenchSceneWindow>();
            try
            {
                w.catalog = new WorkbenchCatalog();
                var entries = w.DirectoryEntries();
                CheckUX(entries.Count >= 9, "Directory");
                int rows = 0;
                foreach (var e in entries.Take(4))
                {
                    e.open();
                    CheckUX(w.Doc.document == e.path, "Open " + e.title);
                    rows += w.Doc.lines.Count;
                }
                CheckUX(rows == 1652, "DEMO length " + rows);
                var entriesH = entries.Where(e => e.title.StartsWith("A0")).ToList();
                CheckUX(entriesH.Count == 5, "H01");
                int origins = 0, slots = 0, roles = 0;
                foreach (var e in entriesH)
                {
                    e.open();
                    origins += w.Index.Origins.Count(x => x != null);
                    slots += w.Index.Shots.Count;
                    roles += w.Index.Origins.Count(x => x?.NeedsCastReview == true);
                }
                CheckUX(origins == 99 && slots == 13 && roles == 5, $"Origins {origins}/{slots}/{roles}");
                entriesH.Single(e => e.title.StartsWith("A03")).open();
                var id = w.Doc.id;
                var original = w.draft.Revision;
                var shot = w.Index.Shots[14];
                CheckUX(shot.Image && shot.First == 15 && shot.Last == 16, "Shot");
                w.artStart = 16;
                w.artEnd = 17;
                w.artText = "复核左侧纸箱的位置";
                w.artArea = new Rect(.08f, .19f, .25f, .3f);
                w.SaveArt(shot, shot.Image);
                var saved = w.draft.Revision;
                var note = w.Doc.annotations.Single();
                CheckUX(note.Covers(w.Doc, w.Index, w.Index.Shots[14], 15) &&
                    !note.Covers(w.Doc, w.Index, w.Index.Shots[14], 13) &&
                    !note.Covers(w.Doc, w.Index, w.Index.Shots[17], 18), "Range");
                CheckUX(w.draft.Changes().Any(x => x.Contains(note.text)), "Changes");
                var moved = WorkbenchArtNote.Drag(1, note.area, Vector2.zero, Vector2.one);
                CheckUX(moved.xMax == 1 && moved.yMax == 1 &&
                    WorkbenchArtNote.Drag(2, note.area, Vector2.zero, Vector2.one).xMax == 1, "Clamp");
                Undo.PerformUndo();
                CheckUX(w.draft.Revision == original, "Undo");
                Undo.PerformRedo();
                CheckUX(w.draft.Revision == saved, "Redo");
                string temp = Path.Combine("Library", Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    File.WriteAllText(temp, saved);
                    var copy = JsonUtility.FromJson<WorkbenchManuscript>(File.ReadAllText(temp));
                    copy.Validate();
                    CheckUX(copy.annotations.Single().id == note.id && copy.id == id, "Reload");
                }
                finally { File.Delete(temp); }
                if (play)
                {
                    DirectorWorkspaceSmoke.Arm();
                    WorkbenchArtPreview.Start(w.Doc, w.Index, w.Index.Shots[14], 15, w.catalog);
                    return "STARTED";
                }
                var block = new WorkbenchSceneImport(w.draft, w.catalog, "一。\n\n【待核】\n……\n……", WorkbenchSceneImport.Mode.Insert, 15);
                block.Correct(block.Items[2], "", "手动修正。", w.catalog);
                CheckUX(w.draft.Revision == saved && block.Items[2].Incoming.raw == "【待核】", "Dry run");
                block.Apply(w.draft, 0, block.Items.Count);
                var data = w.Doc;
                CheckUX(data.lines[16].kind == "空行" && data.lines[17].body == "手动修正。" && data.lines[17].actor == "" &&
                    data.lines[18].key != data.lines[19].key && data.lines[20].id == note.start &&
                    data.annotations.Single().Covers(data, new WorkbenchShotIndex(data, w.catalog), null, 20) == false, "Insert");
                w.draft.Begin(new WorkbenchManuscript());
                w.BeginInsert(true);
                w.review.Correct(w.correcting, "", "单句。", w.catalog);
                w.review.Apply(w.draft, 0, 1);
                CheckUX(w.Doc.lines.Single().body == "单句。", "Single row");
                w.draft.Begin(new WorkbenchManuscript());
                w.Rebuild();
                entries[0].open();
                var ph = Saved.sounds.Where(s => s.ReplacementRequired).ToList();
                CheckUX(ph.Count == 6 && Saved.sounds.Count == 42 && Saved.sounds.All(s => Problem(s, w.catalog) == null), "42 bindings");
                var item = ph.First(s => s.kind == BankKind.Effect);
                var cue = WorkbenchAudioScore.Add(w.draft, 71, item, BankAction.Start, null, false, "");
                var audit = new WorkbenchAudioAudit(Saved);
                audit.Scan(w.Doc);
                CheckUX(audit.findings.Any(x => x.line == 71 && x.text.Contains(cue.id) && x.text.Contains("待替换")), "Audit");
                CheckUX(audit.findings.Any(x => x.line == 63 && x.text.Contains("stop()")) &&
                    new[]{30,119,326}.All(n=>audit.findings.Any(x=>x.line == n && x.text.Contains("Vib2t"))), "Baseline risks");
                try { _ = new WorkbenchPublication(w.Doc); throw new Exception("Allowed"); }
                catch (InvalidDataException e) { CheckUX(e.Message.Contains("占位音"), e.Message); }
                var test = Instantiate(Saved);
                try
                {
                    var sound = test.Find(item.id);
                    var real = Saved.sounds.First(s => s.kind == item.kind && !s.ReplacementRequired);
                    Bind(sound, Resources.Load<AudioClip>(real.resource));
                    WorkbenchAudioBankWindow.Prepare(test, Saved);
                    CheckUX(!sound.ReplacementRequired && sound.id == item.id && sound.revision == item.revision + 1 &&
                        sound.volume == item.volume && sound.loop == item.loop && sound.fadeIn == item.fadeIn && sound.fadeOut == item.fadeOut, "Replace");
                }
                finally { DestroyImmediate(test); }
                return "PASS directory 4+5, 1652/99, 13 shots, 5 role reviews, notes, undo/redo, reload, paste+single, bank 36+6, verifier, publish guard, replace";
            }
            finally { DestroyImmediate(w); }
        }
    }

    [InitializeOnLoad]
    internal static class DirectorWorkspaceSmoke
    {
        const string Key = "DirectorWorkspaceSmoke";
        static int frame, clips;
        static bool captured;
        internal static void Arm() => SessionState.SetBool(Key, true);
        static DirectorWorkspaceSmoke()
        {
            if (!SessionState.GetBool(Key, false) || !WorkbenchLocalPreview.Active) return;
            WorkbenchLocalPreview.Observe += Observe;
            WorkbenchLocalPreview.Closed += () =>
            {
                SessionState.EraseBool(Key);
                Debug.Log($"WORKSPACE_CLOSED clips={clips} image={captured} isolated={!WorkbenchLocalPreview.Active}");
            };
        }
        static void Observe(DialogueSystem game)
        {
            if (WorkbenchLocalPreview.Mode != "art" || FilePaths.DirectorRoot == null || AudioListener.volume != 0 ||
                Time.realtimeSinceStartup > 80) throw new InvalidOperationException("Art trial not isolated or timeout");
            if (!game.prormpt.isShowing || game.conversationManager.architect.isBuilding) return;
            if (frame == 0) { frame = Time.frameCount; return; }
            if (Time.frameCount < frame + 4) return;
            var image = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0).currentGraphic.renderer;
            const string output = "Library/DirectorWorkspaceReview.png";
            if (!captured)
            {
                if (!image.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(t => t.text == "复核左侧纸箱的位置" && !t.raycastTarget))
                    throw new Exception("Missing overlay");
                if (File.Exists(output)) throw new Exception("Capture path occupied");
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(output));
                captured = true;
                return;
            }
            if (!File.Exists(output) || new FileInfo(output).Length == 0) return;
            if (!VISUALNOVEL.VNManager.instance.TryGetComponent(out BankAudioPlayer player))
                player = VISUALNOVEL.VNManager.instance.gameObject.AddComponent<BankAudioPlayer>();
            foreach (var sound in Saved.sounds.Where(s => s.ReplacementRequired))
            {
                var start = new BankCue { kind = sound.kind, sound = sound.id };
                if (!player.Apply(start) || !UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                    .Any(x => x.clip && AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(x.clip)) == sound.guid && x.isPlaying))
                    throw new Exception("Playback " + sound.title);
                if (!player.Apply(new BankCue { kind = sound.kind, sound = sound.id, action = BankAction.Stop, target = start.id }))
                    throw new Exception("Stop " + sound.title);
                clips++;
            }
            WorkbenchLocalPreview.Stop();
        }
    }
}
