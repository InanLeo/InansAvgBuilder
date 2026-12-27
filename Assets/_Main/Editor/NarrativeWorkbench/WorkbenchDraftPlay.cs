using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using VISUALNOVEL;
using Object = UnityEngine.Object;
using Request = Goldfish.Narrative.Editor.WorkbenchGameRoute.Request;

namespace Goldfish.Narrative.Editor
{
    // The only editor import is a nonce-named asset in a verified disposable Play project.
    // It never shadows the original key. The normal loader therefore cannot grant a
    // reviewed unit, even on a genuine player confirmation after handoff.
    internal static class WorkbenchDraftPlay
    {
        private const string Owner = "Goldfish.Workbench.Staged";
        private static VisualNovelSO config;
        private static Request request;
        private static WorkbenchHandoffText source;

        internal static bool MatchesSource(Conversation live) =>
            source != null && live != null && source.SameLines(live.GetLines());

        internal static bool MatchesText(DialogueSegmentSource segment, string text) =>
            source != null && source.Matches(segment.Line, segment.Segment, text);
        internal static bool NextPrompt(int line, int part, DialogueSegmentSource next, string text) =>
            source != null && source.Follows(line, part, next.Line, next.Segment, text);

        internal static WorkbenchRehearsalView View { get; private set; }
        internal static bool MenusLocked => View?.Locked == true;
        internal static bool Occupied => SessionState.GetString(Owner, "") != "";
        internal static string Folder(string id)
        {
            if (!Guid.TryParseExact(id, "N", out var token) || token.ToString("N") != id)
                throw new InvalidOperationException("草稿请求标识无效。");
            return WorkbenchTrialStore.Prefix + id;
        }
        internal static string Resource(string id) => "Dialogue Files/Trial_" + id;
        private static string FileName(string id) => Folder(id) + "/Resources/" + Resource(id) + ".txt";

        internal static string Check(WorkbenchScript source, int index) => Check(source, index, out _);

        internal static string Check(WorkbenchScript source, int index, out int editedPart)
        {
            editedPart = 0;
            var row = source.Beats[index];
            bool moving = index == 70 && source.Beats.Count > 75 && source.Beats[75].Row.Changed;
            if (source.Beats.Any(b => b.Row.Changed && b.Index != index && (!moving || b.Index != 75)))
                return "存在未核验的其他改动。仅可联合试演第 71 行对白与第 76 行横坐标，不会省略任何改动。";
            if (moving)
            {
                var move = source.Beats[75];
                var cue = move.Cues.FirstOrDefault();
                if (source.Blocked || move.Row.sourceLine != 76 ||
                    move.Cues.Count != 1 || !cue.Supported ||
                    cue.Receiver != "Yuri" || cue.Operation != "move" || cue.Blocking || cue.Smooth || cue.Immediate || cue.Speed != 1 ||
                    !float.IsFinite(cue.Position.x) || !float.IsFinite(cue.Position.y) ||
                    !Regex.IsMatch(move.Text, @"^Yuri\.move\(-x -?[0-9]+(?:\.[0-9]+)? -y -?[0-9]+(?:\.[0-9]+)?\)$"))
                    return "第 76 行只能调整侑里的移动坐标，需保留原有时序。";
                if (!row.Row.Changed) return null;
                if (cue.Position.y != -.6f || cue.Position.x == .73f || !move.Text.EndsWith(" -y -0.6)", StringComparison.Ordinal))
                    return "联合试演只允许修改第 76 行横坐标。纵坐标须保留原稿值 -0.6。";
            }
            if (!row.Row.Changed || row.Row.sourceLine != index + 1 || source.Blocked || !row.HasQuote ||
                row.Kind != BeatKind.Speech || row.Arms.Count != 0 || row.Cues.Count != 0 ||
                (row.Parsed?.dialoguesData?.segments?.Count ?? 0) < 1)
                return "草稿试演只支持当前主线对白。请保留行数、角色和演出。";
            if (row.Parsed.dialoguesData.segments.Count > 1)
            {
                var parts = WorkbenchSpeechParts.For(source, row);
                if (parts == null || parts.ChangedPart <= 0)
                    return "分段试演仅支持一处正文改动。须保留说话人、其他段、等待和语速，不会省略其他改动。";
                editedPart = parts.ChangedPart;
                return null;
            }
            string prior = row.Row.original;
            int first = prior.IndexOf('"'), last = prior.LastIndexOf('"');
            if (first < 0 || first >= last || prior.Substring(0, first + 1) != row.Text.Substring(0, row.OpenQuote + 1) ||
                prior.Substring(last) != row.Text.Substring(row.CloseQuote) ||
                Regex.IsMatch(prior + row.Text, @"[{}<>$\\]") || prior.Count(c => c == '"') != 2)
                return "角色、标签、变量、分段或指令发生变化，无法按同一路线试演。";
            return null;
        }

