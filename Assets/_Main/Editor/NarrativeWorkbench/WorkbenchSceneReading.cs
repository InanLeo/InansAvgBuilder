using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchShotIndex;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchSceneWindow
    {
        private Vector2 textScroll;
        private bool originalMode, lastRawMode;
        private int stageCursor = -1, stageEnd;
        private Shot incomingShot, previousShot;
        private readonly System.Collections.Generic.Dictionary<int, Texture2D> letterBoards = new();

        private Texture2D ReadingImage(Shot shot)
        {
            if (shot == null || shot.Image || shot.Slot.plate == "" || shot.Slot.image != "") return shot?.Image;
            if (!letterBoards.TryGetValue(shot.Index, out var image))
            {
                try { image = WorkbenchSceneMedia.Board(Doc.cards.Single(c => c.id == shot.Slot.plate), 960); }
                catch (Exception e) { notice = e.Message; }
                letterBoards[shot.Index] = image;
            }
            return image;
        }
        private double transitionStart;

        private sealed class RawRow
        {
            internal int index;
            internal string original, prefix, body;
            internal bool include = true;
        }

        private RawRow[] rawRows;
        private string[] rawGroups, rawOptions;
        private int rawGroup, rawChoice;
        private Vector2 rawScroll;
        private int rawBack;
        private string rawCounts;
        private static readonly Regex RawRole = new(@"^([\p{L}\p{N}_.-]{1,40})\s+""([^""{}<>$]+)""$");

        private static string PreservedCount(int total, int named) =>
            named > 0 ? $"保留原文 {total}（带称呼 {named}）" : $"保留原文 {total}";

        private void OpenRaw(int from, int to)
        {
            rawBack = cursor;
            rawRows = Enumerable.Range(from - 1, to - from + 1).Select(i =>
            {
                var line = Doc.lines[i];
                var row = new RawRow { index = i, original = line.raw };
                if (line.kind != "原文") return row;
                var m = RawRole.Match(line.raw.Trim());
                if (m.Success) { row.prefix = m.Groups[1].Value; row.body = m.Groups[2].Value; }
                return row;
            }).ToArray();
            var groups = rawRows.Where(r => r.prefix != null).GroupBy(r => r.prefix).ToList();
            rawGroups = new[] { "按原序阅读" }.Concat(groups.Select(g => g.Key)).ToArray();
            rawOptions = new[] { "全部 " + rawRows.Length }.Concat(groups.Select(g => $"{g.Key} · {g.Count()} 行")).ToArray();
            int Count(string kind) => rawRows.Count(r => Doc.lines[r.index].kind == kind);
            int spoken = Count("对白"), preserved = Count("原文"), blank = Count("空行");
            rawCounts = $"稿 {from}–{to}    已识别对白 {spoken}    {PreservedCount(preserved, groups.Sum(g => g.Count()))}" +
                $"    空行 {blank}    其他 {rawRows.Length - spoken - preserved - blank}";
            ChooseGroup(0);
        }

        private void ChooseGroup(int group)
        {
            rawGroup = group;
            rawChoice = 0;
            rawScroll = Vector2.zero;
            foreach (var row in rawRows) row.include = true;
        }

        private IEnumerable<RawRow> RawSelection() =>
            rawRows.Where(r => rawGroup == 0 || r.prefix == rawGroups[rawGroup]);

        private string Proposed(RawRow row) =>
            rawGroup > 0 && rawChoice > 0 && row.include && row.prefix == rawGroups[rawGroup]
                ? (catalog.Speakers[rawChoice - 1] == "narrator" ? "旁白／内心" : catalog.Speakers[rawChoice - 1]) + "　" + row.body : null;

        private void DrawRawRange()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("连续读原文 · 仅文字，不执行指令或声音，不写稿", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (Bar("首行")) rawScroll = Vector2.zero;
                if (Bar("末行")) rawScroll = new Vector2(0, float.MaxValue);
                if (Bar("返回稿 " + rawBack)) { StopReading(); return; }
            }
            GUILayout.Label(rawCounts, EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("按原称呼核对", GUILayout.Width(90));
                int group = EditorGUILayout.Popup(rawGroup, rawOptions, GUILayout.MaxWidth(200));
                if (group != rawGroup) ChooseGroup(group);
                if (rawGroup == 0)
                {
                    if (rawOptions.Length > 1)
                        GUILayout.Label(string.Join("    ", rawOptions.Skip(1)), EditorStyles.miniLabel);
                }
                else
                {
                    rawChoice = EditorGUILayout.Popup(rawChoice, new[] { "手动选择已有角色" }.Concat(catalog.Speakers).ToArray());
                    GUILayout.Label($"仅预览 · {RawSelection().Count(r => Proposed(r) != null)} 行");
                    if (GUILayout.Button("取消核对")) ChooseGroup(0);
                }
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(rawScroll);
            rawScroll = scroll.scrollPosition;
            var style = new GUIStyle(EditorStyles.wordWrappedLabel) { richText = false };
            foreach (var row in RawSelection())
            {
                using var line = new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                if (GUILayout.Button($"稿 {row.index + 1}", GUILayout.Width(60)))
                {
                    StopReading();
                    Jump(row.index);
                    originalMode = true;
                    return;
                }
                if (rawGroup > 0) row.include = GUILayout.Toggle(row.include, "纳入", GUILayout.Width(50));
                using var column = new EditorGUILayout.VerticalScope();
                GUILayout.Label(row.original, style);
                if (Proposed(row) is string change) GUILayout.Label("预览 → " + change, style);
            }
        }

        private void StopReading()
        {
            foreach (var image in letterBoards.Values) if (image) DestroyImmediate(image);
            letterBoards.Clear();
            rawRows = null;
            stageCursor = -1;
            incomingShot = previousShot = null;
            textScroll = Vector2.zero;
        }

        private Shot CurrentShot(int at) => Index.Active.TryGetValue(at, out var shots) ? shots[0] : null;

        private void StartReading()
        {
            // Only replay a proven linear static prefix. Never invoke the dialogue parser as a runner.
            int start = -1;
            for (int i = 0; i < last; i++)
            {
                var row = Doc.lines[i];
                string problem = null;
                if (row.kind == "原文") problem = "原文或指令待核，可用「连续读原文」";
                else if (Index.Shots.TryGetValue(i, out var shot))
                {
                    if (!ReadingImage(shot)) problem = shot.Status;
                    else if (!shot.Slot.immediate && !string.IsNullOrEmpty(shot.Slot.blend)) problem = "不支持遮罩";
                    else if (Index.Active[i].Count > 1) problem = "暂不合成多层画面";
                }
                else if (row.Speech)
                {
                    if (i >= first - 1 && start < 0) start = i;
                    if (row.body.IndexOfAny(new[] { '{', '}', '<', '>', '$' }) >= 0) problem = "含控制符或变量";
                }
                else if (row.kind is not ("空行" or "注释")) problem = "不支持的演出类型";
                if (problem == null) continue;
                notice = $"{Index.Positions[i]} · {problem} · {row.raw}";
                Jump(i, keepRange: true);
                return;
            }
            if (start < 0) { notice = "选段没有可试读的对白。"; return; }
            stageEnd = last - 1;
            int previous = first <= 1 ? -1 : Doc.lines.FindLastIndex(first - 2, r => r.Speech);
            incomingShot = previous < 0 ? null : CurrentShot(previous);
            transitionStart = double.NegativeInfinity;
            StageStep(start);
        }

        private void StageStep(int target)
        {
            var shot = CurrentShot(target);
            if (shot != incomingShot)
            {
                previousShot = incomingShot;
                incomingShot = shot;
                transitionStart = EditorApplication.timeSinceStartup;
            }
            stageCursor = target;
            textScroll = Vector2.zero;
            Repaint();
        }

        private float StageAlpha => incomingShot == null || incomingShot.Slot.immediate ? 1 :
            Mathf.Clamp01((float)(EditorApplication.timeSinceStartup - transitionStart) * 3 * incomingShot.Slot.speed);

        private void DrawReading(bool playing)
        {
            using var panelScope = new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (playing)
            {
                using var bar = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                GUILayout.Label($"{Doc.title} · Director 选段预演 {first}–{last} · 仅静图、基础淡入、名字及正文 · 无声");
                if (Bar("停止并返回")) { StopReading(); return; }
            }
            else
            {
                using var bar = new EditorGUILayout.HorizontalScope();
                originalMode = GUILayout.Toolbar(originalMode ? 1 : 0, new[] { "只读对白", "逐行读原稿" }) == 1;
                if (string.IsNullOrEmpty(Doc.document))
                {
                    GUILayout.Label("稿");
                    first = Mathf.Clamp(EditorGUILayout.DelayedIntField(first, GUILayout.Width(38)), 1, Doc.lines.Count);
                    last = Mathf.Clamp(EditorGUILayout.DelayedIntField(last, GUILayout.Width(38)), first, Doc.lines.Count);
                    if (GUILayout.Button("选段预演")) Act(StartReading);
                }
            }
            if (!playing && Doc.lines.Any(r => r.kind == "原文"))
            {
                using var range = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button($"连续读原文 · 全稿 {Doc.lines.Count} 行")) OpenRaw(1, Doc.lines.Count);
                if (GUILayout.Button($"只读选段 {first}–{last}")) OpenRaw(first, last);
            }
            if (Doc.annotations.Count > 0) showArt = GUILayout.Toggle(showArt, "显示美术标注");
            int at = playing ? stageCursor : cursor - 1;
            var row = Doc.lines[at];
            bool raw = !playing && originalMode;
            if (raw != lastRawMode) { textScroll = Vector2.zero; lastRawMode = raw; }
            var shot = raw ? null : CurrentShot(at);
            if (!raw)
            {
                GUILayout.Label(shot?.Label ?? "无已确认静图 · 仅文字", EditorStyles.wordWrappedMiniLabel);
                Rect rect = GUILayoutUtility.GetRect(1, 48, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                EditorGUI.DrawRect(rect, Color.black);
                var current = ReadingImage(shot);
                if (current)
                {
                    float alpha = playing ? StageAlpha : 1;
                    if (alpha < 1)
                    {
                        var oldImage = ReadingImage(previousShot);
                        if (oldImage) GUI.DrawTexture(rect, oldImage, ScaleMode.ScaleToFit);
                        Repaint();
                    }
                    var old = GUI.color;
                    GUI.color = new Color(old.r, old.g, old.b, alpha);
                    GUI.DrawTexture(rect, current, ScaleMode.ScaleToFit);
                    GUI.color = old;
                    if (showArt) DrawNotes(WorkbenchArtNote.Fit(rect, current), shot, at);
                }
            }
            GUILayout.Label($"{Index.Positions[at]}   ·   {RoleLabel(row)}" +
                (row.sounds.Count > 0 ? " · 声音未执行" : "") + (raw ? " · 原始字符，不执行指令" : ""), EditorStyles.boldLabel);
            using (var scroll = new EditorGUILayout.ScrollViewScope(textScroll, raw ? GUILayout.ExpandHeight(true) :
                GUILayout.Height(Mathf.Clamp(position.height * .18f, 54, 150))))
            {
                textScroll = scroll.scrollPosition;
                GUILayout.Label(raw || !row.Speech ? row.raw : row.body, EditorStyles.wordWrappedLabel);
            }
            int back = raw ? at - 1 : at == 0 ? -1 : Doc.lines.FindLastIndex(at - 1, x => x.Speech);
            int ahead = raw ? at + 1 : Doc.lines.FindIndex(at + 1, x => x.Speech);
            if (playing && back < first - 1) back = -1;
            bool end = ahead < 0 || ahead > (playing ? stageEnd : Doc.lines.Count - 1);
            void Move(int i)
            {
                if (playing) StageStep(i);
                else Jump(i);
            }
            using var bottom = new EditorGUILayout.HorizontalScope();
            using (new EditorGUI.DisabledScope(back < 0))
                if (GUILayout.Button(raw ? "上一行" : "上一句")) Move(back);
            int pending = Doc.lines.Count(x => x.kind == "原文");
            if (!raw && !playing && pending > 0 && GUILayout.Button($"逐行读保留原文（{pending}）"))
            {
                originalMode = true;
                Jump(Doc.lines.FindIndex(x => x.kind == "原文"));
            }
            GUILayout.Label(end ? raw ? "原稿结束" : "可读对白已结束" : $"稿 {at + 1}/{Doc.lines.Count}");
            using (new EditorGUI.DisabledScope(end))
                if (GUILayout.Button(raw ? "下一行" : "下一句")) Move(ahead);
        }
    }
}
