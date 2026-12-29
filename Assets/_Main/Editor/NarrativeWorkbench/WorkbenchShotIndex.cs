using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchManuscript;

namespace Goldfish.Narrative.Editor
{
    // Read-only projection of Designer SourceRows and the enabled H01 manifest entries.
    // Coordinates describe a verified identity. They never select a row on their own.
    internal sealed class WorkbenchShotIndex
    {
        internal sealed class Source
        {
            internal readonly string Scene, LineId, Key, Draft, Document, Word, File, OriginalId, Version, Digest;
            internal readonly int Row, Paragraph;
            internal readonly string CueId, ImageId, Title, Content, ImageGuid;
            internal readonly bool Immediate;
            internal readonly float Speed;
            internal Source(string[] f)
            {
                Scene = f[0]; LineId = f[1]; Key = f[2]; Draft = f[3]; Row = int.Parse(f[4]);
                Document = f[5]; Paragraph = int.Parse(f[6]); Word = f[7]; File = f[8];
                OriginalId = f[9]; Version = f[10]; Digest = f[11];
                if (f.Length == 12) { CueId = ""; return; }
                if (f.Length != 19) throw new FormatException();
                ImageGuid = f[18];
                CueId = f[12]; ImageId = f[13];
                Title = f[14]; Content = f[17];
                Immediate = f[15] == "immediate";
                Speed = f[15] == "fade" ? float.Parse(f[16], System.Globalization.CultureInfo.InvariantCulture) : 1;
                if (CueId != "" && !Immediate && f[15] != "fade") throw new FormatException();
            }
            internal string Mark => Document + (Word == "" ? " 行" : " ¶") + Paragraph;
            internal bool NeedsCastReview => Document == "D05" && Paragraph is 78 or 80 or 84 or 100 or 106;
            internal string Short => $"{Draft} · 原{Row} · {Mark}";
            internal string Full => Short + (Word == "" ? "" : " · Word " + Word) +
                "\n" + File + "\n" + OriginalId + " · " + Version;
        }

        private static readonly Dictionary<string, Source> sources = Load();
        private static Dictionary<string, Source> Load()
        {
            try
            {
                return File.ReadLines("Assets/_Main/Editor/NarrativeWorkbench/WorkbenchH01.txt")
                    .Select(s => new Source(s.Split('\t'))).ToDictionary(s => s.LineId);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Director source index unavailable: " + e.Message);
                return new();
            }
        }

        internal static IEnumerable<Source> Manifest(string scene) =>
            sources.Values.Where(s => s.Scene == scene && s.CueId != "").OrderBy(s => s.Row);

        internal static Source Resolve(string scene, Line row)
        {
            if (!sources.TryGetValue(row.id, out var source) || source.Scene != scene ||
                source.Key != (row.key ?? "") || source.Digest != WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(row.raw))) return null;
            return source;
        }

        internal enum Role { Other, Cast, Narration, Pending, Source }
        internal static Role Classify(string scene, Line row, WorkbenchCatalog catalog)
        {
            if (!row.Speech) return Role.Other;
            if (row.pendingCast) return Role.Pending;
            if (row.actor == "narrator") return Role.Narration;
            if (row.actor != "") return Known(catalog, row.actor) ? Role.Cast : Role.Source;
            return !row.narrationConfirmed && Resolve(scene, row)?.NeedsCastReview == true
                ? Role.Source : Role.Narration;
        }

        internal sealed class Shot
        {
            internal int Index, First = -1, Last = -1;
            internal Slot Slot;
            internal string Name, Status, Range;
            internal bool Uncertain;
            internal Texture2D Image;
            internal string Label => $"{Name} · {Range} · {WorkbenchSceneMedia.Describe(Slot)} · {Status}";
        }

        internal readonly Dictionary<int, Shot> Shots = new();
        internal readonly Dictionary<int, List<Shot>> Active = new();
        internal readonly Source[] Origins;
        internal readonly string[] Positions;
        private readonly WorkbenchManuscript doc;
        private readonly WorkbenchCatalog catalog;

