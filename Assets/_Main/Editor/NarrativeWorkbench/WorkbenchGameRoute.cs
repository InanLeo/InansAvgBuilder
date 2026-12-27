using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DIALOGUE;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;

namespace Goldfish.Narrative.Editor
{
    // This is a supervised client of the real Main Menu and DialogueSystem. It
    // neither constructs a Conversation nor writes a cursor, save, variable or read ID.
    [InitializeOnLoad]
    internal static partial class WorkbenchGameRoute
    {
        internal const string Key = "Dialogue Files/Yuri event DEMO";
        internal const string Version = "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B";
        internal const string Manifest = DialogueSegmentMap.TrialMap;
        internal const string Locale = "zh-Hans";
        internal const string ReviewedDependencies = "C58A8139C75BF47E36A912A54374212A39E2F1596FF05DA2C5CF51EAEEE480AF";
        private const string Menu = "Assets/Scenes/Main Menu.unity";
        private const string Token = "Goldfish.Workbench.Rehearsal.";
        private const string Ticket = Token + "Request";
        private static readonly PropertyInfo CanAdvance = typeof(ConversationManager).GetProperty("CanAdvance",
            BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly PropertyInfo Visible = typeof(DialogueSystem).GetProperty("PresentsDialogue",
            BindingFlags.NonPublic | BindingFlags.Instance);

        [Serializable]
        internal sealed class Request
        {
            public string key, locale, sourceVersion, mapVersion, id, importVersion, dependencies, readers;
            public string ActiveKey => importVersion == null || importVersion.Length == 0 ? key : WorkbenchDraftPlay.Resource(id);
            public string ActiveVersion => string.IsNullOrEmpty(importVersion) ? sourceVersion : importVersion;
            public bool Imported => !string.IsNullOrEmpty(importVersion);
            public bool Draft => changes is { Length: > 0 };
            public int[] changes = Array.Empty<int>();
            public int selected, line, segment, revision, editedPart;
            public string arrival, following, prompt, runtime, modules;
            public string layout = "", sceneRequest = "";
            internal bool Scene => !string.IsNullOrEmpty(sceneRequest);
            internal bool AtArrival => line == 91 && selected == 91 && segment == 1;
            public string[] entrySprites;
            public Vector2 moveTarget;
        }

        // Module IDs are local to one receiver. Independently compiled author
        // and rehearsal projects need not produce identical assembly binaries.
        private static string LoadedModules => typeof(DialogueSystem).Module.ModuleVersionId.ToString("N") + "/" +
            typeof(WorkbenchGameRoute).Module.ModuleVersionId.ToString("N");

        private static Request target;
        private static DialogueSegmentMap validated;
        private static int lastFrame, previousLine, previousPart;
        private static bool started, loaded;
        private static WorkbenchInputFence input;
        private static bool waitingRelease;
        internal static bool WaitingRelease => waitingRelease;
        private static Conversation owner;
        private static string lastAdvance;
        private static double deadline;
        internal static bool Busy => SessionState.GetString(Ticket, "") != "";
        internal static string Status => SessionState.GetString(Token + "Status", "");
        internal static bool Reached => SessionState.GetBool(Token + "Reached", false);
        // English keeps the observation lease after returning input, even
        // before the requested second stop. Exit normally to retain evidence.
        internal static bool HandedOff => Reached
#if GOLDFISH_DIRECTOR_ENGLISH
            || (Busy && target?.locale == "en" && handedEnglish)
#endif
            ;
        internal static int Prompts { get; private set; }
        internal static int Reviewed { get; private set; }

        static WorkbenchGameRoute()
        {
            if (!WorkbenchExchange.PairedProject) return;
            EditorApplication.playModeStateChanged += OnMode;
            EditorApplication.update += Tick;
            // A hidden batch process has no interactive focus. Its test injects loss explicitly.
            if (!Application.isBatchMode) EditorApplication.focusChanged += FocusChanged;
        }

        // The accepted prefix has no variable assignment, player-name input, branch
        // or external load. Its source AND reviewed edition are pinned. The only
        // eligible segments are completed, mapped, manual prompts on the root route.
        internal static int Handoff(WorkbenchScript script, int index) =>
            index is 28 or 29 or 72 or 75 or 80 && script?.Beats.Count > index && script.Beats[index].Row.sourceLine == index + 1 &&
            WorkbenchCatalog.Key(script.Draft.SourcePath) == Key && script.Version == Version ? (index < 30 ? 27 : 70) : index;

        internal static bool WatchesNext(int line, int selected) => line == 28 && selected is 29 or 30;

        internal static string MomentHint(int line) => line switch
        {
            29 or 30 => "确认一次后，第 29 行自动推进第 30 行。请等到第 31 行第 2 段再操作。",
            73 => "确认后观察第 73 行侑里三层立绘，预计第 91 行再停。",
            91 => "从主菜单回放至第 91 行第 1 段。角色可能仍在移动。确认一次后，等待第 94 行第 2 段。",
            81 => "确认后观察第 81 行浅子淡入，预计第 91 行再停。",
            71 or 76 => "确认后观察第 76–81 行入场，预计第 91 行再停。",
            _ => "从主菜单逐段回放，停在该行最后一个已核验的手动停顿。"
        };

        internal static string EntryHint(Request plan)
        {
            string handoff = $"第 {plan.line} 行第 {plan.segment} 段接手";
            string entry = plan.line == plan.selected ? $"可请求回放 · {handoff}" :
                $"选中第 {plan.selected} 行 · 须从{handoff}，尚需确认后观察目标。";
            if (plan.editedPart > 0) entry = $"草稿仅改第 {plan.editedPart} 段 · 将核对拼接后的完整正文。\n" + entry;
            return entry + "\n" + MomentHint(plan.selected);
        }

        // Preserve the selected operation through validation and Play Mode. Its
        // preceding prompt is a safe place to release input, never proof of execution.
        internal static string Selection(WorkbenchScript script, int index, bool pending, out Request plan)
        {
            int entry = Handoff(script, index);
            string reason = CheckEntry(script, entry, index, pending, out plan);
            if (reason != null) return reason;
            plan.selected = index + 1;
            if (entry == index)
            {
                try { plan.layout = WorkbenchDialogueLayout.Projection(script, index); }
                catch (Exception ex) { return "本句布局无法核对 · " + ex.Message; }
                return null;
            }
            if (WorkbenchDialogueLayout.At(script.Draft, index + 1) != null)
                return "本句只能从前停观察，无法携带对白布局。请在舞台预演。";
            if (WatchesNext(plan.line, plan.selected))
            {
                if (script.Beats.Count <= 30) return "草稿缺少自动推进后的停顿。";
                var trigger = script.Beats[28];
                var speech = script.Beats[29];
                if (plan.segment != 3 || trigger.Row.Changed || trigger.Arms.Count != 0 ||
                    trigger.Cues.Count != 1 || trigger.Cues[0].Operation != "next" || trigger.Cues[0].Call.Definition == null ||
                    speech.Kind != BeatKind.Speech || speech.Arms.Count != 0 || speech.Cues.Count != 0 ||
                    speech.Parsed.dialoguesData.segments.Count != 1 || script.Beats[30].Row.Changed)
                    return "自动推进的指令、对白或前后停顿与核验版本不一致。";
                return null;
            }
            var beat = script.Beats[index];
            if (beat.Arms.Count > 0 || beat.Kind != BeatKind.Command)
                return "所选演出不在已核验的入场路线上。";
            if (index == 72)
            {
                var cues = beat.Cues.OrderBy(c => c.Layer).ToArray();
                if (cues.Length != 3 || cues.Where((c, i) => !c.Supported || c.Receiver != "Yuri" ||
                    c.Operation != "setsprite" || c.Layer != i).Any()) return "第 73 行立绘图层与核验版本不一致。";
                plan.entrySprites = cues.Select(c => c.Key).ToArray();
            }
            else if (beat.Cues.Count != 1 || !beat.Cues[0].Supported ||
                (index == 75 ? beat.Cues[0].Operation != "move" || beat.Cues[0].Receiver != "Yuri" :
                    beat.Cues[0].Operation != "show" || beat.Cues[0].Receiver != "Asako"))
                return "所选操作与核验版本不一致。";
            return null;
        }

        internal static string Plan(WorkbenchScript script, int index, bool unsaved, out Request plan) =>
            CheckEntry(script, index, index, unsaved, out plan);

        private static string CheckEntry(WorkbenchScript script, int index, int selected, bool unsaved, out Request plan)
        {
            plan = null;
            if (script == null || index < 0 || index >= script.Beats.Count) return "请选择一条已核验的对白。";
            if (unsaved || script.Revision != script.Draft.Revision)
                return "请先处理原稿冲突，或将当前输入应用到草稿。";
            var beat = script.Beats[index];
            if (beat.Kind != BeatKind.Speech) return "请选择对白行，演出轨使用上方时间轴。";
            if (beat.Arms.Count != 0) return "分支需要已核验的选项与变量快照，当前入口不推断分支。";
            string path = script.Draft.SourcePath;
            if (WorkbenchCatalog.Key(path) != Key || WorkbenchCatalog.Locale(path) != Locale ||
                script.Catalog.StartingPath != path) return "常规回放仅接通中文开场。当前没有此语言或章节的独立入口快照，不能按行号跳转。";
            if (script.Draft.SourceProblem != null) return script.Draft.SourceProblem;
            if (script.Version != Version || beat.Row.sourceLine != index + 1)
                return "原稿版本或行来源已经改变，需重新核验回放路线。";
            if (index == 29)
                return "第 29 行会自动推进第 30 行。请从第 28 行第 3 段接手，预计在第 31 行第 2 段再停。";
            if (index >= 71 && index != 90) return "尚无到此处的已核验路线或状态快照。可选中文开场前 71 行的手动停顿或第 91 行。";
            int editable = index == 27 && selected == 29 ? selected : index;
            int editedPart = 0;
            if (script.Draft.Changed && WorkbenchDraftPlay.Check(script, editable, out editedPart) is string problem) return problem;
            if (editedPart != 0 && selected != index) return "分段正文草稿请直接选择改动的对白行试演。";
            int part = beat.Parsed?.dialoguesData?.segments?.Count ?? 0;
            if (part < 1) return "该行没有可确认的对白段。";
            string prompt = WorkbenchHandoffText.Terminal(beat.Parsed.dialoguesData, part);
            if (prompt == null) return "无法核对该停顿的完整静态正文。";
            if (script.Catalog.CheckPrompt(script.Draft, index, part, Manifest) is string missing) return missing;
            plan = new Request { key = Key, locale = Locale, sourceVersion = Version, mapVersion = Manifest,
                selected = index + 1, line = index + 1, segment = part, editedPart = editedPart, prompt = prompt };
            if (index == 90)
            {
                if (!plan.AtArrival || beat.Cues.Count != 0 || script.Beats.Count < 94 ||
                    script.Beats[93].Parsed?.dialoguesData?.segments?.Count != 2 ||
                    script.Beats[93].Row.Changed || script.Beats[93].Row.sourceLine != 94)
                    return "入场对白或后续停顿已改变，请核对第 91–94 行。";
                plan.arrival = prompt;
                plan.following = WorkbenchHandoffText.Terminal(script.Beats[93].Parsed.dialoguesData, 2);
                if (string.IsNullOrWhiteSpace(plan.arrival) || string.IsNullOrWhiteSpace(plan.following))
                    return "无法核对入场前后的完整显示文本。";
            }
            return null;
        }

        internal static string Isolation()
        {
            string root = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath)).Replace('\\', '/');
            if (Application.companyName != "GoldfishWorkbenchIsolation" || Application.productName != "WorkbenchPlayEE84C42" ||
                !root.EndsWith("/Logs/WorkbenchChecks/RehearsalRuntime", StringComparison.Ordinal) ||
                File.Exists(root + "/.git") || Directory.Exists(root + "/.git") ||
                !Application.persistentDataPath.Replace('\\', '/').EndsWith("/GoldfishWorkbenchIsolation/WorkbenchPlayEE84C42", StringComparison.Ordinal) ||
                Path.GetFullPath(FilePaths.runtimePath).TrimEnd('/', '\\').Replace('\\', '/') != root + "/Assets/Appdata" ||
                FilePaths.root != root + "/Assets/gameData/")
                return "需要独立的试演工程、公司名与存档目录。此工程只允许时间轴预演。";
            foreach (var path in new[] { root, Application.dataPath, FilePaths.runtimePath, FilePaths.root, Application.persistentDataPath })
                if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    return "试演目录存在链接，无法确认隔离。";
            if (Directory.Exists(FilePaths.runtimePath) && Directory.EnumerateFileSystemEntries(FilePaths.runtimePath).Any())
                return "试演目录已有玩家数据，拒绝在此回放。";
            return null;
        }

