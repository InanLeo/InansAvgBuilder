using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;

namespace Goldfish.Narrative.Editor
{
    // A snapshot of physical rows. Never evaluate story expressions or execute a command.
    internal sealed class WorkbenchAudioAudit
    {
        internal sealed class Finding
        {
            internal string level, path, version, text, sound, scene, route;
            internal int line, column;
            internal string Location => $"{Path.GetFileNameWithoutExtension(path)}  {line} 行 {column} 列  ·  {version}";
        }
        private sealed class Chapter
        {
            internal string path, version;
            internal WorkbenchManuscript doc;
            internal Dictionary<int, List<BankCue>> events;
            internal PublishedAudio.Chapter release;
            internal WorkbenchScript script;
        }
        private sealed class Playing
        {
            internal Chapter chapter;
            internal int line, column, channel;
            internal string id, sound, clip, clipPath, destination;
            internal bool loop, legacy;
        }
        private sealed class Route
        {
            internal Chapter chapter;
            internal WorkbenchFlow.Node node;
            internal List<Playing> playing = new();
            internal List<string> queue = new();
            internal List<string> visited = new();
            internal string label = "";
            internal Route Fork(WorkbenchFlow.Node next) => new Route
            {
                chapter = chapter, node = next, playing = new(playing), queue = new(queue), visited = new(visited),
                label = label + " → 分支 " + (next.First.Index + 1)
            };
        }

        private readonly WorkbenchCatalog catalog = new();
        private readonly GoldfishAudioBank bank;
        private readonly Dictionary<string, Chapter> sources = new();
        private readonly HashSet<string> seen = new();
        private bool publishing;
        internal readonly List<Finding> findings = new();
        internal readonly HashSet<string> references = new();
        private readonly string menu = File.ReadAllText("Assets/Scenes/Main Menu.unity");
        internal WorkbenchAudioAudit(GoldfishAudioBank bank) => this.bank = bank;

        private void Report(string level, Chapter c, int line, int column, string text, string sound = "", string route = "")
        {
            string key = $"{level}|{c?.path}|{c?.doc?.id}|{line}|{column}|{text}|{sound}|{route}";
            if (!seen.Add(key)) return;
            findings.Add(new Finding { level = level, path = c?.path ?? PathName, version = c?.version ?? "库 " + bank.revision,
                scene = c?.doc?.id, line = line, column = column, sound = sound, text = text, route = route });
        }

        private void RouteRisk(Chapter c, int line, int column, string text, string sound = "", string route = "")
        {
            if (publishing) throw new InvalidDataException($"{c.path} · 第 {line} 行 {column} 列 · {text} · {route}");
            Report("风险", c, line, column, text, sound, route);
        }

        internal void Scan(WorkbenchManuscript current = null)
        {
            foreach (var s in bank.sounds)
            {
                if (s.ReplacementRequired) Report("提示", null, 0, 0, Display(s) + " · PLACEHOLDER，仅可预演", s.id);
                string reason = Problem(s, catalog);
                if (reason != null || bank.Find(s.id) == null)
                    Report(s.enabled ? "错误" : "提示", null, 0, 0, s.title + " · " + (reason ?? "身份重复"), s.id);
            }
            foreach (string path in Paths())
                if (bank.sounds.All(s => s.guid != AssetDatabase.AssetPathToGUID(path)))
                    Report("风险", null, 0, 0, "未登记素材 · " + path);
            var published = PublishedAudio.Read(WorkbenchPair.Imported(PublishedAudio.Resource).text);
            foreach (var chapter in published.chapters)
                foreach (bool english in new[] { false, true }) Attach(chapter, english);
            Follow(Read(catalog.StartingPath));
            var alternate = catalog.Alternate(catalog.StartingPath);
            if (alternate == null) Report("错误", null, 0, 0, "缺少英文起点");
            else Follow(Read(alternate));
            CompareLanguages();
            if (current != null) Draft(current);
            const string folder = "GoldfishDirector/Scenes";
            if (Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0)
                foreach (string path in Directory.GetFiles(folder, "scene.*.json"))
                {
                    if (Path.GetFileNameWithoutExtension(path) == current?.id) continue;
                    try
                    {
                        var doc = JsonUtility.FromJson<WorkbenchManuscript>(System.Text.Encoding.UTF8.GetString(
                            WorkbenchLocaleJournal.Read(path, WorkbenchManuscript.Bytes)));
                        doc.Validate();
                        if (Path.GetFileNameWithoutExtension(path) != doc.id) throw new InvalidDataException();
                        if (doc.lines.Any(l => l.sounds.Count > 0)) Draft(doc);
                    }
                    catch (Exception) { Report("风险", null, 0, 0, "无法核对工作稿 · " + path); }
                }
            foreach (var s in bank.sounds.Where(s => !references.Contains(s.id)))
                Report("提示", null, 0, 0, s.title + " · 在本次核查的剧本及工作稿中未找到引用", s.id);
        }

