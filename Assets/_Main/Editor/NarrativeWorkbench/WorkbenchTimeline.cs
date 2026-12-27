using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // A single call, starting from its settled prefix. Never schedule commands or run tweens.
    // Each sampler assigns absolute values from captured endpoints, including on reverse seeks.
    internal sealed class WorkbenchTimeline
    {
        private Action<float> sample;
        private readonly bool nested;
        private double origin;
        internal WorkbenchStage Frame { get; private set; }
        internal string Caption { get; private set; }
        private Func<string> readout;
        internal string Readout => Active ? readout?.Invoke() : null;
        internal string Reason { get; private set; }
        internal float Duration { get; private set; }
        internal float Seconds { get; private set; }
        internal bool Playing { get; private set; }
        internal bool Active { get; private set; }
        internal bool Available => sample != null;

        // Character.MovingToPosition measures distance in anchorMin space.
        internal static float TravelSeconds(WorkbenchStage.Actor actor, Vector2 target) =>
            Vector2.Scale(actor.Travel, target - actor.Position).magnitude / 0.35f;

        internal WorkbenchSequence Sequence { get; }
        internal WorkbenchMix Mix { get; private set; }

        // Each clip in a run binds its sampler to one shared editor-only stage.
        internal WorkbenchTimeline(WorkbenchStage frame, Cue cue)
        {
            Caption = CueFields.Label(cue);
            Frame = frame;
            nested = true;
            BindChecked(cue);
        }

        internal WorkbenchTimeline(WorkbenchScript script, int row, Cue cue, bool continuous = false)
        {
            if (continuous && cue != null)
            {
                Sequence = new WorkbenchSequence(script, row, cue);
                Frame = Sequence.Frame;
                Mix = Sequence.Mix;
                Reason = Sequence.Reason;
                Caption = Sequence.Caption;
                Duration = Seconds = Sequence.Duration;
                if (Reason == null) sample = _ => Sequence.Seek(Seconds);
                return;
            }
            if (cue == null) { Reason = "在演出轨选择一条移动、出入场、普通转场或等待指令。"; return; }
            Caption = CueFields.Label(cue);
            if (!cue.Supported) { Reason = "参数动态、未知或格式异常，无法推算时长。"; return; }
            if (cue.Effect && !cue.Memory) { Reason = "仅检查效果目标，未运行场景效果或着色器。"; return; }
            bool movie = cue.Operation == "setlayermedia" && cue.Asset is UnityEngine.Video.VideoClip;
            if (cue.Operation == "setlayermedia" && !movie && cue.Asset is not Texture2D)
            { Reason = "画面资源缺失。"; return; }
            if (!movie && !cue.Sound && cue.Immediate && !(cue.Operation == "setsprite" && cue.Value("speed")?.Supplied == true))
            { Reason = "立即完成，没有过渡时长。"; return; }
            Frame = new WorkbenchStage(script, row, cue.Call.Ordinal);
            if (Frame.SkippedBranches)
            { Reason = "分支汇合后起始状态未知，仅显示公共演出。"; return; }
            BindChecked(cue);
        }

        private void BindChecked(Cue cue)
        {
            Reason = Bind(cue);
            if (Reason != null) return;
            if (!float.IsFinite(Duration) || Duration <= 0 || sample == null)
            {
                Reason = "时长无效或为零，请检查速度、距离和等待参数。";
                sample = null;
                return;
            }
            Seconds = Duration;
        }

        private string Bind(Cue cue)
        {
            if (cue.Operation == "wait")
            {
                if (!cue.Blocking) return "此拼写不会阻塞后续指令，不能作为停顿。";
                Duration = cue.Amount;
                Caption = "等待 · 游戏秒";
                sample = _ => { };
                return null;
            }
            if (cue.Sound)
            {
                Mix = new WorkbenchMix(Frame);
                var problem = Mix.Add(cue, 0, out var sound, out float length);
                if (problem != null) return problem;
                Duration = cue.Audio ? Mathf.Max(sound.Duration, length) : length;
                Caption = "静音 · " + sound.Bus + "  " + sound.Cue.Key;
                readout = () => $"音量  {sound.Level(Seconds):P0}";
                sample = _ => { };
                return null;
            }
            if (cue.Memory)
            {
                if (!Frame.ResolveOverlay()) return "找不到回忆叠图。";
                bool target = cue.Operation == "togglememory" ? !Frame.Memory : cue.Operation == "showmemory";
                float start = Frame.OverlayAlpha, end = target ? 1 : 0;
                if (start == end) return "叠图已到达目标状态。";
                // MemoryController uses CanvasGroupController.Show/Hide(1).
                Duration = Mathf.Abs(end - start);
                Caption = target ? "回忆叠图 · 渐入" : "回忆叠图 · 渐出";
                readout = () => $"不透明度  {Frame.OverlayAlpha:P0}";
                sample = t => Frame.SampleMemory(target, Mathf.Lerp(start, end, t));
                return null;
            }
            if (cue.Media) return BindMedia(cue);
            if (cue.Operation is not ("move" or "movecharacter" or "show" or "hide" or "setsprite" or "setscale"))
                return "该指令没有可单独回放的演出。";
            string name = cue.Operation == "movecharacter" ? cue.Get<string>("actor") : cue.Receiver;
            if (string.IsNullOrEmpty(name)) return "全局角色列表仅检查目标，请选择单角色指令。";
            var actor = Frame.Actors.Find(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (actor == null || !actor.Root || actor.Layers.Count == 0) return "本章没有可确认的起始立绘。";
            Caption = actor.Name + "  ·  " + Caption;
            bool show = cue.Operation == "show";
            if (cue.Operation != "move" && cue.Operation != "movecharacter" && !show && !actor.Visible) return "角色已隐藏，当前只显示最终目标。";
            if (show && actor.Visible) return "角色已显示，无需淡入。";
            if (cue.Operation is "move" or "movecharacter") return BindMove(actor, cue);
            if (cue.Operation == "setsprite") return BindSprite(actor, cue);

            // The project uses DOTween's configured OutQuad for both DOFade and DOScale.
            // Inspect the settings asset without initializing DOTween or allocating a tween.
            var settings = AssetDatabase.LoadMainAssetAtPath("Assets/Resources/DOTweenSettings.asset");
            if (!settings) return "无法确认项目的缓动设置。";
            using var data = new SerializedObject(settings);
            if (data.FindProperty("defaultEaseType")?.intValue != (int)DG.Tweening.Ease.OutQuad ||
                data.FindProperty("timeScale")?.floatValue != 1f) return "当前项目的缓动或时间倍率不受支持。";
            if (cue.Operation == "setscale")
            {
                float start = actor.Scale;
                if (!float.IsFinite(cue.Amount) || start == cue.Amount) return "缩放目标无变化或无效。";
                Duration = 0.5f;
                readout = () => $"× {actor.Scale:0.###}";
                sample = t => actor.Scale = Mathf.Lerp(start, cue.Amount, OutQuad(t));
                return null;
            }
            Duration = 0.3f;
            Caption += "  ·  渐变估算";
            readout = () => $"不透明度  {actor.Opacity:P0}";
            sample = t =>
            {
                actor.Opacity = show ? OutQuad(t) : 1 - OutQuad(t);
                actor.Visible = actor.Opacity > 0;
            };
            return null;
        }

        private static float OutQuad(float t) => t * (2 - t);

        private string BindMove(WorkbenchStage.Actor actor, Cue cue)
        {
            if (!float.IsFinite(cue.Speed) || cue.Speed <= 0) return "移动速度必须为正数。";
            Vector2 start = actor.Position;
            readout = () => $"X  {actor.Position.x:0.###}    Y  {actor.Position.y:0.###}";
            float travel = TravelSeconds(actor, cue.Position);
            if (!float.IsFinite(travel) || travel <= 0) return "锚点没有可测的移动距离。";
            if (!cue.Smooth)
            {
                Duration = travel / cue.Speed;
                sample = t => actor.Position = Vector2.Lerp(start, cue.Position, t);
                return null;
            }

            // MovingToPosition applies Lerp each frame, then snaps within 0.001 anchor units.
            // A fixed reference rate is deterministic and explicitly identified as an estimate.
            const float hz = 60;
            double remaining = 1d - Math.Min(1d, cue.Speed / hz);
            if (remaining >= 1) return "平滑速度过小，无法估算时长。";
            double frames = remaining == 0 ? 1 :
                Math.Max(1, Math.Ceiling(Math.Log(0.001 / (travel * 0.35)) / Math.Log(remaining)));
            Duration = (float)(frames / hz);
            Caption += "  ·  平滑估算 60 帧/秒";
            sample = t => actor.Position = Vector2.Lerp(start, cue.Position,
                t >= 1 ? 1 : (float)(1 - Math.Pow(remaining, Math.Floor(t * frames + 0.00001))));
            return null;
        }

        private string BindMedia(Cue cue)
        {
            var video = cue.Asset as UnityEngine.Video.VideoClip;
            if (video && WorkbenchVideo.Unsupported(video) is string issue) return issue;
            bool masked = !cue.Immediate && !string.IsNullOrEmpty(cue.Blend);
            if (masked && !cue.Mask) return "遮罩资源无效。";
            if (masked && WorkbenchCompositor.CheckMaterial() is string problem) return problem;
            if (string.IsNullOrEmpty(cue.Panel) || cue.Panel.ToLowerInvariant() is not ("background" or "foreground" or "cinematic"))
                return "无法确定目标面板。";
            bool clear = cue.Operation == "clearlayermedia";
            if (cue.Layer < (clear ? -1 : 0)) return "图层编号无效。";
            var prior = Frame.Images.Where(i => i.Opacity > 0 && string.Equals(i.Cue.Panel, cue.Panel, StringComparison.OrdinalIgnoreCase)
                && (cue.Layer == -1 || cue.Layer == i.Cue.Layer)).ToArray();
            if (prior.Any(i => !i.Texture && (!i.Video || i.Start < 0))) return "上个画面是视频或缺失贴图，无法确定起点。";
            if (clear && prior.Length == 0) return "没有可淡出的画面。";
            float fade = cue.Immediate ? 0 : 1 / (3 * cue.Speed);
            if (!float.IsFinite(fade) || fade < 0) return "转场速度无效。";
            Duration = video && !nested ? Mathf.Max(fade, (float)video.length) : cue.Immediate ? 1 : fade;
            Caption = cue.Panel + "  ·  " + (clear ? "淡出" : cue.Key + " 淡入");
            WorkbenchStage.ImageTarget incoming = null;
            if (!clear)
            {
                incoming = new WorkbenchStage.ImageTarget
                    { Line = cue.Call.Line - 1, Cue = cue, Texture = cue.Asset as Texture2D, Opacity = 0, Video = video, Start = 0 };
                int above = Frame.Images.FindIndex(i => i.Cue.Layer > cue.Layer);
                Frame.Images.Insert(above < 0 ? Frame.Images.Count : above, incoming);
            }
            if (video) Caption += nested ? " · 静音" : " · 静音一轮";
            if (masked) Caption += "  ·  " + cue.Blend;
            readout = () => (masked ? "遮罩混合  " : "不透明度  ") + (incoming ?? prior[0]).Opacity.ToString("P0");
            // GraphicObject.Fading leaves the old texture intact behind an incoming texture.
            sample = t =>
            {
                if (video) t = fade > 0 ? Mathf.Min(1, Seconds / fade) : 1;
                var mask = masked && t is > 0 and < 1 ? cue.Mask : null;
                foreach (var image in prior)
                {
                    image.Opacity = clear ? 1 - t : t >= 1 ? 0 : 1;
                    image.Mask = clear ? mask : null;
                }
                if (incoming != null)
                {
                    incoming.Mask = mask;
                    incoming.Opacity = t;
                }
            };
            return null;
        }

        private string BindSprite(WorkbenchStage.Actor actor, Cue cue)
        {
            if (cue.Layer < 0 || cue.Layer >= actor.Layers.Count || string.IsNullOrEmpty(cue.Key) ||
                actor.Config == null || !actor.Config.sprites.TryGetValue(cue.Key, out var next) || !next)
                return "无法确认立绘图层或资源键。";
            var layer = actor.Layers[cue.Layer];
            var prior = layer.Sprite;
            if (prior == next) return "立绘相同，运行时跳过渐变。";
            Duration = 1 / (3 * cue.Speed);
            Caption += "  ·  图层 " + cue.Layer + " 淡入估算";
            readout = () => $"新图  {(Seconds == 0 ? 0 : layer.Opacity):P0}";
            // RunAlphaLeveling reads its step once. It derives the old alpha from the NEW
            // alpha minus the step, dropping the old renderer on the first step.
            sample = t =>
            {
                layer.Sprite = t == 0 ? prior : next;
                layer.Opacity = t == 0 ? 1 : t;
            };
            return null;
        }

        internal void Seek(float seconds)
        {
            if (!Available || !float.IsFinite(seconds)) return;
            Playing = false;
            Active = true;
            Seconds = Mathf.Clamp(seconds, 0, Duration);
            sample(Seconds / Duration);
            if (!nested)
                foreach (var target in Frame.Images)
                    if (target.Video && target.Start >= 0) target.MovieTime = Mathf.Max(0, Seconds - target.Start);
        }

        internal void Toggle(double clock)
        {
            if (!Available) return;
            if (Playing) { Tick(clock); Playing = false; return; }
            Seek(Seconds >= Duration ? 0 : Seconds);
            origin = clock - Seconds;
            Playing = true;
        }

        internal void Tick(double clock)
        {
            if (!Playing) return;
            Seek((float)(clock - origin));
            Playing = Seconds < Duration;
        }

        internal void ReturnToRow()
        {
            Playing = Active = false;
            Seconds = Duration;
        }
    }
}
