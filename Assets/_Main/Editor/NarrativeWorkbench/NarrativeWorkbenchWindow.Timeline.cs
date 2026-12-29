using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow
    {
        [SerializeField] private bool continuous;
        private int laneOffset;
        private WorkbenchTimeline timeline;
        private const int LaneHeight = 20;
        private WorkbenchSequence.Clip[] markerHits;
        private float markerTime;
        private Vector2 pickerScroll;

        private void CancelPicker()
        {
            markerHits = null;
            pickerScroll = Vector2.zero;
            Repaint();
        }

        private void PickMarker(WorkbenchSequence.Clip hit, float at)
        {
            CancelPicker();
            if (pending || stale || timeline?.Sequence?.Clips.Contains(hit) != true ||
                script.Revision != draft.Revision || !draft.Current) return;
            SwitchView(Cues);
            FocusCommand(hit.Row, hit.Cue.Call.Ordinal);
            if (timeline?.Available == true) timeline.Seek(at);
        }

        private void OpenPicker(List<WorkbenchSequence.Clip> hits, float at)
        {
            if (hits.Count == 1) { PickMarker(hits[0], at); return; }
            if (pending || stale || timeline?.Sequence?.Clips.Contains(hits[0]) != true) return;
            PauseTimeline();
            GUI.FocusControl(null);
            markerTime = at;
            markerHits = hits.ToArray();
            pickerScroll = Vector2.zero;
        }

        private float TimelineHeight(float upper)
        {
            if (timeline?.Available != true) return Bar;
            if (timeline.Sequence == null) return 42;
            int lanes = Mathf.Clamp(Mathf.FloorToInt((upper - 195) / LaneHeight), 1, 6);
            return 42 + LaneHeight * Mathf.Min(lanes, timeline.Sequence.Lanes.Count);
        }

        private void BindTimeline(WorkbenchScript source, Cue cue)
        {
            timeline = new WorkbenchTimeline(source, selected, cue, continuous);
            laneOffset = Mathf.Max(0, (timeline.Sequence?.Selected?.Lane ?? 0) - 2);
        }

        internal void SetContinuous(bool enabled)
        {
            continuous = enabled;
            if (pending && CueForm) PreviewCommand();
            else if (inspector != Insert)
            {
                ResetPreview();
                BindTimeline(script, ActiveCue);
            }
            Repaint();
        }
        private int scrubControl;
        internal WorkbenchTimeline Timeline => timeline;
        internal WorkbenchStage DisplayStage => timeline?.Active == true || timeline?.Sequence?.Instant == true ? timeline.Frame : stage;
        internal Rect TimeRuler { get; private set; }

        private void PauseTimeline()
        {
            if (timeline?.Playing == true) timeline.Seek(timeline.Seconds);
            if (scrubControl != 0 && GUIUtility.hotControl == scrubControl) GUIUtility.hotControl = 0;
            scrubControl = 0;
        }

        private void ReleaseTimeline()
        {
            markerHits = null;
            PauseTimeline();
            compositor.Dispose();
            foreach (var movie in movies.Values) movie.Dispose();
            movies.Clear();
            MediaError = null;
            timeline = null;
        }

        private void AdvanceTimeline()
        {
            if (layoutCue != null && EditorApplication.timeSinceStartup - layoutStarted <= layoutCue.seconds + .08) Repaint();
            if (timeline?.Playing != true) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || stale)
            {
                PauseTimeline();
                return;
            }
            timeline.Tick(EditorApplication.timeSinceStartup);
            Repaint();
        }

        private void DrawSequence(Rect area, Rect ruler, WorkbenchSequence run)
        {
            int count = Mathf.RoundToInt((area.height - 42) / LaneHeight);
            int max = Mathf.Max(0, run.Lanes.Count - count);
            laneOffset = Mathf.Clamp(laneOffset, 0, max);
            Event e = Event.current;
            if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition))
            {
                laneOffset = Mathf.Clamp(laneOffset + Math.Sign(e.delta.y), 0, max);
                Repaint();
                e.Use();
            }
            for (int i = 0; i < count; i++)
            {
                float y = area.y + 42 + LaneHeight * i;
                int lane = i + laneOffset;
                if (i % 2 == 0) EditorGUI.DrawRect(new Rect(area.x, y, area.width, LaneHeight), Stripe);
                string prefix = i == 0 && laneOffset > 0 ? "↑ " : i == count - 1 && laneOffset < max ? "↓ " : "";
                int total = run.Clips.Count(c => c.Lane == lane);
                string countText = total < 2 ? "" : $"   ·   {total} 条";
                FitLabel(new Rect(area.x + 7, y, 154, LaneHeight), prefix + run.Lanes[lane] + countText,
                    run.Selected.Lane == lane ? EditorStyles.boldLabel : EditorStyles.label);
            }
            List<WorkbenchSequence.Clip> hits = null;
            foreach (var clip in run.Clips)
            {
                int visible = clip.Lane - laneOffset;
                if (visible < 0 || visible >= count) continue;
                float start = ruler.x + ruler.width * (clip.Start / run.Duration);
                float width = Mathf.Max(5, ruler.width * (clip.Length / run.Duration));
                Rect bar = new(Mathf.Min(start, ruler.xMax - width), area.y + 43 + visible * LaneHeight, width, LaneHeight - 2);
                Color color = clip.Marker ? Changed : clip.Selected ? Accent :
                    clip.Hold > 0 ? new Color(0.22f, 0.55f, 0.42f) : SelectionColor;
                EditorGUI.DrawRect(bar, color);
                string label = $"{clip.Row + 1}  {clip.Label}";
                string details = $"{label}   ·   {ClockText(clip.Start)}–{ClockText(clip.End)} 秒" +
                    $"   ·   等待 {ClockText(clip.Hold)} 秒\n{clip.Cue.Call.Raw}\n双击定位，滚轮切换轨道。";
                GUI.Label(bar, Tip("", details));
                if (width > 50)
                    FitLabel(new Rect(bar.x + 4, bar.y, bar.width - 6, bar.height), label, EditorStyles.label);
                if (bar.Contains(e.mousePosition)) (hits ??= new()).Add(clip);
            }
            if (hits == null) return;
            if (hits.Count > 1 && e.type == EventType.Repaint)
            {
                var bounds = new Rect(ruler.x, area.y + 43 + (hits[0].Lane - laneOffset) * LaneHeight,
                    ruler.width, LaneHeight - 2);
                GUI.Label(bounds, Tip("", $"双击选择重叠的 {hits.Count} 条指令\n" +
                    string.Join("\n", hits.Select(h => CallOption(h.Cue, h.Row + 1).text))));
            }
            if (pending || e.type != EventType.MouseDown || e.button != 0 || e.clickCount != 2) return;
            float at = Mathf.InverseLerp(ruler.x, ruler.xMax, e.mousePosition.x) * run.Duration;
            Queue(() => OpenPicker(hits, at));
            e.Use();
        }

        private static string ClockText(float seconds) =>
            seconds > 9999 || (seconds > 0 && seconds < 0.001f) ? seconds.ToString("G3") : seconds.ToString("0.###");

        private void DrawTimeline(Rect area)
        {
            EditorGUI.DrawRect(area, Stripe);
            EditorGUI.DrawRect(new Rect(area.x, area.y, area.width, 1), Divider);
            TimeRuler = default;
            if (timeline?.Available != true)
            {
                string message = candidateError ?? timeline?.Reason ?? "等待有效输入。";
                var blocked = timeline?.Sequence?.Blocker;
                float button = blocked == null ? 0 : 116;
                FitLabel(new Rect(area.x + 6, area.y, area.width - 10 - button, Bar),
                    "时间轴    " + message, EditorStyles.label);
                if (blocked != null)
                {
                    using var guard = new EditorGUI.DisabledScope(pending || stale || script.Revision != draft.Revision || !draft.Current);
                    if (Tool(new Rect(area.xMax - button, area.y, button, Bar), $"定位第 {blocked.Row + 1} 行", message))
                    {
                        SwitchView(Cues);
                        FocusCommand(blocked.Row, blocked.Cue.Call.Ordinal);
                    }
                }
                return;
            }

            float x = area.x, y = area.y + 1;
            const float transport = 166;
            if (Tool(new Rect(x, y, 53, Bar), "起点", "Home  ·  暂停并回到预演起点"))
                timeline.Seek(0);
            if (Tool(new Rect(x + 53, y, 58, Bar), timeline.Playing ? "暂停" : "播放",
                "空格  ·  只播放当前预演，不执行剧情，不登记已读"))
                timeline.Toggle(EditorApplication.timeSinceStartup);
            using (new EditorGUI.DisabledScope(!timeline.Active))
                if (Tool(new Rect(x + 111, y, transport - 111, Bar), "整行",
                    "Esc  ·  返回整行目标并恢复角色定位。End 跳到预演终点。"))
                    timeline.ReturnToRow();

            string time = ClockText(timeline.Seconds) + " / " + ClockText(timeline.Duration) + " 秒";
            FitLabel(new Rect(x + 7, y + Bar, transport - 8, Bar - 1), time, EditorStyles.boldLabel);
            EditorGUI.DrawRect(new Rect(x + transport, y, 1, area.height - 1), Divider);
            Rect ruler = new(x + transport + 9, y, area.width - transport - 19, area.height - 2);
            TimeRuler = ruler;
            GUI.Label(ruler, Tip("", timeline.Sequence?.Detail ??
                "拖动定位 · 仅计算当前指令，之前的演出按终态处理。\n开启工具栏的连演可查看同段并行演出。"));
            if (timeline.Sequence != null) DrawSequence(area, ruler, timeline.Sequence);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            EditorGUIUtility.AddCursorRect(ruler, MouseCursor.SlideArrow);
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && ruler.Contains(e.mousePosition))
            {
                GUI.FocusControl(null);
                scrubControl = GUIUtility.hotControl = id;
            }
            if (scrubControl == id && GUIUtility.hotControl == id &&
                e.type is EventType.MouseDown or EventType.MouseDrag or EventType.MouseUp)
            {
                timeline.Seek(Mathf.InverseLerp(ruler.x, ruler.xMax, e.mousePosition.x) * timeline.Duration);
                if (e.type == EventType.MouseUp) PauseTimeline();
                e.Use();
                Repaint();
            }
            if (e.type != EventType.Repaint) return;

            float trackY = ruler.y + Bar;
            var lane = new Rect(ruler.x, trackY, ruler.width, 19);
            EditorGUI.DrawRect(lane, SelectionColor);
            // Use 1, 2 or 5 times a decimal unit so labels land on usable game times.
            double ideal = timeline.Duration / Math.Max(1.0, ruler.width / 76.0);
            double unit = Math.Pow(10, Math.Floor(Math.Log10(ideal)));
            double step = unit * (ideal <= unit ? 1 : ideal <= 2 * unit ? 2 : ideal <= 5 * unit ? 5 : 10);
            int ticks = (int)Math.Ceiling(5d * timeline.Duration / step);
            for (int i = 0; i <= ticks; i++)
            {
                bool final = i == ticks;
                float p = final ? 1 : (float)(i * step / (5d * timeline.Duration));
                float at = Mathf.Round(ruler.x + p * ruler.width);
                bool major = final || i % 5 == 0;
                float length = major ? 8 : 4;
                EditorGUI.DrawRect(new Rect(at, trackY - length, 1, length), Color.gray);
                if (!major || (!final && ruler.xMax - at < 72)) continue;
                string mark = ClockText(timeline.Duration * p);
                var content = new GUIContent(mark);
                float width = EditorStyles.miniLabel.CalcSize(content).x + 3;
                float leftEdge = final ? at - width - 2 : at + 3;
                GUI.Label(new Rect(leftEdge, ruler.y, width, 17), content, EditorStyles.miniLabel);
            }

            float head = Mathf.Round(ruler.x + ruler.width * (timeline.Seconds / timeline.Duration));
            EditorGUI.DrawRect(new Rect(head - 1, ruler.y, 2, Bar), Changed);
            EditorGUI.DrawRect(new Rect(head - 1, trackY, 2, ruler.yMax - trackY), Changed * new Color(1, 1, 1, 0.65f));
            float readoutWidth = lane.width >= 380 && timeline.Readout != null ? 158 : 0;
            if (readoutWidth > 0)
                FitLabel(new Rect(lane.xMax - readoutWidth, trackY, readoutWidth, lane.height),
                    timeline.Readout, EditorStyles.boldLabel);
            FitLabel(new Rect(lane.x + 7, trackY, lane.width - 11 - readoutWidth, lane.height),
                (displayingProposal ? "待应用  ·  " : "") + timeline.Caption +
                (timeline.Sequence?.HasWarnings == true ? "   ·   悬停查看估算与限制" : ""), EditorStyles.boldLabel);
            EditorGUI.DrawRect(new Rect(head - 5, ruler.y, 10, 5), Changed);
            EditorGUI.DrawRect(new Rect(head - 3, ruler.y + 5, 6, 2), Changed);
        }
    }
}
