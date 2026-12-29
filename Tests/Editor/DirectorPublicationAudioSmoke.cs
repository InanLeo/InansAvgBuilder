using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEngine;
using VISUALNOVEL;
using Object = UnityEngine.Object;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class DirectorPublicationAudioSmoke
    {
        private const string Key = "Goldfish.PublishAudioSmoke";
        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private static void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException e) { Debug.Log("AUDIO_REFUSED " + reason + " " + e.Message); return; }
            throw new InvalidOperationException("Accepted " + reason);
        }

        private static PublishedAudio Prepare()
        {
            Check(Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode, "Closed batch only");
            var catalog = new WorkbenchCatalog();
            var original = WorkbenchDraft.Open(catalog.StartingPath);
            var draft = ScriptableObject.CreateInstance<WorkbenchSceneDraft>();
            draft.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var doc = WorkbenchManuscript.From(new WorkbenchScript(original, catalog));
                draft.Begin(doc);
                BankSound Sound(string name) => Saved.sounds.Single(s => s.legacyKey == name);
                var rain = WorkbenchAudioScore.Add(draft, 71, Sound("RainyMood"), BankAction.Start, null, false, "");
                WorkbenchAudioScore.Add(draft, 71, Sound("DemoNatashaVib3t"), BankAction.Start, null, false, "");
                Reject(() => new WorkbenchPublication(draft.Value), "unclosed");
                var change = WorkbenchAudioScore.Add(draft, 71, Sound("RainyMood"), BankAction.Replace, rain, true, "");
                WorkbenchAudioScore.Add(draft, 91, Sound("RainyMood"), BankAction.Stop, change, true, "");
                var plan = new WorkbenchPublication(draft.Value);
                Check(plan.Audio != null && plan.Review.Contains("Coming!") && plan.Review.Contains("来了"), "Bilingual diff");
                plan.DryRun();
                plan.Audio.Recheck();
                foreach (var mutate in new Action<WorkbenchManuscript>[] {
                    d => d.audioEnglish = "changed", d => d.baseline = "changed", d => d.audioParent = "changed",
                    d => d.audioMap = "changed", d => d.lines[70].sounds[0].bankRevision++,
                    d => d.lines[70].sounds[0].binding = "", d => d.lines[70].pairedAudioUnit = "en:unknown",
                    d => d.lines[70].origin = "wrong", d => d.lines[70].body += "!", d => d.lines[70].original++,
                    d => d.lines[70].sounds[0].id = change.id, d => d.lines[90].sounds[0].target = rain.id })
                {
                    var copy = JsonUtility.FromJson<WorkbenchManuscript>(draft.Revision);
                    mutate(copy);
                    Reject(() => new WorkbenchPublication(copy), "stale or ambiguous");
                }
                var table = ImportFixture(plan.Audio.CandidateBytes);
                foreach (string locale in new[] { "zh-Hans", "en" })
                {
                    var key = doc.document + (locale == "en" ? "_eng" : "");
                    var asset = WorkbenchPair.Imported(key);
                    var lines = asset.text.Replace("\r\n", "\n").Split('\n').ToList();
                    var schedule = table.Bind(key, locale, DialogueSegmentMap.Version(asset), lines);
                    Check(schedule != null && schedule.chapter.entries.Count == 4, "Schedule " + locale);
                    Reject(() => table.Bind(key, locale, "stale", lines), "version " + locale);
                }
                Debug.Log("AUDIO_PAIR_PASS");
                return table;
            }
            finally { Object.DestroyImmediate(draft); Object.DestroyImmediate(original); }
        }

        private static PublishedAudio ImportFixture(byte[] data)
        {
            string file = "Assets/_Main/Editor/AudioRelease-" + Guid.NewGuid().ToString("N") + ".json";
            Check(!File.Exists(file) && !File.Exists(file + ".meta"), "Occupied release fixture");
            WorkbenchLocaleJournal.Create(file, data);
            try
            {
                AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var imported = AssetDatabase.LoadAssetAtPath<TextAsset>(file);
                Check(imported && imported.bytes.SequenceEqual(data), "Import bytes");
                Debug.Log("AUDIO_RELEASE_IMPORT_PASS");
                return PublishedAudio.Read(imported.text);
            }
            finally
            {
                Check(File.ReadAllBytes(file).SequenceEqual(data) && AssetDatabase.DeleteAsset(file), "Release fixture cleanup");
            }
        }

        internal static void Run() => Prepare();

        internal static void Regression()
        {
            DirectorAuthoringSmoke.Run();
            DirectorAudioSmoke.Run();
            Run();
        }

        static DirectorPublicationAudioSmoke()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(Key, false)) return;
            WorkbenchLocalPreview.Observe += Tick;
            WorkbenchLocalPreview.Closed += () => EditorApplication.delayCall += () =>
            {
                bool passed = SessionState.GetBool(Key + ".done", false) && !WorkbenchLocalPreview.Active;
                Debug.Log("AUDIO_RELEASE_EXIT " + passed);
                EditorApplication.Exit(passed ? 0 : 2);
            };
        }

        internal static void Play()
        {
            var candidate = Prepare();
            SessionState.SetString(Key + ".table", JsonUtility.ToJson(candidate));
            SessionState.SetBool(Key, true);
            var lines = WorkbenchPair.Imported(WorkbenchYuriExcerpt.Original).text.Split('\n');
            var setup = lines.Take(70).Select(l => l.Trim()).Where(l => l.StartsWith("createcharacter(") &&
                (l.Contains("\"Yuri\"") || l.Contains("\"Asako\""))).ToList();
            Check(setup.Count == 2, "Character setup");
            setup.Add("narrator \"准备\"");
            WorkbenchLocalPreview.Start(setup, "publish");
        }

        private static int step, frame;
        private static string path;
        private static AudioTrack previous;
        private static void Begin(DialogueSystem game, bool english)
        {
            var table = PublishedAudio.Read(SessionState.GetString(Key + ".table", ""));
            var chapter = table.chapters.Single(c => c.key == WorkbenchYuriExcerpt.Original);
            string key = chapter.key + (english ? "_eng" : "");
            var asset = Resources.Load<TextAsset>(key);
            var lines = FileManager.ReadTextAsset(asset);
            var schedule = table.Bind(key, english ? "en" : "zh-Hans", DialogueSegmentMap.Version(asset), lines);
            var conversation = new Conversation(lines, 70);
            typeof(Conversation).GetProperty("Audio", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(conversation, schedule);
            game.Say(conversation);
        }

        private static void Tick(DialogueSystem game)
        {
            Check(Time.realtimeSinceStartup < 80 && FilePaths.DirectorRoot != null && FilePaths.root == FilePaths.DirectorRoot, "Isolated runtime");
            if (Time.frameCount < frame || !game.prormpt.isShowing || game.conversationManager.architect.isBuilding) return;
            frame = Time.frameCount + 3;
            var manager = AudioManager.instance;
            var track = manager.TryGetChannel(0)?.activeTrack;
            int Effects() => manager.GetComponentsInChildren<AudioSource>().Count(s => s.clip && s.clip.name == "DemoNatashaVib3t");
            var text = game.conversationManager.architect.currentText;
            Debug.Log($"AUDIO_RELEASE_STEP {step} {text} {track?.name} effects={Effects()}");
            switch (step++)
            {
                case 0: Begin(game, false); break;
                case 1:
                    Check(track?.name == "RainyMood" && Effects() == 1 && text.Contains("来了"), "Initial audio");
                    var save = new VNGameSave { newGame = false, slotNumber = 903, activeState = HistoryState.Capture(),
                        historyLogs = Array.Empty<HistoryState>(), variables = Array.Empty<VN_VariableData>() };
                    save.activeConversations = (string[])typeof(VNGameSave).GetMethod("GetConversationData",
                        BindingFlags.Instance | BindingFlags.NonPublic).Invoke(save, null);
                    Check(save.activeConversations[0].Contains("audioSchedule") && save.activeState.audio.Any(a => a.channel == 0 && !string.IsNullOrEmpty(a.bankEvent)), "Slot fields");
                    path = Path.Combine(FilePaths.DirectorRoot, "903.vns");
                    Check(!File.Exists(path), "Occupied fixture");
                    var broken = JsonUtility.FromJson<VNGameSave>(JsonUtility.ToJson(save));
                    broken.activeState.audio.RemoveAll(a => a.channel == 0);
                    var owner = VNGameSave.activeFile;
                    FileManager.Save(path, JsonUtility.ToJson(broken), VNGameSave.ENCRYPT);
                    Check(VNGameSave.Load(path, false) == null && owner == VNGameSave.activeFile &&
                        manager.TryGetChannel(0).activeTrack == track, "Unmatched slot changed owner");
                    File.Delete(path);
                    var old = new VN_ConversationData { conversation = new List<string> { "narrator \"旧稿\"" } };
                    var legacy = (Conversation)typeof(VNGameSave).GetMethod("ReadConversation", BindingFlags.Static |
                        BindingFlags.NonPublic).Invoke(null, new object[] { JsonUtility.ToJson(old) });
                    Check(legacy.CurrentLine().Contains("旧稿") && legacy.Origin == null, "Legacy inline queue");
                    Debug.Log("AUDIO_SAVE_GUARD_PASS");
                    FileManager.Save(path, JsonUtility.ToJson(save), VNGameSave.ENCRYPT);
                    manager.TryGetChannel(0).StopTrack(true);
                    AudioData.Apply(save.activeState.audio);
                    Check(manager.TryGetChannel(0).activeTrack?.name == "RainyMood", "History recovery");
                    manager.TryGetChannel(0).StopTrack(true);
                    var loaded = VNGameSave.Load(path, true);
                    File.Delete(path);
                    Check(loaded != null, "Load refused");
                    break;
                case 2:
                    Check(track?.name == "RainyMood" && Effects() <= 1 && text.Contains("来了"), "No replay on resume");
                    previous = track;
                    game.OnUserPrompt_next();
                    break;
                case 3:
                    Check(track?.name == "RainyMood" && track != previous && text.Contains("浅子"), "After replace");
                    game.OnUserPrompt_next();
                    break;
                case 4:
                    Check(track == null && game.conversationManager.conversationProgress == 93, "After stop");
                    Begin(game, true);
                    break;
                case 5:
                    Check(text.Contains("Coming!") && track?.name == "RainyMood", "English before");
                    game.OnUserPrompt_next();
                    break;
                case 6:
                    Check(text.Contains("Asa-nee") && track?.name == "RainyMood", "English after");
                    game.OnUserPrompt_next();
                    break;
                case 7:
                    Check(track == null && game.conversationManager.conversationProgress == 93, "English stop");
                    SessionState.SetBool(Key + ".done", true);
                    WorkbenchLocalPreview.Stop();
                    break;
            }
        }
    }
}