        internal static string Validate(Request request, out DialogueSegmentMap map)
        {
            map = null;
            if (request == null || request.key != Key || request.locale != Locale || request.sourceVersion != Version ||
                request.mapVersion != Manifest || request.line < 1 || (request.line > 71 && !request.AtArrival) || request.segment < 1)
                return "回放请求与核验的入口、语言或版本不一致。";
            if (CanAdvance == null || Visible == null) return "当前运行时未提供可核对的输入与显示状态。";
            var source = Resources.Load<TextAsset>(Key);
            var manifest = Resources.Load<TextAsset>(DialogueSegmentMap.Resource);
            if (!source || !manifest || DialogueSegmentMap.Version(source) != Version ||
                DialogueSegmentMap.Version(manifest) != Manifest ||
                !File.ReadAllBytes(AssetDatabase.GetAssetPath(source)).SequenceEqual(source.bytes) ||
                !File.ReadAllBytes(AssetDatabase.GetAssetPath(manifest)).SequenceEqual(manifest.bytes) ||
                !DialogueSegmentMap.TryCreate(manifest.text, Resources.Load<TextAsset>, out map, out _))
                return "剧本或片段映射已变化，不能继续旧路线。";
            var draft = WorkbenchDraft.Open(AssetDatabase.GetAssetPath(source));
            try
            {
                var script = new WorkbenchScript(draft, new WorkbenchCatalog());
                WorkbenchDialogueLayout.Receive(draft, request.layout);
                string error = Selection(script, request.selected - 1, false, out var fresh);
                if (error == null && (fresh.layout ?? "") != (request.layout ?? "")) return "布局与接手对白不匹配。";
                if (error != null) return error;
                if (fresh.line != request.line || !(fresh.entrySprites ?? Array.Empty<string>()).SequenceEqual(
                    request.entrySprites ?? Array.Empty<string>())) return "所选演出或接手位置已经改变。";
                var baseline = new WorkbenchRouteEvidence(script);
                if (request.AtArrival)
                {
                    var binding = script.Catalog.SingleUnit(draft, 90);
                    if (binding.route != "root" || string.IsNullOrEmpty(binding.unit) ||
                        request.following != fresh.following || (request.Imported && !request.Draft && request.arrival != fresh.arrival))
                        return "第 91 行的原稿片段、分支或显示内容与核验结果不符。";
                }
                if (WorkbenchOpeningReview.CheckPlayback(baseline) is string mismatch) return mismatch;
                if (!string.IsNullOrEmpty(request.dependencies) && !request.Draft &&
                    request.dependencies != (request.AtArrival ? WorkbenchImportedEdition.TrialVersion(script, 91) : baseline.Version))
                    return "当前开场已核验，但本次请求的演出版本已过期，请重新发送。";
                if (request.Imported)
                {
                    if (request.runtime != WorkbenchExchange.Revision() || request.modules != LoadedModules)
                        return "回放期间执行代码、包、目标平台或已加载的程序集已变化。";
                    if (!request.Draft && request.prompt != fresh.prompt) return "原稿接手正文与请求不符。";
                    WorkbenchDraftPlay.Verify(request);
                }
                else if (!string.IsNullOrEmpty(request.id) || request.Draft) return "隔离资源缺失。";
                return fresh.segment != request.segment ? "目标不是该行已核验的手动停顿。" : null;
            }
            finally { UnityEngine.Object.DestroyImmediate(draft); }
        }

