using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchSceneImport;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchSceneWindow
    {
        [SerializeField] private bool showShelf = true, showTrack;
        private Vector2 shelfScroll, trackScroll;
        private string search = "", editActor = "", editBody = "";
        private Proposal correcting;
        private List<ShelfEntry> shelf;
        private readonly Dictionary<string, string> remembered = new();

        private void Remember()
        {
            if (cursor > Doc.lines.Count || cursor < 1) return;
            var row = Doc.lines[cursor - 1];
            remembered[Doc.id] = row.id;
            if (!string.IsNullOrEmpty(Doc.baseline) && row.original > 0)
                remembered[Doc.document + Doc.baseline] = row.original.ToString();
        }

        private void ResumePosition()
        {
            int index = -1;
            if (remembered.TryGetValue(Doc.id, out var id))
                index = Doc.lines.FindIndex(r => r.id == id);
            else if (!string.IsNullOrEmpty(Doc.baseline) && remembered.TryGetValue(Doc.document + Doc.baseline, out var value) &&
                int.TryParse(value, out int original))
                index = Doc.lines.FindIndex(r => r.original == original);
            if (index >= 0) Reset(index + 1);
            if (position.width < 975) showShelf = false;
        }

        [MenuItem("工具/金鱼综合征/中文工作稿")]
        private static void OpenWorkspace() => GetWindow<WorkbenchSceneWindow>().Show();

        private void BeginInsert(bool single)
        {
            notice = "";
            diff = null;
            merge = null;
            rawImport = false;
            showImport = true;
            mode = Doc.lines.Count == 0 ? Mode.Create : Mode.Insert;
            insertAfter = Doc.lines.Count == 0 ? 0 : cursor;
            review = null;
            correcting = null;
            pickPage = 0;
            if (!single) return;
            review = new WorkbenchSceneImport(draft, catalog, "【手动新增】", mode, insertAfter, "手动新增");
            EditProposal(review.Items[0]);
        }

        private void EditProposal(Proposal item)
        {
            correcting = item;
            editActor = item.Prior?.actor ?? item.Incoming.actor;
            editBody = item.Incoming.body;
        }

        private void CorrectionPanel()
        {
            var p = correcting;
            GUILayout.Label($"稿 {insertAfter} 行后 · {p.Label} · 留空角色即旁白／内心", EditorStyles.boldLabel);
            GUILayout.Label(p.Incoming.raw, EditorStyles.wordWrappedLabel);
            using (new EditorGUI.DisabledScope(p.Prior != null))
                editActor = EditorGUILayout.TextField("角色", editActor);
            editBody = EditorGUILayout.TextArea(editBody, GUILayout.ExpandHeight(true));
            using var tools = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button("取消修正")) correcting = null;
            if (GUILayout.Button("预览修正")) Act(() =>
            {
                review.Correct(p, editActor, editBody, catalog);
                correcting = null;
                rawImport = false;
                pickPage = review.Items.IndexOf(p) / Block;
            });
        }

        internal sealed class ShelfEntry
        {
            internal string section, title, source, path;
            internal Action open;
        }

        internal void LoadResource(string key)
        {
            if (Doc.document == key) { if (position.width < 975) showShelf = false; return; }
            Remember();
            if (owner && owner.Script != null && WorkbenchCatalog.Key(owner.Script.Draft.SourcePath) == key)
            { LoadChapter(1); if (Doc.document == key) ResumePosition(); return; }
            var source = WorkbenchDraft.Open("Assets/_Main/Resources/" + key + ".txt");
            try { LoadScript(new WorkbenchScript(source, catalog), 1); }
            finally { DestroyImmediate(source); }
            if (Doc.document == key) ResumePosition();
        }

        private List<ShelfEntry> DirectoryEntries()
        {
            var result = new List<ShelfEntry>();
            // Existing-Reuse/2. Only these exact project editions have a reviewed chapter binding.
            var chapters = new[] {
                ("浅子、侑里", "Yuri event DEMO", "L07", "bc3b08ba5a6858b428d5c2253b193fe6",
                    "3F202B63E5EE925248CFC8DEE42E7A4EDA77305B427E0EB662407A0B8FE6189B"),
                ("高野紬", "Tsumugi Dream DEMO", "L05", "c450ed9a67f3ecc469c9daaa540a3871",
                    "1948C1B71EC8D04CAD91618B0987B3E9620DB5E839B89ED1BE64BD28C13F547A"),
                ("本多", "Honda event DEMO", "L01", "941f37ea836aa514998352254b75facb",
                    "6614094C90AF41AF5476D7D4D9CB94D925F7034CE991B43C8C8132269615DCFA"),
                ("娜塔莎", "Natasha Dream DEMO", "L03", "58dda37bdbcb58e47a869c9e05357db5",
                    "3D40C88511DBAB50FEBEA24A519C326121BFCFB8148F2F9BABD6FC5459227111")
            };
            foreach (var (title, name, source, guid, hash) in chapters)
            {
                string key = "Dialogue Files/" + name;
                string path = "Assets/_Main/Resources/" + key + ".txt";
                bool Current() => AssetDatabase.AssetPathToGUID(path) == guid && File.Exists(path) &&
                    WorkbenchExchange.Hash(File.ReadAllBytes(path)) == hash;
                result.Add(new ShelfEntry { section = "DEMO · 中文章节", title = title + "  ·  " + name,
                    source = source + (Current() ? " · 现行中文" : " · 来源变化待核") + "\n" + path + "\n" + hash, path = key,
                    open = () => { Require(Current(), "来源版本已变化，请复核后再绑定。"); LoadResource(key); } });
            }
            foreach (var path in Directory.GetFiles(WorkbenchSceneDraft.Folder(), "scene.*.json").OrderBy(x => x))
            {
                try
                {
                    var scene = JsonUtility.FromJson<WorkbenchManuscript>(System.Text.Encoding.UTF8.GetString(
                        WorkbenchLocaleJournal.Read(path, WorkbenchManuscript.Bytes)));
                    scene.Validate();
                    var origin = scene.lines.Select(r => WorkbenchShotIndex.Resolve(scene.id, r)).FirstOrDefault(x => x != null);
                    string label = scene.title.Replace("〔独立工作稿〕", "");
                    string author = origin?.Draft switch
                    {
                        "A01" => "gf.author.wake · 咨询 娜塔莎 · 梦醒",
                        "A02" => "gf.author.tiger · 梦 观察动物",
                        "A03" => "gf.author.street · 梦 逛动物园",
                        "A04" => "gf.author.punish · 梦 惩罚",
                        "A05" => "gf.author.hours · Node A", _ => ""
                    };
                    result.Add(new ShelfEntry { section = "本地工作稿", title = label, path = scene.id,
                        source = (origin != null ? origin.Document + " · 独立稿" : scene.document == "" ? "独立稿" : scene.document) + " · " + scene.lines.Count + " 行 · " +
                            File.GetLastWriteTime(path).ToString("MM-dd HH:mm") + "\n" + author + "\n" + path,
                        open = () => { if (Doc.id == scene.id) { if (position.width < 975) showShelf = false; return; }
                            if (!CanLeave()) return;
                            Remember(); draft.Open(path); Reset(1); ResumePosition(); } });
                }
                catch (Exception e)
                {
                    result.Add(new ShelfEntry { section = "本地工作稿", title = "无法读取 · " + Path.GetFileName(path), source = e.Message });
                }
            }
            return result.OrderBy(x => x.section == "本地工作稿" ? x.title : "", StringComparer.Ordinal).ToList();
        }



        private void DrawShelf(float width)
        {
            using var rail = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(width), GUILayout.ExpandHeight(true));
            using (new EditorGUILayout.HorizontalScope())
            {
                search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("刷新", EditorStyles.miniButton, GUILayout.Width(42))) shelf = null;
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(shelfScroll);
            shelfScroll = scroll.scrollPosition;
            string section = null;
            foreach (var entry in shelf ??= DirectoryEntries())
            {
                if ((entry.title + " " + entry.source).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (entry.section != section) GUILayout.Label(section = entry.section, EditorStyles.boldLabel);
                bool active = entry.path == Doc.id || entry.path == Doc.document;
                var rect = GUILayoutUtility.GetRect(1, 36, GUILayout.ExpandWidth(true));
                if (active) EditorGUI.DrawRect(rect, new Color(.24f, .53f, .85f, .38f));
                if (GUI.Button(rect, new GUIContent("", entry.title + "\n" + entry.source), GUIStyle.none) && entry.open != null)
                {
                    Act(entry.open);
                    GUIUtility.ExitGUI();
                }
                rect.height = 18;
                GUI.Label(rect, entry.title, EditorStyles.label);
                rect.y += 17;
                GUI.Label(rect, entry.source.Split('\n')[0], EditorStyles.miniLabel);
            }
        }

        private void DrawWorkspace()
        {
            float width = position.width;
            float rail = showShelf ? Mathf.Clamp(width * .18f, 166, 260) : 0;
            if (showShelf)
            {
                DrawShelf(rail);
                if (width < 975)
                {
                    using var panel = new EditorGUILayout.VerticalScope();
                    if (GUILayout.Button("收起目录，继续编辑")) showShelf = false;
                    ListPanel();
                    return;
                }
            }
            using (new EditorGUILayout.VerticalScope(GUILayout.Width((width - rail) * .51f)))
            {
                ListPanel();
                if (showTrack)
                {
                    using var scroll = new EditorGUILayout.ScrollViewScope(trackScroll, GUILayout.Height(68));
                    trackScroll = scroll.scrollPosition;
                    using var strip = new EditorGUILayout.HorizontalScope();
                    foreach (var shot in Index.Shots.Values.OrderBy(s => s.Index))
                    {
                        var rect = GUILayoutUtility.GetRect(158, 44, GUILayout.Width(158));
                        if (GUI.Button(rect, new GUIContent("", shot.Label))) Jump(shot.Index);
                        if (shot.Image) GUI.DrawTexture(new Rect(rect.x + 4, rect.y + 3, 62, 38), shot.Image, ScaleMode.ScaleToFit);
                        GUI.Label(new Rect(rect.x + 70, rect.y + 4, 86, 36),
                            $"稿{shot.Index + 1} · {(shot.Slot.immediate ? "立即" : "淡入")}\n{shot.Name.Split(' ')[0]}", EditorStyles.miniLabel);
                    }
                    if (Index.Shots.Count == 0) GUILayout.Label("暂无镜头");
                }
            }
            using var inspector = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandHeight(true));
            int pick = GUILayout.Toolbar(workingTab, new[] { "正文", "镜头", "演出轨", "试读", "交翻", "声音", "美术" }, EditorStyles.toolbarButton);
            if (pick != workingTab) { workingTab = pick; sideScroll = Vector2.zero; follow = true; }
            if (workingTab == 3 && Doc.lines.Count > 0) DrawReading(false);
            else
            {
                using var scroll = new EditorGUILayout.ScrollViewScope(sideScroll, false, false);
                sideScroll = scroll.scrollPosition;
                float old = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 104;
                try
                {
                    if (Doc.lines.Count > 0) WorkingDetail();
                    else EditorGUILayout.HelpBox("选择章节或打开本地工作稿，也可插入一行或粘贴中文长稿。确认前保留原文。", MessageType.Info);
                }
                finally { EditorGUIUtility.labelWidth = old; }
            }
        }
    }
}
