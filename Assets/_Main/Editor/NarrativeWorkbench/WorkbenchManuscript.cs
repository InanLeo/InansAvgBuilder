using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;
using static Goldfish.Narrative.Editor.WorkbenchLocaleSet;

namespace Goldfish.Narrative.Editor
{
    // A private scene is a working copy, never a new entry in the game's segment registry.
    [Serializable]
    internal sealed class WorkbenchManuscript
    {
        internal const int Limit = 12000, Bytes = 24 * 1024 * 1024;
        internal const string Format = "director-scene/1";
        public string format = Format, id = New("scene."), title = "未命名场景", document = "", edition = "", journal = "";
        public string pilot = "", baseline = "";
        public string audioParent = "", audioEnglish = "", audioMap = "";
        public string[] originals = Array.Empty<string>();
        public List<Line> lines = new();
        public List<Card> cards = new();
        public List<WorkbenchArtNote> annotations = new();

        [Serializable]
        internal sealed class Card
        {
            public string id = New("plate."), name, purpose, guid = "", revision = "";
            public int width, height;
        }

        [Serializable]
        internal sealed class Slot
        {
            public string panel, media, plate = "", blend = "", image = "", stamp = "";
            public int layer, ordinal;
            public bool immediate, blocking;
            public float speed;
        }

        [Serializable]
        internal sealed class Line
        {
            public string id = New("line."), raw = "", body = "", actor = "", kind = "原文";
            public string key = "", origin = "", sourceBody = "", sourceActor = "", sourceVersion = "", targetVersion = "";
            public string english = "", layout = "", sourceSlot = "";
            public int original;
            public bool pendingCast, narrationConfirmed;
            public string castNote = "", importSource = "";
            public int importRow;
            public Slot[] slots = Array.Empty<Slot>();
            public List<BankCue> sounds = new();
            public string pairedAudioUnit = "";
            internal bool Speech => kind == "对白";
            internal string Label => !Speech ? kind == "原文" ? "保留原文" : kind :
                pendingCast ? "待分角 " + castNote : actor.Length == 0 ? "旁白／内心" : actor;
            internal string Render => Speech ? $"{actor} \"{body}\"".TrimStart() : raw;
            internal string Review => !Speech ? "" : origin.Length == 0 ? "场景独立键" :
                body != sourceBody || actor != sourceActor ? "中文改动 · 英文待复核" : english;
            internal Line Duplicate()
            {
                var copy = JsonUtility.FromJson<Line>(JsonUtility.ToJson(this));
                copy.id = New("line.");
                copy.original = 0;
                copy.importSource = "";
                copy.importRow = 0;
                copy.pairedAudioUnit = "";
                copy.key = Speech ? New("gf.dlg.") : "";
                copy.origin = copy.sourceVersion = copy.targetVersion = copy.english = copy.layout = "";
                copy.sourceActor = copy.actor;
                copy.sourceBody = copy.body;
                copy.sourceSlot = "";
                return copy;
            }

            internal static Line Read(string raw, WorkbenchCatalog catalog, int number)
            {
                Require(raw != null && raw.Length <= 10000 && raw.IndexOfAny(new[] { '\r', '\n', '\0' }) < 0,
                    $"第 {number} 行超长或含无效字符。");
                var row = new Line { raw = raw };
                string value = raw.Trim();
                if (value == "" || value.StartsWith("//")) { row.kind = value == "" ? "空行" : "注释"; return row; }
                if (value.StartsWith("#") || value.StartsWith("【") || value.StartsWith("（") ||
                    value.StartsWith("[") && !value.StartsWith("[wait]") || value.IndexOfAny(new[] { '$', '<', '>', '\\' }) >= 0)
                    return row;
                try
                {
                    var calls = catalog.Commands.Project("Director/Scene", number, value);
                    if (calls.Count > 0)
                    {
                        if (calls.Count != 1 || value.Contains('"')) return row;
                        var cue = new Cue(calls[0], value);
                        if (cue.Operation != "setlayermedia" || !cue.Supported || cue.Get<bool>("audio")) return row;
                        var parsed = DialogueParser.Parse(value);
                        if (parsed.hasDialogue || parsed.commandData?.commands.Count != 1 ||
                            !parsed.commandData.commands[0].name.Equals("setlayermedia", StringComparison.OrdinalIgnoreCase)) return row;
                        var slot = new Slot { panel = cue.Get<string>("panel"), media = cue.Get<string>("media"),
                            ordinal = cue.Call.Ordinal, layer = cue.Get<int>("layer"), speed = cue.Get<float>("speed"),
                            immediate = cue.Get<bool>("immediate"), blocking = cue.Blocking, blend = cue.Get<string>("blend") ?? "" };
                        if (!Valid(slot)) return row;
                        row.slots = new[] { slot };
                        row.sourceSlot = JsonUtility.ToJson(slot);
                        row.kind = "画面";
                        return row;
                    }
                    string role = "", text = value;
                    int quote = value.IndexOf('"');
                    if (quote >= 0)
                    {
                        if (value.Count(c => c == '"') != 2 || !value.EndsWith("\"")) return row;
                        role = value.Substring(0, quote).Trim();
                        text = value.Substring(quote + 1, value.Length - quote - 2);
                    }
                    else
                    {
                        int colon = value.IndexOfAny(new[] { ':', '：' });
                        if (colon >= 0)
                        {
                            if (colon == 0) return row;
                            role = value.Substring(0, colon).Trim();
                            text = value.Substring(colon + 1).Trim();
                        }
                        if (value.Contains('(') || value.StartsWith("{") || value == "}") return row;
                    }
                    if (role != "" && !Known(catalog, role)) return row;
                    CheckBody(text);
                    var line = DialogueParser.Parse(role + " \"" + text + "\"");
                    if (line.hasComands || line.dialoguesData?.rawData != text || (line.speakerData?.rawData ?? "") != role)
                        return row;
                    row.body = row.sourceBody = text;
                    row.actor = row.sourceActor = role;
                    row.key = New("gf.dlg.");
                    row.kind = "对白";
                }
                catch (Exception e) when (e is not OutOfMemoryException) { /* Keep unrecognized source verbatim. */ }
                return row;
            }
        }

