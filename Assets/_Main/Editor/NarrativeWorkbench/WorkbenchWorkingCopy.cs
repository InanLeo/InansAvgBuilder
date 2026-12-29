using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchManuscript;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal sealed class WorkbenchWorkingCopy
    {
        internal sealed class Difference
        {
            internal string Description;
            internal int Choice;
            internal bool Conflict;
            internal Line Incoming;
            internal int Index;
        }

        internal readonly List<Difference> Changes = new();
        private readonly string revision, hash;
        private readonly string[] incoming;
        internal static string PathFor(WorkbenchManuscript doc)
        {
            Require(WorkbenchLocaleChapter.Scope(doc.document) != null, "请先从已支持的中文章建立工作稿。");
            return "Assets/_Main/Resources/" + doc.document + ".txt";
        }

        internal static bool Edited(Line row, string original) => row.raw != original ||
            row.Speech && (row.actor != row.sourceActor || row.body != row.sourceBody) ||
            row.slots.Length == 1 && JsonUtility.ToJson(row.slots[0]) != row.sourceSlot;

        internal WorkbenchWorkingCopy(WorkbenchSceneDraft draft, WorkbenchCatalog catalog, byte[] bytes)
        {
            revision = draft.Revision;
            hash = WorkbenchExchange.Hash(bytes);
            var doc = draft.Value;
            Require(doc.originals?.Length > 0 && !string.IsNullOrEmpty(doc.baseline), "旧稿缺少源版本，保留原稿，请手动对照。");
            var text = WorkbenchDraft.Decode(bytes, out int page, out _);
            Require(page != 28591, "无法确认源稿编码。");
            var rows = new List<string>();
            using var reader = new StringReader(text);
            while (reader.ReadLine() is string line) rows.Add(line);
            incoming = rows.ToArray();
            Require(incoming.Length == doc.originals.Length, "源稿行数变化，无法确认插入或删除位置，已保留双方。");
            var bound = doc.lines.Where(x => x.original > 0).ToArray();
            Require(bound.Select(x => x.original).SequenceEqual(Enumerable.Range(1, incoming.Length)), "原行顺序或数量变化，请手动核对。");
            var old = new HashSet<string>(doc.originals);
            for (int i = 0; i < incoming.Length; i++)
            {
                var prior = doc.originals[i];
                if (incoming[i] == prior) continue;
                var local = bound[i];
                var next = Line.Read(incoming[i], catalog, i + 1);
                bool same = local.Speech && next.Speech && local.actor == next.actor && local.body == next.body;
                bool conflict = local.pendingCast || old.Contains(incoming[i]) || local.kind != next.kind || Edited(local, prior) && !same;
                Changes.Add(new Difference { Index = i, Incoming = next, Conflict = conflict, Choice = conflict ? 0 : 2,
                    Description = $"源行 {i + 1}   {(conflict ? "冲突，需选择" : "可合并")}\n基准  {prior}\n工作  {local.Render}" +
                        (local.slots.Length == 1 ? "  " + WorkbenchSceneMedia.Describe(local.slots[0]) + " " + local.slots[0].plate : "") +
                        "\n最新  " + incoming[i] });
            }
        }

        internal void Apply(WorkbenchSceneDraft draft, byte[] bytes)
        {
            Require(revision == draft.Revision && WorkbenchExchange.Hash(bytes) == hash && Changes.All(x => x.Choice > 0),
                "请解决全部冲突，源稿或工作稿变化后需重新核对。");
            draft.Change("合并中文原稿", doc =>
            {
                foreach (var change in Changes.Where(x => x.Choice == 2))
                {
                    int index = doc.lines.FindIndex(x => x.original == change.Index + 1);
                    var prior = doc.lines[index];
                    var next = change.Incoming;
                    next.original = prior.original;
                    next.sounds = prior.sounds;
                    if ((prior.pendingCast || prior.narrationConfirmed) && next.Speech && next.actor == "")
                    {
                        next.pendingCast = prior.pendingCast;
                        next.narrationConfirmed = prior.narrationConfirmed;
                        next.castNote = prior.castNote;
                    }
                    next.pairedAudioUnit = prior.pairedAudioUnit;
                    if (!change.Conflict && prior.kind == next.kind)
                    {
                        next.id = prior.id;
                        next.key = prior.key;
                        next.origin = prior.origin;
                        next.layout = prior.layout;
                        next.english = "源稿已改 · 英文待复核";
                    }
                    doc.lines[index] = next;
                }
                doc.originals = incoming;
                doc.baseline = doc.edition = hash;
            });
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        private WorkbenchWorkingCopy merge;
        [SerializeField] private int workingTab;
        private bool WorkingTools()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                showShelf = GUILayout.Toggle(showShelf, "章节目录", EditorStyles.toolbarButton);
                showTrack = GUILayout.Toggle(showTrack, "底部演出轨", EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                if (!string.IsNullOrEmpty(Doc.document) && Bar("核对源稿")) Act(() =>
                {
                    merge = new WorkbenchWorkingCopy(draft, catalog, File.ReadAllBytes(WorkbenchWorkingCopy.PathFor(Doc)));
                    previewScroll = Vector2.zero;
                });
                if (Bar("版本回滚")) Act(() =>
                {
                    var menu = new GenericMenu();
                    foreach (var path in Directory.GetFiles(WorkbenchSceneDraft.Folder(), Doc.id + ".*.history").OrderByDescending(x => x))
                        menu.AddItem(new GUIContent(File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss.fff")), false,
                            () => Act(() => { draft.Rollback(path); Reset(1); notice = "已载入历史版本，可撤销。保存后生效。"; }));
                    if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("尚无历史版本"));
                    menu.ShowAsContext();
                });
                if (!string.IsNullOrEmpty(Doc.document)) DeliveryTools();
            }
            if (merge == null) return false;
            if (GUILayout.Button("取消核对")) { merge = null; return true; }
            if (GUILayout.Button($"合并至工作稿 · {merge.Changes.Count} 处变化（不写原稿）"))
            {
                Act(() => { merge.Apply(draft, File.ReadAllBytes(WorkbenchWorkingCopy.PathFor(Doc))); Rebuild(); });
                return true;
            }
            GUILayout.Label(notice);
            using var scroll = new EditorGUILayout.ScrollViewScope(previewScroll);
            previewScroll = scroll.scrollPosition;
            foreach (var item in merge.Changes)
            {
                GUILayout.Label(item.Description, EditorStyles.wordWrappedLabel);
                item.Choice = GUILayout.Toolbar(item.Choice, new[] { "未处理", "保留工作稿", "采用最新源稿" });
            }
            return true;
        }

        partial void DeliveryTools();

        private void WorkingDetail()
        {
            var row = Doc.lines[cursor - 1];
            LocationTools(row);
            if (workingTab == 0) { Detail(); return; }
            GUILayout.Label($"第 {cursor} 行 · {RoleLabel(row)}", EditorStyles.boldLabel);
            if (workingTab == 6) { DrawArt(); return; }
            if (workingTab == 5) { AudioDetail(row); return; }
            if (workingTab == 1) { DrawSlot(row); return; }
            if (workingTab == 2)
            {
                for (int i = Math.Max(0, cursor - 12); i < Math.Min(cursor + 10, Doc.lines.Count); i++)
                {
                    var line = Doc.lines[i];
                    if (line.sounds.Count == 0 && line.kind is "空行" or "注释") continue;
                    var label = line.slots.Length == 0 ? line.Render : WorkbenchSceneMedia.Describe(line.slots[0]) + " " +
                        (Doc.cards.Find(c => c.id == line.slots[0].plate)?.name ?? line.slots[0].media);
                    label += string.Concat(line.sounds.Select(WorkbenchAudioAssets.Describe));
                    if (GUILayout.Button((cursor == i + 1 ? "▶ " : "") + (i + 1) + "  " + label, EditorStyles.wordWrappedLabel))
                    Jump(i);
                }
                return;
            }
            GUILayout.Label(journalStale ? "译表已更新，请重新核对" : row.Review, EditorStyles.helpBox);
            if (row.pendingCast) EditorGUILayout.HelpBox("待分角 · " + row.castNote, MessageType.Warning);
            if (!row.Speech) return;
            GUILayout.Label(row.body, EditorStyles.wordWrappedLabel);
            EditorGUILayout.SelectableLabel(row.key, GUILayout.Height(20));
            var parts = new DIALOGUE.DL_DIALOGUE_DATA(row.body).segments;
            for (int i = 0; i < parts.Count; i++)
                EditorGUILayout.SelectableLabel(row.id + "." + (i + 1), GUILayout.Height(18));
            GUILayout.Label("先定中文，保留原译键。新增对白与改句须在章节交翻中复核。", EditorStyles.wordWrappedLabel);
        }
    }
}
