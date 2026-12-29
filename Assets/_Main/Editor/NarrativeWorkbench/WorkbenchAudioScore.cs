using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal static class WorkbenchAudioScore
    {
        internal static string Describe(BankCue e) =>
            $"  ♪ {(e.after ? "行后" : "行前")}{Actions[(int)e.action]} · {(Saved?.Find(e.sound) is BankSound sound ? Display(sound) : e.sound)}" +
            $"  {e.id.Substring(4, 6)}" + (e.action == BankAction.Start ? "" : " → " + e.target.Substring(4, 6)) +
            (string.IsNullOrEmpty(e.continueTo) ? "" : "  延续至 " + e.continueTo);

        internal static BankCue Add(WorkbenchSceneDraft draft, int line, BankSound sound, BankAction action,
            BankCue target, bool after, string destination)
        {
            Require(sound != null && sound.enabled && sound.Valid, "请在音频库选择已启用的声音。");
            var cue = new BankCue { sound = sound.id, action = action, kind = sound.kind,
                target = target?.id ?? "", after = after, continueTo = sound.loop && action != BankAction.Stop ? destination : "" };
            WorkbenchAudioPublication.Pin(cue, sound);
            draft.Change("安排声音", doc => doc.lines[line - 1].sounds.Add(cue));
            return cue;
        }

        internal static void Emit(List<string> lines, WorkbenchManuscript.Line row, bool after, bool earlier = false)
        {
            foreach (var cue in row.sounds.Where(e => e.after == after))
            {
                var sound = Saved?.Find(cue.sound);
                Require(sound != null && sound.enabled && sound.kind == cue.kind && sound.Valid,
                    "声音缺失、分类改变或已停用，请先核查。");
                if (earlier && !sound.loop && sound.Channel < 0) continue;
                lines.Add(cue.Command());
            }
        }

        internal sealed class Issue
        {
            internal string Message, Target;
            internal int Start;
        }

        internal static Issue Check(WorkbenchManuscript doc, int first, int last)
        {
            var bank = Saved;
            return Check(doc, first, last, id => bank?.Find(id));
        }

        internal static Issue Check(WorkbenchManuscript doc, int first, int last, Func<string, BankSound> lookup)
        {
            Require(first > 0 && first <= last && last <= doc.lines.Count, "选段超出工作稿。");
            var events = doc.lines.SelectMany((line, i) => line.sounds.OrderBy(e => e.after)
                .Select(e => (cue: e, number: i + 1))).ToList();
            var byId = events.ToDictionary(x => x.cue.id);
            var active = new HashSet<string>();
            var retired = new Dictionary<string, string>();
            Issue missing = null;
            foreach (var (cue, number) in events)
            {
                if (number > last) break;
                bool selected = number >= first;
                var sound = lookup(cue.sound);
                Issue Problem(string text) => new Issue { Message = $"稿{number} · {cue.id.Substring(4, 6)} · {text}" };
                if (selected && (sound == null || !sound.enabled || !sound.Valid || sound.kind != cue.kind))
                    return Problem("声音缺失、停用或分类改变。");
                if (cue.action != BankAction.Start)
                {
                    if (selected)
                    {
                        if (!byId.TryGetValue(cue.target, out var start)) return Problem("目标已删除或不存在 · " + cue.target);
                        var prior = lookup(start.cue.sound);
                        if (start.cue.action == BankAction.Stop || prior == null || !prior.enabled || !prior.Valid ||
                            prior.kind != start.cue.kind || prior.kind != cue.kind || prior.Channel != sound.Channel ||
                            cue.action == BankAction.Stop && prior.id != sound.id)
                            return Problem("启动目标类型、音层或资源不匹配 · 稿" + start.number);
                        if (!active.Contains(cue.target))
                            return Problem(retired.TryGetValue(cue.target, out string why) ? why : "启动目标尚未执行 · 稿" + start.number);
                        if (start.number < first && (missing == null || start.number < missing.Start))
                        {
                            var origin = WorkbenchShotIndex.Resolve(doc.id, doc.lines[start.number - 1]);
                            missing = Problem($"{Actions[(int)cue.action]} · {prior.title} 的启动在选段外 · {origin?.Short} 稿{start.number}" +
                                (start.cue.after ? "行后" : "行前") + " · " + cue.target);
                            missing.Start = start.number;
                            missing.Target = cue.target;
                        }
                    }
                    if (active.Remove(cue.target)) retired[cue.target] =
                        $"启动目标已在稿{number}" + (cue.action == BankAction.Stop ? "停止" : "被替换");
                }
                if (cue.action == BankAction.Stop || sound == null) continue;
                if (sound.Channel >= 0)
                    foreach (var id in active.Where(id => lookup(byId[id].cue.sound)?.Channel == sound.Channel).ToArray())
                    {
                        active.Remove(id);
                        retired[id] = $"启动目标已在稿{number}被同音层声音替换";
                    }
                active.Add(cue.id);
            }
            return missing;
        }

        internal static string RehearsalLine(WorkbenchManuscript doc, int i)
        {
            var row = doc.lines[i - 1];
            Require(row.Speech, "只能排练已核对的对白。");
            var origin = WorkbenchShotIndex.Resolve(doc.id, row);
            string label = origin?.Short ?? (row.original > 0 ? "原" + row.original : "");
            string body = $"第 {i} 行 · {label}  {row.Label}    {row.body}";
            Require(body.IndexOfAny(new[] { '"', '\n', '\r', '{', '}', '$', '<', '>', '\\' }) < 0,
                $"稿{i} 含控制符或特殊标记，请用原稿阅读。");
            string text = "narrator \"" + body + "\"";
            var parsed = DIALOGUE.DialogueParser.Parse(text);
            Require(!parsed.hasComands && parsed.dialoguesData?.rawData == body, $"稿{i} 无法安全试读。");
            return text;
        }

        internal static List<string> Rehearse(WorkbenchManuscript doc, int first, int last)
        {
            doc.Validate();
            var issue = Check(doc, first, last);
            if (issue != null) throw new InvalidOperationException(issue.Message);
            var lines = new List<string>();
            for (int i = first; i <= last; ++i)
            {
                var row = doc.lines[i - 1];
                Emit(lines, row, false);
                if (row.Speech)
                {
                    lines.Add(RehearsalLine(doc, i));
                }
                else Require(row.kind is "空行" or "注释" or "画面", $"稿{i} 原文或分支待核，请另选线性片段。");
                Emit(lines, row, true);
            }
            lines.Add("narrator \"选段结束 · 继续退出试听\"");
            return lines;
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        private string soundSearch = "", soundChoice = "", startChoice = "", destination = "";
        private int soundKind, soundAction, timing;
        private WorkbenchAudioScore.Issue scoreIssue;
        private int checkedFirst, checkedLast;
        private string focusedEvent;
        internal void LocateSound(int number) { Reset(number); workingTab = 5; sideScroll = Vector2.zero; Focus(); }

        private void EditCue(BankCue cue, int move, bool toggle)
        {
            draft.Change("调整声音事件", doc =>
            {
                var entries = doc.lines[cursor - 1].sounds;
                var entry = entries.Single(e => e.id == cue.id);
                if (toggle) entry.after = !entry.after;
                else
                {
                    entries.Remove(entry);
                    if (move != 0) doc.lines[cursor - 1 + move].sounds.Add(entry);
                }
            });
            Rebuild();
        }

        private void ChangeResource(BankCue cue, BankSound replacement)
        {
            draft.Change("更换事件声音并保留停止目标", doc =>
            {
                var start = doc.lines[cursor - 1].sounds.Single(e => e.id == cue.id);
                start.sound = replacement.id;
                WorkbenchAudioPublication.Pin(start, replacement);
                if (!replacement.loop) start.continueTo = "";
                foreach (var stop in doc.lines.SelectMany(l => l.sounds)
                    .Where(e => e.action == BankAction.Stop && e.target == start.id))
                {
                    stop.sound = replacement.id;
                    WorkbenchAudioPublication.Pin(stop, replacement);
                }
            });
            Rebuild();
        }

        private void AudioDetail(WorkbenchManuscript.Line row)
        {
            var bank = Saved;
            if (!bank) { GUILayout.Label("音频库缺失。"); return; }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("打开音频库")) WorkbenchAudioBankWindow.Open(soundChoice);
                if (GUILayout.Button("核查声音")) Act(() => WorkbenchAudioReport.Open(bank, this));
                if (GUILayout.Button($"原句排练 {first}–{last} 行")) Act(() =>
                {
                    checkedFirst = first;
                    checkedLast = last;
                    scoreIssue = WorkbenchAudioScore.Check(Doc, first, last);
                    if (scoreIssue == null) WorkbenchLocalPreview.Start(WorkbenchAudioScore.Rehearse(Doc, first, last), "score");
                });
            }
            if (scoreIssue != null && checkedFirst == first && checkedLast == last)
            {
                var issue = scoreIssue;
                EditorGUILayout.HelpBox(issue.Message, MessageType.Warning);
                using var tools = new EditorGUILayout.HorizontalScope();
                if (issue.Start > 0)
                {
                    if (GUILayout.Button("定位启动事件")) { Jump(issue.Start - 1, keepRange: true); focusedEvent = issue.Target; }
                    if (GUILayout.Button($"扩选到稿{issue.Start}")) { first = issue.Start; scoreIssue = null; }
                }
                if (GUILayout.Button("取消")) scoreIssue = null;
            }
            GUILayout.Label("按住 Shift 选段。按正文逐句排练已保存的库声音，跳过静图，不执行旧指令和分支。", EditorStyles.wordWrappedMiniLabel);
            if (Doc.document == "Dialogue Files/Yuri event DEMO" && row.Speech && row.original <= 91 &&
                GUILayout.Button("带声试读本句 · 含侑里开场原演出"))
                Act(() => WorkbenchLocalPreview.Start(WorkbenchLocalPreview.Select(Doc, cursor), "sceneAudio"));
            GUILayout.Label(row.Render, EditorStyles.wordWrappedLabel);
            AudioPairTools(row);
            foreach (var e in row.sounds.OrderBy(x => x.after))
            {
                GUILayout.Label((focusedEvent == e.id ? "▶ 目标启动 " : "") + WorkbenchAudioScore.Describe(e), EditorStyles.helpBox);
                if (e.action != BankAction.Start && GUILayout.Button("定位启动事件 · " + e.target))
                {
                    int at = Doc.lines.FindIndex(x => x.sounds.Any(c => c.id == e.target && c.action != BankAction.Stop));
                    if (at < 0) notice = "目标已删除或类型不匹配。";
                    else { Jump(at, keepRange: true); focusedEvent = e.target; }
                }
                using var buttons = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button("库内查看")) WorkbenchAudioBankWindow.Open(e.sound);
                if (e.action != BankAction.Stop && GUILayout.Button("作为目标"))
                {
                    startChoice = e.id;
                    soundAction = (int)BankAction.Stop;
                    timing = e.after ? 1 : 0;
                }
                if (GUILayout.Button(e.after ? "改到行前" : "改到行后")) Act(() => EditCue(e, 0, true));
                if (cursor > 1 && GUILayout.Button("上移一行")) Act(() => EditCue(e, -1, false));
                if (cursor < Doc.lines.Count && GUILayout.Button("下移一行")) Act(() => EditCue(e, 1, false));
                if (GUILayout.Button("移除")) Act(() => EditCue(e, 0, false));
            }
            EditorGUILayout.Space();
            soundAction = GUILayout.Toolbar(soundAction, Actions);
            var action = (BankAction)soundAction;
            timing = GUILayout.Toolbar(timing, new[] { "行前", "行后" });
            BankCue target = null;
            BankSound original = null;
            if (action != BankAction.Start)
            {
                var starts = Doc.lines.Take(cursor).SelectMany((l, i) => l.sounds
                    .Where(e => e.action != BankAction.Stop && (i < cursor - 1 || !e.after || timing == 1))
                    .Select(e => (line: i + 1, cue: e))).ToList();
                if (starts.Count == 0) { GUILayout.Label("上文尚无启动事件。"); return; }
                int pick = EditorGUILayout.Popup("目标（候选含其他分支）", Math.Max(0, starts.FindIndex(p => p.cue.id == startChoice)),
                    starts.Select(p => p.line + " " + WorkbenchAudioScore.Describe(p.cue)).ToArray());
                target = starts[pick].cue;
                startChoice = target.id;
                original = bank.Find(target.sound);
                if (original == null) { GUILayout.Label("启动事件的声音已缺失。"); return; }
                soundKind = (int)original.kind;
            }
            BankSound selected = original;
            if (action != BankAction.Stop)
            {
                using (new EditorGUI.DisabledScope(target != null)) soundKind = GUILayout.Toolbar(soundKind, Kinds);
                soundSearch = EditorGUILayout.TextField("搜索名称、标签或身份", soundSearch);
                var options = bank.sounds.Where(s => s.enabled && (int)s.kind == soundKind &&
                    (original == null || original.Channel == s.Channel) && Matches(s, soundSearch)).ToList();
                if (options.Count == 0) { GUILayout.Label("此分类或层没有匹配的声音。"); return; }
                int pick = EditorGUILayout.Popup("选择声音", Math.Max(0, options.FindIndex(s => s.id == soundChoice)),
                    options.Select(s => Display(s) + " · " + s.id.Substring(4, 6)).ToArray());
                selected = options[pick];
                if (selected.loop)
                {
                    var paths = catalog.Paths.Where(p => WorkbenchCatalog.Locale(p) == "zh-Hans")
                        .Select(WorkbenchCatalog.Key).Prepend("").ToArray();
                    int dest = EditorGUILayout.Popup("延续到下一章", Math.Max(0, Array.IndexOf(paths, destination)),
                        paths.Select(p => p == "" ? "不声明" : Path.GetFileName(p)).ToArray());
                    destination = paths[dest];
                    GUILayout.Label("仅认可指定的下一章，仍须在目标章停止或替换。", EditorStyles.miniLabel);
                }
            }
            soundChoice = selected.id;
            GUILayout.Label(Summary(selected), EditorStyles.helpBox);
            if (action == BankAction.Start)
                foreach (var item in row.sounds.Where(e => e.action != BankAction.Stop && e.kind == selected.kind &&
                    e.sound != selected.id && (bank.Find(e.sound) == null || bank.Find(e.sound).Channel == selected.Channel)))
                    if (GUILayout.Button($"改用所选声音 · {item.id.Substring(4, 6)}（同步关联的停止事件）"))
                        Act(() => ChangeResource(item, selected));
            if (GUILayout.Button("添加到本行")) Act(() =>
            {
                WorkbenchAudioScore.Add(draft, cursor, selected, action, target, timing != 0, destination);
                destination = "";
                Rebuild();
            });
        }
    }
}
