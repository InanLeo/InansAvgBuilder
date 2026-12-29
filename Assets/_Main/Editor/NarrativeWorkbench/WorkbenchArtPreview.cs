using System;
using System.Collections.Generic;
using System.Linq;
using DIALOGUE;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // All review visuals live under a transient game layer. No scene, prefab or player-side component changes.
    internal static class WorkbenchArtPreview
    {
        [Serializable]
        private sealed class Review
        {
            public string guid, version, panel;
            public int layer;
            public WorkbenchManuscript.Card card;
            public WorkbenchArtNote[] notes;
            public int[] numbers;
        }
        private const string Key = "Goldfish.Director.Preview.art";
        private static Texture2D board;
        private static bool drawn;
        private static Review pending;

        internal static void Start(WorkbenchManuscript doc, WorkbenchShotIndex index,
            WorkbenchShotIndex.Shot shot, int at, WorkbenchCatalog catalog, bool full = false, bool showNotes = true)
        {
            var line = doc.lines[at];
            Require(!WorkbenchLocalPreview.Active && WorkbenchShotIndex.Classify(doc.id, line, catalog) is (WorkbenchShotIndex.Role.Cast or WorkbenchShotIndex.Role.Narration), "请选择已确认角色或旁白的对白。");
            var lines = full ? WorkbenchLocalPreview.Select(doc, at + 1) :
                new List<string> { WorkbenchSceneImport.Speech(line, catalog, true) };
            Require(full || line.body.IndexOfAny(new[] { '{', '}', '$', '<', '>' }) < 0,
                "单句静图审阅只支持无控制符的纯对白。");
            var review = new Review { panel = shot.Slot.panel, layer = shot.Slot.layer,
                notes = !showNotes ? Array.Empty<WorkbenchArtNote>() : doc.annotations.Where(n => n.Covers(doc, index, shot, at)).ToArray() };
            review.numbers = review.notes.Select(n => doc.annotations.IndexOf(n) + 1).ToArray();
            if (shot.Image)
            {
                review.guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(shot.Image));
                review.version = WorkbenchSceneMedia.Stamp(shot.Image);
            }
            else
            {
                Require(!full && shot.Slot.image == "" && shot.Slot.plate != "", "需重新核对静图。");
                review.card = doc.cards.Single(c => c.id == shot.Slot.plate);
            }
            SessionState.SetString(Key, JsonUtility.ToJson(review));
            try { WorkbenchLocalPreview.Start(lines, full ? "draft" : "art"); }
            catch { Clear(); throw; }
        }

        internal static void Clear()
        {
            SessionState.EraseString(Key);
            if (board) UnityEngine.Object.DestroyImmediate(board);
            board = null;
            pending = null;
            drawn = false;
        }

        internal static void Tick(DialogueSystem game)
        {
            if (drawn || WorkbenchLocalPreview.Mode is not ("draft" or "art")) return;
            if (pending == null)
            {
                string data = SessionState.GetString(Key, "");
                if (data.Length == 0) { drawn = true; return; }
                pending = JsonUtility.FromJson<Review>(data);
            }
            bool still = WorkbenchLocalPreview.Mode == "art";
            var layer = GraphicPanelManager.instance.GetPanel(still ? "Cinematic" : pending.panel)
                ?.GetLayer(still ? 0 : pending.layer, still);
            if (layer == null || !still && !game.prormpt.isShowing) return;
            var tex = !string.IsNullOrEmpty(pending.guid) ? WorkbenchSceneMedia.Image(pending.guid, pending.version)
                : board = WorkbenchSceneMedia.Board(pending.card, 1920);
            if (still) layer.SetTexture(tex, filePath: "Director/ArtReview", immediate: true);
            var image = layer.currentGraphic?.renderer;
            if (!image || image.texture != tex && image.material.GetTexture("_MainTex") != tex) return;
            drawn = true;
            var occupied = new List<Rect>();
            for (int i = 0; i < pending.notes.Length; i++)
                Overlay(image.rectTransform, pending.notes[i], game.dialogueContainer.dialogueText.font, pending.numbers[i], occupied);
        }

        private static void Overlay(RectTransform parent, WorkbenchArtNote note, TMP_FontAsset font, int number, List<Rect> occupied)
        {
            RectTransform Element(Vector2 min, Vector2 max)
            {
                var t = new GameObject("Director Art", typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
                var rect = (RectTransform)t.transform;
                rect.SetParent(parent, false);
                rect.anchorMin = min;
                rect.anchorMax = max;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                return rect;
            }
            void Edge(float x, float y, float right, float top)
            {
                var rect = Element(new Vector2(x, y), new Vector2(right, top));
                rect.sizeDelta = new Vector2(x == right ? 3 : 0, y == top ? 3 : 0);
                var edge = rect.gameObject.AddComponent<Image>();
                edge.raycastTarget = false;
                edge.color = new Color(1, .77f, .24f);
            }
            var a = note.area;
            Edge(a.x, 1 - a.yMax, a.xMax, 1 - a.yMax);
            Edge(a.x, 1 - a.y, a.xMax, 1 - a.y);
            Edge(a.x, 1 - a.yMax, a.x, 1 - a.y);
            Edge(a.xMax, 1 - a.yMax, a.xMax, 1 - a.y);
            RectTransform Fill(Rect box, Color tint)
            {
                var r = Element(new Vector2(box.x, 1 - box.yMax), new Vector2(box.xMax, 1 - box.y));
                var fill = r.gameObject.AddComponent<Image>();
                fill.raycastTarget = false;
                fill.color = tint;
                return r;
            }
            var caption = Element(Vector2.zero, Vector2.one);
            var text = caption.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.raycastTarget = false;
            text.richText = false;
            text.fontSize = 30;
            text.alignment = TextAlignmentOptions.Center;
            text.color = WorkbenchArtNote.Accent;
            text.text = note.text;
            Rect Place()
            {
                var size = text.GetPreferredValues(text.text, Mathf.Infinity, Mathf.Infinity) + new Vector2(36, 18);
                return WorkbenchArtNote.Place(a, new Vector2(size.x / parent.rect.width, size.y / parent.rect.height), note.side, occupied);
            }
            var box = Place();
            if (box.width == 0)
            {
                text.text = "#" + number;
                var marker = text.GetPreferredValues(text.text, Mathf.Infinity, Mathf.Infinity) + new Vector2(24, 12);
                box = WorkbenchArtNote.Marker(a, new Vector2(marker.x / parent.rect.width, marker.y / parent.rect.height), note.side, occupied);
            }
            if (box.width == 0) { UnityEngine.Object.Destroy(caption.gameObject); return; }
            occupied.Add(box);
            Fill(WorkbenchArtNote.Leader(box, a), WorkbenchArtNote.Accent);
            caption.SetParent(Fill(box, WorkbenchArtNote.Backdrop), false);
            caption.offsetMin = caption.offsetMax = Vector2.zero;
        }
    }
}