        internal static void InvalidateResult()
        {
            SessionState.SetBool(Token + "Reached", false);
            SessionState.EraseString(Token + "Result");
            Report("接手后正文、来源或试演环境已变化，本次结果无效。");
        }

        internal static bool HasResult => !string.IsNullOrEmpty(SessionState.GetString(Token + "Result", ""));

        internal static string ReviewResult(WorkbenchScript script, int selection, bool pending)
        {
            if (!HasResult || Busy || EditorApplication.isPlayingOrWillChangePlaymode) return "没有已完成的试演。";
            var last = JsonUtility.FromJson<Request>(SessionState.GetString(Token + "Result", ""));
            if (script == null || pending || last.revision != script.Draft.Revision ||
                !script.Draft.Current || script.Revision != script.Draft.Revision ||
                last.selected != selection + 1 || Handoff(script, selection) != last.line - 1 ||
                Selection(script, selection, false, out var plan) != null ||
                plan.layout != last.layout || plan.segment != last.segment || plan.prompt != last.prompt || plan.editedPart != last.editedPart ||
                last.modules != LoadedModules ||
                last.runtime != WorkbenchExchange.Revision() ||
                Validate(plan, out _) != null ||
                last.dependencies != WorkbenchImportedEdition.TrialVersion(script, last.selected))
                return "试演结果已过期，请核对当前改动后重试。";
            using var candidate = new WorkbenchPair.Asset(script.Draft.Encode());
            if (last.readers != WorkbenchImportedEdition.PlaybackVersion(candidate.Value))
                return "整版剧本、映射或导入文本已变更，请重新试演。";
            if (DialogueSegmentMap.Version(candidate.Value) != last.ActiveVersion)
                return "试演结果与当前草稿版本不符。";
            return null;
        }

