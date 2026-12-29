using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using COMMANDS;
using UnityEngine;

// One asset is the commit point for both languages. No dialogue row is inserted or rewritten.
[Serializable]
public sealed class PublishedAudio
{
    public const string Resource = "GoldfishPublishedAudio";
    public int schema = 1;
    public string previous = "";
    public List<Chapter> chapters = new();

    [Serializable]
    public sealed class Entry
    {
        public string lineId, chineseUnit, englishUnit;
        public int chineseLine, englishLine;
        public BankCue cue;
        public int Row(bool english) => english ? englishLine : chineseLine;
    }

    [Serializable]
    public sealed class Chapter
    {
        public string key, chinese, english, registry, bank;
        public int revision;
        public List<Entry> entries = new();
        public List<BankSound> sounds = new();
        public BankSound Sound(string id) => sounds.Find(s => s.id == id);

        public bool Valid()
        {
            if (string.IsNullOrEmpty(key) || chinese?.Length != 64 || english?.Length != 64 ||
                registry?.Length != 64 || bank?.Length != 64 || revision < 1 || entries == null ||
                sounds == null || entries.Count == 0 || entries.Count > 4096 ||
                sounds.Any(s => s == null || !s.enabled || !s.Valid || s.revision < 1 ||
                    (s.Channel < 0 ? s.loop : !s.loop)) ||
                sounds.Select(s => s.id).Distinct().Count() != sounds.Count) return false;
            var events = new HashSet<string>();
            var active = new Dictionary<string, BankSound>();
            int cn = 0, en = 0;
            Entry priorEntry = null;
            foreach (var item in entries)
            {
                var e = item?.cue;
                if (e == null || !e.Valid || !events.Add(e.id) || item.chineseLine < 1 || item.englishLine < 1 ||
                    item.chineseLine < cn || item.englishLine < en || (item.chineseLine == cn) != (item.englishLine == en) ||
                    !BankCue.Identity(item.lineId, "line.") || string.IsNullOrEmpty(e.binding) ||
                    item.chineseUnit?.StartsWith("zh-Hans:", StringComparison.Ordinal) != true ||
                    item.englishUnit?.StartsWith("en:", StringComparison.Ordinal) != true) return false;
                if (item.chineseLine == cn && (priorEntry.lineId != item.lineId ||
                    priorEntry.chineseUnit != item.chineseUnit || priorEntry.englishUnit != item.englishUnit ||
                    priorEntry.cue.after && !e.after)) return false;
                priorEntry = item;
                cn = item.chineseLine;
                en = item.englishLine;
                var sound = Sound(e.sound);
                if (sound == null || sound.kind != e.kind || sound.revision != e.soundRevision || e.bankRevision != revision)
                    return false;
                if (sound.Channel < 0)
                {
                    if (e.action != BankAction.Start) return false;
                    continue;
                }
                if (e.action != BankAction.Start)
                {
                    if (!active.TryGetValue(e.target, out var prior) || prior.Channel != sound.Channel ||
                        e.action == BankAction.Stop && prior.id != sound.id) return false;
                    active.Remove(e.target);
                }
                if (e.action == BankAction.Stop) continue;
                if (active.Values.Any(s => s.Channel == sound.Channel)) return false;
                active.Add(e.id, sound);
            }
            return active.Count == 0;
        }
    }

    public static PublishedAudio Read(string json)
    {
        var data = JsonUtility.FromJson<PublishedAudio>(json);
        if (data == null || data.schema != 1 || data.chapters == null || data.chapters.Any(c => c == null || !c.Valid()) ||
            data.chapters.Select(c => c.key).Distinct().Count() != data.chapters.Count ||
            data.chapters.SelectMany(c => c.entries).GroupBy(e => e.cue.id).Any(group => group.Count() > 1))
            throw new InvalidDataException("正式声音表结构或事件归属无效。");
        return data;
    }