        internal static bool Valid(Slot s) => s != null && s.panel?.ToLowerInvariant() is "background" or "cinematic" or "foreground" &&
            s.ordinal == 1 && s.layer >= 0 && s.layer <= 99 && s.speed > 0 && float.IsFinite(s.speed) && !string.IsNullOrEmpty(s.media);
        internal static bool Known(WorkbenchCatalog c, string actor) => c.Speakers.Contains(actor) ||
            actor.EndsWith(" as Unknown", StringComparison.Ordinal) && c.Speakers.Contains(actor.Substring(0, actor.Length - 11));
        internal static void CheckBody(string text)
        {
            Require(!string.IsNullOrWhiteSpace(text) && text.IndexOfAny(new[] { '$', '<', '>' }) < 0, "仅接受完整、无变量的对白。");
            _ = new WorkbenchLocaleProtection(text);
        }
        internal void MarkCast(int first, int last, bool pending, string note)
        {
            var rows = lines.Skip(first - 1).Take(last - first + 1).Where(x => x.Speech && x.actor == "").ToList();
            Require(rows.Count > 0, "请选择空角色的对白。");
            foreach (var line in rows)
            {
                line.pendingCast = pending;
                line.narrationConfirmed = !pending;
                line.castNote = pending ? note.Trim() : "";
            }
        }

        internal void CopyRange(int first, int last)
        {
            var copies = lines.GetRange(first - 1, last - first + 1).Select(x => x.Duplicate()).ToList();
            var events = copies.SelectMany(l => l.sounds).ToArray();
            var ids = events.ToDictionary(e => e.id, _ => BankCue.NewId());
            foreach (var e in events)
            {
                e.id = ids[e.id];
                if (!string.IsNullOrEmpty(e.target) && ids.TryGetValue(e.target, out string next)) e.target = next;
            }
            lines.InsertRange(last, copies);
        }

        internal static List<Line> Parse(string text, WorkbenchCatalog catalog)
        {
            Require(!string.IsNullOrWhiteSpace(text) && text.Length <= 4000000, "没有可导入的中文稿或内容超过 400 万字。");
            var rows = new List<Line>();
            using var reader = new StringReader(text.TrimStart('\ufeff'));
            while (reader.ReadLine() is string line)
            {
                Require(rows.Count < Limit, $"场景最多 {Limit} 行，请分章导入。");
                rows.Add(Line.Read(line, catalog, rows.Count + 1));
            }
            return rows;
        }

