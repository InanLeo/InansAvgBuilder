using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CHARACTERS;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Import callbacks can run before EditorWindow.OnProjectChange or before the window
    // has reopened a document. Invalidate only. Asset access stays out of the import callback.
    internal sealed class WorkbenchImports : AssetPostprocessor
    {
        internal static ulong Revision { get; private set; }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted,
            string[] moved, string[] previous) => Revision++;
    }

    internal sealed class WorkbenchCatalog
    {
        private const string Config = "Assets/_Main/Configuration/";
        public readonly WorkbenchCommandAdapter Commands = new();
        private readonly Dictionary<string, string> assets = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> files = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<int, string>> bindings = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Object> resources = new(StringComparer.Ordinal);
        private readonly CharacterConfigSO roster;
        private CharacterConfigData[] cast => roster ? roster.characters : Array.Empty<CharacterConfigData>();
        public readonly string[] Paths;
        public readonly string StartingPath;
        private readonly Dictionary<string, byte[]> verified = new(StringComparer.Ordinal);
        private readonly Dictionary<(string path, int row), (string unit, string route)> singleUnits = new();
        private readonly Dictionary<(string path, int row, int part), string> rootPrompts = new();
        // Source editing accepts the two separately verified checkouts. Keep
        // their actual byte identities distinct. Never relax Game View tickets.
        private static ulong? sourceRevision;
        private static string authoringManifest;
        internal static string AuthoringManifest
        {
            get
            {
                if (sourceRevision == WorkbenchImports.Revision) return authoringManifest;
                var map = Resources.Load<TextAsset>(DialogueSegmentMap.Resource);
                string hash = map ? DialogueSegmentMap.Version(map) : null;
                authoringManifest = hash is DialogueSegmentMap.ProjectMap or DialogueSegmentMap.TrialMap
                    ? hash : string.Empty;
                sourceRevision = WorkbenchImports.Revision;
                return authoringManifest;
            }
        }

        private string manifestVersion;
        private ulong? validatedRevision;
        private string mapIssue;
        private int bindingCount;
        public readonly string[] Speakers;
        public string MapIssue { get { EnsureBindings(); return mapIssue; } }
        public int BindingCount { get { EnsureBindings(); return bindingCount; } }
        public void InvalidateBindings() => validatedRevision = null;

        public WorkbenchCatalog()
        {
            var novel = AssetDatabase.LoadAssetAtPath<VisualNovelSO>(Config + "Visual Novel Configuration.asset");
            StartingPath = novel && novel.StartingFile ? AssetDatabase.GetAssetPath(novel.StartingFile) : "";
            var dialogue = AssetDatabase.LoadAssetAtPath<DialogueSystemConfigurationSO>(
                Config + "Dialogue System Configuration.asset");
            roster = dialogue ? dialogue.characterConfigurationAsset : null;
            Speakers = cast.Select(c => c.name).Where(s => !string.IsNullOrWhiteSpace(s))
                .Append("narrator").Distinct().OrderBy(s => s, StringComparer.Ordinal).ToArray();
            var paths = AssetDatabase.GetAllAssetPaths().Where(path => !WorkbenchTrialStore.IsTrial(path)).ToArray();
            foreach (string path in paths)
            {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !path.Contains("/Resources/") ||
                    !Path.HasExtension(path)) continue;
                string key = Key(path);
                assets[key] = assets.ContainsKey(key) ? null : path;
            }
            Paths = paths.Where(p =>
                p.StartsWith("Assets/", StringComparison.Ordinal) && p.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                && (p.Contains("/Resources/Dialogue Files/") || p == StartingPath || p == "Assets/Resources/Commandtesting.txt"))
                .OrderBy(p => p == StartingPath ? 0 : 1).ThenBy(p => p, StringComparer.Ordinal).ToArray();
            foreach (string path in Paths)
                files[Key(path)] = path;
        }

        private void EnsureBindings()
        {
            ulong revision = WorkbenchImports.Revision;
            if (validatedRevision == revision) return;
            bindings.Clear();
            verified.Clear();
            singleUnits.Clear();
            rootPrompts.Clear();
            manifestVersion = null;
            bindingCount = 0;
            mapIssue = "片段映射待重新校验，不显示标识。";
            ReloadBindings();
            validatedRevision = revision;
        }

        private void ReloadBindings()
        {
            TextAsset manifest = Resources.Load<TextAsset>(DialogueSegmentMap.Resource);
            if (!DialogueSegmentMap.TryCreate(manifest ? manifest.text : null, Resources.Load<TextAsset>,
                    out var map, out int badLine))
            {
                mapIssue = $"片段映射校验失败（第 {badLine} 行），不显示标识。";
                return;
            }
            if (AuthoringManifest.Length == 0)
            {
                mapIssue = "片段表未核验，暂不绑定身份。请保留原始文件及换行。";
                return;
            }
            // Display the validated manifest's *source* evidence. Resolve() is reserved for live conversations.
            using var reader = new StringReader(manifest.text);
            reader.ReadLine();
            Dictionary<int, string> document = null;
            string locale = null;
            string currentPath = null;
            while (reader.ReadLine() is string line)
            {
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] fields = line.Split('|');
                if (fields.Length == 3)
                {
                    locale = fields[1];
                    var asset = Resources.Load<TextAsset>(fields[0]);
                    if (!asset || !files.TryGetValue(fields[0], out string path) || Locale(path) != locale ||
                        AssetDatabase.GetAssetPath(asset) != path || DialogueSegmentMap.Version(asset) != fields[2])
                    {
                        mapIssue = "映射资源或语言已变化，请刷新并核对所有剧本。";
                        return;
                    }
                    byte[] bytes = asset.bytes;
                    if (WorkbenchSourceReading.Original(fields[0], locale, bytes, out mapIssue) == null) return;
                    verified[path] = bytes;
                    currentPath = path;
                    bindings[path] = document = new Dictionary<int, string>();
                    continue;
                }
                int row = int.Parse(fields[0]);
                string units = string.Join(", ", fields[3].Split(',').Select(u => locale + ":" + u));
                if (fields[2] == "root")
                    rootPrompts[(currentPath, row, int.Parse(fields[1]))] = fields[3].Contains(",") ? null : units;
                if (document.ContainsKey(row)) singleUnits.Remove((currentPath, row));
                else if (fields[1] == "1" && !fields[3].Contains(","))
                    singleUnits[(currentPath, row)] = (units, fields[2]);
                string label = $"片段 {fields[1]} · {fields[2]}\n{units}";
                document[row] = document.TryGetValue(row, out string prev) ? prev + "\n" + label : label;
            }
            manifestVersion = DialogueSegmentMap.Version(manifest);
            bindingCount = map.Count;
            mapIssue = null;
        }

        public static string Key(string path)
        {
            int root = path.IndexOf("/Resources/", StringComparison.Ordinal);
            if (root < 0) return "";
            return Path.ChangeExtension(path.Substring(root + "/Resources/".Length), null).Replace('\\', '/');
        }

        public static string Locale(string path) =>
            path.EndsWith("_eng.txt", StringComparison.Ordinal) ? "en" : "zh-Hans";

        public string Alternate(string path)
        {
            string partner = Locale(path) == "en" ? path.Substring(0, path.Length - 8) + ".txt" :
                path.Substring(0, path.Length - 4) + "_eng.txt";
            return Paths.Contains(partner) ? partner : null;
        }

        public string LoadTarget(string path, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string key = FilePaths.GetPathToResources(FilePaths.resources_dialogueFiles, name);
            if (!files.TryGetValue(key, out string target)) return null;
            if (Locale(path) != "en") return target;
            // FileManager.ResolveDialogue resolves the English asset from the base filename.
            return files.TryGetValue(FilePaths.resources_dialogueFiles + Path.GetFileNameWithoutExtension(target) +
                "_eng", out string english) ? english : null;
        }

        // This only locates a reviewed prompt in the source. Even an accepted
        // rehearsal draft remains unmapped and cannot acquire the source unit.
        internal string CheckPrompt(WorkbenchDraft draft, int index, int part, string expectedManifest)
        {
            EnsureBindings();
            if (mapIssue != null) return mapIssue;
            if (manifestVersion != expectedManifest || !verified.TryGetValue(draft.SourcePath, out var bytes) || !draft.Matches(bytes))
                return "原稿或映射版本与试演路线不符，请重新核验。";
            if (index < 0 || index >= draft.Rows.Count || draft.Rows[index].sourceLine != index + 1 ||
                !rootPrompts.ContainsKey((draft.SourcePath, index + 1, part)))
                return $"原稿第 {index + 1} 行第 {part} 段没有已核验的主线停顿，不能按行号跳转。";
            return null;
        }

        internal bool MatchesLayoutSource(WorkbenchDraft draft)
        {
            EnsureBindings();
            return mapIssue == null && manifestVersion == WorkbenchCatalog.AuthoringManifest &&
                verified.TryGetValue(draft.SourcePath, out var bytes) && draft.Matches(bytes);
        }

        // A terminal unit may cover several appended segments. Only return it
        // for the verified, unchanged source at its actual mapped address.
        internal string TerminalUnit(WorkbenchDraft baseline, int index, int part) =>
            Binding(baseline, index) != null && rootPrompts.TryGetValue((baseline.SourcePath,
                baseline.Rows[index].sourceLine, part), out string unit) ? unit : null;

        // Availability only. Never expose an original unit as a binding on an edited draft.
        internal string LogicProblem(WorkbenchDraft draft, WorkbenchFlow.Block condition)
        {
            EnsureBindings();
            if (mapIssue != null) return mapIssue;
            if (manifestVersion != WorkbenchCatalog.AuthoringManifest || bindingCount != 1117 ||
                !verified.TryGetValue(draft.SourcePath, out var source) || !draft.Matches(source))
                return "原稿或映射版本不符，逻辑字段只读。";
            return WorkbenchBranchReview.MissingResult(condition, index =>
                singleUnits.TryGetValue((draft.SourcePath, index + 1), out var entry) ? entry : default);
        }

        internal (string unit, string route) SingleUnit(WorkbenchDraft draft, int index) =>
            Binding(draft, index) != null && singleUnits.TryGetValue((draft.SourcePath,
                draft.Rows[index].sourceLine), out var value) ? value : default;

        public string Binding(WorkbenchDraft draft, int index)
        {
            if (!draft || draft.SourceProblem != null || draft.Changed || index < 0 || index >= draft.Rows.Count) return null;
            EnsureBindings();
            if (mapIssue != null || !bindings.TryGetValue(draft.SourcePath, out var map) ||
                !map.TryGetValue(draft.Rows[index].sourceLine, out string label)) return null;
            // The ID belongs to the bytes validated with the entire manifest. Comparing
            // only the draft with today's TextAsset would admit a newly shifted edition.
            return draft.Matches(verified[draft.SourcePath]) ? label : null;
        }

        public CharacterConfigData Character(string name) => cast.FirstOrDefault(c =>
            string.Equals(name, c.name, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(c.alias) && string.Equals(name, c.alias, StringComparison.OrdinalIgnoreCase)));

        public T Resource<T>(string key) where T : Object
        {
            if (string.IsNullOrEmpty(key)) return null;
            string cacheKey = typeof(T).Name + ":" + key;
            if (!resources.TryGetValue(cacheKey, out Object result) || !result)
                resources[cacheKey] = result = Resources.Load<T>(key);
            return result as T;
        }

        internal HashSet<string> SpriteKeys(Sprite target) => new(cast.Where(c => c?.sprites != null)
            .SelectMany(c => c.sprites).Where(pair => pair.Value && pair.Value == target)
            .Select(pair => pair.Key), StringComparer.Ordinal);

        internal bool UniqueResource(Object item)
        {
            string path = AssetDatabase.GetAssetPath(item);
            return !string.IsNullOrEmpty(path) && assets.TryGetValue(Key(path), out var only) && only == path;
        }

        public string AssetPath<T>(string root, string key) where T : Object
        {
            if (string.IsNullOrEmpty(key)) return null;
            string resource = FilePaths.GetPathToResources(root, key);
            return assets.TryGetValue(resource, out string path) && path != null &&
                typeof(T).IsAssignableFrom(AssetDatabase.GetMainAssetTypeAtPath(path)) ? path : null;
        }

        public string MediaPath(string name) => AssetPath<Texture2D>(FilePaths.resources_backgroundImages, name)
            ?? AssetPath<VideoClip>(FilePaths.resources_backgroundVideos, name);

        public static string AudioRoot(string operation) => operation switch
        {
            "playsong" => FilePaths.resources_music,
            "playambience" => FilePaths.resources_ambience,
            "playvoice" or "stopvoice" => FilePaths.resources_voices,
            _ => FilePaths.resources_SFX
        };
    }
}
