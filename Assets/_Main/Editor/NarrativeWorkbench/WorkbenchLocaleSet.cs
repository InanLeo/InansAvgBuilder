using System;
using System.Linq;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // This is the identity sidecar. Text is hydrated only from the two Unity
    // String Tables or a proposed edit, never a second current translation file.
    [Serializable]
    internal sealed class WorkbenchLocaleSet
    {
        [Serializable]
        internal sealed class Row
        {
            public string key, from, to, sourceVersion, targetVersion, reviewedSource, note;
            // Optional source citation only. Core mappings remain in from/to.
            public string referenceUnit = "";
            public long tableId;
            public int originalLine;
            public string speaker;
            [NonSerialized] internal string Chinese, English;

            internal bool Approved => English.Length > 0 && reviewedSource == sourceVersion;
            internal string Status => English.Length == 0 ? "缺少译文" : Approved ? "已核对" :
                reviewedSource.Length == 0 ? "译文待核对" : "原文已更新";
            internal Row Copy() => (Row)MemberwiseClone();

            internal void Translate(string text, string notes, bool acknowledge)
            {
                Require(!string.IsNullOrWhiteSpace(text) && ValidNote(notes), "不能清空现有译文，备注请用单行文字。");
                string reviewed = acknowledge ? sourceVersion :
                    English == text && !Approved ? reviewedSource : "";
                if (English == text && reviewedSource == reviewed && note == notes) return;
                English = text;
                note = notes;
                reviewedSource = reviewed;
                targetVersion = New("en.");
            }
        }

        internal bool Chapter => schema is WorkbenchLocaleChapter.Schema or WorkbenchLocaleChapter.Previous;
        internal bool Unified => Chapter && document == Original && schema == WorkbenchLocaleChapter.Schema;
        internal bool HasChapterIdentity => Chapter && (document != Original || Unified);
        // Empty when no standalone translation existed. It never points to a live second table.
        public string importedPilot = "";
        internal string Scope => Chapter ? WorkbenchLocaleChapter.Scope(document) : "Yuri71";
        public string schema, document, carrierVersion, registry, edition;
        public bool useWait;
        public float waitSeconds;
        public Row[] rows;
        internal float? Timing => useWait ? waitSeconds : null;

        internal WorkbenchLocaleSet Copy()
        {
            var value = (WorkbenchLocaleSet)MemberwiseClone();
            value.rows = rows.Select(r => r.Copy()).ToArray();
            return value;
        }

        internal static bool ValidNote(string value) => value != null && value.Length <= 512 && !value.Any(char.IsControl);
        internal static string New(string prefix) => prefix + Guid.NewGuid().ToString("N");
        internal static bool Token(string value, string prefix) => value != null &&
            value.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(value.Substring(prefix.Length), "N", out _);

        internal static WorkbenchLocaleSet Propose(WorkbenchYuriExcerpt source, WorkbenchLocaleSet old)
        {
            old?.Validate();
            var next = old?.Copy() ?? new WorkbenchLocaleSet
            {
                schema = "director-yuri-translation/1", document = Original, registry = WorkbenchCatalog.AuthoringManifest,
                carrierVersion = Carrier, waitSeconds = 0.5f,
                rows = Links.Select(pair => new Row
                {
                    key = New("gf.dlg."), from = pair.from, to = pair.to, English = "", reviewedSource = "",
                    targetVersion = New("en."), note = ""
                }).ToArray()
            };
            next.edition = source.Edition;
            for (int i = 0; i < next.rows.Length; i++)
            {
                var row = next.rows[i];
                if (row.Chinese == source.Chinese[i]) continue;
                row.Chinese = source.Chinese[i];
                row.sourceVersion = New("zh.");
            }
            next.Match(source);
            return next;
        }

        internal void Validate()
        {
            bool valid = Chapter ? Scope != null && carrierVersion?.Length == 64 &&
                (!useWait || Unified && float.IsFinite(waitSeconds) && waitSeconds > 0) &&
                (string.IsNullOrEmpty(importedPilot) || Unified && importedPilot.Length == 64 && importedPilot.All(Uri.IsHexDigit)) :
                schema == "director-yuri-translation/1" && document == Original && carrierVersion == Carrier && rows?.Length == Links.Length;
            Require(valid && registry == WorkbenchCatalog.AuthoringManifest && edition?.Length == 64 &&
                rows?.Length is > 0 and <= WorkbenchLocaleChapter.Limit && rows.All(r => r != null) &&
                rows.Select(r => r.key).Distinct().Count() == rows.Length &&
                rows.Select(r => r.from).Distinct().Count() == rows.Length &&
                rows.Where(r => r.tableId != 0).Select(r => r.tableId).Distinct().Count() == rows.Count(r => r.tableId != 0),
                "本地化来源、表结构或身份有冲突，已停止更新。");
            var references = rows.Where(r => !string.IsNullOrEmpty(r.referenceUnit)).ToArray();
            Require(references.Select(r => r.referenceUnit).Distinct().Count() == references.Length &&
                references.All(r => HasChapterIdentity && document != WorkbenchBranchReview.Resource && r.to == "" &&
                    r.referenceUnit.StartsWith("en:", StringComparison.Ordinal) && !r.referenceUnit.Any(char.IsWhiteSpace) &&
                    !string.IsNullOrEmpty(r.English)), "引用来源重复或不完整，请保留已有版本并核对。");
            if (Unified) Require(Links.All(l => rows.Any(r => r.from == Origin(l.from))), "原有双语片段不能缺项。");
            for (int i = 0; i < rows.Length; i++)
            {
                Row r = rows[i];
                bool linked = Chapter ? !string.IsNullOrWhiteSpace(r.from) && r.to == Destination(document, r.from, r.originalLine, r.speaker) &&
                    !string.IsNullOrWhiteSpace(r.speaker) && r.originalLine > 0 :
                    r.from == Links[i].from && r.to == Links[i].to;
                Require(linked && Token(r.key, "gf.dlg.") &&
                    Token(r.sourceVersion, "zh.") && Token(r.targetVersion, "en.") &&
                    (r.reviewedSource == "" || Token(r.reviewedSource, "zh.")) && ValidNote(r.note) &&
                    r.English != null && !string.IsNullOrWhiteSpace(r.Chinese), $"第 {i + 1} 个表项的对应关系不可信。");
            }
        }

        internal void Match(WorkbenchYuriExcerpt source)
        {
            Validate();
            Require(!Chapter && edition == source.Edition && rows.Select(r => r.Chinese).SequenceEqual(source.Chinese),
                "中文草稿版本已变化，请先重新核对本地化。");
            for (int i = 0; i < rows.Length; i++)
                if (rows[i].English.Length > 0) source.EnglishRow(i, rows[i].English);
            source.Wait(Timing);
        }
    }
}
