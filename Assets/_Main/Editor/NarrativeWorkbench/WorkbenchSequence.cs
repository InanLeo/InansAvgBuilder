using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // A bounded presentation projection. It never dispatches commands, branches or input.
    // Compilation resolves assets and captures property baselines. Sampling just resets
    // those properties and evaluates all started contributions in authored order.
    internal sealed class WorkbenchSequence
    {
        internal sealed class Clip
        {
            public int Row, Lane;
            public Cue Cue;
            public string Label, Property;
            public float Start, Length, Hold;
            public bool Selected, Marker;
            public float End => Start + Length;
            public Action<float> Apply;
        }

        private const float FrameStep = 1f / 60;
        private readonly List<Action> restore = new();
        private readonly List<string> notes = new();
        private readonly HashSet<string> declared = new(StringComparer.OrdinalIgnoreCase);
        internal readonly List<Clip> Clips = new();
        internal readonly List<string> Lanes = new();
        internal readonly WorkbenchStage Frame;
        internal readonly WorkbenchMix Mix;
        internal string Reason { get; private set; }
        internal string Caption { get; private set; }
        internal string Detail { get; private set; }
        internal float Duration { get; private set; }
        internal Clip Blocker { get; private set; }
        internal bool Instant { get; private set; }
        internal Clip Selected { get; private set; }
        internal bool HasWarnings => notes.Count > 0;
        private bool orderChanged;

        internal WorkbenchSequence(WorkbenchScript script, int selectedRow, Cue selected)
        {
            var beats = script.Beats;
            bool Member(int i) => beats[i].Kind is BeatKind.Command or BeatKind.Wait or BeatKind.Blank or BeatKind.Note
                && beats[i].Arms.SequenceEqual(beats[selectedRow].Arms);
            if (!Member(selectedRow))
            {
                Reason = "此行包含对白或控制流，请改用单条预演。";
                return;
            }
            int first = selectedRow, last = selectedRow;
            while (first > 0 && Member(first - 1)) first--;
            while (last + 1 < beats.Count && Member(last + 1)) last++;
            while (first < selectedRow && beats[first].Cues.Count == 0) first++;
            Frame = new WorkbenchStage(script, first, 0);
            if (Frame.SkippedBranches)
            {
                Reason = "分支汇合后的起点暂不确定。请选择分支内的演出。";
                return;
            }

            Mix = new WorkbenchMix(Frame);
            foreach (var actor in Frame.Actors) Remember(actor);
            bool memory = Frame.Memory;
            float alpha = Frame.OverlayAlpha;
            restore.Add(() => Frame.SampleMemory(memory, alpha));
            var initialImages = Frame.Images.ToArray();
            foreach (var image in initialImages) restore.Add(() => { image.Opacity = 1; image.Mask = null; });
            float cursor = 0;
            for (int row = first; row <= last; row++)
            {
                var beat = beats[row];
                if (beat.Cues.Count == 0) continue;
                foreach (var cue in beat.Cues)
                {
                    // Earlier nonblocking motion can already be part-way to its target.
                    Seek(cursor);
                    var clip = new Clip
                    {
                        Row = row, Cue = cue, Start = cursor, Selected = cue == selected,
                        Label = CueFields.Label(cue)
                    };
                    string problem = Add(clip);
                    if (problem != null)
                    {
                        Blocker = clip;
                        Reason = $"受限 · 第 {row + 1} 行 · {cue.Name} · {problem}";
                        return;
                    }
                    if (clip.Selected) Selected = clip;
                    Clips.Add(clip);
                    cursor += clip.Hold;
                    Duration = Mathf.Max(Duration, Mathf.Max(cursor, clip.End));
                }
                // ConversationManager.Line_RunCommands yields once per nonempty command row.
                // Calls on that row dispatch together unless a prior one waits for its handle.
                cursor += FrameStep;
            }
            if (Selected == null || !float.IsFinite(Duration) || Duration <= 0)
            {
                Instant = Selected != null && Duration == 0;
                if (Instant) Seek(0);
                Reason = Instant ? "即时演出 · 无持续时间（仅标记的效果不执行）" : "受限 · 缺少有效的预演时长。";
                return;
            }
            foreach (var image in Frame.Images)
                if (!initialImages.Contains(image)) restore.Add(() => { image.Opacity = 0; image.Mask = null; });

            Caption = $"连演  {first + 1}–{Clips.Last().Row + 1}   ·   {Clips.Count} 条   ·   60 帧/秒估算";
            Detail = "区间止于对白或流程边界。上一段视为已完成。每个指令行末按一帧估算，行内指令按等待关系排列。" +
                "\n只计算画面，不执行跳读、中断、变量或玩家输入。双击轨道中的片段定位原文。";
            if (notes.Count > 0) Detail += "\n" + string.Join("\n", notes.Distinct());
            Seek(0);
        }

        private void Remember(WorkbenchStage.Actor actor)
        {
            declared.Add(actor.Name);
            var start = actor.Position;
            float scale = actor.Scale;
            bool visible = actor.Visible, right = actor.Right;
            int priority = actor.Priority;
            var sprites = actor.Layers.Select(layer => layer.Sprite).ToArray();
            restore.Add(() =>
            {
                actor.Position = start;
                actor.Scale = scale;
                actor.Visible = visible;
                actor.Opacity = 1;
                actor.Right = right;
                actor.Priority = priority;
                for (int i = 0; i < sprites.Length; i++)
                {
                    actor.Layers[i].Sprite = sprites[i];
                    actor.Layers[i].Opacity = 1;
                }
            });
        }

        private void Lane(Clip clip, string name)
        {
            int index = Lanes.IndexOf(name);
            if (index < 0) { index = Lanes.Count; Lanes.Add(name); }
            clip.Lane = index;
        }

        private string Add(Clip clip)
        {
            var cue = clip.Cue;
            string op = cue.Operation;
            if (!cue.Supported) return "动态、未知或残缺指令阻止整段预演。";
            if (op == "wait")
            {
                if (!float.IsFinite(cue.Amount) || cue.Amount < 0) return "无效等待时长。";
                Lane(clip, "等待");
                if (cue.Blocking)
                {
                    clip.Hold = clip.Length = cue.Amount;
                    clip.Label = $"等待 {cue.Amount:0.###} 秒";
                }
                else Mark(clip, "此拼写并不阻塞后续指令。");
                return null;
            }
            if (cue.Sound)
            {
                var problem = Mix.Add(cue, clip.Start, out var sound, out float length);
                string bus = sound == null ? "音频标记" : "静音 · " + sound.Bus;
                Lane(clip, bus);
                int alternate = 1;
                while (Clips.Any(c => c.Lane == clip.Lane && c.End > clip.Start + 0.00001f))
                    Lane(clip, bus + " ／ " + ++alternate);
                if (problem != null) Mark(clip, problem);
                else
                {
                    clip.Length = length;
                    clip.Label = (cue.Audio ? "播放 " : "停止 ") + sound.Cue.Key;
                    notes.Add("音轨只显示音量变化和源位置，不输出声音。");
                }
                return null;
            }
            if (op is "autohighlight" or "highlist" or "unhighlist"
                or "highlight" or "unhighlight" or "facedarken" or "togglecrt")
            {
                if (cue.Blocking) return "不能确定此处理器的等待时长。";
                Lane(clip, "效果标记");
                Mark(clip, "仅标记触发位置，不播放声音或执行效果。");
                return null;
            }
            if (cue.Memory)
            {
                Lane(clip, "回忆叠图");
                bool target = op == "togglememory" ? !Frame.Memory : op == "showmemory";
                if (target == Frame.Memory)
                {
                    Mark(clip, "叠图已在前往相同目标。");
                    return null;
                }
                // OpenRoot / CloseRoot cancel an opposite fade at its current alpha.
                string reason = Animate(clip);
                clip.Hold = 0;
                return reason;
            }
            if (cue.Media)
            {
                if (op == "setlayermedia" && cue.Asset is not (Texture2D or UnityEngine.Video.VideoClip)) return "缺少画面资源。";
                Lane(clip, cue.Panel + " · " + (cue.Layer < 0 ? "全部" : cue.Layer.ToString()));
                if (Clips.Any(p => p.Cue.Media && string.Equals(p.Cue.Panel, cue.Panel, StringComparison.OrdinalIgnoreCase)
                    && (p.Cue.Layer == cue.Layer || p.Cue.Layer < 0 || cue.Layer < 0) && p.End > clip.Start + 0.00001f))
                    return "同层转场未结束，运行时可能销毁旧画面，暂不推断。";
                if (op == "clearlayermedia" && !Frame.Images.Any(i => i.Opacity > 0 &&
                    string.Equals(i.Cue.Panel, cue.Panel, StringComparison.OrdinalIgnoreCase) &&
                    (cue.Layer < 0 || cue.Layer == i.Cue.Layer)))
                {
                    Mark(clip, "起始画面为空，无法淡出。");
                    return null;
                }
                string issue = Animate(clip, cue.Immediate);
                if (issue == null && cue.Asset is UnityEngine.Video.VideoClip)
                    Frame.Images.Single(i => i.Cue == cue).Start = clip.Start;
                return issue;
            }
            if (op == "createcharacter")
            {
                if (string.IsNullOrEmpty(cue.Key)) return "缺少角色名称。";
                var created = Frame.PrepareActor(cue.Key);
                if (created == null || !created.Root || declared.Contains(created.Name)) return "重复或缺失角色。";
                Remember(created);
                Lane(clip, created.Name + " · 出入场");
                if (cue.Enabled && !cue.Immediate) return "创建与渐入绑定，请分别使用创建和出场。";
                clip.Apply = _ => created.Visible = cue.Enabled;
                return null;
            }
            if (op == "sort")
            {
                Lane(clip, "角色层序");
                orderChanged = true;
                clip.Apply = _ => Frame.Apply(cue, clip.Row);
                return null;
            }
            string name = op == "movecharacter" ? cue.Get<string>("actor") : cue.Receiver;
            if (string.IsNullOrEmpty(name)) return "需要场景逻辑或未支持的全局指令。";
            var actor = Frame.Actors.Find(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (actor == null || !actor.Root) return "缺少当前角色的起始状态。";
            bool instant = cue.Immediate;
            string property = op switch
            {
                "setposition" or "move" or "movecharacter" => "移动",
                "show" or "hide" => "出入场",
                "setsprite" => "立绘 " + cue.Layer,
                "setscale" => "缩放",
                "setpriority" => "层序",
                "setright" or "setleft" => "朝向",
                _ => null
            };
            if (property == null) return "暂未支持此角色指令。";
            Lane(clip, instant && op is "setposition" or "setscale" or "setsprite" or "setpriority" or "setright" or "setleft"
                ? actor.Name + " · 设置" : actor.Name + " · " + property);
            // Instant setup calls share a compact UI lane. Conflict detection must still
            // address the actual property, including a snap during a timed movement.
            clip.Property = actor.Name + "/" + property;
            if (Clips.Any(p => p.Property == clip.Property && p.End > clip.Start + 0.00001f))
                return "同一属性在变化中被再次写入，不能可靠预测中断结果。";
            if (op is "show" or "hide")
            {
                bool visible = op == "show";
                if (actor.Visible == visible) instant = true;
                if (!instant) notes.Add("出入场按 60 帧/秒估算。完成回调会短暂写入终值，下一帧缓动继续。");
                if (instant)
                {
                    clip.Apply = _ => { actor.Visible = visible; actor.Opacity = visible ? 1 : 0; };
                    return null;
                }
                var reason = Animate(clip);
                if (reason != null) return reason;
                // ShowingOrHiding yields once. The command's termination action writes
                // its final value on that frame. The live DOTween then regains control.
                // A frame before the first tween update is visible in the measured run.
                Action<float> tween = clip.Apply;
                clip.Length += FrameStep;
                clip.Apply = t =>
                {
                    float local = Mathf.Max(0, t - FrameStep);
                    if (local >= FrameStep - 0.000001f && local < 2 * FrameStep - 0.000001f)
                    {
                        actor.Visible = visible;
                        actor.Opacity = visible ? 1 : 0;
                    }
                    else tween(local);
                };
                return null;
            }
            if (op is "move" or "movecharacter" or "setposition")
            {
                if (!float.IsFinite(cue.Position.x) || !float.IsFinite(cue.Position.y)) return "坐标无效。";
                if (instant || WorkbenchTimeline.TravelSeconds(actor, cue.Position) <= 0)
                {
                    clip.Apply = _ => actor.Position = cue.Position;
                    return null;
                }
                return Animate(clip);
            }
            if (op == "setsprite")
            {
                if (cue.Layer < 0 || cue.Layer >= actor.Layers.Count || actor.Config == null ||
                    string.IsNullOrEmpty(cue.Key) || !actor.Config.sprites.TryGetValue(cue.Key, out var sprite) || !sprite)
                    return "立绘图层或资源不存在。";
                var layer = actor.Layers[cue.Layer];
                if ((!instant || cue.Value("speed")?.Supplied == true) && sprite != layer.Sprite)
                    return Animate(clip);
                clip.Apply = _ => { layer.Sprite = sprite; layer.Opacity = 1; };
                return null;
            }
            if (op == "setscale" && !instant && !Mathf.Approximately(actor.Scale, cue.Amount)) return Animate(clip);
            if (op == "setpriority") orderChanged = true;
            clip.Apply = _ => Frame.Apply(cue, clip.Row);
            return null;
        }

        private void Mark(Clip clip, string reason)
        {
            clip.Marker = true;
            notes.Add($"第 {clip.Row + 1} 行 · {clip.Cue.Name} · {reason}");
        }

        private string Animate(Clip clip, bool immediate = false)
        {
            var motion = new WorkbenchTimeline(Frame, clip.Cue);
            if (!motion.Available) return motion.Reason;
            clip.Label = motion.Caption;
            clip.Length = immediate ? 0 : motion.Duration;
            clip.Apply = t => motion.Seek(immediate ? motion.Duration : t);
            if (clip.Cue.Blocking)
            {
                // Show/hide yields once after starting a tween. Clear starts fades and
                // returns directly. Neither handler waits for visual completion.
                clip.Hold = clip.Cue.Operation switch
                {
                    "show" or "hide" => immediate ? 0 : FrameStep,
                    "clearlayermedia" => 0,
                    _ => clip.Length
                };
            }
            return null;
        }

        internal void Seek(float time)
        {
            foreach (var reset in restore) reset();
            foreach (var clip in Clips)
            {
                if (clip.Start > time) break;
                clip.Apply?.Invoke(Mathf.Min(clip.Length, time - clip.Start));
            }
            if (orderChanged) Frame.OrderActors();
        }
    }
}
