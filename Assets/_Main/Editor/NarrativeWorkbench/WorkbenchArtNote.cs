using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchLocaleSet;
using static Goldfish.Narrative.Editor.WorkbenchShotIndex;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    [Serializable]
    internal sealed class WorkbenchArtNote
    {
        // The manuscript contract permits exactly one media slot per shot line.
        public string id = New("art."), shot, start, end, asset, name, text;
        public int width, height, status, side;
        public Rect area;
        internal static readonly string[] States = { "待处理", "制作中", "待复核", "已完成" };
        internal bool Valid => Token(id, "art.") && Token(shot, "line.") && Token(start, "line.") && Token(end, "line.") &&
            !string.IsNullOrWhiteSpace(text) && text.Length <= 512 && width > 0 && height > 0 &&
            side >= 0 && side < Sides.Length && status >= 0 && status < States.Length && area.x >= 0 && area.y >= 0 && area.width > 0 && area.height > 0 &&
            area.xMax <= 1.000001f && area.yMax <= 1.000001f;
        internal string Summary => $"{name} · {States[status]} · 标签{Sides[side]} · {area:F3} · {text}";
        internal static string Binding(Shot s) => string.Join("|", s.Slot.panel, s.Slot.layer, s.Slot.media,
            s.Slot.plate, s.Slot.image, s.Slot.stamp, s.Image ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(s.Image)) : "");

        internal bool Covers(WorkbenchManuscript doc, WorkbenchShotIndex index, Shot s, int at)
        {
            if (s == null || doc.lines[s.Index].id != shot || Binding(s) != asset) return false;
            int a = doc.lines.FindIndex(x => x.id == start), b = doc.lines.FindIndex(x => x.id == end);
            return a >= s.Index && a <= at && at <= b && index.Active.TryGetValue(b, out var live) && live.Contains(s);
        }

        internal static readonly string[] Sides = { "自动", "上", "下", "左", "右" };
        internal static readonly Color Backdrop = new(.095f, .11f, .14f, .98f);
        internal static readonly Color Accent = new(1, .83f, .36f);

        // Both renderers use top-left, image-relative coordinates. Reserve the placeholder
        // heading and description (20–55%) and everything below 72% for dialogue.
        internal static Rect Place(Rect target, Vector2 size, int side, List<Rect> occupied)
        {
            Rect best = default;
            float cost = float.PositiveInfinity;
            const float gap = .022f;
            if (size.x > .96f || size.y > .16f) return best;
            void Try(int direction, float x, float y)
            {
                var box = new Rect(x, y, size.x, size.y);
                if (box.xMin < .019f || box.xMax > .981f || box.yMin < .029f || box.yMax > .721f ||
                    box.yMax > .2f && box.yMin < .55f || box.Overlaps(target) || occupied.Any(r => box.Overlaps(r))) return;
                float distance = (box.center - target.center).sqrMagnitude + (side != 0 && direction != side ? 4 : 0);
                if (distance >= cost) return;
                best = box;
                cost = distance;
            }
            float center = Mathf.Clamp(target.center.x - size.x / 2, .02f, .98f - size.x);
            foreach (float y in new[] { .19f - size.y, .03f, .56f, .72f - size.y })
            {
                if (y + size.y <= target.yMin - gap) Try(1, center, y);
                if (y >= target.yMax + gap) Try(2, center, y);
                Try(3, target.xMin - gap - size.x, y);
                Try(4, target.xMax + gap, y);
            }
            return best;
        }

        internal static Rect Marker(Rect area, Vector2 size, int side, List<Rect> occupied)
        {
            var box = Place(area, size, side, occupied);
            if (box.width > 0 || size.y > .16f || size.x > .95f) return box;
            // A full-frame annotation has no outside edge. Keep its index in the upper margin.
            for (float x = .02f; x + size.x < .99f; x += size.x + .01f)
            {
                var slot = new Rect(x, .03f, size.x, size.y);
                if (!occupied.Any(r => r.Overlaps(slot))) return slot;
            }
            return default;
        }

        internal static Rect Leader(Rect label, Rect target)
        {
            // Keep the short tick in the same safe band as the caption.
            float y = label.center.y;
            if (label.xMax < target.xMin) return new Rect(label.xMax, y, .02f, .004f);
            if (label.xMin > target.xMax) return new Rect(label.xMin - .02f, y, .02f, .004f);
            float x = Mathf.Clamp(target.center.x, label.xMin, label.xMax);
            float top = label.yMax < target.yMin ? label.yMax : label.yMin - .02f;
            return new Rect(x, top, .0025f, .02f);
        }

        internal static Rect Fit(Rect r, Texture t)
        {
            float scale = Mathf.Min(r.width / t.width, r.height / t.height);
            var size = new Vector2(t.width, t.height) * scale;
            return new Rect(r.center - size / 2, size);
        }

        internal static Rect Pixels(Rect view, Rect n) =>
            new(Rect.NormalizedToPoint(view, n.position), Vector2.Scale(view.size, n.size));

        internal static Rect Drag(int operation, Rect old, Vector2 origin, Vector2 point)
        {
            point = Vector2.Min(Vector2.one, Vector2.Max(Vector2.zero, point));
            if (operation == 1)
                return new Rect(Vector2.Max(Vector2.zero, Vector2.Min(Vector2.one - old.size, old.position + point - origin)), old.size);
            if (operation == 2) return new Rect(old.position, Vector2.Max(Vector2.zero, point - old.position));
            return new Rect(Vector2.Min(point, origin), Vector2.Max(point, origin) - Vector2.Min(point, origin));
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        [SerializeField] private bool showArt = true;
        private string artSelection, artAnchor, artQuery = "", artText = "";
        private int artStart, artEnd, artStatus, artSide, artDrag, artLayer;
        private Rect artArea, originalArea;
        private Vector2 artOrigin;
        private static readonly Color Ink = new(1, .77f, .24f);

        private static void Outline(Rect r, Color color)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2), color);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2, r.width, 2), color);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 2, r.height), color);
            EditorGUI.DrawRect(new Rect(r.xMax - 2, r.y, 2, r.height), color);
        }

        private void DrawNotes(Rect view, Shot shot, int at, bool editing = false)
        {
            if (view.width <= 0 || view.height <= 0) return;
            var occupied = new List<Rect>();
            var style = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, richText = false };
            style.normal.textColor = WorkbenchArtNote.Accent;
            for (int i = 0; i < Doc.annotations.Count; i++)
            {
                var n = Doc.annotations[i];
                if (!n.Covers(Doc, Index, shot, at)) continue;
                bool selected = editing && n.id == artSelection;
                Rect area = selected ? artArea : n.area;
                if (!selected) Outline(WorkbenchArtNote.Pixels(view, area), Ink);
                var caption = new GUIContent(selected ? artText : n.text, n.Summary);
                int side = selected ? artSide : n.side;
                Rect Place()
                {
                    Vector2 size = style.CalcSize(caption) + new Vector2(14, 6);
                    return WorkbenchArtNote.Place(area, new Vector2(size.x / view.width, size.y / view.height), side, occupied);
                }
                var box = Place();
                if (box.width == 0)
                {
                    caption.text = "#" + (i + 1);
                    Vector2 marker = style.CalcSize(caption) + new Vector2(6, 1);
                    box = WorkbenchArtNote.Marker(area, new Vector2(marker.x / view.width, marker.y / view.height), side, occupied);
                }
                if (box.width == 0) continue;
                occupied.Add(box);
                var label = WorkbenchArtNote.Pixels(view, box);
                var tick = WorkbenchArtNote.Pixels(view, WorkbenchArtNote.Leader(box, area));
                tick.size = Vector2.Max(Vector2.one, tick.size);
                EditorGUI.DrawRect(tick, Ink);
                EditorGUI.DrawRect(label, WorkbenchArtNote.Backdrop);
                GUI.Label(label, caption, style);
            }
        }

        private void SelectNote(WorkbenchArtNote note, int at)
        {
            artSelection = note?.id;
            artText = note?.text ?? "";
            artArea = note?.area ?? default;
            artStatus = note?.status ?? 0;
            artSide = note?.side ?? 0;
            artStart = note == null ? at + 1 : Doc.lines.FindIndex(x => x.id == note.start) + 1;
            artEnd = note == null ? at + 1 : Doc.lines.FindIndex(x => x.id == note.end) + 1;
        }

        private void DrawCanvas(Shot shot, Texture2D image, int at)
        {
            Rect outer = GUILayoutUtility.GetRect(1, Mathf.Clamp(position.height * .37f, 142, 400), GUILayout.ExpandWidth(true));
            Rect r = WorkbenchArtNote.Fit(outer, image);
            EditorGUI.DrawRect(outer, Color.black);
            GUI.DrawTexture(r, image);
            DrawNotes(r, shot, at, true);
            var bounds = WorkbenchArtNote.Pixels(r, artArea);
            var handle = new Rect(bounds.xMax - 6, bounds.yMax - 6, 10, 10);
            if (artArea.width > 0 && artArea.height > 0)
            {
                Outline(bounds, Color.cyan);
                EditorGUI.DrawRect(handle, Color.cyan);
            }
            int control = GUIUtility.GetControlID(FocusType.Passive, r);
            var e = Event.current;
            Vector2 mouse = e.mousePosition;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(mouse))
            {
                GUI.FocusControl(null);
                artDrag = 0;
                if (artArea.width > 0 && handle.Contains(mouse)) artDrag = 2;
                else if (bounds.Contains(mouse)) artDrag = 1;
                else
                {
                    var hit = Doc.annotations.LastOrDefault(n => n.Covers(Doc, Index, shot, at) &&
                        WorkbenchArtNote.Pixels(r, n.area).Contains(mouse));
                    if (hit != null) { SelectNote(hit, at); artDrag = 1; }
                    else if (artSelection != null) SelectNote(null, at);
                }
                originalArea = artArea;
                artOrigin = Rect.PointToNormalized(r, mouse);
                GUIUtility.hotControl = control;
                e.Use();
            }
            else if (GUIUtility.hotControl == control)
            {
                if (e.type == EventType.MouseDrag)
                {
                    artArea = WorkbenchArtNote.Drag(artDrag, originalArea, artOrigin, Rect.PointToNormalized(r, mouse));
                    e.Use();
                    Repaint();
                }
                else if (e.type == EventType.MouseUp || e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    if (e.type == EventType.KeyDown || artArea.width * r.width < 4 || artArea.height * r.height < 4)
                        artArea = originalArea;
                    GUIUtility.hotControl = 0;
                    e.Use();
                }
            }
        }

        internal void SaveArt(Shot shot, Texture2D image)
        {
            Require(artStart > 0 && artStart <= artEnd && artEnd <= Doc.lines.Count, "起止稿行无效。");
            var note = new WorkbenchArtNote { shot = Doc.lines[shot.Index].id, name = shot.Name,
                start = Doc.lines[artStart - 1].id, end = Doc.lines[artEnd - 1].id, area = artArea,
                width = image.width, height = image.height, text = artText.Trim(), asset = WorkbenchArtNote.Binding(shot), status = artStatus, side = artSide };
            Require(note.Valid && note.Covers(Doc, Index, shot, artStart - 1), "请在同一镜头范围内框选并填写需求，最多 512 字。");
            if (artSelection != null) note.id = artSelection;
            draft.Change("更新美术标注", doc =>
            {
                int i = doc.annotations.FindIndex(x => x.id == note.id);
                if (i < 0) doc.annotations.Add(note);
                else doc.annotations[i] = note;
            });
            Rebuild();
            artAnchor = null;
            notice = "标注已应用到工作稿。保存工作稿后可重开。";
        }

        private void DrawArt()
        {
            int at = cursor - 1;
            if (Index.Active.TryGetValue(at, out var live) && live.Count > 1)
                artLayer = EditorGUILayout.Popup(Mathf.Clamp(artLayer, 0, live.Count - 1), live.Select(s => s.Name).ToArray());
            else artLayer = 0;
            var shot = live?[artLayer];
            var image = ReadingImage(shot);
            if (image)
            {
                string anchor = Doc.lines[shot.Index].id + Doc.lines[at].id + revisionLabel;
                if (artAnchor != anchor)
                {
                    SelectNote(null, at);
                    artEnd = Math.Max(artStart, shot.Last + 1);
                    artAnchor = anchor;
                }
                showArt = GUILayout.Toggle(showArt, "审阅时显示已应用标注");
                GUILayout.Label(shot.Label, EditorStyles.wordWrappedMiniLabel);
                DrawCanvas(shot, image, at);
                GUILayout.Label($"{image.width}×{image.height} · 拖框、拖动或拉右下角 · 应用后可撤销", EditorStyles.miniLabel);
                artSide = EditorGUILayout.Popup(new GUIContent("标签位置", "优先使用指定方向。空间不足时自动避让，长文按编号查阅美术清单。"), artSide,
                    WorkbenchArtNote.Sides.Select(s => new GUIContent(s)).ToArray());
                artText = EditorGUILayout.TextArea(artText, GUILayout.MinHeight(36));
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("稿行");
                    artStart = EditorGUILayout.IntField(artStart, GUILayout.Width(44));
                    GUILayout.Label("至");
                    artEnd = EditorGUILayout.IntField(artEnd, GUILayout.Width(44));
                    artStatus = EditorGUILayout.Popup(artStatus, WorkbenchArtNote.States);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("新框")) SelectNote(null, at);
                    if (GUILayout.Button(artSelection == null ? "添加标注" : "应用修改")) Act(() => SaveArt(shot, image));
                    if (Confirmed(Doc.lines[at]) && live.Count == 1 && GUILayout.Button("单句静图审阅"))
                        Act(() => WorkbenchArtPreview.Start(Doc, Index, shot, at, catalog, showNotes: showArt));
                }
            }
            else GUILayout.Label("请选择有静图的镜头或其覆盖行。", EditorStyles.helpBox);
            GUILayout.Label($"本稿美术清单 · {Doc.annotations.Count}   按镜头名、需求或状态查找", EditorStyles.miniLabel);
            artQuery = EditorGUILayout.TextField(artQuery, EditorStyles.toolbarSearchField);
            int number = 0;
            foreach (var note in Doc.annotations)
            {
                number++;
                if (note.Summary.IndexOf(artQuery, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int i = Doc.lines.FindIndex(x => x.id == note.start);
                int ownerIndex = Doc.lines.FindIndex(x => x.id == note.shot);
                Index.Shots.TryGetValue(ownerIndex, out var ownerShot);
                bool valid = note.Covers(Doc, Index, ownerShot, i);
                using var line = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button($"#{number}  " + (valid ? $"稿{i + 1}" : "失效待核") + " · " + note.name + " · " +
                    WorkbenchArtNote.States[note.status] + "\n" + note.text, EditorStyles.wordWrappedLabel) && ownerShot != null)
                {
                    int target = valid ? i : ownerIndex;
                    Jump(target);
                    artLayer = Index.Active[target].IndexOf(ownerShot);
                    artAnchor = note.shot + Doc.lines[target].id + revisionLabel;
                    SelectNote(note, target);
                }
                if (GUILayout.Button("删除", GUILayout.Width(44))) Act(() =>
                {
                    draft.Change("删除美术标注", d => d.annotations.RemoveAll(n => n.id == note.id));
                    Rebuild();
                });
            }
        }
    }
}
