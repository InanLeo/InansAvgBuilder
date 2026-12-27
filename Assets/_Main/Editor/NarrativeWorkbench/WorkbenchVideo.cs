using System;
using System.Reflection;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // The 6000.3 Editor has a synchronous, scene-free decoder. Its type is internal.
    // Bind just the tested VideoClip API, never a user path or the global importer
    // preview. A different editor API must report unavailable, not start a player.
    internal sealed class WorkbenchVideo : IDisposable
    {
        private static readonly Type Decoder = Type.GetType("UnityEditorInternal.Media.MediaDecoder, UnityEditor.MediaModule");
        private static readonly ConstructorInfo Open = Decoder?.GetConstructor(new[] { typeof(VideoClip) });
        private static readonly MethodInfo Seek = Decoder?.GetMethod("SetPosition", new[] { typeof(MediaTime) });
        private static readonly MethodInfo Next = Decoder?.GetMethod("GetNextFrame",
            new[] { typeof(Texture2D), typeof(MediaTime).MakeByRefType() });
        private readonly VideoClip clip;
        private IDisposable decoder;
        private Texture2D texture;
        private long last = -1;
        internal double Timestamp { get; private set; }

        internal static string Unsupported(VideoClip video)
        {
            if (Open == null || Seek?.ReturnType != typeof(bool) || Next?.ReturnType != typeof(bool) ||
                !typeof(IDisposable).IsAssignableFrom(Decoder)) return "当前编辑器没有兼容的静音视频解码接口。";
            if (!video || video.length <= 0 || video.frameRate <= 0 || video.frameCount == 0 ||
                video.width == 0 || video.height == 0 || video.width > 4096 || video.height > 4096)
                return "视频尺寸或时间信息不可用。";
            return null;
        }

        internal WorkbenchVideo(VideoClip source)
        {
            if (Unsupported(source) is string reason) throw new InvalidOperationException(reason);
            clip = source;
            decoder = (IDisposable)Open.Invoke(new object[] { source });
        }

        internal Texture2D Frame(double seconds)
        {
            if (decoder == null) throw new ObjectDisposedException(nameof(WorkbenchVideo));
            double fps = clip.frameRate;
            long index = Math.Min((long)clip.frameCount - 1, (long)Math.Floor(seconds % clip.length * fps));
            if (index == last && texture) return texture;
            if (!texture) texture = new Texture2D((int)clip.width, (int)clip.height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, name = "Workbench video frame", wrapMode = TextureWrapMode.Clamp
            };
            var position = new MediaTime((long)Math.Round(index / fps * 1000000d), 1000000, 1);
            if (index != last + 1 && !(bool)Seek.Invoke(decoder, new object[] { position }))
                throw new InvalidOperationException("视频无法定位到所选时间。");
            object[] frame = { texture, MediaTime.Invalid };
            if (!(bool)Next.Invoke(decoder, frame)) throw new InvalidOperationException("视频帧解码失败。");
            Timestamp = (double)(MediaTime)frame[1];
            // Some decoders seek one presentation frame before the requested timestamp.
            // Advance only a bounded number of frames and check time before exposing it.
            for (int step = 0; step < 3 && Timestamp < (index - 0.55) / fps; ++step)
            {
                if (!(bool)Next.Invoke(decoder, frame)) break;
                Timestamp = (double)(MediaTime)frame[1];
            }
            if (!double.IsFinite(Timestamp) || Math.Abs(Timestamp - index / fps) > 1.51 / fps)
                throw new InvalidOperationException($"视频只定位到 {Timestamp:0.###} 秒，超出允许的帧偏差。");
            texture.Apply(false, false);
            last = index;
            return texture;
        }

        public void Dispose()
        {
            decoder?.Dispose();
            decoder = null;
            if (texture) Object.DestroyImmediate(texture);
            texture = null;
        }
    }
}
