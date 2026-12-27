using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // An optional local direction, never a script command or a translation.
    [Serializable]
    internal sealed class WorkbenchDialogueLayout
    {
        public string origin, speaker;
        public int line, preset, entrance;
        public float x, y, seconds = .16f;
        public string translation = "";
        public float englishX, englishY, width = .36f;
        public int breakAfter;
        internal bool Vertical => preset >= 4;
        internal bool Separate => !string.IsNullOrEmpty(translation);
        internal WorkbenchDialogueLayout Copy() => (WorkbenchDialogueLayout)MemberwiseClone();

        internal void SetPreset(int value)
        {
            preset = value;
            x = value switch { 2 => .21f, 3 => .79f, 4 => .105f, 5 => .895f, _ => .5f };
            y = value switch { 0 => .86f, 1 => .18f, _ => .48f };
        }

        internal void ResetEnglish()
        {
            translation = "";
            englishX = englishY = 0;
            width = .36f;
            breakAfter = 0;
        }

        internal void Validate()
        {
            bool Unit(float v) => v >= 0 && v <= 1;
            Require(origin != null && origin.StartsWith("speech|", StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(speaker) && line > 0 && preset is >= 1 and <= 5 &&
                entrance is >= 0 and <= 4 && seconds >= .08f && seconds <= .32f &&
                Unit(x) && Unit(y) && Unit(englishX) && Unit(englishY) &&
                width >= .22f && width <= .74f && breakAfter is >= 0 and <= 2000 &&
                translation != null && (!Separate || translation.Length == 64),
                "对白布局参数无效，已保留原记录。");
        }

        internal static WorkbenchLocaleChapter.Item Resolve(WorkbenchScript script, Beat beat)
        {
            var draft = script.Draft;
            var source = script.Reading?.Reviewed;
            Require(beat.Kind == BeatKind.Speech && beat.Row.sourceLine > 0 && draft.CanEdit &&
                source?.Locale == "zh-Hans" && WorkbenchLocaleChapter.Scope(source.ResourceKey) != null &&
                draft.Current && script.Revision == draft.Revision && source.ExecutionVersion == draft.ReviewedSource &&
                !draft.Rows.Any(r => r.sourceLine == 0) && script.Catalog.BindingCount == 1117 &&
                script.Catalog.MapIssue == null,
                "需要已核对的中文原稿与稳定对白身份。请先处理插入行、映射或版本冲突。");
            var original = draft.Changed ? WorkbenchDraft.Open(draft.SourcePath) : draft;
            try
            {
                Require(script.Catalog.MatchesLayoutSource(original), "原稿或身份映射已变化，请重新打开。");
                return WorkbenchLocaleChapter.SpeechItem(beat, (index, part) =>
                    WorkbenchLocaleChapter.Address(script.Catalog, original, index, part));
            }
            finally { if (original != draft) UnityEngine.Object.DestroyImmediate(original); }
        }

        internal static WorkbenchDialogueLayout Bind(WorkbenchLocaleChapter.Item row, WorkbenchDialogueLayout value)
        {
            if (value == null)
            {
                value = new WorkbenchDialogueLayout { line = row.OriginalLine, origin = row.Origin, speaker = row.Speaker };
                value.SetPreset(0);
            }
            Require(value.line == row.OriginalLine && value.origin == row.Origin && value.speaker == row.Speaker,
                "此布局所属的角色或对白身份已变，已停用。");
            return value;
        }

        internal static string English(WorkbenchScript script, WorkbenchLocaleChapter.Item item,
            WorkbenchLocaleSet model, out string token)
        {
            var source = script.Reading.Reviewed;
            Require(model != null && model.HasChapterIdentity, "缺少已保存的章节译表，请先进入章节交翻。");
            Require(source.ResourceKey == model.document && source.RawVersion == model.carrierVersion &&
                model.registry == WorkbenchCatalog.AuthoringManifest && model.edition == WorkbenchExchange.Hash(script.Draft.Encode()),
                "章节或草稿版本已过期，请先在章节交翻中同步原稿。");
            var row = model.rows.SingleOrDefault(r => r.from == item.Origin);
            Require(row != null && row.originalLine == item.OriginalLine && row.speaker == item.Speaker &&
                row.Chinese == item.Text, "未确认本句与章节键的对应关系。");
            Require(!string.IsNullOrWhiteSpace(row.English), "缺少译文，未确认对应的旧英文不会自动套用。");
            Require(row.Approved, "英文对应或译文尚未核对，暂不排演。");
            item.Protection.Validate(row.English);
            token = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(row.key + "\n" + row.sourceVersion + "\n" +
                row.targetVersion + "\n" + row.English));
            return row.English;
        }

        [Serializable]
        private sealed class Book
        {
            public int format;
            public string document, source, registry;
            public WorkbenchDialogueLayout[] entries;
        }

        private static Book Parse(WorkbenchDraft draft, string json)
        {
            var key = WorkbenchCatalog.Key(draft.SourcePath);
            var book = string.IsNullOrEmpty(json) ? new Book { format = 1, document = key,
                source = draft.ReviewedSource, registry = WorkbenchCatalog.AuthoringManifest, entries = Array.Empty<WorkbenchDialogueLayout>() }
                : JsonUtility.FromJson<Book>(json);
            Require(book?.format == 1 && book.document == key && book.source == draft.ReviewedSource &&
                WorkbenchCatalog.AuthoringManifest.Length == 64 && book.registry == WorkbenchCatalog.AuthoringManifest &&
                book.entries != null && book.entries.Length <= draft.Rows.Count &&
                book.entries.All(e => e != null && e.line <= draft.Rows.Count) &&
                book.entries.Select(e => e.line).Distinct().Count() == book.entries.Length &&
                book.entries.Select(e => e.origin).Distinct().Count() == book.entries.Length,
                "本地布局与当前原稿、映射或身份不符，请保留旧稿并重新核对。");
            foreach (var entry in book.entries) entry.Validate();
            return book;
        }

        internal static WorkbenchDialogueLayout At(WorkbenchDraft draft, int line) =>
            string.IsNullOrEmpty(draft.dialogueLayouts) ? null :
                Parse(draft, draft.dialogueLayouts).entries.SingleOrDefault(e => e.line == line);

        internal string Updated(WorkbenchDraft draft)
        {
            var book = Parse(draft, draft.dialogueLayouts);
            var others = book.entries.Where(e => e.line != line);
            book.entries = (preset == 0 ? others : others.Append(this)).OrderBy(e => e.line).ToArray();
            string json = JsonUtility.ToJson(book);
            Parse(draft, json);
            return json;
        }

        internal static string Projection(WorkbenchScript script, int index)
        {
            var item = At(script.Draft, script.Beats[index].Row.sourceLine);
            if (item == null) return "";
            var layout = Bind(Resolve(script, script.Beats[index]), item);
            layout.ResetEnglish();
            return JsonUtility.ToJson(layout);
        }

        internal static void Receive(WorkbenchDraft draft, string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            var item = JsonUtility.FromJson<WorkbenchDialogueLayout>(json);
            item.Validate();
            Require(!item.Separate && JsonUtility.ToJson(item) == json, "隔离试演只接受本句中文布局。");
            draft.dialogueLayouts = item.Updated(draft);
        }

        private static string Location(WorkbenchDraft draft, bool create)
        {
            string folder = Path.GetFullPath(".");
            foreach (string part in new[] { "GoldfishDirector", "Layouts" })
            {
                folder = Path.Combine(folder, part);
                if (create) Directory.CreateDirectory(folder);
                Require(!File.Exists(folder) && (!Directory.Exists(folder) ||
                    (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0), "布局目录被占用或为链接。");
            }
            string scope = WorkbenchLocaleChapter.Scope(WorkbenchCatalog.Key(draft.SourcePath));
            Require(scope != null, "仅中文章节支持保存布局。");
            return Path.Combine(folder, scope + ".json");
        }

        internal static string Load(WorkbenchDraft draft)
        {
            string path = Location(draft, false);
            if (!File.Exists(path)) return "";
            string json = new UTF8Encoding(false, true).GetString(WorkbenchLocaleJournal.Read(path));
            Parse(draft, json);
            return json;
        }

        internal static string Save(WorkbenchDraft draft, string previous, string next)
        {
            Require(!WorkbenchExchange.IsReceiver && !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode &&
                draft.Current, "仅可在创作工程中保存当前版本的本地对白布局。");
            if (string.IsNullOrEmpty(next)) next = JsonUtility.ToJson(Parse(draft, ""));
            Parse(draft, next);
            string path = Location(draft, true);
            string temp = path + "." + Guid.NewGuid().ToString("N");
            string gatePath = path + ".lock";
            Require(!File.Exists(gatePath) || (File.GetAttributes(gatePath) & FileAttributes.ReparsePoint) == 0,
                "布局锁文件为链接，未写入。");
            using var gate = new FileStream(gatePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            Require(Load(draft) == previous, "布局已在别处更新，未覆盖。请重新打开剧本。");
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                var data = Encoding.UTF8.GetBytes(next);
                file.Write(data, 0, data.Length);
                file.Flush(true);
            }
            Require(Load(draft) == previous && draft.Current, "保存前来源已变化，未覆盖。");
            if (previous == "") File.Move(temp, path);
            else File.Replace(temp, path, null);
            Require(Load(draft) == next, "本地布局回读失败，请检查文件。");
            return next;
        }
    }
}
