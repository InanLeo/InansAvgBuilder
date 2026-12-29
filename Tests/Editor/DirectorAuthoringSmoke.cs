using System;
using System.Linq;
using System.IO;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Place a temporary copy beside the Director Editor directory for a clean,
    // closed-project batch check. No Play, sidecar commits or asset writes.
    internal static class DirectorAuthoringSmoke
    {
        private static void Expect(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void VerifyWorkingCopy(WorkbenchSceneDraft draft, WorkbenchScript script)
        {
            var source = WorkbenchManuscript.From(script);
            draft.Begin(source);
            string path = Path.Combine(WorkbenchSceneDraft.Folder(), source.id + ".json");
            Expect(!File.Exists(path), "Occupied fixture");
            var line = source.lines[70];
            Expect(line.Speech, "Yuri 71 speech");
            var bytes = File.ReadAllBytes(script.Draft.SourcePath);
            var incoming = Encoding.UTF8.GetBytes(string.Join("\n", source.originals.Select((s, i) =>
                i == 70 || i == 90 ? s.Replace(source.lines[i].body, source.lines[i].body + "!") : s)));
            try
            {
                draft.Save();
                draft.Change("Fixture", v => v.lines[70].body += "?");
                var publication = new WorkbenchPublication(draft.Value);
                publication.DryRun();
                Expect(publication.Review.Contains("71"), "Publication diff");
                Debug.Log("DIRECTOR_PUBLICATION_DRY_RUN_PASS");
                new WorkbenchSceneImport(draft, script.Catalog, "无名旁白", WorkbenchSceneImport.Mode.Insert, 0).Apply(draft, 0, 1);
                var plan = new WorkbenchWorkingCopy(draft, script.Catalog, incoming);
                Expect(plan.Changes.Count == 2 && plan.Changes[0].Conflict && !plan.Changes[1].Conflict, "Conflict classification");
                bool blocked = false;
                try { plan.Apply(draft, incoming); } catch (Exception) { blocked = true; }
                Expect(blocked, "Unresolved conflict");
                plan.Changes[0].Choice = 1;
                plan.Apply(draft, incoming);
                Expect(draft.Value.lines[91].body.EndsWith("!") && draft.Value.lines[71].body.EndsWith("?"), "Merge");
                draft.Save();
                draft.Open(path);
                Expect(draft.Value.lines[0].actor == "" && draft.Value.lines[71].id == line.id &&
                    draft.Value.lines[71].key == line.key, "Reopen");
                var saved = draft.Revision;
                draft.Rollback(Directory.GetFiles(WorkbenchSceneDraft.Folder(), source.id + ".*.history").Single());
                Expect(draft.Value.lines[70].id == line.id && draft.Value.lines[70].body == line.body, "Rollback");
                Undo.PerformUndo();
                draft.Refresh();
                Expect(saved == draft.Revision && bytes.SequenceEqual(File.ReadAllBytes(script.Draft.SourcePath)), "Rollback undo");
                Debug.Log("WORKING_COPY_PASS");
            }
            finally
            {
                File.Delete(path);
                foreach (var history in Directory.GetFiles(WorkbenchSceneDraft.Folder(), source.id + ".*.history")) File.Delete(history);
            }
        }
        internal static void Run()
        {
            Expect(Application.isBatchMode && !Application.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating && !EditorUtility.scriptCompilationFailed,
                "Requires an idle batch Editor.");
            Expect(!WorkbenchExchange.PairedProject && !WorkbenchExchange.IsReceiver &&
                WorkbenchGameRoute.Isolation() != null && !WorkbenchGameRoute.Busy, "Project must be authoring-only.");
            Expect(!EditorWindow.HasOpenInstances<NarrativeWorkbenchWindow>() &&
                !EditorWindow.HasOpenInstances<WorkbenchSceneWindow>() &&
                !EditorWindow.HasOpenInstances<WorkbenchChapterWindow>(), "Refusing to reuse existing author windows.");
            var scene = SceneManager.GetActiveScene();
            bool dirty = scene.isDirty;
            NarrativeWorkbenchWindow director = null;
            WorkbenchSceneWindow shots = null;
            WorkbenchChapterWindow translations = null;
            var initial = WorkbenchImportedEdition.InventoryVersion();
            try
            {
                Expect(EditorApplication.ExecuteMenuItem("Tools/Goldfish Director"), "Tools menu");
                director = Resources.FindObjectsOfTypeAll<NarrativeWorkbenchWindow>().Single();
                Expect(EditorApplication.ExecuteMenuItem("工具/金鱼综合征/Goldfish Director") &&
                    Resources.FindObjectsOfTypeAll<NarrativeWorkbenchWindow>().Single() == director, "Shared menu window");
                director.OpenPath("Assets/_Main/Resources/Dialogue Files/Yuri event DEMO.txt");
                director.SelectRow(24);
                var script = director.Script;
                var catalog = script.Catalog;
                Expect(catalog.MapIssue == null && catalog.BindingCount == 1117 && script.Draft.Current, catalog.MapIssue ?? "Bindings");
                var current = WorkbenchCatalog.AuthoringManifest;
                Expect(current == DialogueSegmentMap.Version(Resources.Load<TextAsset>(DialogueSegmentMap.Resource)),
                    "Authoring manifest must match the imported bytes");
                Debug.Log($"DIRECTOR_INSTALL menu=Tools+Chinese documents={catalog.Paths.Length} bindings={catalog.BindingCount} map={current}");
                director.OpenChapterTranslation();
                translations = Resources.FindObjectsOfTypeAll<WorkbenchChapterWindow>().Single();
                var chapter = WorkbenchLocaleChapter.Capture(script);
                var model = chapter.Propose(null);
                Expect(model.rows.Length >= 160 && model.rows.Select(row => row.key).Distinct().Count() == model.rows.Length &&
                    model.registry == current && model.rows.All(r => string.IsNullOrEmpty(r.English)), "Chinese-first identity");
                using (var pair = new WorkbenchChapterFields(model))
                {
                    var incoming = pair.Existing(chapter);
                    Expect(incoming.Rows.Any(r => r.Valid && r.SourceLine == 71 && r.EnglishLine == 71) &&
                        incoming.Rows.Any(r => r.Valid && r.SourceLine == 91 && r.EnglishLine == 91), "Reviewed English citations");
                    var groups = pair.Existing(chapter, true).Groups;
                    Expect(groups.Length > 0 && model.rows.All(r => string.IsNullOrEmpty(r.English)), "Suggestions may not import translations");
                    Debug.Log($"DIRECTOR_INSTALL chapter={model.rows.Length} english=71+91 proposals={groups.Length} adopted=0");
                }
                translations.Close();
                var y25 = script.Beats[24];
                var layout = WorkbenchDialogueLayout.Bind(WorkbenchDialogueLayout.Resolve(script, y25), null);
                layout.SetPreset(5);
                layout.Validate();
                var frame = new WorkbenchDialogueFrame(layout, y25.Summary, false, _ => 38);
                Expect(frame.Vertical && !frame.Overflow && frame.Box.width > 0 &&
                    layout.Updated(script.Draft).Contains(layout.origin), "Yuri 25 vertical frame");
                director.SelectRow(25);
                Expect(WorkbenchDialogueLayout.At(script.Draft, 26) == null, "No layout carried to next row");
                director.SelectRow(70);
                director.EditDialogue(script.Beats[70].Summary + "!");
                director.Review();
                Expect(director.Script.Draft.Changed && director.InspectChanges().Contains("71"), "Draft difference review");
                var revised = WorkbenchLocaleChapter.Capture(director.Script).Propose(model);
                int changed = chapter.Items.FindIndex(r => r.OriginalLine == 71);
                Expect(revised.rows[changed].key == model.rows[changed].key &&
                    revised.rows[changed].sourceVersion != model.rows[changed].sourceVersion, "Identity across draft edits");
                director.Revert(70);
                Expect(!director.Script.Draft.Changed, "Source revert");
                Debug.Log("DIRECTOR_INSTALL vertical=25 next=default diff=71 key=preserved revert=clean");

                shots = WorkbenchSceneWindow.ShowScene(director);
                var draft = shots.Draft;
                VerifyWorkingCopy(draft, director.Script);
                foreach (var name in new[] { "Yuri event DEMO", "Tsumugi Dream DEMO", "Honda event DEMO", "Natasha Dream DEMO" })
                {
                    director.OpenPath("Assets/_Main/Resources/Dialogue Files/" + name + ".txt");
                    var linked = WorkbenchManuscript.From(director.Script);
                    Expect(linked.originals.Length == linked.lines.Count && linked.lines.Select(x => x.original)
                        .SequenceEqual(Enumerable.Range(1, linked.lines.Count)), "Working copy " + name);
                    Debug.Log("DIRECTOR_CHAPTER " + name + " rows=" + linked.lines.Count);
                }
                director.OpenPath("Assets/_Main/Resources/Dialogue Files/Yuri event DEMO.txt");
                draft.Begin(new WorkbenchManuscript());
                var input = string.Join("\n", Enumerable.Range(0, 3000).Select(i => script.Beats[i % 2 == 0 ? 6 : 24].Summary));
                var import = new WorkbenchSceneImport(draft, catalog, input, WorkbenchSceneImport.Mode.Create, 0);
                Expect(import.Apply(draft, 0, 3000) == 3000 && draft.Value.lines.Select(r => r.key).Distinct().Count() == 3000,
                    "Long manuscript identity");
                Expect(WorkbenchSceneImport.Assign(draft, 1, 2, "Asako", "Yuri", true) == 2, "Two-speaker selection");
                var original = draft.Value.lines[0].key;
                WorkbenchSceneMedia.Add(draft, catalog, 0, "Cinematic", 0);
                var card = new WorkbenchManuscript.Card { name = "ShotVedio01", purpose = "夜窗", width = 960, height = 540 };
                WorkbenchSceneMedia.Place(draft, 0, card, true);
                WorkbenchSceneMedia.Timing(draft, 0, .25f, false);
                var thumb = WorkbenchSceneMedia.Board(card, 320);
                try { Expect(thumb.width == 320 && thumb.height == 180 && !EditorUtility.IsPersistent(thumb), "Private placeholder"); }
                finally { Object.DestroyImmediate(thumb); }
                string before = draft.Revision;
                var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(catalog.MediaPath("Shot14"));
                Expect(picture != null, "Shot14");
                WorkbenchSceneMedia.Bind(draft, 0, picture, true);
                Expect(draft.Value.lines[0].slots[0].image != "" && draft.Value.lines[1].key == original, "Replace placeholder");
                Undo.PerformUndo();
                Expect(draft.Revision == before && draft.Value.lines[1].key == original, "Exact placeholder undo");
                Debug.Log("DIRECTOR_INSTALL lines=3000 cast=2 board=320x180 replacement=Shot14 undo=exact");
            }
            finally
            {
                if (translations) translations.Close();
                if (shots) { shots.DiscardChanges(); shots.Close(); }
                if (director) { director.DiscardChanges(); director.Close(); }
            }
            Expect(WorkbenchImportedEdition.InventoryVersion() == initial && scene == SceneManager.GetActiveScene() &&
                scene.isDirty == dirty && !EditorApplication.isPlayingOrWillChangePlaymode, "Source, scene or play state changed");
            Debug.Log("DIRECTOR_AUTHORING_PASS source=unchanged play=false relay=blocked");
        }
    }
}