        internal static void Start(WorkbenchScript script, int index, bool pending, string transfer = null,
            string expectedReaders = null, string expectedRuntime = null)
        {
            if (Busy || WorkbenchDraftPlay.Occupied || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("已有试演请求正在处理。");
            string reason = Selection(script, index, pending, out var plan);
            if (reason != null) throw new InvalidOperationException(reason);
            if (!script.Draft.Current) throw new InvalidOperationException("原稿已在外部改变，请重新载入。");
            reason = Isolation() ?? Validate(plan, out _);
            if (reason != null) throw new InvalidOperationException(reason);
            var menu = CheckMenu();
            plan.dependencies = WorkbenchImportedEdition.TrialVersion(script, plan.selected);
            plan.runtime = WorkbenchExchange.Revision();
            plan.modules = LoadedModules;
            if (expectedRuntime != null && plan.runtime != expectedRuntime)
                throw new InvalidOperationException("确认后执行版本已变化，请重新请求试演。");
            plan.id = transfer ?? Guid.NewGuid().ToString("N");
            plan.readers = expectedReaders;
            if (plan.line == 71) plan.moveTarget = script.Beats[75].Cues.Single().Position;
            // The legacy player has no progress scope. A byte-identical copy also
            // needs a separate key or the first manual click will credit the original.
            WorkbenchDraftPlay.Import(plan, script.Draft);
            Launch(plan, menu);
        }

        private static SceneAsset CheckMenu()
        {
            if (EditorSettings.enterPlayModeOptionsEnabled && EditorSettings.enterPlayModeOptions != EnterPlayModeOptions.None)
                throw new InvalidOperationException("此路线要求进入运行模式时重新载入场景和脚本域。");
            if (Busy || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || EditorApplication.isPaused || EditorSceneManager.playModeStartScene)
                throw new InvalidOperationException("编辑器忙碌、已暂停或已有起始场景设置。");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("当前场景尚未保存，不能进入试演。");
            var menu = AssetDatabase.LoadAssetAtPath<SceneAsset>(Menu);
            if (!menu) throw new InvalidOperationException("缺少主菜单场景。");
            return menu;
        }

        private static void Launch(Request plan, SceneAsset menu)
        {
            SessionState.SetBool(Token + "Reached", false);
            SessionState.EraseString(Token + "Result");
            SessionState.SetString(Token + "Lease", plan.id);
            SessionState.SetString(Ticket, JsonUtility.ToJson(plan));
            Report($"正在进入试演 · 第 {plan.line} 行，第 {plan.segment} 段");
            try
            {
                EditorSceneManager.playModeStartScene = menu;
                EditorApplication.EnterPlaymode();
            }
            catch { Clear(); WorkbenchDraftPlay.Cleanup(); throw; }
        }

        private static void OnMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode) WorkbenchDraftPlay.Release();
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                WorkbenchDraftPlay.Cleanup();
                WorkbenchExchange.Finish();
            }
            if (!Busy)
            {
                if (change == PlayModeStateChange.ExitingEditMode)
                {
                    SessionState.SetBool(Token + "Reached", false);
                    SessionState.EraseString(Token + "Status");
                }
                return;
            }
            if (change is PlayModeStateChange.ExitingPlayMode or PlayModeStateChange.EnteredEditMode)
            {
#if GOLDFISH_DIRECTOR_ENGLISH
                if (target?.locale == "en" && handedEnglish)
                    Report("英文试演已结束，请在创作端核对本次回执。");
                else
#endif
                    Report(target?.Scene == true && HandedOff ? "场景选段已结束。" : "已取消游戏试演。");
                Clear();
            }
            else if (change == PlayModeStateChange.EnteredPlayMode)
            {
                target = JsonUtility.FromJson<Request>(SessionState.GetString(Ticket, ""));
                try
                {
                    if (target == null || !Consume(target.id)) { Fail("过期或重复的试演请求。"); return; }
#if GOLDFISH_DIRECTOR_ENGLISH
                    if (target.locale == "en") EnterEnglish();
                    else
#endif
                    if (target.Scene) EnterScene();
                    else
                    {
                        string reason = Isolation() ?? Validate(target, out validated);
                        if (reason != null) { Fail(reason); return; }
                        WorkbenchDraftPlay.Bind(target);
                    }
                    started = loaded = false;
                    input = null;
                    waitingRelease = false;
                    owner = null;
                    lastAdvance = "";
                    lastFrame = -1;
                    Prompts = Reviewed = previousLine = previousPart = 0;
                    deadline = EditorApplication.timeSinceStartup + 150;
                }
                catch (Exception ex) { Fail(ex.Message); }
            }
        }

        internal static bool Consume(string id)
        {
            if (string.IsNullOrEmpty(id) || SessionState.GetString(Token + "Lease", "") != id) return false;
            SessionState.EraseString(Token + "Lease");
            return true;
        }

        internal static void FocusChanged(bool focused)
        {
#if GOLDFISH_DIRECTOR_ENGLISH
            if (target?.locale == "en" && handedEnglish) return;
#endif
            if (target?.Scene == true && HandedOff) return;
            if (!focused && Busy && target != null) Fail("编辑器失去焦点，已停止自动推进。");
        }

        private static void Tick()
        {
            if (target == null || !EditorApplication.isPlaying || EditorApplication.isPaused) return;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) { Fail("等待游戏响应超时。"); return; }
                if (Time.frameCount < 10 || Time.frameCount == lastFrame) return;
                lastFrame = Time.frameCount;