        internal static void Import(Request plan, WorkbenchDraft draft)
        {
            if (Occupied || WorkbenchGameRoute.Isolation() != null)
                throw new InvalidOperationException("试演尚未释放或目录未隔离。");
            plan.changes = draft.Rows.Select((row, index) => row.Changed ? index + 1 : 0).Where(v => v > 0).ToArray();
            plan.revision = draft.Revision;
            byte[] bytes = draft.Encode();
            string path = FileName(plan.id);
            if (Directory.Exists(Folder(plan.id)) || File.Exists(Folder(plan.id) + ".meta"))
                throw new IOException("临时资源目录冲突。");
            using var candidate = new WorkbenchPair.Asset(bytes);
            string readers = WorkbenchImportedEdition.PlaybackVersion(candidate.Value);
            if (plan.readers != null && plan.readers != readers)
                throw new InvalidDataException("接收期间剧本、映射或导入文本已变化，请重新确认。");
            plan.readers = readers;
            plan.importVersion = DialogueSegmentMap.Version(candidate.Value);
            if (plan.Draft == (plan.importVersion == WorkbenchGameRoute.Version)) throw new InvalidDataException("试演来源与副本版本不符。");
            Store(plan, path, bytes, () => Verify(plan));
        }

#if GOLDFISH_DIRECTOR_ENGLISH
        internal static void ImportEnglish(Request plan, byte[] bytes)
        {
            string path = FileName(plan.id);
            WorkbenchYuriExcerpt.Require(!Occupied && WorkbenchGameRoute.Isolation() == null &&
                plan.locale == "en" && plan.sourceVersion == WorkbenchTrialStore.EnglishVersion(plan.key) &&
                plan.importVersion == WorkbenchExchange.Hash(bytes) &&
                !Directory.Exists(Folder(plan.id)) && !File.Exists(Folder(plan.id) + ".meta"),
                "无法独占英文试演副本。");
            Store(plan, path, bytes, () => ReadEnglish(plan));
        }

        internal static byte[] ReadEnglish(Request plan)
        {
            var asset = WorkbenchPair.Imported(Resource(plan.id));
            var bytes = asset.bytes;
            WorkbenchYuriExcerpt.Require(AssetDatabase.GetAssetPath(asset) == FileName(plan.id) &&
                WorkbenchExchange.Hash(bytes) == plan.importVersion, "英文试演导入位置或版本已变化。");
            return bytes;
        }
#endif

        private static void Store(Request plan, string path, byte[] bytes, Action verify)
        {
            SessionState.SetString(Owner, JsonUtility.ToJson(plan));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                // Record exact ownership before any downstream verification
                // can fail. Retire still refuses mismatched bytes or metadata.
                WorkbenchTrialStore.Register(plan);
                verify();
            }
            catch { Cleanup(); throw; }
        }