    public Schedule Bind(string resource, string locale, string version, List<string> lines)
    {
        bool english = locale == "en";
        if (!english && locale != "zh-Hans") return null;
        var chapter = chapters.Find(c => resource == c.key + (english ? "_eng" : ""));
        if (chapter == null) return null;
        if ((english ? chapter.english : chapter.chinese) != version)
            throw new InvalidDataException("声音表与剧本版本不匹配。");
        var schedule = new Schedule { chapter = chapter, english = english, body = Digest(lines) };
        if (!schedule.Check(lines)) throw new InvalidDataException("声音素材或锚点已失效。");
        return schedule;
    }

    internal static Schedule Load(string resource, string locale, string version, List<string> lines)
    {
        var asset = Resources.Load<TextAsset>(Resource);
        if (!asset) return null;
        try { return Read(asset.text).Bind(resource, locale, version, lines); }
        catch (Exception e) { Debug.LogError("Rejected published audio for " + resource + " · " + e.Message); return null; }
    }

    private static string Digest(List<string> lines)
    {
        using var hash = System.Security.Cryptography.SHA256.Create();
        return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
    }

    // Legacy inline queues own their original edition. Restoring one grants no read credit.
    [Serializable]
    public sealed class Schedule
    {
        public Chapter chapter;
        public string body;
        public bool english;
        public int entered;
        [NonSerialized] private Dictionary<int, List<BankCue>> rows;
        internal bool Check(List<string> lines)
        {
            if (chapter == null || !chapter.Valid() || body != Digest(lines) ||
                chapter.sounds.Any(s => !BankAudioBinding.Resolve(s))) return false;
            rows = new();
            foreach (var entry in chapter.entries)
            {
                int row = entry.Row(english);
                if (row > lines.Count) return false;
                if (!rows.TryGetValue(row, out var list)) rows.Add(row, list = new());
                list.Add(entry.cue);
            }
            return true;
        }

        internal void Fire(int line, bool after)
        {
            if (!rows.TryGetValue(line, out var list)) return;
            if (!after && entered == line) return;
            entered = after ? 0 : line;
            foreach (var e in list)
                if (e.after == after) CommandManager.instance.Execute("bankcue", e.Argument());
        }

        internal BankSound Resolve(BankCue cue) => cue != null && chapter.entries.Exists(e => e.cue.id == cue.id &&
            e.cue.Argument() == cue.Argument()) ? chapter.Sound(cue.sound) : null;

        // Published sustained events form a closed sequence on root speech.
        // Check the recorded handles before the slot replaces the live session.
        internal bool MatchesActive(int progress, List<History.AudioData> audio)
        {
            var active = new Dictionary<string, BankSound>();
            foreach (var item in chapter.entries)
            {
                int line = item.Row(english);
                if (line > progress + 1 || line == progress + 1 && (entered != line || item.cue.after)) break;
                var e = item.cue;
                var sound = chapter.Sound(e.sound);
                if (sound.Channel < 0) continue;
                if (e.action != BankAction.Start) active.Remove(e.target);
                if (e.action != BankAction.Stop) active.Add(e.id, sound);
            }
            if (audio != null)
                foreach (var state in audio)
                {
                    if (string.IsNullOrEmpty(state.bankEvent)) continue;
                    if (!active.TryGetValue(state.bankEvent, out var sound) || state.bankSound != JsonUtility.ToJson(sound))
                        return false;
                    active.Remove(state.bankEvent);
                }
            return active.Count == 0;
        }

        internal static Schedule Restore(string data, List<string> lines, int progress)
        {
            if (string.IsNullOrEmpty(data)) return null;
            var result = JsonUtility.FromJson<Schedule>(data);
            if (result == null || !result.Check(lines) || result.entered != 0 &&
                (result.entered != progress + 1 || !result.rows.ContainsKey(result.entered)))
                throw new ArgumentException("Cannot restore audio schedule");
            return result;
        }
    }
}
