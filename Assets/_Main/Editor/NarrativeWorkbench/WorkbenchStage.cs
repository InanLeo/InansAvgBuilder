using System;
using System.Collections.Generic;
using System.Linq;
using CHARACTERS;
using UnityEditor;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Goldfish.Narrative.Editor
{
    // One seek builds a new list of settled visual targets. No scene objects or scene services.
    internal sealed class WorkbenchStage
    {
        internal sealed class Actor
        {
            internal sealed class Layer
            {
                public Sprite Sprite;
                public Image Image;
                public float Opacity = 1;
            }

            public string Name;
            public CharacterConfigData Config;
            public RectTransform Root;
            public readonly List<Layer> Layers = new();
            public bool Visible, Right;
            public int Priority, CreatedOrder;
            public Vector2 Position;
            public float Scale = 1, Opacity = 1;
            public Vector2 Travel => Root ? Vector2.one - (Root.anchorMax - Root.anchorMin) : Vector2.one;

            public bool CanPlace => Root && Mathf.Abs(Travel.x) > 0.0001f && Mathf.Abs(Travel.y) > 0.0001f;
            internal string Framing()
            {
                if (Config == null) return "缺少配置";
                if (!Root) return "缺少预制体";
                if (Layers.Count == 0) return "缺少图层";
                if (!Visible) return "隐藏";
                if (Opacity <= 0) return "透明";
                var frame = new Rect(0, 0, 1920, 1080);
                bool content = false;
                foreach (var layer in Layers)
                {
                    if (!layer.Image || !layer.Sprite || layer.Opacity <= 0) continue;
                    content = true;
                    if (LayerRect(layer, frame, Position).Overlaps(frame)) return "画内";
                }
                return content ? "画外" : "无可见立绘";
            }

            public Vector2 Translate(Vector2 delta, Rect stage) => Position + new Vector2(
                delta.x / (stage.width * Travel.x), -delta.y / (stage.height * Travel.y));

            // Use the same root anchor span as Character.ConvertUIPositionToRelativeCharacterTargets.
            // Resolve child offsets in the unscaled 1920 x 1080 character panel before pivot scaling.
            public Rect LayerRect(Layer layer, Rect stage, Vector2 position)
            {
                var size = new Vector2(1920, 1080);
                Vector2 span = Root.anchorMax - Root.anchorMin;
                Vector2 parent = Vector2.Scale(size, span) + Root.sizeDelta;
                Vector2 origin = Vector2.Scale(size, Vector2.Scale(position, Travel)) +
                    Root.anchoredPosition - Vector2.Scale(Root.sizeDelta, Root.pivot);
                Vector2 pivot = origin + Vector2.Scale(parent, Root.pivot);
                var path = new Stack<RectTransform>();
                for (var child = layer.Image.rectTransform; child && child != Root; child = child.parent as RectTransform)
                    path.Push(child);
                foreach (var child in path)
                {
                    origin += Vector2.Scale(parent, child.anchorMin) + child.anchoredPosition -
                        Vector2.Scale(child.sizeDelta, child.pivot);
                    parent = Vector2.Scale(parent, child.anchorMax - child.anchorMin) + child.sizeDelta;
                }
                if (layer.Image.preserveAspect && layer.Sprite && parent.x > 0 && parent.y > 0)
                {
                    var native = layer.Sprite.rect.size;
                    Vector2 fit = native * Mathf.Min(parent.x / native.x, parent.y / native.y);
                    origin += Vector2.Scale(parent - fit, layer.Image.rectTransform.pivot);
                    parent = fit;
                }
                origin = pivot + (origin - pivot) * Scale;
                parent *= Scale;
                return new Rect(stage.x + stage.width * origin.x / size.x,
                    stage.yMax - stage.height * (origin.y + parent.y) / size.y,
                    stage.width * parent.x / size.x, stage.height * parent.y / size.y);
            }
        }

        internal sealed class ImageTarget
        {
            public int Line;
            public Cue Cue;
            public Texture2D Texture, Mask;
            public UnityEngine.Video.VideoClip Video;
            public float Start = -1, MovieTime;
            public float Opacity = 1;
        }

        private readonly WorkbenchCatalog catalog;
        private readonly Dictionary<string, Actor> cast = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(string panel, int layer), ImageTarget> media = new();
        public readonly List<string> Notes = new();
        public readonly List<ImageTarget> Images = new();
        public readonly List<Actor> Actors;
        public readonly Dictionary<int, Cue> Tracks = new();
        public string Speaker { get; private set; }
        public string SpeakerId { get; private set; }
        public string Speech { get; private set; }
        public bool SkippedBranches { get; }
        public bool Memory { get; private set; }
        public float OverlayAlpha { get; private set; }

        internal void SampleMemory(bool enabled, float alpha)
        {
            Memory = enabled;
            OverlayAlpha = alpha;
        }

        internal bool ResolveOverlay()
        {
            // Sprite referenced by the Memory Image in Game Scene. The scene itself stays closed.
            if (!Overlay) Overlay = AssetDatabase.LoadAssetAtPath<Sprite>(
                AssetDatabase.GUIDToAssetPath("5f0f0c8f391ce2443a9ac50efe992aac"));
            return Overlay;
        }

        public bool Crt { get; private set; }
        public Sprite Overlay { get; private set; }

        public WorkbenchStage(WorkbenchScript script, int selection, int beforeOrdinal = int.MaxValue)
        {
            catalog = script.Catalog;
            var arms = script.Beats[selection].Arms;
            bool skipped = false;
            for (int i = 0; i <= selection; i++)
            {
                if (i == selection && beforeOrdinal == 0) break;
                var beat = script.Beats[i];
                if (beat.Arms.Any(a => !arms.Contains(a)))
                {
                    skipped = true;
                    continue;
                }
                if (beat.Kind == BeatKind.Speech)
                {
                    var speaker = beat.Parsed.speakerData;
                    Speaker = beat.Speaker;
                    SpeakerId = speaker?.charName;
                    Speech = beat.Summary;
                    if (speaker != null && (speaker.makeCharacterEnter || speaker.isCastingExpression || speaker.isCastingPosition))
                    {
                        Actor actor = Create(speaker.charName);
                        if (actor != null)
                        {
                            if (speaker.makeCharacterEnter) actor.Visible = true;
                            if (speaker.isCastingPosition) actor.Position = speaker.castPosition;
                            foreach (var (layer, expression) in speaker.castExpression) SetSprite(actor, layer, expression, i);
                        }
                    }
                }
                foreach (var cue in beat.Cues)
                {
                    if (i == selection && cue.Call.Ordinal >= beforeOrdinal) break;
                    if (cue.Supported) Apply(cue, i);
                    else Notes.Add($"第 {i + 1} 行 · {cue.Name} 没有可靠静态值，已略过。");
                }
            }
            SkippedBranches = skipped;
            if (skipped) Notes.Insert(0, "未执行分支条件。汇合后只显示公共演出，先前选项的效果未知。");
            if (arms.Count > 0) Notes.Insert(0, "按当前位置所属分支预览，不计算变量，也不提交选项。");
            Actors = cast.Values.OrderBy(a => a.Priority).ToList();
            foreach (var target in media.Values.OrderBy(t => t.Cue.Layer))
            {
                target.Texture = target.Cue.Asset as Texture2D;
                target.Video = target.Cue.Asset as UnityEngine.Video.VideoClip;
                if (target.Video) Notes.Add("视频起始时间未知。请选中设置视频的指令，拖动时间轴查看静音画面。");
                else if (!target.Texture) Notes.Add("缺少画面资源 · " + target.Cue.Key);
                Images.Add(target);
            }
            if (Memory)
            {
                OverlayAlpha = 1;
                if (!ResolveOverlay()) Notes.Add("找不到回忆叠图。");
            }
            if (Crt) Notes.Add("已启用显像管效果，静态预览不运行着色器。");
        }

        private Actor Create(string declaration)
        {
            if (string.IsNullOrWhiteSpace(declaration)) return null;
            string[] parts = declaration.Split(new[] { " as " }, StringSplitOptions.None);
            string name = parts[0], assetName = parts[parts.Length - 1];
            if (cast.TryGetValue(name, out Actor actor)) return actor;
            var prefab = catalog.Resource<GameObject>($"Character Art/{assetName}/Character - [{assetName}]");
            actor = new Actor { Name = name, Config = catalog.Character(assetName), CreatedOrder = cast.Count };
            cast[name] = actor;
            if (prefab)
            {
                actor.Root = prefab.GetComponent<RectTransform>();
                Transform renderers = prefab.GetComponentInChildren<Animator>(true)?.transform.Find("Renderers");
                if (renderers)
                    foreach (Transform child in renderers)
                    {
                        var image = child.GetComponentInChildren<Image>(true);
                        if (image) actor.Layers.Add(new Actor.Layer { Sprite = image.sprite, Image = image });
                    }
                if (actor.CanPlace) actor.Position = actor.Root.anchorMin / actor.Travel;
            }
            if (!actor.Root || actor.Layers.Count == 0) Notes.Add("没有可用立绘预制体 · " + assetName);
            return actor;
        }

        private void SetSprite(Actor actor, int layer, string key, int index)
        {
            if (layer >= 0 && layer < actor.Layers.Count && !string.IsNullOrEmpty(key) &&
                actor.Config != null && actor.Config.sprites.TryGetValue(key, out Sprite sprite) && sprite)
                actor.Layers[layer].Sprite = sprite;
            else Notes.Add($"第 {index + 1} 行 · 无法解析 {actor.Name} 图层 {layer} / {key}");
        }

        internal Actor PrepareActor(string key)
        {
            Actor actor = Create(key);
            if (actor != null && !Actors.Contains(actor)) Actors.Add(actor);
            return actor;
        }

        internal void OrderActors() => Actors.Sort((a, b) => a.Priority == b.Priority
            ? a.CreatedOrder.CompareTo(b.CreatedOrder) : a.Priority.CompareTo(b.Priority));

        internal void Apply(Cue cue, int index)
        {
            string op = cue.Operation;
            if (cue.Media)
            {
                if (op == "setlayermedia" && cue.AssetPath == null)
                    Notes.Add($"第 {index + 1} 行 · 缺少画面资源 {cue.Key}，保留上一状态。");
                string panel = cue.Panel?.ToLowerInvariant();
                if (string.IsNullOrEmpty(panel)) return;
                if (op == "setlayermedia")
                {
                    if (cue.AssetPath != null)
                        media[(panel, cue.Layer)] = new ImageTarget { Line = index, Cue = cue };
                }
                else if (cue.Layer == -1)
                    foreach (var key in media.Keys.Where(k => k.panel == panel).ToArray()) media.Remove(key);
                else media.Remove((panel, cue.Layer));
                return;
            }

            switch (op)
            {
                case "playsong":
                case "playambience":
                    if (cue.Asset is not AudioClip clip) return;
                    if (Tracks.TryGetValue(cue.Channel, out var last) && last.Asset is AudioClip prior &&
                        WorkbenchAudioTarget.SameName(prior.name, clip.name))
                        Notes.Add($"第 {index + 1} 行 · 通道 {cue.Channel} 复用曲目，沿用第 {last.Source.Line} 行的音量上限、音高和循环设置。");
                    else Tracks[cue.Channel] = cue;
                    return;
                case "stopsong":
                case "stopambience":
                    object track = cue.Value("track").Value;
                    if (track is int channel) Tracks.Remove(channel);
                    else
                    {
                        var matches = Tracks.Where(p => p.Value.Asset is AudioClip song &&
                            WorkbenchAudioTarget.SameName(song.name, track as string)).ToArray();
                        if (matches.Length > 1)
                            Notes.Add($"第 {index + 1} 行 · 多个通道同名，无法确定停止哪一轨，已略过这些通道。");
                        foreach (var pair in matches) Tracks.Remove(pair.Key);
                    }
                    return;
                case "togglememory": Memory = !Memory; return;
                case "showmemory": Memory = true; return;
                case "hidememory": Memory = false; return;
                case "togglecrt": Crt = cue.Enabled; return;
                case "createcharacter":
                    var created = Create(cue.Key);
                    if (created != null && cue.Enabled) created.Visible = true;
                    return;
                case "sort":
                    int priority = cast.Values.Where(a => !cue.Arguments.Contains(a.Name, StringComparer.OrdinalIgnoreCase))
                        .Select(a => a.Priority).DefaultIfEmpty(0).Max();
                    foreach (string name in cue.Arguments.Reverse())
                        if (cast.TryGetValue(name, out Actor item)) item.Priority = ++priority;
                    return;
            }

            if (cue.Receiver == "" && op is "show" or "hide")
            {
                // Both globals are currently bound to ShowAll.
                foreach (var name in cue.Arguments)
                    if (cast.TryGetValue(name, out Actor target)) target.Visible = true;
                return;
            }
            string receiver = op == "movecharacter" ? cue.Arguments.FirstOrDefault() : cue.Receiver;
            if (string.IsNullOrEmpty(receiver)) return;
            if (!cast.TryGetValue(receiver, out Actor actor))
            {
                Notes.Add($"第 {index + 1} 行 · 当前剧本尚未创建 {receiver}");
                return;
            }
            switch (op)
            {
                case "show": actor.Visible = true; break;
                case "hide": actor.Visible = false; break;
                case "setright": actor.Right = true; break;
                case "setleft": actor.Right = false; break;
                case "move":
                case "movecharacter":
                case "setposition": actor.Position = cue.Position; break;
                case "setscale": actor.Scale = cue.Amount; break;
                case "setpriority": actor.Priority = cue.Layer; break;
                case "setsprite": SetSprite(actor, cue.Layer, cue.Key, index); break;
                case "facedarken":
                    Notes.Add($"第 {index + 1} 行 · {actor.Name} 面部暗化依赖场景材质控制器，未渲染。");
                    break;
                case "setcolor":
                case "highlight":
                case "unhighlight": Notes.Add($"第 {index + 1} 行 · 未模拟角色颜色或高亮。"); break;
            }
        }

        public static void DrawSprite(Rect bounds, Sprite sprite, bool right = false)
        {
            if (!sprite || !sprite.texture) return;
            // Unity's Image pairs its cropped outer UVs with a padded quad. A small expression
            // sprite often occupies only a few percent of the original transparent body canvas.
            Vector4 padding = DataUtility.GetPadding(sprite);
            Vector2 native = sprite.rect.size;
            float sx = bounds.width / native.x, sy = bounds.height / native.y;
            bounds.x += (right ? padding.z : padding.x) * sx;
            bounds.y += padding.w * sy;
            bounds.width -= (padding.x + padding.z) * sx;
            bounds.height -= (padding.y + padding.w) * sy;
            if (bounds.width <= 0 || bounds.height <= 0) return;
            Vector4 uv = DataUtility.GetOuterUV(sprite);
            GUI.DrawTextureWithTexCoords(bounds, sprite.texture,
                new Rect(right ? uv.z : uv.x, uv.y, right ? uv.x - uv.z : uv.z - uv.x, uv.w - uv.y), true);
        }
    }
}
