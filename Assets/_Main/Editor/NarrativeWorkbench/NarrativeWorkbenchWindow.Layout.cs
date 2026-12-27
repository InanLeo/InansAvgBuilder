using System;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using LayoutCue = Goldfish.Narrative.Editor.WorkbenchDialogueLayout;
using LayoutFrame = Goldfish.Narrative.Editor.WorkbenchDialogueFrame;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow
    {
        private static readonly string[] Placements = { "底部默认", "上方横排", "左侧横排", "右侧横排", "左侧竖排", "右侧竖排" };
        private static readonly string[] Entrances = { "原地", "从左", "从右", "从上", "从下" };
        [SerializeField] private string layoutSaved = "", layoutObserved = "", layoutFileIssue;
        private bool layoutExpanded, englishLayout;
        private WorkbenchLocaleChapter.Item layoutRow;
        private LayoutCue layoutCue, movingLayout;
        private LayoutFrame layoutFrame;
        private string layoutIssue, englishIssue, englishToken, layoutBody, englishBody;
        private double layoutStarted = -10;
        private int layoutControl;
        private Vector2 layoutPick;
        private GUIStyle stageLetter;

        private void OpenLayouts()
        {
            layoutFileIssue = "";
            layoutObserved = layoutSaved = draft.dialogueLayouts = "";
            if (WorkbenchExchange.IsReceiver || WorkbenchLocaleChapter.Scope(WorkbenchCatalog.Key(draft.SourcePath)) == null) return;
            try { layoutObserved = layoutSaved = draft.dialogueLayouts = LayoutCue.Load(draft); }
            catch (Exception ex) { layoutFileIssue = ex.Message; }
        }

        private void StopLayoutDrag()
        {
            if (layoutControl != 0 && GUIUtility.hotControl == layoutControl) GUIUtility.hotControl = 0;
            layoutControl = 0;
            movingLayout = null;
        }

        private void SelectLayout()
        {
            StopLayoutDrag();
            layoutRow = null;
            layoutCue = null;
            layoutFrame = null;
            layoutIssue = englishIssue = englishToken = layoutBody = englishBody = null;
            layoutStarted = -10;
            englishLayout = false;
            if (Current.Kind != BeatKind.Speech || !string.IsNullOrEmpty(layoutFileIssue)) { layoutExpanded = false; return; }
            try
            {
                var previous = LayoutCue.At(draft, Current.Row.sourceLine);
                if (previous == null) { layoutExpanded = false; return; }
                ResolveLayout(previous);
            }
            catch (Exception ex) { layoutIssue = ex.Message; }
        }

        private void ResolveLayout(LayoutCue previous)
        {
            try
            {
                layoutRow = LayoutCue.Resolve(script, Current);
                layoutCue = LayoutCue.Bind(layoutRow, previous);
                var data = Current.Parsed.dialoguesData;
                layoutBody = WorkbenchHandoffText.Terminal(data, data.segments.Count);
                if (LayoutFrame.Unsafe(layoutBody))
                    throw new InvalidOperationException("动态变量、样式或特殊字符无法忠实重排，保留底部原版。");
                layoutIssue = null;
            }
            catch (Exception ex) { layoutIssue = ex.Message; layoutCue = null; }
        }

        private void ReadEnglishLayout()
        {
            englishBody = englishToken = englishIssue = null;
            try
            {
                var set = WorkbenchLocaleJournal.Current(out _, out _, WorkbenchLocaleChapter.Scope(WorkbenchCatalog.Key(draft.SourcePath)));
                string raw = LayoutCue.English(script, layoutRow, set, out englishToken);
                var projected = DialogueParser.Parse(Current.Text.Substring(0, Current.OpenQuote + 1) +
                    raw + Current.Text.Substring(Current.CloseQuote));
                var data = projected?.dialoguesData;
                if (data == null || data.rawData != raw || projected.hasComands ||
                    LayoutFrame.Unsafe(englishBody = WorkbenchHandoffText.Terminal(data, data.segments.Count)))
                    throw new InvalidOperationException("英文正文不能安全重排，保留原版。");
            }
            catch (Exception ex) { englishBody = null; englishIssue = ex.Message; }
            layoutFrame = null;
        }

        private void SyncLayoutUndo()
        {
            if (!draft || layoutObserved == draft.dialogueLayouts || WorkbenchExchange.IsReceiver) return;
            try
            {
                layoutSaved = LayoutCue.Save(draft, layoutSaved, draft.dialogueLayouts);
                layoutObserved = draft.dialogueLayouts;
                layoutFileIssue = "";
                status = "已同步撤销或重做的本地对白布局。";
            }
            catch (Exception ex) { layoutFileIssue = status = ex.Message; }
            if (script != null && script.Revision == draft.Revision)
            {
                bool english = englishLayout;
                SelectLayout();
                if (english && layoutRow != null && layoutCue != null)
                {
                    englishLayout = true;
                    ReadEnglishLayout();
                }
            }
            Repaint();
        }

        internal bool ApplyLayout(LayoutCue next)
        {
            try
            {
                if (!string.IsNullOrEmpty(layoutFileIssue) || pending || stale || script.Revision != draft.Revision)
                    throw new InvalidOperationException("请先核对来源、布局文件及尚未应用的输入。");
                LayoutCue.Bind(LayoutCue.Resolve(script, Current), next);
                if (next.Separate && englishLayout)
                {
                    ReadEnglishLayout();
                    if (englishBody == null || englishToken != next.translation)
                        throw new InvalidOperationException("译文或核对状态已改变，未保存位置。");
                }
                string json = next.Updated(draft);
                if (draft.dialogueLayouts == json) return true;
                string saved = LayoutCue.Save(draft, layoutSaved, json);
                Undo.IncrementCurrentGroup();
                Undo.RegisterCompleteObjectUndo(draft, "本句对白布局");
                draft.dialogueLayouts = layoutObserved = layoutSaved = saved;
                EditorUtility.SetDirty(draft);
                layoutCue = next;
                layoutFrame = null;
                reportedScript = attemptedScript = null;
                hintSource = default;
                status = next.preset == 0 ? "本句已恢复底部默认布局。" : "本句布局已保存到本地草稿，可撤销。未写入剧本或译表。";
                Repaint();
                return true;
            }
            catch (Exception ex) { status = ex.Message; Repaint(); return false; }
        }

        private bool TranslationChanged => layoutCue.Separate && layoutCue.translation != englishToken;

        private void LayoutInspector()
        {
            if (Current.Kind != BeatKind.Speech || WorkbenchExchange.IsReceiver) return;
            string hint = layoutCue?.preset > 0 ? "  ·  " + Placements[layoutCue.preset] : "";
            string issue = !string.IsNullOrEmpty(layoutFileIssue) ? layoutFileIssue : layoutIssue;
            layoutExpanded = EditorGUILayout.Foldout(layoutExpanded,
                "对白布局" + hint + (!string.IsNullOrEmpty(issue) ? "  ·  请核对" : ""), true);
            if (!layoutExpanded)
            {
                if (englishLayout) { englishLayout = false; layoutFrame = null; }
                return;
            }
            if (string.IsNullOrEmpty(issue) && layoutCue == null) ResolveLayout(null);
            if (layoutCue == null || stale || !string.IsNullOrEmpty(layoutFileIssue))
            {
                EditorGUILayout.HelpBox(stale ? "原稿已变化，已停用本地布局。" : issue ?? layoutIssue, MessageType.Warning);
                return;
            }
            using (new EditorGUI.DisabledScope(pending || AdjustingPlate || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                int language = GUILayout.Toolbar(englishLayout ? 1 : 0, new[] { "中文主稿", "英文横排" }, EditorStyles.toolbarButton);
                if ((language == 1) != englishLayout)
                {
                    englishLayout = language == 1;
                    if (englishLayout) ReadEnglishLayout();
                    layoutFrame = null;
                    Repaint();
                }
                if (englishLayout)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("读取已保存译文")) ReadEnglishLayout();
                        if (GUILayout.Button("章节交翻…")) Queue(OpenChapterTranslation);
                    }
                    if (englishIssue != null) { EditorGUILayout.HelpBox(englishIssue, MessageType.Warning); return; }
                    EditorGUILayout.LabelField("已核对译文 · 仅舞台预览，沿用中文入场时序", EditorStyles.wordWrappedMiniLabel);
                }
                var next = layoutCue.Copy();
                if (!englishLayout)
                {
                    int choice = GUILayout.SelectionGrid(next.preset, Placements, 3, EditorStyles.miniButton);
                    if (choice != next.preset)
                    {
                        next.SetPreset(choice);
                        if (choice == 0) next.ResetEnglish();
                        ApplyLayout(next);
                        layoutStarted = EditorApplication.timeSinceStartup;
                        return;
                    }
                }
                if (next.preset == 0)
                {
                    EditorGUILayout.LabelField("沿用原稿。选择中文布局后仅改变本句。", EditorStyles.wordWrappedMiniLabel);
                    return;
                }
                float oldLabelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 96;
                try
                {
                    if (!englishLayout)
                    {
                        int entrance = GUILayout.Toolbar(next.entrance, Entrances, EditorStyles.miniButton);
                        float seconds = next.entrance == 0 ? next.seconds : Mathf.Clamp(
                            EditorGUILayout.DelayedFloatField("入场秒数", next.seconds), .08f, .32f);
                        if (entrance != next.entrance || next.seconds != seconds)
                        {
                            next.entrance = entrance;
                            next.seconds = seconds;
                            ApplyLayout(next);
                            layoutStarted = EditorApplication.timeSinceStartup;
                        }
                    }
                    else
                    {
                        if (TranslationChanged) EditorGUILayout.HelpBox("译文已改变。旧英文微调已停用，当前按共用布局显示。", MessageType.Warning);
                        using (new EditorGUI.DisabledScope(TranslationChanged))
                        {
                            float old = next.Separate ? next.width : next.preset == 1 ? .68f : .36f;
                            float value = Mathf.Clamp(EditorGUILayout.DelayedFloatField("宽度 %", old * 100), 22, 74);
                            int words = englishBody.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
                            int cut = Mathf.Clamp(EditorGUILayout.DelayedIntField("第几词后换行", next.breakAfter), 0, Mathf.Max(0, words - 1));
                            if (!Mathf.Approximately(value, old * 100) || cut != next.breakAfter)
                            {
                                SeparateEnglish(next);
                                next.width = value / 100;
                                next.breakAfter = cut;
                                ApplyLayout(next);
                            }
                        }
                        using (new EditorGUI.DisabledScope(!next.Separate))
                            if (GUILayout.Button("恢复英文共用布局")) { next.ResetEnglish(); ApplyLayout(next); }
                    }
                }
                finally { EditorGUIUtility.labelWidth = oldLabelWidth; }
                if (layoutFrame?.Overflow == true)
                {
                    EditorGUILayout.HelpBox("超出本句区域，回退到底部原版。请调整布局或换行。", MessageType.Warning);
                    EditorGUILayout.LabelField(layoutFrame.Text, EditorStyles.wordWrappedLabel);
                }
                else EditorGUILayout.LabelField(englishLayout ? "拖动仅调整英文。0 表示自动换行。" :
                    "直接拖动舞台对白 · 跟随显字，建议 0.16 秒 · 本地自动保存", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(layoutCue.entrance == 0))
                        if (GUILayout.Button("预演入场")) layoutStarted = EditorApplication.timeSinceStartup;
                    if (GUILayout.Button("恢复本句默认"))
                    {
                        next.SetPreset(0);
                        next.ResetEnglish();
                        ApplyLayout(next);
                    }
                }
                if (Current.Parsed.dialoguesData.segments.Count > 1)
                    EditorGUILayout.LabelField("舞台显示末段，实机保留原追加、清屏与等待。", EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void SeparateEnglish(LayoutCue next)
        {
            if (next.Separate) return;
            next.translation = englishToken;
            next.englishX = next.x;
            next.englishY = next.y;
            next.width = next.preset == 1 ? .68f : .36f;
        }

        private void DrawDialogue(Rect full)
        {
            if (layoutCue == null || stale || displayingProposal || layoutCue.preset == 0 && !layoutExpanded ||
                englishLayout && englishBody == null || full.width <= 0) return;
            string body = englishLayout ? englishBody : layoutBody;
            var cue = movingLayout ?? layoutCue;
            if (englishLayout && TranslationChanged) { cue = cue.Copy(); cue.ResetEnglish(); }
            if (stageLetter == null)
            {
                stageLetter = new GUIStyle(EditorStyles.label)
                {
                    richText = false, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow,
                    padding = new RectOffset(), margin = new RectOffset(),
                    font = Resources.Load<Font>("Fonts/SourceHanSansCN-Regular"), fontSize = (int)LayoutFrame.Size,
                    fixedHeight = 0, fixedWidth = 0, normal = { textColor = Color.white }
                };
            }
            layoutFrame ??= new LayoutFrame(cue, body, englishLayout, i =>
                stageLetter.CalcSize(new GUIContent(body[i].ToString())).x);
            var frame = layoutFrame;
            if (frame.Box.width <= 0) return; // Full overflow stays readable in the inspector.
            float scale = full.width / LayoutFrame.Width;
            var offset = frame.Offset(cue, EditorApplication.timeSinceStartup - layoutStarted);
            var box = new Rect((frame.Box.position + offset) * scale, frame.Box.size * scale);
            if (layoutExpanded && !frame.Overflow && cue.preset != 0 && !pending && !AdjustingPlate &&
                !(englishLayout && TranslationChanged)) DragDialogue(box, scale);
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(box, new Color(.03f, .045f, .065f, .86f));
            PaintLetters(stageLetter, frame, scale, offset);
        }

        // The stage is already clipped by GUI.BeginGroup. Feed the IMGUI text
        // renderer local points so its culling test and the box share one space.
        internal static void PaintLetters(GUIStyle style, LayoutFrame frame, float scale, Vector2 offset)
        {
            var matrix = GUI.matrix;
            int size = style.fontSize;
            var tint = GUI.contentColor;
            try
            {
                style.fontSize = Mathf.Max(1, Mathf.RoundToInt(LayoutFrame.Size * scale));
                GUI.contentColor = Color.white;
                for (int i = 0; i < frame.Text.Length; i++)
                {
                    char ch = frame.Text[i];
                    if (char.IsWhiteSpace(ch)) continue;
                    Vector2 p = frame.Centers[i] + offset;
                    if (frame.Vertical && LayoutFrame.Raised(ch)) p += new Vector2(18, -18);
                    p *= scale;
                    if (frame.Vertical && LayoutFrame.Rotate(ch)) GUIUtility.RotateAroundPivot(90, p);
                    var cell = new Rect(p.x - 45 * scale, p.y - 30 * scale, 90 * scale, 60 * scale);
                    style.Draw(cell, new GUIContent(ch.ToString()), false, false, false, false);
                    GUI.matrix = matrix;
                }
            }
            finally { GUI.matrix = matrix; GUI.contentColor = tint; style.fontSize = size; }
        }

        internal void DragDialogue(Rect box, float scale)
        {
            var e = Event.current;
            int control = GUIUtility.GetControlID("Goldfish.DialogueLayout".GetHashCode(), FocusType.Passive);
            EditorGUIUtility.AddCursorRect(box, MouseCursor.MoveArrow);
            if (e.type == EventType.MouseDown && e.button == 0 && box.Contains(e.mousePosition) && GUIUtility.hotControl == 0)
            {
                layoutControl = GUIUtility.hotControl = control;
                movingLayout = layoutCue.Copy();
                if (englishLayout) SeparateEnglish(movingLayout);
                layoutPick = e.mousePosition - box.center;
                e.Use();
            }
            if (movingLayout == null || GUIUtility.hotControl != layoutControl) return;
            if (e.type == EventType.MouseDrag)
            {
                Vector2 center = (e.mousePosition - layoutPick) / scale;
                float x = Mathf.Clamp01(center.x / LayoutFrame.Width), y = Mathf.Clamp01(center.y / LayoutFrame.Height);
                if (englishLayout) { movingLayout.englishX = x; movingLayout.englishY = y; }
                else { movingLayout.x = x; movingLayout.y = y; }
                layoutFrame = null;
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.MouseUp && e.button == 0)
            {
                var next = movingLayout;
                StopLayoutDrag();
                e.Use();
                if (next.x != layoutCue.x || next.y != layoutCue.y || englishLayout &&
                    (next.englishX != (layoutCue.Separate ? layoutCue.englishX : layoutCue.x) ||
                     next.englishY != (layoutCue.Separate ? layoutCue.englishY : layoutCue.y))) ApplyLayout(next);
            }
        }
    }
}