#if GOLDFISH_DIRECTOR_ENGLISH
                if (target.locale == "en") { TickEnglish(); return; }
#endif
                if (!started)
                {
                    if (SceneManager.GetActiveScene().path != Menu) { Fail("没有从核验的主菜单启动。"); return; }
                    if (!MainMenu.instance || !LocalizationSettings.InitializationOperation.IsDone) return;
                    var locale = LocalizationSettings.AvailableLocales.Locales.SingleOrDefault(x => x.Identifier.Code == Locale);
                    if (locale == null) { Fail("找不到简体中文语言包。"); return; }
                    LocalizationSettings.SelectedLocale = locale;
                    started = true;
                    MainMenu.instance.ClickStartNewGame();
                    return;
                }
                var game = DialogueSystem.instance;
                var story = game ? game.conversationManager : null;
                if (target.Scene) { ObserveScene(game, story); return; }
                if (story?.conversation == null)
                {
                    if (loaded) Fail("抵达目标前会话已结束。");
                    return;
                }
                var origin = story.conversation.Origin;
                owner ??= story.conversation;
                if (owner != story.conversation || origin == null || origin.ResourceKey != target.ActiveKey ||
                    origin.Version != target.ActiveVersion ||
                    origin.Locale != target.locale || origin.Parent != null || origin.Branch != DialogueOrigin.Route.Root ||
                    story.isOnLogicalLine || LocalizationSettings.SelectedLocale.Identifier.Code != Locale)
                { Fail($"第 {story.conversationProgress + 1} 行的入口、语言、变量或分支不符合核验路线。"); return; }
                if (!WorkbenchDraftPlay.MatchesSource(owner))
                { Fail("实际会话正文与隔离导入版本不符，已停止回放。"); return; }
                if (!WorkbenchDraftPlay.MenusLocked)
                { Fail("草稿试演的存档隔离已失效。"); return; }
                loaded = true;
                input ??= new WorkbenchInputFence();
                if (!input.Owned) { Fail("确认输入已被其他界面接管。"); return; }
                if (input.Held)
                {
                    if (story.CurrentSegment?.Line == target.line && story.CurrentSegment?.Segment == target.segment)
                    {
                        if (!waitingRelease) Report("请松开确认键，等待核对接手正文。");
                        WorkbenchDraftPlay.View?.Label("请松开确认键");
                        waitingRelease = true;
                    }
                    else Fail("检测到按住的确认键，请松开后重试。");
                    return;
                }
                if (waitingRelease) { waitingRelease = false; return; }
                if (game.autoReader.isOn)
                {
                    // The authored next() at physical line 29 owns line 30. Its
                    // QuickAutoRead issues one system prompt, then releases the reader.
                    // Never compete for input, skip this interval or turn Auto off.
                    if (previousLine == 28 && target.line > 30 && story.conversationProgress is 28 or 29) return;
                    Fail($"第 {story.conversationProgress + 1} 行出现计划之外的自动推进。");
                    return;
                }
                if (story.architect.isBuilding || !(bool)CanAdvance.GetValue(story)) return;
                if (story.CurrentSegment is not DialogueSegmentSource segment || segment.Origin != origin ||
                    origin.SourceLine(story.conversationProgress) != segment.Line ||
                    segment.Line < previousLine || segment.Line > target.line ||
                    (segment.Line == target.line && segment.Segment > target.segment))
                { Fail("运行时的片段顺序或来源不符合预期。"); return; }
                if (segment.Line == previousLine && segment.Segment == previousPart) return;
                if (previousLine == 0 && (segment.Line != 3 || segment.Segment != 1))
                { Fail("主菜单没有进入预期的第一段对白。"); return; }
                if (!(bool)Visible.GetValue(game) || story.architect.currentText != story.architect.fulltargetText ||
                    !story.architect.tmpro.isActiveAndEnabled) return;
                if (story.PendingSegment != null ||
                    !WorkbenchDraftPlay.NextPrompt(previousLine, previousPart, segment, story.architect.currentText))
                { Fail($"第 {segment.Line} 行第 {segment.Segment} 段的正文或前一停顿不符合核验路线。"); return; }
                if (target.AtArrival && segment.Line == 91 &&
                    (previousLine != 71 || story.architect.currentText != target.arrival))
                { Fail("入场前的停顿或第 91 行实际显示的对白不符。"); return; }
                if (segment.Line == target.line && segment.Segment == target.segment && !string.IsNullOrEmpty(target.layout))
                {
                    var layout = WorkbenchDraftPlay.View?.Layout;
                    if (layout == null) { Fail("本句布局未载入。"); return; }
                    if (!layout.Ready && !layout.Fallback) return;
                    Debug.Log($"DIRECTOR_LAYOUT line={segment.Line} presented={layout.Ready} bottom={layout.Fallback} draws={layout.Draws}");
                }
                previousLine = segment.Line;
                previousPart = segment.Segment;
                var units = validated.Resolve(story.conversation, segment);
                if (units != null) ++Reviewed;
                if (segment.Line == target.line && segment.Segment == target.segment)
                {
                    if (units != null || !Presented(game, story) || story.architect.currentText != target.prompt)
                    { Fail("接手正文、片段或可见字符与当前试演版本不符。"); return; }
                    string reason = Validate(target, out var fresh);
                    if (reason != null || fresh.Resolve(story.conversation, segment) != null)
                    { Fail(reason ?? "片段绑定已改变。"); return; }
                    string label = (target.Draft ? "隔离草稿 " : "原稿隔离副本 ") + target.importVersion.Substring(0, 12) + " · 无已读标识";
                    string observation = target.selected != target.line ? $"所选第 {target.selected} 行尚未观察。" : "";
                    Report($"{label} · 已到达第 {segment.Line} 行，第 {segment.Segment} 段。{observation}请在游戏视图中继续。");
                    string bindings = target.Draft ? "draft-unmapped" : "saved-copy-unmapped";
                    Debug.Log($"WORKBENCH_ROUTE reached {segment.Line}.{segment.Segment} units={bindings} prompts={Prompts} verified={Reviewed}");
                    WorkbenchExchange.Handoff(target, segment);
                    WorkbenchDraftPlay.Handoff(target);
                    SessionState.SetString(Token + "Result", JsonUtility.ToJson(target));
                    SessionState.SetBool(Token + "Reached", true);
                    Clear();
                    if (!Application.isBatchMode && EditorApplication.isFocused) GameView(true);
                    return;
                }
                string mode = (target.Draft ? "隔离草稿 " : "原稿隔离副本 ") + target.importVersion.Substring(0, 12);
                Report($"{mode}  ·  主菜单回放中  ·  第 {segment.Line} 行 → 第 {target.line} 行");
                string stamp = $"{target.id}/{segment.Line}/{segment.Segment}";
                if (lastAdvance == stamp || DialogueSystem.instance != game || owner != story.conversation ||
                    !ReferenceEquals(story.CurrentSegment?.Origin, origin) ||
                    !Equals(story.CurrentSegment, segment) || !(bool)CanAdvance.GetValue(story) || !input.Owned || input.Held)
                { Fail("输入所有权或当前段落已变化。"); return; }
                lastAdvance = stamp;
                ++Prompts;
                // The existing system prompt has no player/read attribution.
                game.OnSystemPrompt_next();
            }
            catch (Exception ex) { Fail(ex.GetBaseException().Message); }
        }

        internal static bool Presented(DialogueSystem game, ConversationManager story) =>
            !story.architect.isBuilding && (bool)CanAdvance.GetValue(story) && (bool)Visible.GetValue(game) &&
            story.architect.currentText == story.architect.fulltargetText && story.architect.tmpro.isActiveAndEnabled &&
            WorkbenchHandoffText.Complete(story.architect.tmpro.textInfo.characterCount,
                story.architect.tmpro.maxVisibleCharacters);

        internal static Type GameViewType => typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");

        internal static EditorWindow GameView(bool focus)
        {
            var type = GameViewType;
            if (type == null) return null;
            return EditorWindow.GetWindow(type, false, null, focus && !Application.isBatchMode);
        }

        internal static string CurrentRequest => Busy ? JsonUtility.FromJson<Request>(SessionState.GetString(Ticket, "")).id : "";

        internal static void Cancel() => Cancel(CurrentRequest);

        internal static void Cancel(string id)
        {
            if (!string.IsNullOrEmpty(id) && id == CurrentRequest) Fail("已停止路线回放。");
        }

        internal static void Fail(string reason)
        {
            if (!Busy) return;
#if GOLDFISH_DIRECTOR_ENGLISH
            if (target?.locale == "en")
            {
                WorkbenchExchange.InvalidateEnglish();
                SessionState.SetBool(Token + "Reached", false);
            }
#endif
            if (target?.Scene == true) WorkbenchExchange.InvalidateScene();
            Report("试演已停止 · " + reason);
            Clear();
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            else { WorkbenchDraftPlay.Cleanup(); WorkbenchExchange.Finish(); }
        }

        private static void Report(string message)
        {
            SessionState.SetString(Token + "Status", message);
            foreach (var window in Resources.FindObjectsOfTypeAll<NarrativeWorkbenchWindow>()) window.Repaint();
        }

        private static void Clear()
        {
            target = null;
            owner = null;
            input?.Dispose();
            input = null;
            waitingRelease = false;
            validated = null;
            SessionState.EraseString(Token + "Lease");
            SessionState.EraseString(Ticket);
            if (AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == Menu)
                EditorSceneManager.playModeStartScene = null;
        }
    }
}