        internal static TextAsset Verify(Request plan)
        {
            if (SessionState.GetString(Owner, "") != JsonUtility.ToJson(plan))
                throw new InvalidOperationException("草稿请求已失效，拒绝复用。");
            string path = FileName(plan.id);
            var asset = WorkbenchPair.Imported(Resource(plan.id));
            if (AssetDatabase.GetAssetPath(asset) != path || DialogueSegmentMap.Version(asset) != plan.importVersion)
                throw new InvalidDataException("草稿导入版本不一致。");
            if (plan.readers != WorkbenchImportedEdition.PlaybackVersion(asset))
                throw new InvalidDataException("试演副本或其他章节的读取结果与请求时不同，已停止试演。");
            if (!plan.Draft)
            {
                if (plan.importVersion != WorkbenchGameRoute.Version ||
                    !asset.bytes.SequenceEqual(WorkbenchPair.Imported(WorkbenchGameRoute.Key).bytes))
                    throw new InvalidDataException("原稿副本与已核验版本不一致。");
                return asset;
            }
            var original = WorkbenchDraft.Open(AssetDatabase.GetAssetPath(WorkbenchPair.Imported(WorkbenchGameRoute.Key)));
            var staged = WorkbenchDraft.Open(path);
            try
            {
                int index = plan.line - 1;
                int editableLine = plan.line == 28 && plan.selected == 30 ? 30 : plan.line;
                if (staged.Rows.Count != original.Rows.Count ||
                    !(plan.changes.SequenceEqual(new[] { editableLine }) ||
                    (index == 70 && (plan.changes.SequenceEqual(new[] { 76 }) ||
                        plan.changes.SequenceEqual(new[] { 71, 76 })))))
                    throw new InvalidDataException("草稿修改不在许可范围内。");
                // Rebuild from the pinned original and exactly the reviewed physical rows.
                // A valid first change can never authorize a second, omitted, or injected one.
                int first = plan.changes[0] - 1;
                var trial = original.Candidate(first, staged.Rows[first].text, false);
                try
                {
                    if (plan.changes.Length == 2)
                    {
                        int next = plan.changes[1] - 1;
                        var pair = trial.Candidate(next, staged.Rows[next].text, false);
                        Object.DestroyImmediate(trial);
                        trial = pair;
                    }
                    if (trial.Rows.Count(r => r.Changed) != plan.changes.Length || !trial.Encode().SequenceEqual(asset.bytes))
                        throw new InvalidDataException("草稿还有其他未核验改动。");
                    var script = new WorkbenchScript(trial, new WorkbenchCatalog());
                    string problem = WorkbenchGameRoute.Selection(script, plan.selected - 1, false, out var selected);
                    if (problem == null && (selected.line != plan.line || selected.segment != plan.segment ||
                        selected.prompt != plan.prompt || selected.editedPart != plan.editedPart ||
                        (plan.AtArrival && (selected.arrival != plan.arrival || selected.following != plan.following))))
                        problem = "草稿的实际接手位置已改变。";
                    if (problem == null && WorkbenchImportedEdition.TrialVersion(script, plan.selected) != plan.dependencies)
                        problem = "角色、素材、场景或演出指令已变化，请重新核对试演。";
                    if (problem != null) throw new InvalidDataException(problem);
                }
                finally { Object.DestroyImmediate(trial); }
            }
            finally { Object.DestroyImmediate(original); Object.DestroyImmediate(staged); }
            return asset;
        }

        internal static void Bind(Request plan)
        {
            request = plan;
            SceneManager.sceneLoaded += Loaded;
        }

