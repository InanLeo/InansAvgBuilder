using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Explicit, local, one-use handoff between a Workbench and its preprovisioned
    // rehearsal Editor. A request is data only. It cannot choose a path or method.
    internal static partial class WorkbenchExchange
    {
        private const string Running = "Goldfish.Workbench.External.Active";
        private const string Evidence = "Goldfish.Workbench.External.Evidence";
        private const string Inbox = "Library/GoldfishWorkbench/Requests";
        private const string Target = "Logs/WorkbenchChecks/RehearsalRuntime";
        private const string RuntimeProduct = "WorkbenchPlayEE84C42";
        private static readonly UTF8Encoding Utf8 = new(false, true);

        [Serializable]
        internal sealed class Edit
        {
            public int line;
            public string text;
        }

        [Serializable]
        internal sealed class Ticket
        {
            public string id, source, sourceVersion, manifest, locale, candidate, runtime, dependencies, readers;
            public string layout = "", scene = "";
            internal bool Scene => source == WorkbenchSceneClip.Key || !string.IsNullOrEmpty(scene);
#if GOLDFISH_DIRECTOR_ENGLISH
            public string release, snapshot, master, draftId;
#if GOLDFISH_DIRECTOR_CHAPTER
            public string[] fields;
            public string admission;
            public int originalLine;
            internal bool ChapterSelection => fields?.Length > 0 || !string.IsNullOrEmpty(admission);
            internal bool Continuous => ChapterSelection && source == WorkbenchChapterFields.LaterEnglish;
#endif
            internal bool English => locale == "en";
#endif
            public Edit[] edits;
            public long issued;
            public int selected, handoff, part, revision, editedPart;
            internal bool IsDraft => edits.Length > 0;
            internal string Label => (IsDraft ? "隔离草稿  " : "原稿隔离副本  ") + candidate.Substring(0, 12) +
                $"   ·   选中第 {selected} 行  →  第 {handoff} 行第 {part} 段接手";
            internal string Summary =>
                Scene ? JsonUtility.FromJson<WorkbenchSceneClip>(scene).Summary + "\n请求 " + id + " · 仅独立工程" :
#if GOLDFISH_DIRECTOR_ENGLISH
                English ? EnglishSummary(this) :
#endif
                $"{source}   ·   {locale}\n{Label}\n" +
                (string.IsNullOrEmpty(layout) ? "" : "含接手本句的中文布局 · 不含英文微调，溢出回退底部。\n") +
                (editedPart > 0 ? $"第 {editedPart} 段正文已改 · 核对完整对白后在第 {part} 段接手。\n" : "") +
                (handoff is 71 or 91 || WorkbenchGameRoute.WatchesNext(handoff, selected) ? WorkbenchGameRoute.MomentHint(selected) + "\n" : "") +
                $"原稿 {sourceVersion.Substring(0, 12)}    映射 {manifest.Substring(0, 12)}\n" +
                $"演出依赖 {dependencies.Substring(0, 12)}    执行源码 {runtime.Substring(0, 12)}\n" +
                (readers?.Length == 64 ? $"游戏沿用 Unity 导入文本 · 整版读取 {readers.Substring(0, 12)}\n" : "旧请求缺少整版读取凭据，请重新发送。\n") +
                (IsDraft ? string.Join("\n", edits.Select(e => $"第 {e.line} 行   {e.text}")) : "沿用原稿全部字节") +
                $"\n请求 {id}  ·  20 分钟内有效";
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal static string Hash(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        internal static string Fingerprint(Ticket item) => Hash(Utf8.GetBytes(JsonUtility.ToJson(item)));

        internal const string SceneComponent = "Assets/_Testing/Scripts/TestDialogueFile.cs";
        internal const string LegacySceneComponent = "Assets/_Testing/Scripts/Editor/TestDialogueFile.cs";
        internal const string SceneComponentGuid = "0aea959294e74e444b7d5b2b8c7e1c16";

        internal static string Revision() => CurrentRevision(false);
        internal static string GameRevision() => CurrentRevision(true);

        private static string CurrentRevision(bool gameOnly)
        {
            Require(!EditorApplication.isUpdating && !EditorApplication.isCompiling && !EditorUtility.scriptCompilationFailed,
                "请等待导入与脚本编译完成。");
            string path = AssetDatabase.GUIDToAssetPath(SceneComponentGuid);
            Require(path is SceneComponent or LegacySceneComponent, "游戏场景引用的对白组件缺失或已移动，请重新核验。");
            return ExecutionRevision(Application.unityVersion + "|" + EditorUserBuildSettings.activeBuildTarget,
                AssetDatabase.GetAllAssetPaths(), File.ReadAllBytes, gameOnly);
        }

        // Method-only changes to a referenced MonoBehaviour need not change the
        // scene dependency hash. Bind the same game source roots as the compiler
        // probe, Director, packages and the disabled Game Scene component. Its
        // stable GUID survived moving between the Editor and game assemblies.
        internal static string ExecutionRevision(string environment, IEnumerable<string> paths, Func<string, byte[]> read,
            bool gameOnly = false)
        {
            // Bind every non-plugin game source, including scripts outside the
            // original three directories. Keep editor tooling out of the Core
            // review, but always bind Director itself to an exchanged ticket.
            var files = paths.Where(p => p.EndsWith(".cs", StringComparison.Ordinal) &&
                p.StartsWith("Assets/", StringComparison.Ordinal) && !p.StartsWith("Assets/Plugins/", StringComparison.Ordinal) &&
                (p == LegacySceneComponent || !p.Contains("/Editor/") ||
                 !gameOnly && p.StartsWith("Assets/_Main/Editor/NarrativeWorkbench/", StringComparison.Ordinal)))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
            Require(files.Contains("Assets/Localization/LocalSelector.cs") &&
                files.Contains("Assets/Localization/LocalizationConfigButtons.cs") &&
                files.Contains("Assets/_Main/Scripts/Core/Dialogue/Managers/ConversationManager.cs") &&
                (gameOnly || files.Contains("Assets/_Main/Editor/NarrativeWorkbench/WorkbenchExchange.cs")),
                "未找到可核对的演出源码。");
            var scene = files.Where(p => p is SceneComponent or LegacySceneComponent).ToArray();
            Require(scene.Length == 1, "游戏场景的对白组件缺失或存在多个版本，不能试演。");
            var lines = new StringBuilder(environment);
            foreach (var path in files.Append(scene[0] + ".meta").Append("Packages/manifest.json").Append("Packages/packages-lock.json"))
                lines.Append('\n').Append(path).Append('|').Append(Hash(read(path)));
            return Hash(Utf8.GetBytes(lines.ToString()));
        }

        private static void Plain(string path)
        {
            Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "无法通过链接传递试演请求。");
        }

        // Distribution roles only. Isolation(), Root() and the full request
        // checks remain mandatory even for the two reviewed private projects.
        internal const string LocalOnly = "本工程仅开放舞台预演与本地草稿。游戏试演需要已核验的独立创作与接收工程。正式写入未开放。";
        internal static bool PairedProject => Application.companyName == "GoldfishWorkbenchIsolation" &&
            (Application.productName is "DirectorAuthor717935C" or "WorkbenchChecksB92C" || IsReceiver);

        internal static bool IsReceiver => Application.companyName == "GoldfishWorkbenchIsolation" &&
            Application.productName == RuntimeProduct &&
            Application.dataPath.Replace('\\', '/').EndsWith("/" + Target + "/Assets", StringComparison.Ordinal);

        // No registry of arbitrary project destinations. The two layouts below are
        // the author's child rehearsal copy and its sibling in the isolated test pair.
        private static string Root(bool receiving)
        {
            Require(PairedProject, LocalOnly);
            Require(IsReceiver == receiving, "请求方向与当前工程不符。");
            string editor = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath)).Replace('\\', '/');
            string baseDir = editor;
            if (receiving) baseDir = editor.Substring(0, editor.Length - Target.Length - 1);
            else if (Application.productName == "WorkbenchChecksB92C" && Application.companyName == "GoldfishWorkbenchIsolation" &&
                editor.EndsWith("/Logs/WorkbenchChecks/Source", StringComparison.Ordinal))
                baseDir = editor.Substring(0, editor.Length - "/Logs/WorkbenchChecks/Source".Length);
            string root = baseDir + "/" + Target;
            Require(!Directory.Exists(root + "/.git") && !File.Exists(root + "/.git") &&
                Directory.Exists(root + "/Library") && File.Exists(root + "/ProjectSettings/ProjectSettings.asset"),
                "缺少已初始化的独立试演工程。请先在本地准备同版试演副本。");
            foreach (string path in new[] { baseDir, baseDir + "/Logs", baseDir + "/Logs/WorkbenchChecks", root,
                root + "/Library", root + "/Assets", root + "/ProjectSettings", root + "/ProjectSettings/ProjectSettings.asset" })
                Plain(path);
            var settings = File.ReadAllLines(root + "/ProjectSettings/ProjectSettings.asset");
            Require(settings.Contains("  companyName: GoldfishWorkbenchIsolation") && settings.Contains("  productName: " + RuntimeProduct),
                "试演工程标识不符，未发送任何请求。");
            return root;
        }

        private static string DirectoryName(bool receiving, bool create = false)
        {
            string root = Root(receiving);
            string path = root;
            foreach (string part in Inbox.Split('/'))
            {
                path += "/" + part;
                if (!Directory.Exists(path))
                {
                    if (!create) return null;
                    Directory.CreateDirectory(path);
                }
                Plain(path);
            }
            return path;
        }

        private static string FileName(string folder, string id, string suffix)
        {
            Require(folder != null && Guid.TryParseExact(id, "N", out var guid) && guid.ToString("N") == id,
                "试演请求已失效。");
            return folder + "/" + id + "." + suffix;
        }

        private static void Write(string path, object item)
        {
            byte[] bytes = Utf8.GetBytes(JsonUtility.ToJson(item));
            Require(bytes.Length < 32768, "本次改动超出试演请求长度限制。");
            string staging = path + "." + Guid.NewGuid().ToString("N") + ".pending";
            using (var file = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            File.Move(staging, path);
        }

        private static T Read<T>(string path) where T : class
        {
            Plain(path);
            Require(new FileInfo(path).Length < 32768, "试演记录长度异常。");
            var json = File.ReadAllText(path, Utf8);
            var parsed = JsonUtility.FromJson<T>(json);
            Require(parsed != null && json == JsonUtility.ToJson(parsed), "试演记录格式无效。");
            return parsed;
        }

        internal static bool InTime(Ticket ticket)
        {
            long elapsed = DateTime.UtcNow.Ticks - ticket.issued;
            return ticket.issued > 0 && elapsed >= 0 && elapsed < TimeSpan.FromMinutes(20).Ticks;
        }

        private static void Fresh(Ticket ticket) =>
            Require(InTime(ticket), "试演请求过期，请回到创作工程重新发送。");

        internal static Ticket Prepare(WorkbenchScript script, int selection, bool pending)
        {
            Require(!pending && script != null && script.Draft.Current && script.Revision == script.Draft.Revision,
                "请先应用属性输入或核对原稿冲突。");
            string problem = WorkbenchGameRoute.Selection(script, selection, false, out var plan);
            Require(problem == null, problem);
            problem = WorkbenchGameRoute.Validate(plan, out _);
            Require(problem == null, problem);
            using var proposed = new WorkbenchPair.Asset(script.Draft.Encode());
            return new Ticket
            {
                id = Guid.NewGuid().ToString("N"), issued = DateTime.UtcNow.Ticks,
                source = plan.key, locale = plan.locale, layout = plan.layout, sourceVersion = plan.sourceVersion, manifest = plan.mapVersion,
                candidate = DialogueSegmentMap.Version(proposed.Value), selected = selection + 1, handoff = plan.line,
                part = plan.segment, editedPart = plan.editedPart, revision = script.Draft.Revision, runtime = Revision(),
                readers = WorkbenchImportedEdition.PlaybackVersion(proposed.Value),
                dependencies = WorkbenchImportedEdition.TrialVersion(script, plan.selected),
                edits = script.Beats.Where(b => b.Row.Changed).Select(b => new Edit { line = b.Index + 1, text = b.Text }).ToArray()
            };
        }

        private static void Match(Ticket ticket, WorkbenchScript script, int selection, bool pending, bool receiver)
        {
            Fresh(ticket);
            var actual = Prepare(script, selection, pending);
            actual.id = ticket.id;
            actual.issued = ticket.issued;
            // The receiving copy has no authoring Undo history. Every source byte,
            // changed row and effective dependency must still match the sender.
            if (receiver) actual.revision = ticket.revision;
            Require(ticket.runtime == actual.runtime, "两端执行源码或 Unity 版本不一致。");
            Require(ticket.readers == actual.readers, "试演读取版本不一致。请核对九份剧本、映射与 Unity 导入结果后重新发送。");
            Require(ticket.dependencies == actual.dependencies, "演出资源或参数已变化，请重新核对试演。");
            Require(Fingerprint(actual) == Fingerprint(ticket), "选中位置、草稿或版本已改变，本次试演记录已过期。");
        }

        private const string Outbox = "Library/GoldfishWorkbench/Outbox";
        private const string Current = Outbox + "/current.json";

        // Persist the authoring receipt before making the peer request visible.
        // Neither a closed window nor a new Editor process loses withdrawal rights.
        internal static Ticket Tracked()
        {
            if (!PairedProject || IsReceiver || !File.Exists(Current)) return null;
            Plain("Library");
            Plain("Library/GoldfishWorkbench");
            Plain(Outbox);
            var ticket = Read<Ticket>(Current);
            FileName(Outbox, ticket.id, "closed");
            Require(ticket.edits != null && ticket.edits.Length <= 2 && (ticket.source == WorkbenchGameRoute.Key || ticket.source == WorkbenchSceneClip.Key
#if GOLDFISH_DIRECTOR_ENGLISH
                || ticket.English && (ticket.source == WorkbenchYuriExcerpt.English
#if GOLDFISH_DIRECTOR_CHAPTER
                    || ticket.Continuous
#endif
                ) && ticket.release?.Length == 64 && ticket.snapshot?.Length == 64
#endif
                ) &&
                ticket.sourceVersion?.Length == 64 && ticket.manifest?.Length == 64 && ticket.candidate?.Length == 64 &&
                ticket.runtime?.Length == 64 && ticket.dependencies?.Length == 64, "本地试演登记不完整，请检查试演缓存。");
            return ticket;
        }

        private static void Own(Ticket ticket)
        {
            var current = Tracked();
            Require(current != null && Fingerprint(current) == Fingerprint(ticket), "请求已结束或被后续试演替代。");
        }

        internal enum Transfer { Missing, Waiting, Accepted, Returned, Expired }

        // A hint for the controls only. Withdraw, EndTracking and ReadResult
        // still check ownership and actual files at the instant of each action.
        internal static Transfer Progress(Ticket ticket)
        {
            if (!InTime(ticket)) return Transfer.Expired;
            string folder = DirectoryName(false);
            if (folder == null) return Transfer.Missing;
            if (File.Exists(FileName(folder, ticket.id, "result"))) return Transfer.Returned;
            if (File.Exists(FileName(folder, ticket.id, "accepted"))) return Transfer.Accepted;
            if (File.Exists(FileName(folder, ticket.id, "request"))) return Transfer.Waiting;
            return Transfer.Missing;
        }

        internal static void EndTracking(Ticket ticket)
        {
            Own(ticket);
            if (DateTime.UtcNow.Ticks - ticket.issued < TimeSpan.FromMinutes(20).Ticks)
            {
                string folder = DirectoryName(false);
                Require(!File.Exists(FileName(folder, ticket.id, "request")), "请求还在等待接收。请使用「撤回待接收请求」。");
                Require(!File.Exists(FileName(folder, ticket.id, "accepted")) ||
                    File.Exists(FileName(folder, ticket.id, "result")), "独立工程正在试演，请等待退出运行。");
            }
            File.Move(Current, FileName(Outbox, ticket.id, "closed"));
        }

        internal static void Send(Ticket ticket, WorkbenchScript script, int selection, bool pending)
        {
            Match(ticket, script, selection, pending, false);
            Publish(ticket);
        }

        private static void Publish(Ticket ticket)
        {
            string folder = DirectoryName(false, true);
            string path = FileName(folder, ticket.id, "request");
            Require(!File.Exists(path) && !File.Exists(FileName(folder, ticket.id, "accepted")) &&
                !File.Exists(FileName(folder, ticket.id, "withdrawn")) && !File.Exists(FileName(folder, ticket.id, "result")) &&
                !File.Exists(FileName(folder, ticket.id, "entry")) && !File.Exists(FileName(Outbox, ticket.id, "closed")), "请求已被使用。");
            var previous = Tracked();
            if (previous != null) EndTracking(previous);
            Plain("Library");
            foreach (string directory in new[] { "Library/GoldfishWorkbench", Outbox })
            {
                Directory.CreateDirectory(directory);
                Plain(directory);
            }
            Write(Current, ticket);
            try { Write(path, ticket); }
            catch
            {
                if (!File.Exists(path)) EndTracking(ticket);
                throw;
            }
        }

        internal static void Withdraw(Ticket ticket)
        {
            Own(ticket);
            string folder = DirectoryName(false);
            string path = FileName(folder, ticket.id, "request");
            Require(File.Exists(path) && Fingerprint(ticket) == Fingerprint(Read<Ticket>(path)),
                "请求已被接收或修改，无法撤回。");
            File.Move(path, FileName(folder, ticket.id, "withdrawn"));
            EndTracking(ticket);
        }

        // Losing an author's outbox does not withdraw its request. Enumerate
        // identities first so a stale peer cannot prevent inspecting a newer one.
        internal static string[] Pending()
        {
            string folder = DirectoryName(true);
            if (folder == null) return Array.Empty<string>();
            return Directory.EnumerateFiles(folder, "*.request").Where(path =>
            {
                string id = Path.GetFileNameWithoutExtension(path);
                if (!Guid.TryParseExact(id, "N", out var parsed) || parsed.ToString("N") != id) return false;
                try
                {
                    var ticket = Read<Ticket>(path);
                    return ticket.issued <= 0 || DateTime.UtcNow.Ticks - ticket.issued < TimeSpan.FromMinutes(20).Ticks;
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException or
                    UnauthorizedAccessException or ArgumentException)
                {
                    // Preserve a damaged or incompatible request. Its own selection
                    // will report the error without claiming it or blocking others.
                    return true;
                }
            }).Select(path => Path.GetFileNameWithoutExtension(path)).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }

        internal static string DisplayId(string[] ids, string id)
        {
            string prefix = id.Substring(0, 8);
            return ids.Any(other => other != id && other.StartsWith(prefix, StringComparison.Ordinal)) ? id : prefix;
        }

        internal static Ticket Next()
        {
            var ids = Pending();
            Require(ids.Length <= 1, "存在多份待接收试演，请按请求编号选择。");
            return ids.Length == 0 ? null : Inspect(ids[0]);
        }

        internal static Ticket Inspect(string id)
        {
            string path = FileName(DirectoryName(true), id, "request");
            Require(File.Exists(path), "所选试演已撤回或已被接收。");
            var ticket = Read<Ticket>(path);
            Require(id == ticket.id, "请求编号与文件不一致。");
            if (ticket.Scene) { VerifyScene(ticket, true); return ticket; }
#if GOLDFISH_DIRECTOR_ENGLISH
            if (ticket.English) { VerifyEnglish(ticket, null); return ticket; }
#endif
            var draft = Rebuild(ticket);
            Object.DestroyImmediate(draft);
            return ticket;
        }

        private static WorkbenchDraft Rebuild(Ticket ticket)
        {
            Fresh(ticket);
            Require(ticket.edits != null && ticket.edits.Length <= 2 &&
                ticket.source == WorkbenchGameRoute.Key && ticket.locale == WorkbenchGameRoute.Locale &&
                ticket.sourceVersion == WorkbenchGameRoute.Version && ticket.manifest == WorkbenchGameRoute.Manifest &&
                ticket.selected > 0 && (ticket.selected <= 71 || ticket.selected is 73 or 76 or 81 or 91) && ticket.revision >= 0, "试演范围、剧本版本或语言不符。");
            var catalog = new WorkbenchCatalog();
            var draft = WorkbenchDraft.Open(catalog.StartingPath);
            try
            {
                int prior = 0;
                foreach (var edit in ticket.edits)
                {
                    Require(edit != null && edit.line > prior && edit.line <= draft.Rows.Count &&
                        (edit.line == ticket.handoff || (ticket.handoff == 71 && edit.line == 76) ||
                         (ticket.handoff == 28 && ticket.selected == 30 && edit.line == 30)), "存在未核对的试演行。");
                    prior = edit.line;
                    var next = draft.Candidate(prior - 1, edit.text, false);
                    Object.DestroyImmediate(draft);
                    draft = next;
                }
                WorkbenchDialogueLayout.Receive(draft, ticket.layout);
                Match(ticket, new WorkbenchScript(draft, catalog), ticket.selected - 1, false, true);
                return draft;
            }
            catch { Object.DestroyImmediate(draft); throw; }
        }

        internal static void Accept(Ticket ticket)
        {
            Require(!WorkbenchGameRoute.Busy && !WorkbenchDraftPlay.Occupied && !EditorApplication.isPlayingOrWillChangePlaymode &&
                string.IsNullOrEmpty(SessionState.GetString(Running, "")), "已有试演正在处理。");
            string reason = WorkbenchGameRoute.Isolation();
            Require(reason == null, reason);
            string folder = DirectoryName(true);
            string path = FileName(folder, ticket.id, "request");
            string claim = FileName(folder, ticket.id, "accepted");
            Require(File.Exists(path) && !File.Exists(claim) && !File.Exists(FileName(folder, ticket.id, "withdrawn")) &&
                !File.Exists(FileName(folder, ticket.id, "result")) && !File.Exists(FileName(folder, ticket.id, "entry")), "请求已撤回或被使用。");
#if GOLDFISH_DIRECTOR_ENGLISH
            var english = !ticket.Scene && ticket.English ? VerifyEnglish(ticket, null) : null;
            var draft = ticket.English || ticket.Scene ? null : Rebuild(ticket);
#else
            var draft = ticket.Scene ? null : Rebuild(ticket);
#endif
            try
            {
                if (ticket.Scene) VerifyScene(ticket, true);
                string digest = Fingerprint(ticket);
                Require(digest == Fingerprint(Read<Ticket>(path)), "确认期间请求已改变。");
                File.Move(path, claim);
                Require(digest == Fingerprint(Read<Ticket>(claim)), "试演内容与确认时不一致。");
                SessionState.SetString(Running, JsonUtility.ToJson(ticket));
                SessionState.EraseString(Evidence);
                try
                {
                    if (ticket.Scene) { WorkbenchGameRoute.StartScene(ticket); return; }
#if GOLDFISH_DIRECTOR_ENGLISH
                    if (ticket.English) { WorkbenchGameRoute.StartEnglish(ticket, english.Bytes); return; }
#endif
                    WorkbenchGameRoute.Start(new WorkbenchScript(draft, new WorkbenchCatalog()), ticket.selected - 1, false, ticket.id, ticket.readers, ticket.runtime);
                }
                catch
                {
                    Finish();
                    throw;
                }
            }
            finally { if (draft) Object.DestroyImmediate(draft); }
        }
    }
}