        internal WorkbenchShotIndex(WorkbenchManuscript manuscript, WorkbenchCatalog assets)
        {
            doc = manuscript;
            catalog = assets;
            Origins = new Source[doc.lines.Count];
            Positions = new string[doc.lines.Count];
            var layers = new Dictionary<(string panel, int layer), Shot>();
            for (int i = 0; i < doc.lines.Count; i++)
            {
                var line = doc.lines[i];
                var source = Origins[i] = Resolve(doc.id, line);
                string original = source?.Short ?? (line.original > 0 ? $"原{line.original}" :
                    line.importRow > 0 ? $"导入行{line.importRow}" : sources.ContainsKey(line.id) ? "来源待核" : "");
                Positions[i] = (original == "" ? "" : original + " · ") + $"稿{i + 1}";
                if (line.slots.Length == 1)
                {
                    var shot = Build(i, line.slots[0]);
                    Shots.Add(i, shot);
                    layers[(shot.Slot.panel.ToLowerInvariant(), shot.Slot.layer)] = shot;
                }
                else if (line.Speech)
                {
                    foreach (var shot in layers.Values)
                    {
                        if (shot.First < 0) shot.First = i;
                        shot.Last = i;
                    }
                }
                else if (line.kind is not ("空行" or "注释") && !Clear(line, i, layers))
                {
                    foreach (var shot in layers.Values) shot.Uncertain = true;
                    layers.Clear();
                }
                if (layers.Count > 0) Active[i] = layers.Values.OrderByDescending(s => s.Index).ToList();
            }
            foreach (var shot in Shots.Values) shot.Range = Coverage(shot);
        }

        private bool Clear(Line line, int index, Dictionary<(string panel, int layer), Shot> layers)
        {
            try
            {
                var calls = catalog.Commands.Project("Director/Scene", index + 1, line.raw);
                if (calls.Count != 1) return false;
                var cue = new Cue(calls[0], line.raw);
                if (cue.Supported && cue.Operation is "wait" or "playsong" or "playsfx" or "stopsong" or "stopsfx" &&
                    !DIALOGUE.DialogueParser.Parse(line.raw).hasDialogue) return true;
                if (!cue.Supported || cue.Operation != "clearlayermedia" ||
                    DIALOGUE.DialogueParser.Parse(line.raw).hasDialogue) return false;
                var panel = cue.Get<string>("panel")?.ToLowerInvariant();
                if (panel == null || cue.Value("layer")?.Value is not int depth) return false;
                foreach (var key in layers.Keys.Where(k => k.panel == panel && (depth < 0 || k.layer == depth)).ToArray())
                    layers.Remove(key);
                return true;
            }
            catch (Exception) { return false; }
        }

        private string Coverage(Shot shot)
        {
            if (shot.Uncertain) return "范围待核";
            int a = shot.First, b = shot.Last;
            if (a < 0) return "无覆盖对白";
            var start = Origins[a];
            var end = Origins[b];
            if (start != null && end != null && start.Document == end.Document)
            {
                int expected = start.Paragraph;
                for (int i = a; i <= b; ++i)
                    if (doc.lines[i].Speech && (Origins[i]?.Document != start.Document || Origins[i].Paragraph != expected++))
                        return $"稿{a + 1}–{b + 1} · 来源不连续";
                return start.Mark + (a == b ? "" : "–" + end.Paragraph);
            }
            return $"稿{a + 1}–{b + 1}";
        }

        private Shot Build(int index, Slot slot)
        {
            var card = doc.cards.Find(c => c.id == slot.plate);
            var shot = new Shot { Index = index, Slot = slot, Name = card?.name ?? slot.media };
            if (card != null && !string.IsNullOrEmpty(card.purpose))
            {
                string title = card.purpose.Split('。', '\n', '\r')[0];
                shot.Name += " · " + (title.Length > 18 ? title.Substring(0, 18) + "…" : title);
            }
            if (card != null && string.IsNullOrEmpty(slot.image)) { shot.Status = "文字占位"; return shot; }
            if (catalog == null) { shot.Status = "未核对引用"; return shot; }
            try
            {
                if (card != null) shot.Image = WorkbenchSceneMedia.Image(slot.image, slot.stamp);
                else
                {
                    string path = catalog.AssetPath<Texture2D>(FilePaths.resources_backgroundImages, slot.media);
                    if (path != null) shot.Image = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
                if (!shot.Image) { shot.Status = "缺图或非静图"; return shot; }
                string id = shot.Image.name;
                if (!shot.Name.Contains(id)) shot.Name = id + " · " + shot.Name;
                shot.Status = AssetDatabase.GetAssetPath(shot.Image).StartsWith("Assets/_Main/Editor/GoldfishDirectorDraftOnly/", StringComparison.Ordinal)
                    ? "带字占位 · 已绑定" : "静图已绑定";
            }
            catch (Exception) { shot.Status = "引用失效"; }
            return shot;
        }
    }
}
