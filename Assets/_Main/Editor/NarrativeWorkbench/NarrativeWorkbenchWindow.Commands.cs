using System;
using System.IO;
using System.Linq;
using COMMANDS;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow
    {
        [SerializeField] private int ordinal;
        private WorkbenchStage settled;
        private CueFields editFields;
        private PropertyTree editTree;
        private string candidateText, candidateError;
        private bool displayingProposal, invalidatePreview;
        private double previewAt;
        private float? heldSeconds;
        private Cue ActiveCue => ordinal > 0 && ordinal <= Current.Cues.Count ? Current.Cues[ordinal - 1] : null;
        private bool EditCue => inspector == Properties && editFields != null;
        private bool CueForm => inspector == Insert || EditCue;
        internal CueFields CommandFields => inspector == Insert ? cueFields : editFields;
        internal string PreviewError => candidateError;

        private PropertyTree Watch(object input)
        {
            var tree = PropertyTree.Create(input);
            // Odin dropdowns and object selectors may finish after the opening GUI event.
            tree.OnPropertyValueChanged += (_, _) => RecordInput();
            return tree;
        }

        private void RecordInput()
        {
            if (!draft || stale || !draft.CanEdit) return;
            proposal = inspector == Raw ? ">" + raw : JsonUtility.ToJson(CueForm ? (object)CommandFields : fields);
            pending = true;
            reviewText = reviewMessage = null;
            if (CueForm)
            {
                // Odin can finish an object or dropdown edit during repaint. Defer structural
                // changes to the next layout so the same controls consume each layout group.
                if (EditCue && timeline?.Active == true)
                {
                    PauseTimeline();
                    heldSeconds = timeline.Seconds;
                }
                invalidatePreview = true;
                previewAt = EditorApplication.timeSinceStartup + 0.15;
            }
            UpdateDirty();
            Repaint();
        }

        private void SelectCommand(int number)
        {
            ordinal = Mathf.Clamp(number, 0, Current.Cues.Count);
            editTree?.Dispose();
            editTree = null;
            editFields = ActiveCue != null && CueFields.CanEdit(catalog, ActiveCue)
                ? new CueFields(catalog, new WorkbenchStage(script, selected, ordinal), ActiveCue) : null;
            ResetPreview();
            BindTimeline(script, ActiveCue);
        }

        internal void FocusCommand(int index, int number)
        {
            if (!LeaveProposal()) return;
            inspector = Properties;
            SelectRow(index);
            SelectCommand(number);
        }

        internal void BeginInsert()
        {
            if (!LeaveProposal()) return;
            SelectRow(selected);
            inspector = Insert;
            ResetPreview();
        }

        private void MoveCue(int step)
        {
            if (!LeaveProposal()) return;
            for (int i = selected; i >= 0 && i < script.Beats.Count; i += step)
            {
                var calls = script.Beats[i].Cues;
                var sequence = step == 1 ? calls.AsEnumerable() : calls.AsEnumerable().Reverse();
                foreach (var cue in sequence)
                {
                    if (!InTrack(cue) || (i == selected && (cue.Call.Ordinal - ordinal) * step <= 0)) continue;
                    SwitchView(Cues);
                    FocusCommand(i, cue.Call.Ordinal);
                    return;
                }
            }
            status = step > 0 ? "已到最后一条演出指令。" : "已到第一条演出指令。";
        }

        private static bool InTrack(Cue cue) => cue.Track || cue.Receiver.Length > 0 ||
            cue.Operation is "wait" or "createcharacter" or "sort" or "movecharacter" or "show" or "hide";

        private void ResetPreview()
        {
            previewAt = 0;
            heldSeconds = null;
            ClearComposition();
        }

        private void ClearComposition()
        {
            ReleaseTimeline();
            reviewText = reviewMessage = null;
            invalidatePreview = false;
            displayingProposal = false;
            candidateError = candidateText = null;
            stage = settled;
        }

        private void Update()
        {
            if (previewAt == 0 || EditorApplication.timeSinceStartup < previewAt ||
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            PreviewCommand();
        }

        internal void PreviewCommand()
        {
            float? held = heldSeconds;
            ResetPreview();
            if (!CueForm) return;
            bool insert = inspector == Insert;
            try
            {
                candidateText = CommandFields.Build(draft.SourcePath);
                if (insert) ValidateInsertion(candidateText);
                var copy = draft.Candidate(selected, candidateText, insert);
                try
                {
                    var projection = new WorkbenchScript(copy, catalog);
                    var issue = projection.Issues.FirstOrDefault(i => i.Blocking && i.Index == selected);
                    if (issue.Blocking) throw new InvalidOperationException(issue.Message);
                    if (!insert) InspectWrites(candidateText);
                    stage = new WorkbenchStage(projection, selected + (insert ? 1 : 0));
                    var calls = projection.Beats[selected].Cues;
                    var projected = calls.FirstOrDefault(c => c.Call.Ordinal == (insert ? 1 : ordinal));
                    BindTimeline(projection, projected);
                    if (held.HasValue && !insert) timeline.Seek(held.Value);
                    displayingProposal = true;
                }
                finally { DestroyImmediate(copy); }
            }
            catch (Exception e) when (e is InvalidOperationException or InvalidDataException)
            {
                candidateError = e.Message;
                candidateText = null;
            }
            Repaint();
        }

        private void ValidateInsertion(string text)
        {
            if (Current.Kind is BeatKind.Block or BeatKind.Else or BeatKind.Option)
                throw new InvalidOperationException("请在区块内选择一条对白或演出行。");
            catalog.Commands.ValidateOne(draft.SourcePath, selected + 1, text, catalog);
        }

        internal void ApplyCommand()
        {
            PreviewCommand();
            if (candidateError != null) throw new InvalidOperationException(candidateError);
            if (candidateText == null) throw new InvalidOperationException("请先选择指令。");
            int keep = ordinal;
            bool insert = inspector == Insert;
            string proof = null;
            if (!insert && ActiveCue?.Operation == "setsprite" && Current.Row.sourceLine > 0 &&
                candidateText != Current.Row.original && ActiveCue.Key != CommandFields.SpriteKey)
            {
                try { proof = WorkbenchSpriteReview.Capture(script, selected, keep, candidateText, CommandFields.BoundAsset as Sprite); }
                catch (InvalidDataException e)
                {
                    candidateError = $"第 {selected + 1} 行 · 指令 {keep} · {e.Message}";
                    throw new InvalidOperationException(candidateError, e);
                }
            }
            if (Mutate(candidateText, insert, proof) && !insert) SelectCommand(keep);
        }

        private static GUIContent CallOption(Cue c, int line = 0)
        {
            string caption = c.Operation == "setsprite" ? $"图层 {c.Layer}  ·  {c.Key}" :
                c.Media ? $"{c.Panel}  ·  {c.Key ?? "清除"}" : c.Receiver.Length > 0 ? c.Receiver : c.Name;
            string prefix = line == 0 ? $"{c.Call.Ordinal}    " : $"第 {line} 行 · 指令 {c.Call.Ordinal}    ";
            string operation = line != 0 && c.Operation == "setsprite" ? "" : CueFields.Label(c) + "   ";
            return Tip(prefix + operation + caption, $"指令 {c.Call.Ordinal} · 第 {c.Call.Column} 列\n{c.Call.Raw}");
        }

        private void DrawCallSelector()
        {
            if (markerHits != null)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"此处重叠 {markerHits.Length} 条  ·  选择指令", EditorStyles.boldLabel);
                if (GUILayout.Button("取消", EditorStyles.miniButton, GUILayout.Width(48))) Queue(CancelPicker);
                EditorGUILayout.EndHorizontal();
                var first = markerHits[0];
                EditorGUILayout.LabelField(timeline.Sequence.Lanes[first.Lane] + "   ·   " + ClockText(markerTime) + " 秒");
                for (int i = 0; i < markerHits.Length; i++)
                {
                    var hit = markerHits[i];
                    var content = CallOption(hit.Cue, hit.Row + 1);
                    content.text = $"{i + 1}    " + content.text;
                    if (GUILayout.Button(content, GUILayout.Height(23)))
                        Queue(() => PickMarker(hit, markerTime));
                }
                return;
            }
            if (Current.Cues.Count == 0) return;
            bool hasLine = fields.Available && Current.Kind != BeatKind.Wait;
            if (Current.Cues.Count == 1 && !hasLine)
            {
                Cue cue = Current.Cues[0];
                EditorGUILayout.LabelField(Tip(CueFields.Label(cue) + "  ·  " + cue.Name, cue.Call.Raw), EditorStyles.boldLabel);
                return;
            }
            var items = Current.Cues.Select(c => CallOption(c)).ToList();
            if (hasLine) items.Insert(0, new GUIContent("对白与说话角色"));
            int skip = hasLine ? 0 : 1;
            int index = EditorGUILayout.Popup(ordinal - skip, items.ToArray()) + skip;
            if (index != ordinal) Queue(() => FocusCommand(selected, index));
        }

        private void DrawCommandInfo()
        {
            var form = CommandFields;
            var definition = form.Definition;
            if (EditCue && form.Action == "setsprite")
            {
                var current = form.BoundAsset as Sprite;
                Sprite picked;
                using (new EditorGUI.DisabledScope(!draft.CanEdit || stale || ReadOnlyFlow))
                    picked = EditorGUILayout.ObjectField(Tip("立绘资源", "只接受当前角色下唯一匹配的项目立绘。整版预检每行只核对一个键，保留原图层与时序。"),
                        current, typeof(Sprite), false) as Sprite;
                if (picked != current)
                {
                    try
                    {
                        form.PickSprite(picked);
                        editTree?.Dispose();
                        editTree = null;
                        RecordInput();
                    }
                    catch (InvalidDataException e) { status = e.Message; }
                }
                using (new EditorGUI.DisabledScope(pending || stale || !current || AdjustingPlate))
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(Tip("查找立绘引用", "按资源和角色图层核对九份映射原稿及当前草稿。")))
                        Queue(() => FindSpriteReferences(false));
                    if (!string.IsNullOrEmpty(Current.Row.spriteProof) && GUILayout.Button("查找原图引用"))
                        Queue(() => FindSpriteReferences(true));
                }
            }
            else if (form.BoundAsset)
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("引用资源", form.BoundAsset, typeof(UnityEngine.Object), false);
            }
            if (form.Action is "setsprite" or "setposition" or "move" or "setscale" or "setpriority")
            {
                var actor = stage.Actors.FirstOrDefault(a => a.Name == form.Actor);
                if (actor == null) EditorGUILayout.HelpBox("当前分支没有此角色，无法确认指令目标。", MessageType.Warning);
                else if (!actor.Visible) EditorGUILayout.HelpBox("角色处于隐藏状态。参数会保留到出场，当前画面不会显示该立绘。", MessageType.None);
            }
            if (form.Action == "setscale" && form.Scale == 0)
                EditorGUILayout.HelpBox("默认缩放为 0，角色将不可见。原始大小使用 1。", MessageType.Warning);
            if (form.SpeedForcesFade)
                EditorGUILayout.HelpBox("原文已指定立绘速度，运行时强制渐变并忽略立即完成参数。", MessageType.None);
            if (form.Action is "show" or "hide")
                EditorGUILayout.HelpBox(form.Immediate ? "直接切换可见状态。" :
                    "缓动设为 0.3 秒。处理器返回时也会写入可见性，逐帧透明度仅供估算。", MessageType.None);
            if (form.Action == "move" && !form.Immediate && form.Smooth)
                EditorGUILayout.HelpBox("平滑移动依赖每帧间隔。时间轴按每秒 60 帧估算，进入锚点阈值后到达目标。", MessageType.None);
            if (form.Action == "setscale" && !form.Immediate)
                EditorGUILayout.HelpBox("缩放固定为 0.5 秒。", MessageType.None);
            if (form.Action == "setsprite" && !form.Immediate)
                EditorGUILayout.HelpBox("旧图在首次更新时移除。新图按起始帧间隔渐入，时长为匀帧估算。", MessageType.None);
            if (form.Action == "facedarken")
                EditorGUILayout.HelpBox("处理器固定操作第 0、1 层，使用场景材质控制器。静态舞台不运行该效果。", MessageType.Info);
            if (form.Action == "togglecrt")
                EditorGUILayout.HelpBox("可记录开关。显像管效果需要场景渲染管线，静态预览不运行着色器。", MessageType.Info);
            if (form.Action is "playsong" or "playambience")
                EditorGUILayout.HelpBox("拖动时间轴查看音量变化和源位置。保持静音，处理器忽略立即参数。", MessageType.None);
            if (EditCue && form.Action == "setlayermedia" && ActiveCue.Call.UnusedFlags.Any(t => t.Text == "-s"))
            {
                string hint = ActiveCue.Call.UnusedFlags.Any(t => t.Text == "-i") && !ActiveCue.Value("immediate").Supplied
                    ? "原文空 -i 按关闭处理。" : "";
                EditorGUILayout.HelpBox(hint + "原文 -s 不控制速度。速度只读取 -spd 或 -speed，未填写时为 1。", MessageType.None);
            }
            if (form.Action == "setlayermedia" && form.Graphic is UnityEngine.Video.VideoClip)
                EditorGUILayout.HelpBox("拖动时间轴查看静音视频。单条预演显示一轮，连演按本段时间循环。视频声音开关仅写入草稿。", MessageType.None);
            if (candidateError != null) EditorGUILayout.HelpBox(candidateError, MessageType.Error);
            if (candidateText != null)
            {
                EditorGUILayout.LabelField("待应用原文", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(candidateText, EditorStyles.wordWrappedLabel);
            }
            if (definition == null) return;
            var labels = definition.Arguments.Select(field =>
            {
                string unit = field.Unit switch
                {
                    "layer index" => "图层编号", "channel index" => "通道编号",
                    "scaled seconds" => "游戏秒", "relative UI position" => "相对坐标",
                    "uniform local scale" => "等比缩放", _ => ""
                };
                string value = field.DefaultValue switch { true => "开", false => "关", null => "未设", _ => field.DefaultValue.ToString() };
                string flag = field.Flags.Count == 0 ? field.Name : string.Join(" / ", field.Flags);
                string range = field.Range switch
                {
                    "false | true" => "关或开", "Int32 channel | String key" => "通道编号或曲目键", _ => ""
                };
                return $"{flag}    {value}   {unit}{range}";
            });
            string defaults = string.Join("\n", labels);
            EditorGUILayout.LabelField(Tip((definition.Scope == "" ? "全局" : "角色") + "  ·  " + definition.Name +
                "    悬停查看默认值", defaults.Length > 0 ? defaults : "无参数"), EditorStyles.label);
            if (displayingProposal && EditCue)
                EditorGUILayout.LabelField("已应用的指令", EditorStyles.boldLabel);
        }
    }
}
