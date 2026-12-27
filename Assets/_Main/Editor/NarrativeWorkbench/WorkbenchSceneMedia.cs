using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchManuscript;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal static class WorkbenchSceneMedia
    {
        internal static string Stamp(Texture2D image)
        {
            string path = AssetDatabase.GetAssetPath(image);
            Require(image && path.StartsWith("Assets/", StringComparison.Ordinal) && !WorkbenchTrialStore.IsTrial(path) &&
                AssetDatabase.IsMainAsset(image) && AssetDatabase.LoadAssetAtPath<Texture2D>(path) == image,
                "请在工程中选择已导入的独立图片。");
            return AssetDatabase.GetAssetDependencyHash(path).ToString();
        }

        internal static Texture2D Image(string guid, string revision)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Require(texture && AssetDatabase.AssetPathToGUID(path) == guid && Stamp(texture) == revision, "图片被替换、移走或重新导入，请重新绑定。");
            return texture;
        }

        internal static Texture2D Board(Card card, int limit)
        {
            float scale = Mathf.Min(1, (float)limit / Math.Max(card.width, card.height));
            int w = Mathf.Max(1, Mathf.RoundToInt(card.width * scale)), h = Mathf.Max(1, Mathf.RoundToInt(card.height * scale));
            var image = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Director-" + card.id,
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var data = new Color32[w * h];
            var middle = Color.HSVToRGB(Convert.ToByte(card.id.Substring(6, 2), 16) / 255f, .36f, .55f);
            Color32 fill = middle, rule = Color.Lerp(middle, Color.white, .35f), corner = Color.Lerp(middle, Color.black, .42f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + .5f) / w, v = (y + .5f) / h;
                bool grid = Math.Abs(u - v) < .004f || Math.Abs(u + v - 1) < .004f ||
                    Math.Abs(u - .5f) < .0025f || Math.Abs(v - .5f) < .0025f;
                data[y * w + x] = grid ? rule : u < .05f || u > .95f || v < .05f || v > .95f ? corner : fill;
            }
            image.SetPixels32(data);
            image.Apply(false, true);
            return image;
        }

        internal static void Add(WorkbenchSceneDraft draft, WorkbenchCatalog catalog, int index, string panel, int layer)
        {
            var row = Line.Read($"SetLayerMedia({panel} DirectorStill -l {layer} -spd 1)", catalog, index + 1);
            Require(row.slots.Length == 1 && row.slots[0].layer == layer && row.slots[0].panel == panel,
                "无法按现有画面指令创建图层。");
            row.sourceSlot = "";
            draft.Change("在当前位置插入画面槽", scene => scene.lines.Insert(index, row));
        }

        internal static void Place(WorkbenchSceneDraft draft, int index, Card card, bool create)
        {
            Require(card != null && !string.IsNullOrWhiteSpace(card.name) && card.name.Length <= 64 &&
                !string.IsNullOrWhiteSpace(card.purpose) && card.purpose.Length <= 120 &&
                (long)card.width * card.height <= 8388608, "请输入名称、用途及有效尺寸，单图不超过 8388608 像素。");
            draft.Change(create ? "创建图片占位" : "引用场景图片", scene =>
            {
                if (create)
                {
                    Require(scene.cards.All(c => !string.Equals(c.name.Trim(), card.name.Trim(), StringComparison.OrdinalIgnoreCase)),
                        "已有同名占位，请从列表复用或另取名称。");
                    scene.cards.Add(card);
                }
                var source = scene.cards.Single(c => c.id == card.id);
                var slot = scene.lines[index].slots.Single();
                slot.plate = source.id;
                slot.image = source.guid;
                slot.stamp = source.revision;
            });
        }

        internal static void Bind(WorkbenchSceneDraft draft, int index, Texture2D image, bool all)
        {
            string stamp = image ? Stamp(image) : "";
            string guid = image ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image)) : "";
            draft.Change(image ? "绑定真实图片" : "回到图片占位", scene =>
            {
                var slot = scene.lines[index].slots.Single();
                var card = scene.cards.Single(c => c.id == slot.plate);
                if (all) { card.guid = guid; card.revision = stamp; }
                foreach (var target in scene.lines.SelectMany(row => row.slots)
                    .Where(x => all ? x.plate == slot.plate : x == slot))
                { target.image = guid; target.stamp = stamp; }
            });
        }

        internal static void Timing(WorkbenchSceneDraft draft, int index, float speed, bool immediate) =>
            draft.Change("调整图片转场", scene =>
            {
                Require(speed >= .05f && speed <= 10, "试演速度范围 0.05 至 10。");
                var slot = scene.lines[index].slots.Single();
                slot.speed = speed;
                slot.immediate = immediate;
            });

        internal static string Describe(Slot slot)
        {
            string timing = slot.immediate ? "立即" : $"速度 {slot.speed:G4} 约 {1 / (3 * slot.speed):0.###} 秒";
            return $"{slot.panel} / 层 {slot.layer} · {timing}" + (slot.blocking ? " · 等待完成" : "") +
                (string.IsNullOrEmpty(slot.blend) ? "" : " · 遮罩 " + slot.blend);
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        [SerializeField] private string cardName = "窗外", purpose = "镜头背景";
        [SerializeField] private int width = 1920, height = 1080, panel = 1, layer, existing;
        private readonly string[] panels = { "Background", "Cinematic", "Foreground" };
        private Texture2D board, next;
        private bool replaceAll;
        private string boardId, previewError;
        private Texture2D shown;
        private string displayedId;

        partial void ReleaseImages()
        {
            if (board) DestroyImmediate(board);
            boardId = displayedId = previewError = null;
            shown = next = board = null;
        }

        private Texture2D Preview(Line row)
        {
            if (displayedId == row.id) return shown;
            displayedId = row.id;
            previewError = null;
            var slot = row.slots.Single();
            shown = null;
            try
            {
                if (slot.plate == "")
                {
                    string path = catalog.AssetPath<Texture2D>(FilePaths.resources_backgroundImages, slot.media);
                    if (path != null) shown = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (!shown) previewError = "当前槽没有可确认的静态图片，请指定占位。";
                }
                else if (slot.image != "") shown = WorkbenchSceneMedia.Image(slot.image, slot.stamp);
                else
                {
                    if (boardId != slot.plate)
                    {
                        if (board) DestroyImmediate(board);
                        board = WorkbenchSceneMedia.Board(Doc.cards.Single(x => x.id == slot.plate), 900);
                        boardId = slot.plate;
                    }
                    shown = board;
                }
            }
            catch (Exception e) { previewError = e.Message; }
            return shown;
        }

        private void OnProjectChange() => ReleaseImages();

        private static void Stage(Texture2D texture, string title, float aspect)
        {
            Rect frame = GUILayoutUtility.GetAspectRect(16f / 9f, GUILayout.MaxHeight(235), GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(frame, Color.black);
            if (texture) GUI.DrawTexture(frame, texture, ScaleMode.StretchToFill);
            if (texture && aspect > 0 && Math.Abs(aspect - (16f / 9f)) > .01f)
            {
                Rect fit = frame;
                if (aspect < frame.width / frame.height) fit.width = frame.height * aspect;
                else fit.height = frame.width / aspect;
                fit.center = frame.center;
                Handles.BeginGUI();
                Handles.DrawSolidRectangleWithOutline(fit, Color.clear, Color.yellow);
                Handles.EndGUI();
            }
            GUI.Label(new Rect(frame.x + 4, frame.y + 3, frame.width - 8, 21), title, EditorStyles.helpBox);
        }

        partial void DrawSlot(Line row)
        {
            var active = row.slots.Length > 0 ? row : Doc.lines.Take(cursor).LastOrDefault(x => x.slots.Length > 0);
            if (active != null)
            {
                var sceneSlot = active.slots.Single();
                var chosen = Doc.cards.SingleOrDefault(x => x.id == sceneSlot.plate);
                var texture = Preview(active);
                string title = chosen == null ? sceneSlot.media :
                    $"{chosen.name} · {chosen.width}×{chosen.height} · {chosen.purpose}" + (sceneSlot.image == "" ? " · 占位" : " · 已绑定");
                Stage(texture, "当前镜头 · " + title, texture ? (float)texture.width / texture.height : 0);
                if (previewError != null) EditorGUILayout.HelpBox(previewError, MessageType.Warning);
                GUILayout.Label(WorkbenchSceneMedia.Describe(sceneSlot), EditorStyles.miniLabel);
            }
            if (row.slots.Length == 0)
            {
                using var line = new EditorGUILayout.HorizontalScope();
                panel = EditorGUILayout.Popup(panel, panels);
                GUILayout.Label("层"); layer = EditorGUILayout.IntField(layer, GUILayout.Width(38));
                if (GUILayout.Button("在本句前插入画面")) Act(() =>
                {
                    WorkbenchSceneMedia.Add(draft, catalog, cursor - 1, panels[panel], layer);
                    if (first >= cursor) first = cursor;
                    if (last >= cursor) last++;
                    Rebuild();
                });
                return;
            }

            var slot = row.slots.Single();
            if (row.raw.Contains(" -s ")) GUILayout.Label("原稿 -s 没有速度含义。此处使用实际生效的速度。", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool immediate = GUILayout.Toggle(slot.immediate, "立即");
                GUILayout.Label("转场速度");
                float speed = EditorGUILayout.DelayedFloatField(slot.speed, GUILayout.Width(60));
                if (immediate != slot.immediate || speed != slot.speed)
                    Act(() => { WorkbenchSceneMedia.Timing(draft, cursor - 1, speed, immediate); Rebuild(); });
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("名称"); cardName = EditorGUILayout.TextField(cardName);
                width = EditorGUILayout.IntField(width, GUILayout.Width(53));
                GUILayout.Label("×"); height = EditorGUILayout.IntField(height, GUILayout.Width(53));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("用途"); purpose = EditorGUILayout.TextField(purpose);
                if (GUILayout.Button("创建并用于本槽")) Act(() =>
                {
                    var card = new Card { name = cardName.Trim(), purpose = purpose.Trim(), width = width, height = height };
                    WorkbenchSceneMedia.Place(draft, cursor - 1, card, true);
                    existing = Doc.cards.Count - 1;
                    Rebuild();
                });
            }
            if (Doc.cards.Count == 0) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                existing = EditorGUILayout.Popup(Mathf.Clamp(existing, 0, Doc.cards.Count - 1),
                    Doc.cards.Select(x => $"{x.name} · {x.width}×{x.height}").ToArray());
                if (GUILayout.Button("复用")) Act(() =>
                {
                    WorkbenchSceneMedia.Place(draft, cursor - 1, Doc.cards[existing], false);
                    Rebuild();
                });
            }
            if (slot.plate == "") return;
            var reference = Doc.cards.Single(x => x.id == slot.plate);
            var references = Doc.lines.Select((r, i) => (r, i)).Where(x => x.r.slots.Any(s => s.plate == slot.plate)).ToArray();
            next = (Texture2D)EditorGUILayout.ObjectField("替换为", next, typeof(Texture2D), false);
            replaceAll = GUILayout.Toolbar(replaceAll ? 1 : 0, new[] { "仅此槽", $"本稿全部 {references.Length} 处" }) == 1;
            if (replaceAll) GUILayout.Label("将替换第 " + string.Join("、", references.Select(x => x.i + 1)) + " 行及后续复用默认图", EditorStyles.wordWrappedMiniLabel);
            if (next)
            {
                float ratio = (float)next.width / next.height;
                Stage(next, $"替换预览 · {next.name} · {next.width}×{next.height}", ratio);
                if (Math.Abs(ratio - (float)reference.width / reference.height) > .005f)
                    EditorGUILayout.HelpBox("新旧宽高比不同。游戏会铺满画面，黄框表示保持原图比例的范围。", MessageType.Warning);
            }
            void Apply(Texture2D image) => Act(() =>
            {
                WorkbenchSceneMedia.Bind(draft, cursor - 1, image, replaceAll);
                replaceAll = false;
                Rebuild();
            });
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!next)) if (GUILayout.Button("确认替换")) Apply(next);
                if (GUILayout.Button("恢复占位")) Apply(null);
            }
        }
    }
}