        private static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != "Assets/Scenes/Game Scene.unity" || request == null) return;
            SceneManager.sceneLoaded -= Loaded;
            try
            {
                // Scene loaded runs after Awake, before VNManager.Start reads StartingFile.
                // Change the private Play instance only. Its ScriptableObject is cloned.
                var manager = VNManager.instance;
                if (!Application.isPlaying || !manager || manager.gameObject.scene != scene ||
                    WorkbenchGameRoute.Isolation() != null) throw new InvalidOperationException("试演场景来源不符。");
                var staged = request.Scene ? WorkbenchGameRoute.AttachScene(request) : Verify(request);
                if (!request.Scene)
                {
                    var observed = DialogueSourceEdition.ObserveLegacy(request.key, request.locale, staged.bytes, staged.text);
                    source = new WorkbenchHandoffText(observed, request.ActiveVersion);
                    if (!source.Matches(request.line, request.segment, request.prompt))
                        throw new InvalidDataException("隔离工程实际导入的接手对白与请求不一致。");
                }
                View = new WorkbenchRehearsalView(scene, request);
                using var serialized = new SerializedObject(manager);
                var property = serialized.FindProperty("config");
                if (property?.objectReferenceValue is not VisualNovelSO original ||
                    original.StartingFile != Resources.Load<TextAsset>(WorkbenchGameRoute.Key))
                    throw new InvalidOperationException("入口配置与试演计划不符。");
                config = Object.Instantiate(original);
                config.hideFlags = HideFlags.HideAndDontSave;
                config.StartingFile = staged;
                property.objectReferenceValue = config;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (original.StartingFile == staged) throw new InvalidOperationException("原始配置隔离失败。");
                request = null;
            }
            catch (Exception ex) { WorkbenchGameRoute.Fail(ex.Message); }
        }

        private static Request manual;
        private static Conversation manualOwner;

        internal static void Handoff(Request plan)
        {
            manual = plan;
            manualOwner = DialogueSystem.instance.conversationManager.conversation;
            View.Label(View.Layout?.Fallback == true ? "手动操作 · 本句已回退底部原版" :
                plan.AtArrival ? "第 91 行第 1 段 · 手动接手，移动可能仍在继续" :
                WorkbenchGameRoute.WatchesNext(plan.line, plan.selected)
                ? "第 3 段 · 请确认一次，等候自动推进" : "手动操作");
            EditorApplication.update += Supervise;
        }

        // This lease outlives the input owner. The private key is uncredited and
        // the scene menu remains fenced until the play session is destroyed.
        private static void Supervise()
        {
            if (manual == null || !EditorApplication.isPlaying || !EditorApplication.isPlayingOrWillChangePlaymode) return;
            var game = DialogueSystem.instance;
            var story = game ? game.conversationManager : null;
            var origin = story?.conversation?.Origin;
            if (MenusLocked && origin != null && ReferenceEquals(story.conversation, manualOwner) &&
                MatchesSource(manualOwner) &&
                LocalizationSettings.SelectedLocale?.Identifier.Code == manual.locale && origin.ResourceKey == manual.ActiveKey &&
                origin.Version == manual.ActiveVersion && origin.Locale == manual.locale &&
                origin.Parent == null && origin.Branch == DialogueOrigin.Route.Root &&
                story.conversationProgress <= (manual.AtArrival ? 93 : 90))
            {
                bool automatic = WorkbenchGameRoute.WatchesNext(manual.line, manual.selected);
                var current = story.CurrentSegment;
                bool observing = current.HasValue && (manual.AtArrival ? current.Value.Line == 94 :
                    automatic ? current.Value.Line is 30 or 31 : manual.line == 71 && current.Value.Line == 91);
                bool ready = observing && story.PendingSegment == null && WorkbenchGameRoute.Presented(game, story);
                if (!ready || (current.Value.Origin == origin && origin.SourceLine(story.conversationProgress) == current.Value.Line &&
                    MatchesText(current.Value, story.architect.currentText)))
                {
                    if (manual.AtArrival) WorkbenchExchange.ObserveArrival(manual, game, story);
                    else if (automatic) WorkbenchExchange.ObserveAutomatic(game, story);
                    else WorkbenchExchange.Observe(story, ready && !game.autoReader.isOn);
                    return;
                }
            }
            WorkbenchGameRoute.InvalidateResult();
            WorkbenchExchange.EndObservation(manual, true);
            Debug.Log("已离开核验的开场或试演环境已改变，结束本次试演。");
            EditorApplication.ExitPlaymode();
        }

        internal static void Release()
        {
            EditorApplication.update -= Supervise;
            WorkbenchExchange.EndObservation(manual);
            manual = null;
            manualOwner = null;
            source = null;
            SceneManager.sceneLoaded -= Loaded;
            request = null;
            View?.Dispose();
            View = null;
            WorkbenchGameRoute.ReleaseScene();
            if (config) Object.Destroy(config);
            config = null;
        }

        internal static void Cleanup()
        {
            if (!Occupied || Application.isPlaying) return;
            var plan = JsonUtility.FromJson<Request>(SessionState.GetString(Owner, ""));
            try { WorkbenchTrialStore.Retire(plan.id); }
            finally { SessionState.EraseString(Owner); }
        }
    }
}