        internal static WorkbenchManuscript From(WorkbenchScript script)
        {
            var chapter = WorkbenchLocaleChapter.Capture(script);
            var saved = WorkbenchLocaleJournal.Current(out string head, out _, chapter.Store);
            var byLine = chapter.Items.Where(x => x.Origin.StartsWith("speech|")).ToDictionary(x => x.Line);
            var keys = saved?.rows.ToDictionary(x => x.from) ?? new Dictionary<string, WorkbenchLocaleSet.Row>();
            string pilotHead = "";
            if (chapter.NeedsUnion(saved))
            {
                var pilot = WorkbenchLocaleJournal.Current(out pilotHead, out _);
                if (pilot != null)
                {
                    pilot.Validate();
                    foreach (var link in pilot.rows) keys.Add(Origin(link.from), link);
                }
            }
            var scene = new WorkbenchManuscript { title = Path.GetFileName(chapter.Document), document = chapter.Document,
                edition = chapter.Version, journal = head, pilot = pilotHead,
                baseline = WorkbenchExchange.Hash(File.ReadAllBytes(script.Draft.SourcePath)),
                originals = script.Draft.Rows.Where(x => x.sourceLine > 0).Select(x => x.original).ToArray() };
            foreach (var beat in script.Beats)
            {
                int n = beat.Index + 1;
                var row = Line.Read(beat.Text, script.Catalog, n);
                row.original = beat.Row.sourceLine;
                if (row.original > 0 && row.Speech && beat.Row.Changed)
                {
                    var initial = Line.Read(beat.Row.original, script.Catalog, n);
                    row.sourceBody = initial.body;
                    row.sourceActor = initial.actor;
                }
                if (row.Speech && byLine.TryGetValue(n, out var item) && item.Text == row.body && item.Speaker == row.actor)
                {
                    row.origin = item.Origin;
                    row.english = "尚无章节译键";
                    if (keys.TryGetValue(item.Origin, out var previous))
                    {
                        row.key = previous.key;
                        row.sourceVersion = previous.sourceVersion;
                        row.targetVersion = previous.targetVersion;
                        bool linked = previous.from == item.Origin ? previous.speaker == row.actor :
                            Destination(chapter.Document, item.Origin, item.OriginalLine, item.Speaker) == previous.to;
                        row.english = previous.Chinese == row.body && linked ?
                            previous.Status : "中文改动 · 英文待复核";
                    }
                    var layout = WorkbenchDialogueLayout.At(script.Draft, row.original);
                    if (layout != null && layout.origin == item.Origin) row.layout = JsonUtility.ToJson(layout);
                }
                scene.lines.Add(row);
            }
            WorkbenchAudioPublication.Initialize(scene);
            scene.Validate();
            return scene;
        }

        internal void Validate()
        {
            Require(format == Format && Token(id, "scene.") && !string.IsNullOrWhiteSpace(title) && title.Length <= 120 &&
                lines != null && lines.Count <= Limit && cards != null && cards.Count <= 512, "场景版本、名称或规模无效。");
            var ids = new HashSet<string>();
            foreach (var card in cards)
                Require(card != null && Token(card.id, "plate.") && ids.Add(card.id) &&
                    card.width is >= 16 and <= 8192 && card.height is >= 16 and <= 8192 &&
                    !string.IsNullOrWhiteSpace(card.name) && !string.IsNullOrWhiteSpace(card.purpose), "图片占位名称、尺寸、用途或身份无效。");
            foreach (var row in lines)
            {
                Require(row != null && Token(row.id, "line.") && ids.Add(row.id) && row.raw != null && row.actor != null &&
                    (!row.pendingCast || row.Speech && row.actor == "") &&
                    (!row.narrationConfirmed || row.Speech && row.actor == "" && !row.pendingCast) &&
                    (row.castNote?.Length ?? 0) <= 64 && row.body != null && row.origin != null && row.slots != null && row.slots.Length <= 1 &&
                    (row.origin == "" || ids.Add(row.origin)) && (!row.Speech || Token(row.key, "gf.dlg.") && ids.Add(row.key)) &&
                    row.slots.All(s => Valid(s) && !row.Speech && (s.plate == "" || ids.Contains(s.plate))),
                    "行、译键、画面或原稿身份缺失或重复，已停止。");
                row.sounds ??= new List<BankCue>();
                Require(row.sounds.All(e => e != null && e.Valid && ids.Add(e.id)), "声音事件身份无效或重复。");
            }
            annotations ??= new();
            Require(annotations.Count <= 4096 && annotations.All(n => n != null && n.Valid && ids.Add(n.id)),
                "标注身份、范围、尺寸或需求无效。");
        }
    }

    internal sealed class WorkbenchSceneDraft : ScriptableObject
    {
        [SerializeField] private string json;
        // Disk state never participates in an Undo record. The owning window carries it over domain reloads.
        [NonSerialized] internal string saved, before;
        [NonSerialized] internal bool persisted;
        [NonSerialized] private WorkbenchManuscript current;
        internal string Revision => json;
        internal bool Dirty => persisted ? json != saved : Value.lines.Count != 0 || Value.cards.Count != 0;
        internal WorkbenchManuscript Value => current ??= Decode(json);
        internal void Refresh() => current = null;
        internal void Begin(WorkbenchManuscript scene)
        {
            scene.Validate();
            UndoReset();
            json = before = JsonUtility.ToJson(scene);
            saved = null;
            persisted = false;
        }

        private void UndoReset()
        {
            UnityEditor.Undo.ClearUndo(this);
            current = null;
        }

