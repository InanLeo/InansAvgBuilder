using System;
using System.Linq;
using System.Collections.Generic;
using Role = Goldfish.Narrative.Editor.WorkbenchShotIndex.Role;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchManuscript;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchSceneWindow
    {
        private WorkbenchShotIndex shotIndex;
        private WorkbenchShotIndex Index => shotIndex ??= new WorkbenchShotIndex(Doc, catalog);
        private string revisionLabel, saveError, firstPendingName = "";
        private bool rawImport, details, follow, sourceDetails;
        private int filter, originalSearch = 1;

        private static string RawPrefix(Line line)
        {
            int end = line.raw.IndexOfAny(new[] { '"', ':', '：' });
            return end > 0 && end < 40 ? line.raw.Substring(0, end).Trim() : "其他原文";
        }

        private void Jump(int index, bool extend = false, bool keepRange = false)
        {
            if (index < 0 || index >= Doc.lines.Count) return;
            if (!keepRange)
            {
                first = extend ? Math.Min(cursor, index + 1) : index + 1;
                last = extend ? Math.Max(cursor, index + 1) : index + 1;
            }
            cursor = index + 1;
            if (!Visible(Doc.lines[index])) filter = 0;
            page = Doc.lines.Take(index).Count(Visible) / Block;
            follow = true;
            next = null;
            replaceAll = false;
            sideScroll = textScroll = Vector2.zero;
            if (Event.current != null) GUI.FocusControl(null);
            Repaint();
        }

        private Dictionary<string, Role> roles;
        private string[] roleFilters;
        private string rawSummary, emptySourceHint;
        private void CountRoles()
        {
            if (Doc.lines.Count > 0) catalog ??= new WorkbenchCatalog();
            roles = Doc.lines.ToDictionary(x => x.id, x => WorkbenchShotIndex.Classify(Doc.id, x, catalog));
            int Count(Role role) => roles.Values.Count(r => r == role);
            int commands = 0, quoted = 0, other = 0, named = 0;
            foreach (var row in Doc.lines.Where(x => x.kind == "原文"))
            {
                if (RawRole.IsMatch(row.raw.Trim())) named++;
                try
                {
                    if (catalog.Commands.Project("Director/Scene", Math.Max(1, row.original), row.raw).Count > 0 &&
                        !DIALOGUE.DialogueParser.Parse(row.raw).hasDialogue) { commands++; continue; }
                }
                catch (Exception e) when (e is not OutOfMemoryException) { /* Retain unclassified source. */ }
                if (row.raw.Count(c => c == '"') >= 2) quoted++;
                else other++;
            }
            int preserved = commands + quoted + other;
            emptySourceHint = "已识别对白中没有待核称呼。" + (named > 0
                ? $"另有 {named} 行保留原文带称呼，请在「试读 → 连续读原文」中核对。"
                : preserved > 0 ? $"另有 {preserved} 行保留原文，可单独查看。" : "");
            roleFilters = new[] { $"全部 {roles.Count}", $"已分角 {Count(Role.Cast)}", $"旁白／内心 {Count(Role.Narration)}",
                $"待分角 {Count(Role.Pending)}", $"对白称呼待核 {Count(Role.Source)}", PreservedCount(preserved, named), "镜头" };
            summary = string.Join("  ·  ", roleFilters.Skip(1).Take(5));
            rawSummary = $"原指令 {commands} · 含引号原文 {quoted} · 其他原文 {other}（均未执行）";
        }

        private string RoleLabel(Line row) => roles[row.id] switch
        {
            Role.Source => "对白称呼待核" + (row.actor == "" ? "" : " · " + row.actor),
            Role.Narration => row.narrationConfirmed ? "旁白／内心 · 已确认" : "旁白／内心",
            _ => row.Label
        };

        private bool Confirmed(Line row) => roles[row.id] is Role.Cast or Role.Narration;
        private bool Visible(Line row) => filter switch
        {
            >= 1 and <= 4 => roles[row.id] == (Role)filter,
            5 => row.kind == "原文",
            6 => row.slots.Length != 0,
            _ => true
        };

        private void SelectFilter(int value)
        {
            bool repeat = filter == value;
            filter = value;
            page = 0;
            rowsScroll = Vector2.zero;
            int match = Doc.lines.FindIndex(repeat ? Math.Min(cursor, Doc.lines.Count) : 0, Visible);
            if (match < 0) match = Doc.lines.FindIndex(Visible);
            if (match >= 0) Jump(filter == 0 ? cursor - 1 : match);
        }

        private void DrawRows()
        {
            void Chip(int n)
            {
                var label = new GUIContent(roleFilters[n], n == 5 ? rawSummary : "筛选 · 再点一次跳到下一处");
                if (GUILayout.Toggle(filter == n, label, EditorStyles.miniButton, GUILayout.ExpandWidth(true)) != (filter == n))
                    SelectFilter(n);
            }
            using (new EditorGUILayout.HorizontalScope())
                for (int n = 1; n <= 4; n++) Chip(n);
            using (new EditorGUILayout.HorizontalScope())
            {
                Chip(0);
                Chip(5);
                Chip(6);
                originalSearch = EditorGUILayout.DelayedIntField(originalSearch, GUILayout.Width(36));
                if (GUILayout.Button("找原行"))
                {
                    var found = Enumerable.Range(0, Doc.lines.Count).Where(i =>
                        (Index.Origins[i]?.Row ?? Doc.lines[i].original) == originalSearch && originalSearch > 0).ToArray();
                    if (found.Length == 1) Jump(found[0]);
                    else notice = "缺少唯一来源记录，请按行身份核对。";
                }
            }
            if (filter == 5) GUILayout.Label(rawSummary, EditorStyles.wordWrappedMiniLabel);
            var visible = Enumerable.Range(0, Doc.lines.Count).Where(i => Visible(Doc.lines[i])).ToList();
            if (filter == (int)Role.Source && visible.Count == 0)
                GUILayout.Label(emptySourceHint, EditorStyles.helpBox);
            int previous = page;
            Pager(ref page, visible.Count);
            if (previous != page) { rowsScroll = Vector2.zero; follow = false; }
            var rows = visible.Skip(page * Block).Take(Block).ToArray();
            if (follow && Event.current.type == EventType.Layout)
            {
                float offset = 0;
                foreach (int i in rows)
                {
                    if (i == cursor - 1) { rowsScroll.y = Mathf.Max(0, offset - 50); break; }
                    offset += Index.Shots.ContainsKey(i) ? 44 : 22;
                }
                follow = false;
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(rowsScroll);
            rowsScroll = scroll.scrollPosition;
            foreach (int i in rows)
            {
                var row = Doc.lines[i];
                Index.Shots.TryGetValue(i, out var shot);
                string role = RoleLabel(row);
                string audio = row.sounds.Count == 0 ? "" : "♪ " + row.sounds.Count + "  ";
                int original = Index.Origins[i]?.Row ?? row.original;
                string positionLabel = original > 0 ? $"原{original} · 稿{i + 1}" : Index.Positions[i];
                string label = shot == null ? $"{positionLabel}   {audio}{role}    {(row.Speech ? row.body : row.raw)}" :
                    $"稿{i + 1}   {shot.Name} · {shot.Range}\n{WorkbenchSceneMedia.Describe(shot.Slot)} · {shot.Status}";
                var rect = GUILayoutUtility.GetRect(1, shot == null ? 20 : 42, GUILayout.ExpandWidth(true));
                if (cursor == i + 1) EditorGUI.DrawRect(rect, new Color(.24f, .53f, .85f, .38f));
                if (GUI.Button(rect, GUIContent.none, GUIStyle.none)) Jump(i, Event.current.shift);
                if (shot?.Image && rect.width > 440)
                {
                    GUI.DrawTexture(new Rect(rect.x, rect.y, 68, 40), shot.Image, ScaleMode.ScaleToFit);
                    rect.xMin += 74;
                }
                GUI.Label(rect, new GUIContent(label, label + "\n" + row.raw), EditorStyles.label);
            }
        }

        private void LocationTools(Line row)
        {
            int index = cursor - 1;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Index.Positions[index], EditorStyles.boldLabel, GUILayout.MinWidth(60));
                if (Index.Shots.TryGetValue(index, out var shot))
                {
                    if (shot.First >= 0 && GUILayout.Button("查看首句")) Jump(shot.First);
                }
                else if (Index.Active.TryGetValue(index, out var live))
                    foreach (var item in live)
                        if (GUILayout.Button(new GUIContent("镜头 " + (item.Index + 1), item.Label))) Jump(item.Index);
                sourceDetails = GUILayout.Toggle(sourceDetails, "来源详情", "Button");
            }
            if (roles[row.id] == Role.Source)
                GUILayout.Label("对白称呼待核 · 请核对已知角色，或明确确认旁白／内心。", EditorStyles.helpBox);
            if (Doc.baseline != "" && row.original > 0 && row.Speech && row.origin == "")
                GUILayout.Label("本句无已核对的来源绑定，工作稿键仅供编辑。", EditorStyles.helpBox);
            if (sourceDetails)
            {
                string source = Index.Origins[index]?.Full ?? (row.original > 0 ? Doc.document + "\n" + Doc.baseline :
                    row.importRow > 0 ? row.importSource : "无可核对的外部来源");
                GUILayout.Label(source + "\n" + Doc.id + "\n" + row.id + "\n" + row.key, EditorStyles.wordWrappedMiniLabel);
            }
            if (workingTab is 0 or 1 && string.IsNullOrEmpty(Doc.document) &&
                GUILayout.Button("工作稿图卡 · 选择与批量替换")) Act(OpenBatch);
        }

        private void CastTools()
        {
            using var group = new EditorGUILayout.HorizontalScope();
            GUILayout.Label("原称呼（可空）");
            firstPendingName = EditorGUILayout.TextField(firstPendingName ?? "", GUILayout.MinWidth(48));
            void Mark(bool on) => Act(() =>
            {
                draft.Change("标记选段分角状态", doc => doc.MarkCast(first, last, on, firstPendingName));
                firstPendingName = "";
                Rebuild();
            });
            if (GUILayout.Button("标记待分角")) Mark(true);
            if (GUILayout.Button("确认旁白／内心")) Mark(false);
        }

        private bool GameEligible => Doc.document == "Dialogue Files/Yuri event DEMO" && cursor <= Doc.lines.Count &&
            Doc.lines[cursor - 1].Speech && Doc.lines[cursor - 1].original <= 91 &&
            !Doc.lines.Take(cursor).Any(x => x.original > 91);
        private string Capability() => GameEligible ? "Game View · 侑里中文开场，启动时核对来源与演出" :
            "Game View 限侑里中文开场原 1–91 行对白 · 请用原稿阅读" + (string.IsNullOrEmpty(Doc.document) ? "或选段预演" : "");
    }
}