        internal void Draft(WorkbenchManuscript doc)
        {
            doc.Validate();
            string path = doc.document == "" ? doc.title : "Assets/_Main/Resources/" + doc.document + ".txt";
            var chapter = new Chapter { path = path, doc = doc, version = "工作稿 " + doc.title + " · " +
                WorkbenchExchange.Hash(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(doc))).Substring(0, 8) };
            // Unquoted option markers can look like narration to the plain-text importer.
            // Preserve the authored control syntax for the flow parser.
            Index(chapter, doc.lines.Select(l => l.raw.TrimStart().StartsWith("-") ? l.raw : l.Render));
            Follow(chapter);
        }

        private Chapter Read(string path)
        {
            if (sources.TryGetValue(path, out var chapter)) return chapter;
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            var bytes = File.ReadAllBytes(path);
            chapter = new Chapter { path = path, version = WorkbenchCatalog.Locale(path) + " · " +
                WorkbenchExchange.Hash(asset.bytes).Substring(0, 8) };
            sources.Add(path, chapter);
            if (!bytes.SequenceEqual(asset.bytes)) Report("错误", chapter, 1, 1, "导入版本与磁盘不一致");
            string[] imported = asset.text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var decoded = WorkbenchDraft.Decode(bytes, out _, out _).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            Index(chapter, imported);
            for (int i = 0; i < Math.Min(decoded.Length, imported.Length); i++)
            {
                if (decoded[i] == imported[i]) continue;
                foreach (var call in catalog.Commands.Project(WorkbenchCatalog.Key(path), i + 1, decoded[i]))
                {
                    var original = new Cue(call, decoded[i]);
                    if (!original.Sound) continue;
                    var actual = chapter.script.Beats[i].Cues.FirstOrDefault(x => x.Call.Ordinal == call.Ordinal);
                    if (actual?.Call.Raw == call.Raw) continue;
                    original.Inspect(catalog, path, _ => { }, _ => { });
                    var entry = Lookup(original);
                    if (entry != null) references.Add(entry.id);
                    findings.RemoveAll(f => f.path == path && f.line == i + 1 && f.column == call.Column &&
                        f.text.StartsWith("找不到导入资源"));
                    Report("错误", chapter, i + 1, call.Column, $"导入编码或引用异常 · 原文 {call.Raw} → 导入 {actual?.Call.Raw ?? "无法识别"}",
                        entry?.id);
                }
            }
            return chapter;
        }

