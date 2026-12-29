using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchManuscript;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal sealed class WorkbenchSceneBatch
    {
        internal sealed class Entry
        {
            internal string Anchor, Replace, Guid, Stamp, Size, Error, Preview;
            internal WorkbenchShotIndex.Source Source;
            internal Texture2D Image;
            internal bool Selected;
            internal int Width, Height;
        }

        internal readonly List<Entry> Items = new();
        private readonly string revision;
        private readonly WorkbenchCatalog catalog;
        private string selection;
        private WorkbenchManuscript proposal;
        internal bool Reviewed => proposal != null && selection == Selection;
        private string Selection => string.Join("|", Items.Where(x => x.Selected).Select(x => x.Anchor + ":" + x.Guid));

        internal WorkbenchSceneBatch(WorkbenchSceneDraft draft, WorkbenchCatalog assets)
        {
            revision = draft.Revision;
            catalog = assets;
            var doc = draft.Value;
            Require(string.IsNullOrEmpty(doc.document), "批量图卡仅支持独立工作稿。");
            foreach (var source in WorkbenchShotIndex.Manifest(doc.id))
            {
                var entry = new Entry { Anchor = source.LineId, Source = source };
                Items.Add(entry);
                try
                {
                    int i = doc.lines.FindIndex(r => r.id == entry.Anchor);
                    Require(i >= 0 && doc.lines[i].Speech && WorkbenchShotIndex.Resolve(doc.id, doc.lines[i]) == source,
                        "行身份、原文或独立键变化，请人工复核。");
                    var preceding = doc.lines.Take(i).Reverse().TakeWhile(r => !r.Speech).ToList();
                    Require(preceding.All(r => r.slots.Length == 1 || r.kind is "空行" or "注释"), "上文有未识别指令。");
                    var same = preceding.Where(r => r.slots.Any(s => s.layer == 0 &&
                        string.Equals(s.panel, "Cinematic", StringComparison.OrdinalIgnoreCase))).ToArray();
                    Require(same.Length <= 1, "同层存在多个候选镜头，请手动定位。");
                    entry.Replace = same.SingleOrDefault()?.id;
                    string path = source.ImageId == "Shot00" ? "Assets/_Main/Resources/Graphics/BG Images/Shot00.png" :
                        "Assets/_Main/Editor/GoldfishDirectorDraftOnly/H01/" + source.ImageId + ".png";
                    var image = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    Require(image && AssetDatabase.GetAssetPath(image) == path, "缺图或路径变化，请检查图卡目录。");
                    entry.Guid = AssetDatabase.AssetPathToGUID(path);
                    Require(entry.Guid == source.ImageGuid, "交接图卡身份变化，请人工复核。");
                    entry.Stamp = WorkbenchSceneMedia.Stamp(image);
                    entry.Image = image;
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    Require(importer != null, "无法核对导入尺寸。");
                    importer.GetSourceTextureWidthAndHeight(out entry.Width, out entry.Height);
                    entry.Size = $"原图 {entry.Width}×{entry.Height} → 导入 {image.width}×{image.height} · {(float)image.width / image.height:0.###}:1";
                    Require(entry.Width * 9 == entry.Height * 16, "原图比例不是 16:9。");
                    if (source.ImageId != "Shot00") Require(image.width * 9 == image.height * 16, "工作稿图片导入比例异常。");
                    entry.Selected = entry.Replace == null;
                }
                catch (Exception ex) { entry.Error = ex.Message; }
            }
        }

        private void Check(WorkbenchSceneDraft draft)
        {
            Require(revision == draft.Revision && Selection != "", "未选图卡或工作稿已变化，请重新选择。");
            foreach (var e in Items.Where(x => x.Selected))
                Require(e.Error == null && WorkbenchSceneMedia.Image(e.Guid, e.Stamp) == e.Image, "图片已变化，请重新核对。");
        }

        internal void Review(WorkbenchSceneDraft draft)
        {
            proposal = null;
            Check(draft);
            var doc = JsonUtility.FromJson<WorkbenchManuscript>(revision);
            var selected = Items.Where(x => x.Selected).ToArray();
            foreach (var entry in selected)
            {
                var src = entry.Source;
                int at = doc.lines.FindIndex(r => r.id == entry.Anchor);
                var row = entry.Replace == null ? WorkbenchSceneMedia.Create(catalog, at, "Cinematic", 0) :
                    doc.lines.Single(r => r.id == entry.Replace);
                var slot = row.slots.Single();
                if (entry.Replace == null)
                {
                    slot.immediate = src.Immediate;
                    slot.speed = src.Speed;
                    doc.lines.Insert(at, row);
                }
                // Existing bindings own their author-supplied purpose and intended dimensions.
                var card = doc.cards.SingleOrDefault(c => c.id == slot.plate && c.name == src.ImageId) ??
                    doc.cards.SingleOrDefault(c => c.name == src.ImageId && c.purpose == src.Content &&
                        c.width == entry.Width && c.height == entry.Height);
                if (card == null)
                {
                    Require(!doc.cards.Any(c => c.name == src.ImageId), "同名图卡说明或尺寸不同，请改用单槽替换。");
                    card = new Card { name = src.ImageId, purpose = src.Content, width = entry.Width, height = entry.Height };
                    doc.cards.Add(card);
                }
                slot.plate = card.id;
                slot.image = entry.Guid;
                slot.stamp = entry.Stamp;
                entry.Preview = row.id;
            }
            doc.Validate();
            var index = new WorkbenchShotIndex(doc, catalog);
            var before = new WorkbenchShotIndex(draft.Value, catalog);
            foreach (var entry in selected)
            {
                var shot = index.Shots[doc.lines.FindIndex(r => r.id == entry.Preview)];
                Require(shot.Image && !shot.Uncertain && shot.First >= 0 && doc.lines[shot.First].id == entry.Anchor,
                    "无法确认镜头范围，请手动核对。");
                string old = entry.Replace == null ? "新增" :
                    "仅替换本槽 " + before.Shots[draft.Value.lines.FindIndex(r => r.id == entry.Replace)].Label;
                entry.Preview = old + " → " + shot.Label + "\n" + doc.lines[shot.First].raw;
            }
            proposal = doc;
            selection = Selection;
        }

        internal void Apply(WorkbenchSceneDraft draft)
        {
            Require(Reviewed, "请先核对本次选图和替换范围。");
            Check(draft);
            draft.Change("应用工作稿图卡", doc => { doc.lines = proposal.lines; doc.cards = proposal.cards; });
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        private WorkbenchSceneBatch batchPlan;
        private Vector2 batchScroll;

        private void OpenBatch()
        {
            batchPlan = new WorkbenchSceneBatch(draft, catalog);
            notice = "";
            batchScroll = Vector2.zero;
        }

        private void DrawBatch()
        {
            var plan = batchPlan;
            GUILayout.Label("H01 · " + Doc.title + " · 仅工作稿引用，未作美术验收 · 已有镜头默认不替换", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("取消")) { batchPlan = null; notice = ""; return; }
                if (GUILayout.Button("预览所选变化")) Act(() => { plan.Review(draft); notice = ""; batchScroll = Vector2.zero; });
                int add = plan.Items.Count(e => e.Selected && e.Replace == null);
                int replace = plan.Items.Count(e => e.Selected && e.Replace != null);
                using (new EditorGUI.DisabledScope(!plan.Reviewed))
                    if (GUILayout.Button($"确认新增 {add} 镜 · 替换 {replace} 镜（可整批撤销）")) Act(() =>
                    {
                        string anchor = Doc.lines[cursor - 1].id;
                        string prior = draft.Revision;
                        plan.Apply(draft);
                        Rebuild();
                        Jump(Doc.lines.FindIndex(x => x.id == anchor));
                        notice = prior == draft.Revision ? "引用与当前稿相同，未修改。" : "已应用到当前工作稿，尚未保存。";
                    });
            }
            if (plan.Items.Count == 0) GUILayout.Label("本稿没有已开放的交接镜头。可在镜头页手动指定单槽。");
            if (notice != "") EditorGUILayout.HelpBox(notice, MessageType.Warning);
            using var scroll = new EditorGUILayout.ScrollViewScope(batchScroll);
            batchScroll = scroll.scrollPosition;
            foreach (var item in plan.Items)
            {
                var src = item.Source;
                using var group = new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                using (new EditorGUI.DisabledScope(item.Error != null))
                    item.Selected = GUILayout.Toggle(item.Selected, "", GUILayout.Width(18));
                if (item.Image) GUILayout.Label(item.Image, GUILayout.Width(144), GUILayout.Height(81));
                using var detail = new EditorGUILayout.VerticalScope();
                GUILayout.Label($"{src.Short} · {src.CueId} · {src.ImageId} · {src.Title} · " +
                    (src.ImageId == "Shot00" ? "复用现有黑场" : "带字占位"), EditorStyles.boldLabel);
                GUILayout.Label(src.Content + " · " + item.Size, EditorStyles.wordWrappedMiniLabel);
                GUILayout.Label(item.Error ?? (plan.Reviewed && item.Selected ? item.Preview :
                    item.Replace == null ? "新增镜头" : "已有镜头，勾选后仅替换图片，保留转场"), EditorStyles.wordWrappedLabel);
            }
        }
    }
}
