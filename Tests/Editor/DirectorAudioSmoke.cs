using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class DirectorAudioSmoke
    {
        const string Probe = "DirectorAudioSmoke.Pending";
        private static void Expect(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static BankSound Pick(string key) => Saved.sounds.Single(s => s.legacyKey == key);
        internal static void Run()
        {
            Expect(Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode, "Batch only");
            var catalog = new WorkbenchCatalog();
            Expect(Saved.sounds.Count(s => !s.ReplacementRequired) == 36 &&
                Saved.sounds.Count(s => s.ReplacementRequired) == 6 &&
                Saved.sounds.Select(s => s.id).Distinct().Count() == Saved.sounds.Count, "Count");
            foreach (var s in Saved.sounds)
                Expect(Problem(s, catalog) == null && (s.ReplacementRequired ?
                    AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(s.guid)) : Resources.Load<AudioClip>(s.resource)), "Identity " + s.id);
            var next = Object.Instantiate(Saved);
            try
            {
                next.sounds[0].title += "!";
                WorkbenchAudioBankWindow.Prepare(next, Saved);
                Expect(next.sounds[0].revision == 2 && next.sounds[1].revision == 1 &&
                    next.sounds[0].id == Saved.sounds[0].id && next.revision == Saved.revision + 1, "Stable revision");
            }
            finally { Object.DestroyImmediate(next); }
            Persistence();

            var audit = new WorkbenchAudioAudit(Saved);
            audit.Scan();
            foreach (var f in audit.findings.Where(f => f.level is "错误" or "风险" or "延续"))
                Debug.Log("AUDIO_AUDIT " + f.level + " " + f.Location + " " + f.text);
            Expect(audit.findings.Any(f => f.line == 63 && f.level == "错误" && f.text.Contains("stop()")), "Unknown stop");
            foreach (int n in new[] { 30, 119, 326 })
                Expect(audit.findings.Any(f => f.line == n && f.path.EndsWith("_eng.txt") && f.level == "错误" && f.text.Contains("Vib2t")), "Import " + n);
            Expect(audit.findings.Count(f => f.level == "延续" && f.text.Contains("The_Wake")) == 2, "Menu handoffs");
            Expect(!audit.findings.Any(f => f.level == "风险" && f.text.Contains("仍在循环")), "False unresolved loop");
            var draft = ScriptableObject.CreateInstance<WorkbenchSceneDraft>();
            draft.hideFlags = HideFlags.HideAndDontSave;
            var source = WorkbenchDraft.Open(catalog.StartingPath);
            try
            {
                var doc = WorkbenchManuscript.From(new WorkbenchScript(source, catalog));
                draft.Begin(doc);
                var first = WorkbenchAudioScore.Add(draft, 71, Pick("Calm"), BankAction.Start, null, false, "");
                var replace = WorkbenchAudioScore.Add(draft, 72, Pick("Happy"), BankAction.Replace, first, false, "");
                WorkbenchAudioScore.Add(draft, 73, Pick("Happy"), BankAction.Stop, replace, true, "");
                var play = WorkbenchLocalPreview.Select(draft.Value, 71);
                Expect(play.Contains(first.Command()) && play.Contains(replace.Command()), "Yuri projection");
                var call = catalog.Commands.ValidateOne(catalog.StartingPath, 71, first.Command(), catalog);
                Expect(BankCue.Parse(call.Get<string>("cue"))?.id == first.id, "Original registry");
                bool blocked = false;
                try { _ = new WorkbenchPublication(draft.Value); }
                catch (Exception e) { blocked = e.Message.Contains("声音事件"); }
                Expect(blocked, "Publication guard");
                draft.Change("Copy", v => v.CopyRange(71, 73));
                Expect(draft.Value.lines[73].sounds[0].id != first.id &&
                    draft.Value.lines[74].sounds[0].target == draft.Value.lines[73].sounds[0].id, "Copy remap");
                Undo.PerformUndo();
                draft.Refresh();
                Expect(draft.Value.lines.Count == doc.lines.Count, "Undo");
                string path = draft.Save();
                try
                {
                    draft.Open(path);
                    Expect(draft.Value.lines[72].sounds[0].target == replace.id, "Reopen");
                }
                finally { File.Delete(path); }
                string sample = "narrator \"test\"\nchoice \"pick\"\n{\n-A\nnarrator \"a\"\n-B\nnarrator \"b\"\n}";
                draft.Begin(new WorkbenchManuscript { lines = WorkbenchManuscript.Parse(sample, catalog) });
                var rain = WorkbenchAudioScore.Add(draft, 1, Pick("RainyMood"), BankAction.Start, null, false, "");
                WorkbenchAudioScore.Add(draft, 5, Pick("RainyMood"), BankAction.Stop, rain, false, "");
                var branch = new WorkbenchAudioAudit(Saved);
                branch.Draft(draft.Value);
                Expect(branch.findings.Count(f => f.text.Contains("仍在循环") && f.route.Contains("分支 6")) == 1, "Missing stop branch");
                WorkbenchAudioScore.Add(draft, 7, Pick("RainyMood"), BankAction.Stop, rain, false, "");
                var complete = new WorkbenchAudioAudit(Saved);
                complete.Draft(draft.Value);
                Expect(!complete.findings.Any(f => f.level == "风险"), "Both arms stop");
                draft.Begin(new WorkbenchManuscript { lines = WorkbenchManuscript.Parse("narrator \"test\"\nLoad(\"Natasha Dream DEMO\")", catalog) });
                WorkbenchAudioScore.Add(draft, 1, Pick("Calm"), BankAction.Start, null, false, "Dialogue Files/Natasha Dream DEMO");
                var transfer = new WorkbenchAudioAudit(Saved);
                transfer.Draft(draft.Value);
                Expect(transfer.findings.Any(f => f.level == "延续" && f.text.Contains("已声明")), "Transfer");
                draft.Change("Missing", v => v.lines[0].sounds[0].sound = "aud_" + Guid.NewGuid().ToString("N"));
                var missing = new WorkbenchAudioAudit(Saved);
                missing.Draft(draft.Value);
                Expect(missing.findings.Any(f => f.level == "错误" && f.line == 1), "Missing sound");
                Windows(catalog, audit);
                Debug.Log("AUDIO_AUTHOR_PASS");
            }
            finally { Object.DestroyImmediate(source); Object.DestroyImmediate(draft); }
        }

        private static void Persistence()
        {
            string path = "Assets/_Main/Editor/AudioSmoke-" + Guid.NewGuid().ToString("N") + ".asset";
            Expect(!File.Exists(path) && !File.Exists(path + ".meta"), "Occupied audio fixture");
            var asset = Object.Instantiate(Saved);
            var copy = Object.Instantiate(Saved);
            var real = File.ReadAllBytes(PathName);
            try
            {
                AssetDatabase.CreateAsset(asset, path);
                AssetDatabase.SaveAssetIfDirty(asset);
                string before = WorkbenchExchange.Hash(File.ReadAllBytes(path));
                string id = copy.sounds[0].id;
                copy.sounds[0].title = "Fixture";
                copy.sounds[0].volume = .42f;
                WorkbenchAudioBankWindow.SaveBank(asset, copy, before);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var loaded = AssetDatabase.LoadAssetAtPath<GoldfishAudioBank>(path);
                Expect(loaded.Find(id).title == "Fixture" && loaded.Find(id).volume == .42f &&
                    loaded.Find(id).revision == 2 && copy.revision == Saved.revision + 1, "Asset round trip");
                bool refused = false;
                try { WorkbenchAudioBankWindow.SaveBank(loaded, copy, before); }
                catch (InvalidDataException) { refused = true; }
                Expect(refused && real.SequenceEqual(File.ReadAllBytes(PathName)), "Stale bank write");
                Debug.Log("AUDIO_BANK_ROUNDTRIP_PASS");
            }
            finally
            {
                Object.DestroyImmediate(copy);
                if (AssetDatabase.LoadAssetAtPath<GoldfishAudioBank>(path)) Expect(AssetDatabase.DeleteAsset(path), "Fixture cleanup");
            }
        }

        private static void Windows(WorkbenchCatalog catalog, WorkbenchAudioAudit audit)
        {
            Expect(!EditorWindow.HasOpenInstances<NarrativeWorkbenchWindow>() &&
                !EditorWindow.HasOpenInstances<WorkbenchSceneWindow>() &&
                !EditorWindow.HasOpenInstances<WorkbenchAudioBankWindow>() &&
                !EditorWindow.HasOpenInstances<WorkbenchAudioReport>(), "Refusing open windows");
            NarrativeWorkbenchWindow director = null;
            WorkbenchSceneWindow scene = null;
            WorkbenchAudioBankWindow bank = null;
            WorkbenchAudioReport report = null;
            try
            {
                Expect(EditorApplication.ExecuteMenuItem("工具/金鱼综合征/音频库"), "Audio menu");
                bank = Resources.FindObjectsOfTypeAll<WorkbenchAudioBankWindow>().Single();
                director = EditorWindow.GetWindow<NarrativeWorkbenchWindow>();
                director.OpenPath(catalog.StartingPath);
                scene = WorkbenchSceneWindow.ShowScene(director);
                scene.Draft.Begin(WorkbenchManuscript.From(director.Script));
                scene.LocateSound(71);
                var effect = WorkbenchAudioScore.Add(scene.Draft, 71, Pick("DemoNatashaVib3t"), BankAction.Start, null, true, "");
                var timeline = WorkbenchLocalPreview.Select(scene.Draft.Value, 71);
                Expect(timeline.IndexOf(effect.Command()) > 0, "Selected row");
                WorkbenchAudioReport.Open(Saved, scene, effect.sound);
                report = Resources.FindObjectsOfTypeAll<WorkbenchAudioReport>().Single();
                director.SelectAudioLine(audit.findings.First(f => f.level == "错误" && f.line == 63));
                Expect(director.Script.Draft.SourcePath.EndsWith("Natasha Dream DEMO.txt"), "Source navigation");
                Debug.Log("AUDIO_WINDOWS_PASS");
            }
            finally
            {
                if (report) report.Close();
                if (scene) { scene.DiscardChanges(); scene.Close(); }
                if (director) { director.DiscardChanges(); director.Close(); }
                if (bank) { bank.DiscardChanges(); bank.Close(); }
            }
        }

        static DirectorAudioSmoke()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(Probe, false)) return;
            WorkbenchLocalPreview.Observe += Observe;
            WorkbenchLocalPreview.Closed += () => EditorApplication.delayCall += () =>
            {
                bool success = SessionState.GetBool(Probe + ".seen", false) && !WorkbenchLocalPreview.Active;
                Debug.Log("AUDIO_PLAY_EXIT " + success);
                EditorApplication.Exit(success ? 0 : 2);
            };
        }

        internal static void Play()
        {
            Expect(Application.isBatchMode, "Batch only");
            var draft = ScriptableObject.CreateInstance<WorkbenchSceneDraft>();
            draft.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                draft.Begin(new WorkbenchManuscript { lines = WorkbenchManuscript.Parse(
                    "narrator \"一\"\nnarrator \"二\"\nnarrator \"三\"", new WorkbenchCatalog()) });
                var start = WorkbenchAudioScore.Add(draft, 1, Pick("Calm"), BankAction.Start, null, false, "");
                var change = WorkbenchAudioScore.Add(draft, 2, Pick("Happy"), BankAction.Replace, start, false, "");
                WorkbenchAudioScore.Add(draft, 3, Pick("Happy"), BankAction.Stop, change, false, "");
                var rain = WorkbenchAudioScore.Add(draft, 1, Pick("RainyMood"), BankAction.Start, null, false, "");
                WorkbenchAudioScore.Add(draft, 2, Pick("RainyMood"), BankAction.Stop, rain, true, "");
                WorkbenchAudioScore.Add(draft, 1, Pick("DemoNatashaVib3t"), BankAction.Start, null, false, "");
                SessionState.SetBool(Probe, true);
                var score = WorkbenchAudioScore.Rehearse(draft.Value, 1, 3);
                score.RemoveAt(score.Count - 1);
                var catalog = new WorkbenchCatalog();
                foreach (string path in new[] { catalog.StartingPath, catalog.Alternate(catalog.StartingPath) })
                {
                    var lines = AssetDatabase.LoadAssetAtPath<TextAsset>(path).text.Split('\n');
                    string startLine = lines[69].Trim();
                    string stopLine = lines[WorkbenchCatalog.Locale(path) == "en" ? 195 : 196].Trim();
                    Expect(startLine.StartsWith("playsong(-s Asako_and_Yuri_") && stopLine == "stopsong()", "Yuri inputs");
                    score.Add(startLine);
                    score.Add("narrator \"第 " + (WorkbenchCatalog.Locale(path) == "en" ? 6 : 4) + " 行\"");
                    score.Add(stopLine);
                    score.Add("narrator \"第 " + (WorkbenchCatalog.Locale(path) == "en" ? 7 : 5) + " 行\"");
                }
                WorkbenchLocalPreview.Start(score, "score");
            }
            finally { Object.DestroyImmediate(draft); }
        }

        internal static void Listen()
        {
            Expect(Application.isBatchMode, "Batch only");
            var sound = JsonUtility.FromJson<BankSound>(JsonUtility.ToJson(Pick("RainyMood")));
            sound.volume = .35f;
            sound.pitch = .8f;
            sound.fadeIn = 0;
            SessionState.SetBool(Probe, true);
            WorkbenchAudioBankWindow.Audition(sound);
        }

        private static int stage;
        private static void Observe(DialogueSystem game)
        {
            Expect(FilePaths.DirectorRoot != null && FilePaths.root == FilePaths.DirectorRoot &&
                FilePaths.gameSaves.StartsWith(FilePaths.DirectorRoot), "Profile");
            Expect(Time.realtimeSinceStartup < 50, "Timeout");
            var manager = AudioManager.instance;
            var music = manager.TryGetChannel(1)?.activeTrack;
            var rain = manager.TryGetChannel(0)?.activeTrack;
            var text = game.conversationManager.architect.currentText;
            if (!game.prormpt.isShowing || game.conversationManager.architect.isBuilding) return;
            if (WorkbenchLocalPreview.Mode == "bank")
            {
                Expect(rain?.name == "RainyMood" && rain.volumeCap == .35f && rain.pitch == .8f && music == null &&
                    Pick("RainyMood").volume == 1, "Isolated audition");
                Debug.Log("AUDIO_AUDITION_PASS");
            }
            else
            {
                if (!text.Contains("第 " + (stage + 1) + " 行")) return;
                Debug.Log($"AUDIO_PLAY {stage} {music?.name} {rain?.name}");
                if (stage == 0)
                {
                    Expect(music?.name == "Calm" && rain?.name == "RainyMood" && rain.loop, "Starts");
                    var player = Object.FindFirstObjectByType<BankAudioPlayer>();
                    Expect(player && !player.Apply(new BankCue { sound = "aud_" + Guid.NewGuid().ToString("N"),
                        kind = BankKind.Music }) && manager.channels[1].activeTrack == music, "Missing ID preserves music");
                    Expect(manager.GetComponentsInChildren<AudioSource>().Any(s => s.clip && s.clip.name == "DemoNatashaVib3t" &&
                        s.outputAudioMixerGroup == manager.sfxMixer), "Effect");
                }
                if (stage == 1) Expect(music?.name == "Happy" && rain?.name == "RainyMood", "Replacement");
                if (stage == 2) Expect(music == null && rain == null, "Targeted stops");
                if (stage is 3 or 5) Expect(music?.name == "Asako_and_Yuri_maou_bgm_healing15", "Legacy bilingual music");
                if (stage is 4 or 6) Expect(music == null, "Legacy bilingual stop");
                if (++stage < 7) { game.OnUserPrompt_next(); return; }
            }
            SessionState.SetBool(Probe + ".seen", true);
            WorkbenchLocalPreview.Stop();
        }
    }
}