        private void Index(Chapter chapter, IEnumerable<string> lines)
        {
            var temp = WorkbenchDraft.AudioStructure(chapter.path, lines);
            try { chapter.script = new WorkbenchScript(temp, catalog); }
            finally { UnityEngine.Object.DestroyImmediate(temp); }
            foreach (var issue in chapter.script.Issues)
                if (issue.Message.Contains("区块") || issue.Message.Contains("花括号"))
                    RouteRisk(chapter, issue.Index + 1, 1, "分支结构未确认 · " + issue.Message);
            foreach (var beat in chapter.script.Beats)
            {
                int line = beat.Index + 1;
                if (chapter.doc != null)
                    foreach (var e in chapter.doc.lines[beat.Index].sounds)
                    {
                        CheckEvent(chapter, line, 1, e);
                        if (beat.Structural || e.after && beat.Kind is BeatKind.End or BeatKind.Load)
                            Report("风险", chapter, line, 1, "结构行或跳转后的触发位置可能不可达", e.sound);
                    }
                foreach (var cue in beat.Cues)
                {
                    int column = cue.Call.Column;
                    if (cue.Operation == "bankcue") { CheckEvent(chapter, line, column, BankCue.Parse(cue.Get<string>("cue"))); continue; }
                    if (cue.Operation == "stop" || !cue.Supported && (cue.Sound || cue.Operation.StartsWith("stop") ||
                        cue.Operation.StartsWith("plays") || cue.Operation.StartsWith("playamb") ||
                        cue.Operation.StartsWith("playvo") || cue.Operation == "load"))
                    { Report("错误", chapter, line, column, "未注册或参数无效 · " + cue.Call.Raw); continue; }
                    if (cue.Operation == "setlayermedia" && cue.Get<bool>("audio"))
                        Report("提示", chapter, line, column, "画面媒体启用了声音，请独立核对 · " + cue.Call.Raw);
                    if (!cue.Sound) continue;
                    if (!cue.Audio) { Report("引用", chapter, line, column, "旧停止 · " + cue.Call.Raw); continue; }
                    var entry = Lookup(cue);
                    if (entry == null)
                    {
                        Report(cue.AssetPath == null ? "错误" : "风险", chapter, line, column,
                            (cue.AssetPath == null ? "找不到导入资源 · " : "未登记或有多种配置 · ") + cue.Call.Raw);
                        continue;
                    }
                    references.Add(entry.id);
                    bool track = cue.Operation is "playsong" or "playambience";
                    var kind = cue.Operation switch { "playvoice" => BankKind.Voice, "playambience" => BankKind.Ambience,
                        "playsong" => BankKind.Music, _ => BankKind.Effect };
                    bool differs = !entry.enabled || kind != entry.kind || cue.Loop != entry.loop ||
                        cue.Amount != entry.volume || cue.Get<float>("pitch") != entry.pitch ||
                        (track ? cue.Channel != entry.Channel || cue.Get<float>("startVolume") != entry.Initial ||
                        entry.fadeIn != Mathf.Abs(cue.Amount - cue.Get<float>("startVolume")) / AudioManager.TRACK_TRANSITION_SPEED ||
                        entry.fadeOut != cue.Amount / AudioManager.TRACK_TRANSITION_SPEED : entry.Channel >= 0 || entry.fadeIn != 0 || entry.fadeOut != 0);
                    Report(differs ? "风险" : "引用", chapter, line, column,
                        (differs ? "旧参数与默认值不同，保留原文 · " : "旧调用 · ") + cue.Call.Raw + "\n" + Summary(entry), entry.id);
                }
            }
        }

        private void CheckEvent(Chapter c, int line, int column, BankCue e)
        {
            var sound = e == null ? null : bank.Find(e.sound);
            if (e != null) references.Add(e.sound);
            if (sound == null || !sound.enabled || !sound.Valid || sound.kind != e.kind)
                Report("错误", c, line, column, "事件身份缺失、已停用或分类不符 · " + e?.sound, e?.sound);
            else if (sound.ReplacementRequired)
                RouteRisk(c, line, column, Display(sound) + " · 占位音禁止正式发布 · " + e.id, e.sound);
            else Report("引用", c, line, column, $"{(e.after ? "行后" : "行前")}{Actions[(int)e.action]} · {sound.title} · {e.id}", e.sound);
        }

