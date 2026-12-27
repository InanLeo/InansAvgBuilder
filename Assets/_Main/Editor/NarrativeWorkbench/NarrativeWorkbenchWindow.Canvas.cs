using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow
    {
        [SerializeField] private Vector2 pan;
        [SerializeField] private float zoom = 0.93f;
        private float freeZoom = 0.93f;
        [SerializeField] private bool handles = true;
        private bool chapterMode;
        private Vector2 graphSize;
        private readonly List<(string path, int line, string target, string caption)> chapters = new();
        private WorkbenchStage.Actor dragging;
        private int dragControl;
        private Vector2 dragOrigin, dragPosition;
        private readonly List<(WorkbenchStage.Actor actor, Rect rect)> targets = new();

        private void DrawGraph(Rect rect)
        {
            Header(rect, chapterMode ? "章节" : "流程");
            if (Tool(new Rect(rect.xMax - 114, rect.y, 54, Bar), chapterMode ? "分支" : "章节",
                "在当前剧本流程与起点章节链之间切换"))
                Queue(() => { chapterMode = !chapterMode; if (chapterMode) TraceChapters(); recenter = true; });
            if (Tool(new Rect(rect.xMax - 60, rect.y, 60, Bar), $"{Mathf.RoundToInt(zoom * 100)}%",
                "点击重置并居中 · 滚轮缩放 · 拖动空白处平移"))
            { freeZoom = zoom = 1; recenter = true; }
            Rect area = new(rect.x, rect.y + Bar, rect.width, rect.height - Bar);
            GUI.BeginGroup(area);
            var viewport = new Rect(Vector2.zero, area.size);
            EditorGUI.DrawRect(viewport, EditorGUIUtility.isProSkin ? new Color(0.158f, 0.158f, 0.158f) :
                new Color(0.71f, 0.71f, 0.71f));
            if (recenter || graphSize != viewport.size)
            {
                graphSize = viewport.size;
                var focus = script.Flow.Focus(selected, graphSize.x, graphSize.y, freeZoom);
                int chapter = Mathf.Max(0, chapters.FindIndex(c => c.path == draft.SourcePath));
                Vector2 center = chapterMode ? new Vector2(0, chapter * 83) : new Vector2(focus.x, focus.y);
                zoom = chapterMode ? freeZoom : focus.scale;
                pan = viewport.center - center * zoom;
                recenter = false;
            }
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            if (viewport.Contains(e.mousePosition) && e.type == EventType.ScrollWheel)
            {
                float next = Mathf.Clamp(zoom * Mathf.Pow(1.1f, -e.delta.y * 0.6f), 0.53f, 1.45f);
                pan = e.mousePosition - (e.mousePosition - pan) * next / zoom;
                zoom = next;
                if (chapterMode || script.Flow.Fork(selected) == null) freeZoom = next;
                e.Use();
            }
            if (e.type == EventType.Repaint)
            {
                float spacing = 23 * zoom;
                for (float x = pan.x % spacing; x < viewport.width; x += spacing)
                    EditorGUI.DrawRect(new Rect(x, 0, 1, viewport.height), Stripe);
                for (float y = pan.y % spacing; y < viewport.height; y += spacing)
                    EditorGUI.DrawRect(new Rect(0, y, viewport.width, 1), Stripe);
                if (!chapterMode)
                    foreach (var node in script.Flow.Nodes)
                        foreach (var next in node.Next)
                            DrawEdge(NodeRect(node.Center, node.Rank), NodeRect(next.Center, next.Rank), viewport,
                                node == script.Flow.Owner[selected] || next == script.Flow.Owner[selected]);
                else
                    for (int i = 1; i < chapters.Count; i++)
                        DrawEdge(NodeRect(0, i - 1), NodeRect(0, i), viewport, chapters[i].path == draft.SourcePath);
            }

            if (chapterMode)
            {
                for (int i = 0; i < chapters.Count; i++)
                {
                    var chapter = chapters[i];
                    var bounds = NodeRect(0, i);
                    if (!bounds.Overlaps(viewport)) continue;
                    bool active = chapter.path == draft.SourcePath;
                    if (NodeBox(bounds, Path.GetFileNameWithoutExtension(chapter.path), chapter.caption, active,
                        chapter.target == null ? Changed : Accent))
                        Queue(() =>
                        {
                            if (!active) Navigate(chapter.path);
                            if (draft.SourcePath == chapter.path)
                            { chapterMode = false; Go(chapter.line); recenter = true; }
                        });
                }
                if (chapters.Count == 0) GUI.Label(viewport, "没有可追踪的起点", EditorStyles.centeredGreyMiniLabel);
            }
            else
            {
                foreach (var node in script.Flow.Nodes)
                {
                    var bounds = NodeRect(node.Center, node.Rank);
                    if (!bounds.Overlaps(viewport)) continue;
                    Beat first = node.First;
                    string range = first.Index == node.Last ? $"{first.Index + 1}" : $"{first.Index + 1}–{node.Last + 1}";
                    string label = node.Caption == "汇合" || node.Caption == "否则" ? node.Caption :
                        first.Kind == BeatKind.Blank ? "片段" : first.Label;
                    Color color = first.Kind switch
                    {
                        BeatKind.Choice or BeatKind.Condition => Changed,
                        BeatKind.Variable or BeatKind.Option => new Color(0.49f, 0.71f, 0.45f),
                        BeatKind.Load or BeatKind.End => new Color(0.66f, 0.46f, 0.84f),
                        _ => Accent
                    };
                    if (node.Landing != first.Index) range = "→ " + (node.Landing + 1);
                    if (NodeBox(bounds, label + "    " + range, node.Caption, node == script.Flow.Owner[selected], color))
                    {
                        bool follow = e.clickCount == 2 && first.Target != null;
                        Queue(() =>
                        {
                            if (follow) Navigate(first.Target);
                            else { search = ""; SwitchView(Screenplay); Go(node.Landing); }
                        });
                    }
                    if (e.type == EventType.ContextClick && bounds.Contains(e.mousePosition))
                    { RowMenu(node.Landing); e.Use(); }
                }
            }
            if (e.type == EventType.MouseDown && viewport.Contains(e.mousePosition) && e.button != 1)
            { GUIUtility.hotControl = id; e.Use(); }
            if (GUIUtility.hotControl == id)
            {
                if (e.type == EventType.MouseDrag) { pan += e.delta; Repaint(); e.Use(); }
                if (e.type == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); }
            }
            GUI.EndGroup();
        }

        private void TraceChapters()
        {
            chapters.Clear();
            string path = catalog.StartingPath;
            if (WorkbenchCatalog.Locale(draft.SourcePath) == "en" && !string.IsNullOrEmpty(path)) path = catalog.Alternate(path);
            var visited = new HashSet<string>();
            while (!string.IsNullOrEmpty(path) && visited.Add(path))
            {
                var source = path == draft.SourcePath ? draft : WorkbenchDraft.Open(path);
                try
                {
                    var document = source == draft ? script : new WorkbenchScript(source, catalog);
                    var exits = document.Beats.Where(b => b.Kind == BeatKind.Load || b.Kind == BeatKind.End).ToArray();
                    var end = exits.FirstOrDefault();
                    string destination = exits.Length == 1 && end.Arms.Count == 0 ? end.Target : null;
                    string label = exits.Length > 1 ? "存在多条出口，打开剧本查看" : end == null ? "未找到出口" :
                        visited.Contains(destination) ? "循环 · " + end.Summary :
                        end.Kind == BeatKind.Load && destination == null ? "目标待核对 · " + end.Summary : end.Summary;
                    chapters.Add((path, end?.Index ?? 0, destination, label));
                    path = destination;
                }
                finally { if (source != draft) DestroyImmediate(source); }
            }
        }

        private Rect NodeRect(float column, int rank)
        {
            Vector2 size = new Vector2(182, 51) * zoom;
            return new Rect(pan + new Vector2(211 * column, 83 * rank) * zoom - size / 2, size);
        }

        private static void DrawEdge(Rect a, Rect b, Rect viewport, bool active)
        {
            if (a.yMax > viewport.yMax || b.yMin < 0) return;
            Vector2 start = new(a.center.x, a.yMax), end = new(b.center.x, b.yMin - 3);
            float offset = Mathf.Min(37, (end.y - start.y) / 2);
            Color color = active ? Accent : EditorGUIUtility.isProSkin ? Color.gray : Color.darkGray;
            Handles.DrawBezier(start, end, start + Vector2.up * offset, end - Vector2.up * offset,
                color, null, active ? 2.5f : 1.7f);
            Color prev = Handles.color;
            Handles.color = color;
            Handles.DrawAAConvexPolygon(end + new Vector2(-4, -5), end + new Vector2(4, -5), end + new Vector2(0, 1));
            Handles.color = prev;
        }

        private static void FitLabel(Rect rect, string value, GUIStyle style)
        {
            string full = value ?? "";
            var content = Tip(full, full);
            if (Event.current.type == EventType.Repaint && style.CalcSize(content).x > rect.width)
            {
                int low = 0, high = full.Length;
                while (low < high)
                {
                    int mid = (low + high + 1) / 2;
                    content.text = full.Substring(0, mid) + "…";
                    if (style.CalcSize(content).x <= rect.width) low = mid;
                    else high = mid - 1;
                }
                if (low > 0 && char.IsHighSurrogate(full[low - 1])) low--;
                content.text = full.Substring(0, low) + "…";
            }
            GUI.Label(rect, content, style);
        }

        private bool NodeBox(Rect rect, string title, string caption, bool active, Color color)
        {
            EditorGUI.DrawRect(rect, active ? Accent : Divider);
            float edge = active ? 2 : 1;
            Rect inner = new(rect.x + edge, rect.y + edge, rect.width - 2 * edge, rect.height - 2 * edge);
            EditorGUI.DrawRect(inner, EditorGUIUtility.isProSkin ? new Color(0.244f, 0.244f, 0.244f) :
                new Color(0.87f, 0.87f, 0.87f));
            EditorGUI.DrawRect(new Rect(inner.x, inner.y, 4, inner.height), color);
            EditorGUI.DrawRect(new Rect(inner.x + 4, inner.y, inner.width - 4, inner.height * 0.5f), active ? SelectionColor : Stripe);
            var titleRect = new Rect(inner.x + 7, inner.y, inner.width - 10, inner.height * 0.5f);
            if (zoom < 0.76f)
            {
                titleRect.height *= 2;
                FitLabel(titleRect, title + "  " + caption, EditorStyles.label);
            }
            else
            {
                FitLabel(titleRect, title, EditorStyles.boldLabel);
                titleRect.y += titleRect.height;
                FitLabel(titleRect, caption, EditorStyles.label);
            }
            EditorGUI.DrawRect(new Rect(rect.center.x - 3, rect.yMin - 2, 6, 4), color);
            EditorGUI.DrawRect(new Rect(rect.center.x - 3, rect.yMax - 2, 6, 4), color);
            Event e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !rect.Contains(e.mousePosition)) return false;
            e.Use();
            return true;
        }

        private void DrawStage(Rect area)
        {
            bool sampling = timeline?.Active == true;
            var stage = DisplayStage;
            string mode = sampling ? continuous ? "连演预览" : "单条预演" : "整行目标";
            Header(area, "");
            string title = (displayingProposal ? "待应用  ·  " : "舞台  ·  ") + mode;
            string cast = stage.Actors.Count == 0 ? "尚未创建角色" :
                string.Join("   ", stage.Actors.Select(actor => actor.Name + " " + actor.Framing()));
            FitLabel(new Rect(area.x + 6, area.y, Mathf.Max(1, area.width - 110), Bar),
                title + "    " + cast, EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(sampling))
                handles = GUI.Toggle(new Rect(area.xMax - 98, area.y, 46, Bar), handles,
                    Tip("定位", sampling ? "按 Esc 返回整行目标再拖动" : "拖动可见角色，在草稿中记录锚点坐标"),
                    EditorStyles.toolbarButton);
            if (Tool(new Rect(area.xMax - 52, area.y, 52, Bar), "图层" + (stage.Notes.Count > 0 ? " !" : ""),
                stage.Notes.Count == 0 ? "检查角色、图层及未模拟的状态" : string.Join("\n", stage.Notes.Distinct().Take(6))))
                Queue(() => SwitchInspector(Layers));
            Rect canvas = new(area.x, area.y + Bar, area.width, area.height - Bar * 2);
            EditorGUI.DrawRect(canvas, new Color(0.09f, 0.09f, 0.09f));
            float width = Mathf.Min(canvas.width, canvas.height * 16 / 9);
            Rect frame = new(canvas.center.x - width / 2, canvas.center.y - width * 9 / 32, width, width * 9 / 16);
            GUI.BeginGroup(frame);
            var full = new Rect(Vector2.zero, frame.size);
            EditorGUI.DrawRect(full, new Color(0.05f, 0.05f, 0.05f));
            DrawPanel(full, "Background");
            targets.Clear();
            foreach (var actor in stage.Actors)
            {
                if (!actor.Visible || !actor.Root) continue;
                Vector2 at = actor == dragging ? dragPosition : actor.Position;
                Rect hit = default;
                foreach (var layer in actor.Layers)
                {
                    if (!layer.Sprite) continue;
                    var rect = actor.LayerRect(layer, full, at);
                    Color saved = GUI.color;
                    GUI.color = saved * new Color(1, 1, 1, actor.Opacity * layer.Opacity);
                    WorkbenchStage.DrawSprite(rect, layer.Sprite, actor.Right);
                    GUI.color = saved;
                    hit = hit.width == 0 ? rect : Rect.MinMaxRect(Mathf.Min(rect.xMin, hit.xMin),
                        Mathf.Min(rect.yMin, hit.yMin), Mathf.Max(rect.xMax, hit.xMax), Mathf.Max(rect.yMax, hit.yMax));
                }
                if (hit.Overlaps(full)) targets.Add((actor, hit));
            }
            DrawPanel(full, "Cinematic");
            if (stage.Overlay && stage.OverlayAlpha > 0)
            {
                Color saved = GUI.color;
                GUI.color = saved * new Color(1, 1, 1, stage.OverlayAlpha);
                WorkbenchStage.DrawSprite(full, stage.Overlay);
                GUI.color = saved;
            }
            DrawPanel(full, "ForeGround");
            if (Current.Kind is BeatKind.Choice or BeatKind.Condition)
                DrawDecision(full);
            else
            {
                if (!sampling && targets.Count == 0 && stage.Images.Count == 0)
                    GUI.Label(full, "此处没有可预览的画面", EditorStyles.centeredGreyMiniLabel);
                if (!sampling) DrawDialogue(full);
                if (handles && !sampling) DragActors(full);
            }
            GUI.EndGroup();
            var caption = new Rect(area.x + 5, area.yMax - Bar, area.width - 9, Bar);
            string speech = string.IsNullOrEmpty(stage.Speaker) ? stage.Speech : stage.Speaker + "   " + stage.Speech;
            if (!sampling && layoutExpanded && englishLayout) speech = englishIssue ?? englishBody;
            if (dragging != null) speech = $"{dragging.Name}   {dragPosition.x:0.###}, {dragPosition.y:0.###}    松开应用，Esc 取消";
            FitLabel(caption, speech ?? "本章尚无对白", EditorStyles.label);
        }

        private void DrawDecision(Rect frame)
        {
            var header = script.Flow.Owner[selected];
            var branches = header.Next;
            float width = Mathf.Min(390, frame.width - 24);
            float height = Mathf.Min(54 + branches.Count * 28, frame.height);
            Rect area = new(frame.center.x - width / 2, frame.center.y - height / 2, width, height);
            EditorGUI.DrawRect(area, new Color(0.07f, 0.07f, 0.07f, 0.89f));
            float available = height - branches.Count * 24;
            if (available < 1 || width < 108)
            {
                FitLabel(area, "请在属性页定位分支", EditorStyles.whiteMiniLabel);
                return;
            }
            float buttonsStart = available >= 52 ? 45 : available >= 25 ? 23 : 1;
            if (buttonsStart > 1)
                FitLabel(new Rect(area.x + 9, area.y + 2, width - 18, 20), header.Caption, EditorStyles.whiteBoldLabel);
            if (buttonsStart > 23)
                FitLabel(new Rect(area.x + 9, area.y + 23, width - 18, 18),
                    "只定位原文，不执行判定", EditorStyles.whiteMiniLabel);
            for (int i = 0; i < branches.Count; i++)
            {
                var branch = branches[i];
                string label = Current.Kind == BeatKind.Choice ? branch.Caption.TrimStart('-').Trim() :
                    branch.Caption == "否则" ? "否则" : branch.Caption == "汇合" ? "不满足 · 汇合" : "满足";
                string result = branch.Next.FirstOrDefault()?.Caption;
                if (Current.Kind == BeatKind.Choice && !string.IsNullOrEmpty(result) && result != "汇合")
                    label += "    →    " + result;
                Rect line = new(area.x + 8, area.y + buttonsStart + i * 24, width - 16, 22);
                int target = branch.Landing;
                string route = $"第 {target + 1} 行  " + label;
                string help = route + "\n" + script.Beats[target].Text.Trim() + "\n只定位剧本原文，不执行选择或判定。";
                if (GUI.Button(line, Tip("", help))) Queue(() =>
                    { search = ""; SwitchView(Screenplay); Go(target); });
                FitLabel(new Rect(line.x + 6, line.y + 2, line.width - 12, line.height - 4), route, EditorStyles.label);
            }
        }

        private readonly WorkbenchCompositor compositor = new();
        private readonly Dictionary<UnityEngine.Video.VideoClip, WorkbenchVideo> movies = new();
        internal string MediaError { get; private set; }

        private void DrawPanel(Rect rect, string panel)
        {
            foreach (var image in DisplayStage.Images)
            {
                if ((!image.Texture && (!image.Video || image.Start < 0)) || image.Opacity <= 0 ||
                    !string.Equals(panel, image.Cue.Panel, StringComparison.OrdinalIgnoreCase)) continue;
                if (Event.current.type != EventType.Repaint) continue;
                Texture source = image.Texture;
                if (image.Video)
                {
                    if (MediaError == null)
                    {
                        try
                        {
                            if (!movies.TryGetValue(image.Video, out var movie))
                                movies.Add(image.Video, movie = new WorkbenchVideo(image.Video));
                            source = movie.Frame(image.MovieTime);
                        }
                        catch (Exception ex)
                        {
                            MediaError = "静音视频预演不可用 · " + ex.GetBaseException().Message;
                            PauseTimeline();
                        }
                    }
                    if (!source)
                    {
                        GUI.Label(rect, Tip("静音视频预演不可用，悬停查看", MediaError), EditorStyles.centeredGreyMiniLabel);
                        continue;
                    }
                }
                if (image.Mask)
                {
                    try { source = compositor.Draw(image, source, Mathf.CeilToInt(rect.width * EditorGUIUtility.pixelsPerPoint)); }
                    catch (Exception ex)
                    {
                        PauseTimeline();
                        GUI.Label(rect, Tip("遮罩渲染失败，已暂停。", ex.Message), EditorStyles.centeredGreyMiniLabel);
                        continue;
                    }
                }
                Color saved = GUI.color;
                GUI.color = saved * new Color(1, 1, 1, image.Mask ? 1 : image.Opacity);
                GUI.DrawTexture(rect, source, ScaleMode.StretchToFill, true);
                GUI.color = saved;
            }
        }

        private void DragActors(Rect stageRect)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                var (actor, rect) = targets[i];
                var marker = new Rect(Mathf.Clamp(rect.center.x - 42, 0, stageRect.width - 84),
                    Mathf.Clamp(rect.yMax - 21, 2, stageRect.height - 21), 84, 19);
                var color = actor.Name == stage.SpeakerId ? Accent : new Color(0.12f, 0.12f, 0.12f, 0.78f);
                EditorGUI.DrawRect(marker, color);
                GUI.Label(marker, actor.Name, EditorStyles.whiteMiniLabel);
                if (!actor.CanPlace || stale || !draft.CanEdit || pending) continue;
                EditorGUIUtility.AddCursorRect(rect, MouseCursor.MoveArrow);
                if (e.type != EventType.MouseDown || !stageRect.Contains(e.mousePosition) ||
                    (!rect.Contains(e.mousePosition) && !marker.Contains(e.mousePosition))) continue;
                if (e.button == 1) { Queue(() => PrepareActor(actor.Name)); e.Use(); continue; }
                if (e.button != 0) continue;
                dragControl = GUIUtility.hotControl = id;
                dragging = actor;
                dragOrigin = e.mousePosition;
                dragPosition = actor.Position;
                e.Use();
            }
            if (dragging == null || GUIUtility.hotControl != dragControl) return;
            if (e.type == EventType.MouseDrag)
            {
                dragPosition = dragging.Translate(e.mousePosition - dragOrigin, stageRect);
                Repaint();
                e.Use();
            }
            if (e.type == EventType.MouseUp)
            {
                string actor = dragging.Name;
                var position = dragPosition;
                if ((dragging.Position - position).sqrMagnitude > 0.000001f)
                    Queue(() => Place(actor, position));
                else Queue(() => PrepareActor(actor));
                CancelDrag();
                e.Use();
            }
        }

        internal void Place(string name, Vector2 position)
        {
            var changes = Current.Cues.Where(c => c.Receiver == name && c.Operation is "setposition" or "move").ToArray();
            if (changes.Length > 1 || changes.Any(c => !CueFields.CanEdit(catalog, c)))
                throw new InvalidOperationException("本行位置变化不唯一或包含未解析参数。请在演出轨选中具体指令。");
            var existing = changes.SingleOrDefault();
            if (existing == null && (Current.Cues.Any(c => c.Operation == "createcharacter" && c.Key == name) ||
                (Current.Parsed?.speakerData?.charName == name && Current.Parsed.speakerData.isCastingPosition)))
                throw new InvalidOperationException("本行创建了角色或覆盖了坐标，请在下一行拖动。");
            var before = new WorkbenchStage(script, selected, existing?.Call.Ordinal ?? 0);
            var form = new CueFields(catalog, before, existing, selected + 1);
            if (existing == null) form.Choose("setposition");
            form.Actor = name;
            form.Position = position;
            Mutate(form.Build(draft.SourcePath), existing == null);
        }

        private void CancelDrag()
        {
            if (dragging == null) return;
            if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            dragging = null;
            dragControl = 0;
        }
    }
}