        internal void Change(string action, Action<WorkbenchManuscript> edit)
        {
            var next = Decode(json);
            edit(next);
            next.Validate();
            string result = JsonUtility.ToJson(next);
            if (result == json) return;
            Require(Encoding.UTF8.GetByteCount(result) <= WorkbenchManuscript.Bytes, "场景过大，请分章处理。");
            UnityEditor.Undo.IncrementCurrentGroup();
            UnityEditor.Undo.RegisterCompleteObjectUndo(this, action);
            json = result;
            current = next;
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.Undo.IncrementCurrentGroup();
        }

        private static WorkbenchManuscript Decode(string payload)
        {
            var scene = JsonUtility.FromJson<WorkbenchManuscript>(payload);
            scene.Validate();
            return scene;
        }

        internal IEnumerable<string> Changes()
        {
            var previousDoc = Decode(persisted ? saved : before);
            var prior = previousDoc.lines.ToDictionary(x => x.id);
            var oldNotes = previousDoc.annotations.ToDictionary(x => x.id);
            foreach (var note in Value.annotations)
                if (!oldNotes.Remove(note.id, out var old) || JsonUtility.ToJson(note) != JsonUtility.ToJson(old))
                    yield return "美术标注 · " + (old?.Summary ?? "新增") + " → " + note.Summary;
            foreach (var removed in oldNotes.Values) yield return "删除标注 · " + removed.Summary;
            string Show(WorkbenchManuscript.Line line, WorkbenchManuscript doc)
            {
                string events = string.Concat(line.sounds.Select(WorkbenchAudioAssets.Describe));
                if (line.slots.Length == 0) return (line.pendingCast ? line.Label + " · " : line.narrationConfirmed ? "已确认旁白／内心 · " : "") + line.Render + events;
                var slot = line.slots[0];
                var card = doc.cards.SingleOrDefault(c => c.id == slot.plate);
                return events + WorkbenchSceneMedia.Describe(slot) + " · " + (card == null ? slot.media :
                    $"{card.name} {card.width}×{card.height} " + (slot.image == "" ? "占位" : UnityEditor.AssetDatabase.GUIDToAssetPath(slot.image)));
            }
            int number = 0;
            foreach (var row in Value.lines)
            {
                ++number;
                bool found = prior.Remove(row.id, out var previous);
                if (!found || JsonUtility.ToJson(previous) != JsonUtility.ToJson(row))
                    yield return $"第 {number} 行  ·  {row.id.Substring(5, 8)}  " + (found ? Show(previous, previousDoc) : "新增") + " → " + Show(row, Value) + "   " + row.Review;
            }
            foreach (var deleted in prior.Values) yield return "移除 · " + deleted.Render;
        }

        internal static string Folder()
        {
            string root = Path.GetFullPath(".");
            foreach (var part in new[] { ".", "GoldfishDirector", "Scenes" })
            {
                root = Path.GetFullPath(Path.Combine(root, part));
                Directory.CreateDirectory(root);
                Require((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0, "不接受链接目录。");
            }
            return root;
        }

        private static readonly UTF8Encoding Utf8 = new(false, true);
        private static string Read(string path) => Utf8.GetString(WorkbenchLocaleJournal.Read(path, WorkbenchManuscript.Bytes));
        internal void Open(string path)
        {
            string payload = Read(path);
            var scene = Decode(payload);
            Require(Path.GetFullPath(path) == Path.Combine(Folder(), scene.id + ".json"), "仅打开本工程内身份相符的场景稿。");
            UndoReset();
            json = before = saved = payload;
            persisted = true;
        }

        internal void Rollback(string path)
        {
            Require(Directory.GetFiles(Folder(), Value.id + ".*.history").Contains(path), "请选择本稿历史。");
            var prior = Decode(Read(path));
            Require(prior.id == Value.id, "版本不属于当前工作稿。");
            Change("回滚中文工作稿", doc => JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(prior), doc));
        }

        internal string Save()
        {
            Value.Validate();
            string path = Path.Combine(Folder(), Value.id + ".json");
            using var mutex = new FileStream(path + ".lock", FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            Require(!persisted ? !File.Exists(path) : File.Exists(path) && Read(path) == saved,
                "场景稿已在外部修改或移走。保留当前草稿，请重新核对。");
            string temp = path + "." + Guid.NewGuid().ToString("N");
            using (var writer = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Utf8.GetBytes(json);
                writer.Write(bytes, 0, bytes.Length);
                writer.Flush(true);
            }
            Require(Read(temp) == json, "场景稿回读不一致。");
            if (!persisted) File.Move(temp, path);
            else File.Replace(temp, path, Path.ChangeExtension(path, DateTime.UtcNow.Ticks + ".history"));
            saved = json;
            persisted = true;
            return path;
        }
    }
}