        private BankSound Lookup(Cue cue)
        {
            if (cue.AssetPath == null) return null;
            string guid = AssetDatabase.AssetPathToGUID(cue.AssetPath);
            var matches = bank.sounds.Where(s => s.guid == guid && s.legacyKey == cue.Key).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        private void CompareLanguages()
        {
            foreach (var cn in sources.Values.Where(s => WorkbenchCatalog.Locale(s.path) == "zh-Hans"))
            {
                string enPath = catalog.Alternate(cn.path);
                if (enPath == null || !sources.TryGetValue(enPath, out var en))
                { Report("风险", cn, 1, 1, "英文路线未抵达对应章节"); continue; }
                Cue[] Sequence(Chapter c) => c.script.Beats.SelectMany(b => b.Cues).Where(x => x.Sound || x.Operation == "stop").ToArray();
                var left = Sequence(cn);
                var right = Sequence(en);
                // Align operations independently of dialogue row numbers.
                int i = 0, j = 0;
                while (i < left.Length || j < right.Length)
                {
                    var a = left.ElementAtOrDefault(i);
                    var b = right.ElementAtOrDefault(j);
                    if (a != null && b != null && a.Operation == b.Operation &&
                        (string.Equals(a.Call.Raw.Trim(), b.Call.Raw.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        a.Supported && b.Supported && a.Sound && a.Call.Values.Select(v => v.Value)
                            .SequenceEqual(b.Call.Values.Select(v => v.Value)))) { i++; j++; continue; }
                    if (a == null || b != null && a.Operation != b.Operation && right.ElementAtOrDefault(j + 1)?.Operation == a.Operation)
                    { Report("风险", en, b.Call.Line, b.Call.Column, "英文独有调用 · " + b.Call.Raw); j++; continue; }
                    if (b == null || a.Operation != b.Operation && left.ElementAtOrDefault(i + 1)?.Operation == b.Operation)
                    { Report("风险", cn, a.Call.Line, a.Call.Column, "中文独有调用 · " + a.Call.Raw); i++; continue; }
                    Report("风险", cn, a.Call.Line, a.Call.Column, $"双语声音不同 · {a.Call.Raw} ↔ 英文第 {b.Call.Line} 行 {b.Call.Raw}");
                    i++; j++;
                }
            }
        }

        private void Attach(PublishedAudio.Chapter chapter, bool english)
        {
            string path = "Assets/_Main/Resources/" + chapter.key + (english ? "_eng" : "") + ".txt";
            var c = Read(path);
            if (WorkbenchExchange.Hash(File.ReadAllBytes(path)) != (english ? chapter.english : chapter.chinese))
            {
                if (publishing) throw new InvalidDataException("正式声音来源已变化 · " + path);
                Report("错误", c, 1, 1, "正式声音表来源已变化，不能绑定。");
                return;
            }
            c.release = chapter;
            c.events = chapter.entries.GroupBy(e => e.Row(english)).ToDictionary(g => g.Key, g => g.Select(e => e.cue).ToList());
            foreach (var entry in chapter.entries)
            {
                var sound = chapter.Sound(entry.cue.sound);
                references.Add(sound.id);
                string error = Problem(sound, catalog);
                if (error != null && publishing) throw new InvalidDataException(sound.title + " · " + error);
                Report(error == null ? "引用" : "错误", c, entry.Row(english), 1,
                    $"已发布 · 库 {chapter.revision} 版 · {Actions[(int)entry.cue.action]} · {sound.title} · {error}", sound.id);
            }
        }

        internal void VerifyPublication(PublishedAudio published)
        {
            publishing = true;
            foreach (bool english in new[] { false, true })
            {
                string start = english ? catalog.Alternate(catalog.StartingPath) : catalog.StartingPath;
                if (start == null) throw new InvalidDataException("缺少双语路线起点。");
                foreach (var chapter in published.chapters) Attach(chapter, english);
                Follow(Read(start));
                foreach (var chapter in published.chapters)
                    foreach (var item in chapter.entries)
                        if (!reached.Contains((english, item.cue.id))) throw new InvalidDataException("路线未到达声音事件 · " + item.cue.id);
            }
        }
        private readonly HashSet<(bool, string)> reached = new();

        private void Follow(Chapter initial)
        {
            var work = new Queue<Route>();
            work.Enqueue(new Route { chapter = initial, node = initial.script.Flow.Nodes.FirstOrDefault(),
                visited = new() { initial.path }, label = Path.GetFileNameWithoutExtension(initial.path) });
            int budget = 8192;
            while (work.Count > 0)
            {
                var r = work.Dequeue();
                var c = r.chapter;
                var n = r.node;
                if (--budget < 0) { RouteRisk(c, 1, 1, "分支数量超过本次核查上限，未穷尽"); return; }
                bool interrupted = false;
                if (n != null)
                {
                    for (int i = n.First.Index; i <= n.Last && !interrupted; ++i)
                    {
                        var beat = c.script.Beats[i];
                        var score = c.doc?.lines[i].sounds;
                        if (c.events != null) c.events.TryGetValue(i + 1, out score);
                        if (score != null) foreach (var e in score.Where(e => !e.after)) Apply(r, i + 1, 1, e);
                        foreach (var cue in beat.Cues)
                        {
                            if (cue.Operation == "mainsecene") { Finish(r, true); interrupted = true; break; }
                            if (cue.Operation == "load")
                            {
                                if (cue.Target == null || !cue.Supported)
                                { RouteRisk(c, i + 1, cue.Call.Column, "无法确定跳转目的地", "", r.label); interrupted = true; break; }
                                if (cue.Get<bool>("enqueue")) { r.queue.Add(cue.Target); continue; }
                                r.queue.Clear();
                                Transfer(work, r, cue.Target, i + 1);
                                interrupted = true;
                                break;
                            }
                            if (cue.Operation == "bankcue") Apply(r, i + 1, cue.Call.Column, BankCue.Parse(cue.Get<string>("cue")));
                            else if (cue.Sound && cue.Supported) Legacy(r, cue);
                        }
                        if (!interrupted && score != null) foreach (var e in score.Where(e => e.after)) Apply(r, i + 1, 1, e);
                    }
                    if (interrupted) continue;
                    if (n.Next.Count > 1) { foreach (var next in n.Next) work.Enqueue(r.Fork(next)); continue; }
                    if (n.Next.Count == 1) { r.node = n.Next[0]; work.Enqueue(r); continue; }
                }
                if (r.queue.Count == 0) Finish(r, false);
                else { string next = r.queue[0]; r.queue.RemoveAt(0); Transfer(work, r, next, c.script.Beats.Count); }
            }
        }

        private void Transfer(Queue<Route> work, Route r, string path, int line)
        {
            if (r.visited.Contains(path) || r.visited.Count >= 64)
            { RouteRisk(r.chapter, line, 1, "章节循环或过深，后续待核对", "", r.label); return; }
            foreach (var h in r.playing.Where(h => h.loop))
            {
                bool declared = h.chapter == r.chapter && h.destination == WorkbenchCatalog.Key(path);
                if (!declared && publishing) throw new InvalidDataException("未声明跨章延续 · " + h.clip + " · " + r.label);
                Report(declared ? "延续" : "风险", h.chapter, h.line, h.column,
                    (declared ? "已声明延续至 " : "未声明跨章延续至 ") + Path.GetFileNameWithoutExtension(path), h.sound, r.label);
            }
            r.visited.Add(path);
            r.label += " → " + Path.GetFileNameWithoutExtension(path);
            r.chapter = Read(path);
            r.node = r.chapter.script.Flow.Nodes.FirstOrDefault();
            work.Enqueue(r);
        }

        private void Finish(Route r, bool toMenu)
        {
            foreach (var h in r.playing.Where(h => h.loop))
            {
                bool handoff = toMenu && h.legacy && h.channel == 1 && h.clip == "The_Wake_maou_bgm_piano41" &&
                    h.chapter == r.chapter && Path.GetFileNameWithoutExtension(r.chapter.path) is "Natasha Dream DEMO" or "Natasha Dream DEMO_eng" &&
                    menu.Contains("menuMusic: {fileID: 8300000, guid: " + AssetDatabase.AssetPathToGUID(h.clipPath) + ",");
                if (!handoff && publishing) throw new InvalidDataException("未闭合的循环 · " + h.clip + " · " + r.label);
                Report(handoff ? "延续" : "风险", h.chapter, h.line, h.column,
                    h.clip + (handoff ? " · 现有结尾进入菜单，沿用同一音乐" : " · 路线结束仍在循环，缺少停止或替换"), h.sound, r.label);
            }
        }

        private void Apply(Route r, int line, int column, BankCue e)
        {
            if (e != null && r.chapter.events != null) reached.Add((WorkbenchCatalog.Locale(r.chapter.path) == "en", e.id));
            var s = e == null ? null : r.chapter.release?.Sound(e.sound) ?? bank.Find(e.sound);
            if (s == null || s.kind != e.kind || !s.enabled || !s.Valid) return;
            if (e.action != BankAction.Start)
            {
                var old = r.playing.Find(h => h.id == e.target);
                if (old == null || old.channel != s.Channel || (old.chapter.release?.Sound(old.sound) ?? bank.Find(old.sound))?.kind != s.kind ||
                    e.action == BankAction.Stop && old.sound != s.id)
                { RouteRisk(r.chapter, line, column, "本分支没有匹配的启动事件 · " + e.target, s.id, r.label); return; }
                r.playing.Remove(old);
                if (e.action == BankAction.Stop) return;
            }
            if (s.Channel >= 0) r.playing.RemoveAll(h => h.channel == s.Channel);
            else
            {
                var matches = r.playing.Where(h => !h.legacy && h.sound == s.id).ToList();
                if (matches.Count >= s.limit) r.playing.Remove(matches[0]);
            }
            r.playing.Add(new Playing { chapter = r.chapter, line = line, column = column, channel = s.Channel,
                clip = Path.GetFileName(s.resource), sound = s.id, id = e.id, loop = s.loop, destination = e.continueTo });
        }

        private void Legacy(Route r, Cue cue)
        {
            bool sustained = cue.Operation is "playsong" or "playambience";
            if (cue.Audio)
            {
                if (cue.AssetPath == null) return;
                string name = Path.GetFileNameWithoutExtension(cue.AssetPath);
                if (sustained)
                {
                    if (r.playing.Any(h => h.legacy && h.channel == cue.Channel && h.clip == name))
                    { Report("提示", r.chapter, cue.Call.Line, cue.Call.Column, "同名旧音轨复用，参数可能不更新", "", r.label); return; }
                    r.playing.RemoveAll(h => h.channel == cue.Channel);
                }
                r.playing.Add(new Playing { legacy = true, chapter = r.chapter, line = cue.Call.Line, column = cue.Call.Column,
                    clip = name, clipPath = cue.AssetPath, sound = Lookup(cue)?.id, loop = cue.Loop, channel = sustained ? cue.Channel : -1 });
                return;
            }
            bool effect = cue.Operation is "stopsfx" or "stopvoice";
            var matches = r.playing.Where(h => effect ?
                h.channel < 0 && string.Equals(h.clip, cue.Get<string>("key"), StringComparison.OrdinalIgnoreCase) :
                cue.Value("track")?.Value is int n ? h.channel == n :
                h.channel >= 0 && string.Equals(h.clip, cue.Get<string>("track"), StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count != 1)
                RouteRisk(r.chapter, cue.Call.Line, cue.Call.Column, (matches.Count == 0 ?
                    "本路线未发现停止目标 · " : "同名停止目标不唯一 · ") + cue.Call.Raw, "", r.label);
            if (matches.Count > 0)
            {
                var h = matches[0];
                Report("引用", r.chapter, cue.Call.Line, cue.Call.Column, $"停止第 {h.line} 行启动的 {h.clip}", h.sound, r.label);
                r.playing.Remove(h);
            }
        }
    }
}
