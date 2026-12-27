using System;
using System.Collections.Generic;
using System.Linq;
using COMMANDS;
using Sirenix.OdinInspector;
using UnityEditor;
using UnityEngine;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // A detached Odin proposal. Registration supplies types, defaults, flags and binding order.
    // Only actions with a matching presentation control are offered for insertion.
    [Serializable]
    internal sealed class CueFields
    {
        private readonly WorkbenchCatalog catalog;
        private readonly WorkbenchStage stage;
        private readonly Cue original;
        private readonly ulong importRevision;
        private readonly Dictionary<string, Sprite> originalSprites;
        private readonly string[] actors, characters;
        private readonly int line;
        private static readonly string[] Panels = { "Background", "Cinematic", "ForeGround" };
        private static readonly Dictionary<string, string> Labels = new()
        {
            ["setlayermedia"] = "画面／设置背景或叠图", ["clearlayermedia"] = "画面／清除图层",
            ["createcharacter"] = "角色／创建", ["setposition"] = "角色／设置位置",
            ["move"] = "角色／移动", ["setscale"] = "角色／缩放", ["setsprite"] = "角色／替换立绘",
            ["show"] = "角色／出场", ["hide"] = "角色／退场", ["setpriority"] = "角色／显示顺序",
            ["setleft"] = "角色／朝左", ["setright"] = "角色／朝右", ["wait"] = "节奏／等待",
            ["load"] = "章节／载入剧本", ["playsong"] = "音频／音乐", ["playambience"] = "音频／环境声",
            ["playsfx"] = "音频／音效", ["playvoice"] = "音频／语音", ["stopsong"] = "音频／停止音乐",
            ["stopsfx"] = "音频／停止音效", ["stopvoice"] = "音频／停止语音",
            ["stopambience"] = "音频／停止环境声", ["showmemory"] = "效果／显示回忆叠图",
            ["hidememory"] = "效果／隐藏回忆叠图", ["togglememory"] = "效果／切换回忆叠图",
            ["togglecrt"] = "效果／显像管", ["facedarken"] = "效果／面部暗化"
        };

        private static CommandDefinition Resolve(WorkbenchCatalog catalog, string key) =>
            catalog.Commands.Find(key, true) ?? catalog.Commands.Find(key, false);

        public static bool CanEdit(WorkbenchCatalog catalog, Cue cue) => cue.Supported &&
            Labels.ContainsKey(cue.Operation) && cue.Call.Definition == Resolve(catalog, cue.Operation) &&
            (cue.Receiver.Length > 0 || cue.Call.Definition.Targets != TargetKind.Receiver) &&
            (cue.Call.Definition.Arguments.Count > 0 || cue.Receiver.Length > 0);

        private IEnumerable<ValueDropdownItem<string>> Choices => Labels
            .Where(pair => Resolve(catalog, pair.Key) != null)
            .Select(pair => new ValueDropdownItem<string>(pair.Value, pair.Key));

        public static string Label(Cue cue) => Labels.TryGetValue(cue.Operation, out string value) &&
            !(cue.Receiver.Length == 0 && cue.Operation is "show" or "hide")
            ? value.Substring(value.IndexOf('／') + 1) : cue.Name;

        [HideIf(nameof(Editing)), LabelText("添加指令"), ValueDropdown(nameof(Choices)), OnValueChanged(nameof(ResetValues))]
        public string Action = "setlayermedia";

        [ShowIf(nameof(Create)), LabelText("角色定义"), ValueDropdown(nameof(characters))]
        public string Character;

        [ShowIf(nameof(ActorAction)), LabelText("场上角色"), ValueDropdown(nameof(actors))]
        public string Actor;

        [ShowIf(nameof(Media)), LabelText("面板"), ValueDropdown(nameof(Panels))]
        public string Panel;

        [ShowIf(nameof(HasLayer)), LabelText("图层编号")]
        [Tooltip("图层从 0 开始。仅清除画面时可用 -1 清空整个面板。")]
        public int Layer;

        [ShowIf(nameof(SetMedia)), LabelText("画面资源"), AssetsOnly]
        [Tooltip("选择项目中的背景贴图或视频。时间轴可静音预演视频。")]
        public Object Graphic;

        [ShowIf(nameof(Video)), LabelText("使用视频声音")]
        public bool VideoAudio;

        [ShowIf(nameof(Transition)), LabelText("转场遮罩"), AssetsOnly]
        public Texture2D Mask;

        [ShowIf(nameof(SpriteAction)), LabelText("立绘资源键"), ValueDropdown(nameof(SpriteKeys))]
        public string SpriteKey;

        [ShowIf(nameof(Dark)), LabelText("角色材质"), ValueDropdown(nameof(MaterialKeys))]
        public string MaterialKey;

        [ShowIf(nameof(Dark)), LabelText("暗化强度")]
        public float Intensity;

        [ShowIf(nameof(Placement)), LabelText("相对位置")]
        [Tooltip("预制体锚点坐标，向右和向上为正，允许负数和画外位置。")]
        public Vector2 Position;

        [ShowIf(nameof(Smoothing)), LabelText("平滑移动")]
        public bool Smooth;

        [ShowIf(nameof(Scaling)), LabelText("等比缩放")]
        public float Scale;

        [ShowIf(nameof(Order)), LabelText("显示顺序")]
        public int Priority;

        [ShowIf(nameof(Timing)), LabelText("等待（秒）"), MinValue(0)]
        [Tooltip("使用缩放后的游戏时间。小写 wait 才会自动等待。")]
        public float Seconds;

        [ShowIf(nameof(Chapter)), LabelText("目标原稿"), AssetsOnly]
        [Tooltip("选择基础剧本，英文版按游戏的语言入口核验。")]
        public TextAsset Target;

        [ShowIf(nameof(Chapter)), LabelText("追加到队列")]
        public bool Enqueue;

        [ShowIf(nameof(SoundPicker)), LabelText("音频资源"), AssetsOnly]
        [Tooltip("停止音效和语音时，游戏按片段名查找第一个同名音源。不会修改播放指令。")]
        public AudioClip Clip;

        [ShowIf(nameof(HasChannel)), LabelText("通道编号")]
        public int Channel;

        [ShowIf(nameof(StopByKey)), LabelText("停止曲目键")]
        public string TrackKey;

        [ShowIf(nameof(HasStartVolume)), LabelText("起始音量")]
        public float StartVolume;

        [ShowIf(nameof(Audio)), LabelText("目标音量")]
        public float Volume;

        [ShowIf(nameof(Audio)), LabelText("音高倍率")]
        public float Pitch;

        [ShowIf(nameof(Audio)), LabelText("循环")]
        public bool Loop;

        [ShowIf(nameof(Toggle)), LabelText("启用")]
        public bool Enabled;

        [ShowIf(nameof(CanFade)), LabelText("立即完成")]
        [Tooltip("取消勾选使用处理器的渐变或移动。角色出入场的时间由游戏控制。")]
        public bool Immediate;

        [ShowIf(nameof(HasSpeed)), LabelText("速度参数")]
        [Tooltip("速度越大，过渡越快。平滑移动依赖帧率，时长仅供估算。")]
        public float Speed;

        // Duration is an inverse view of the registered speed, never a new script parameter.
        private float UnitSeconds => Action == "move" && !Smooth && Current != null
            ? WorkbenchTimeline.TravelSeconds(Current, Position)
            : Media && !Mask && !Video ? 1f / 3 : 0;
        private bool EditableDuration => HasSpeed && UnitSeconds > 0 && float.IsFinite(UnitSeconds);

        [ShowInInspector, ShowIf(nameof(EditableDuration)), LabelText("时长（秒）"), DelayedProperty]
        [Tooltip("按当前目标换算速度。修改位置后将按速度重新计算时长，源指令只记录速度。")]
        public float Duration
        {
            get => EditableDuration && Speed > 0 ? UnitSeconds / Speed : 0;
            set => Speed = value > 0 && float.IsFinite(value) ? UnitSeconds / value : 0;
        }

        [ShowIf(nameof(CanWait)), LabelText("等待指令返回")]
        [Tooltip("添加 [wait] 前缀。提示输入可能终止最近启动的另一条指令。")]
        public bool Blocking;

        internal CommandDefinition Definition => original?.Call.Definition ?? Resolve(catalog, Action);
        internal bool Editing => original != null;
        private bool Has(string name) => Definition?.Arguments.Any(a => a.Name == name) == true;
        private bool Media => Has("panel");
        private bool SetMedia => Has("media");
        private bool HasLayer => Has("layer") && !Dark;
        private bool Video => SetMedia && Graphic is VideoClip;
        private bool Transition => Media && !Immediate;
        private bool Create => Action == "createcharacter";
        private bool Placement => Has("x") && Has("y");
        private bool Smoothing => Has("smooth") && !Immediate;
        private bool Scaling => Has("scale");
        private bool SpriteAction => Has("sprite");
        private bool Dark => Action == "facedarken";
        private bool Order => Has("priority");
        private bool ActorAction => Definition?.Targets == TargetKind.Receiver;
        private bool Timing => Has("time");
        private bool Chapter => Has("file");
        private bool Audio => Has("volume");
        private bool StopSample => Action is "stopsfx" or "stopvoice";
        private bool SoundPicker => Audio || StopSample;
        private bool StopByKey => Has("track") && original?.Value("track")?.Value is string;
        private bool HasChannel => Has("channel") || (Has("track") && !StopByKey);
        private bool HasStartVolume => Has("startVolume");
        private bool Toggle => Has("enabled");
        internal bool SpeedForcesFade => SpriteAction && original?.Value("speed")?.Supplied == true;
        private bool CanFade => Has("immediate") && !SpeedForcesFade && !Audio && (!Create || Enabled);
        private bool HasSpeed => Has("speed") && (!Immediate || Dark);
        private bool CanWait => Definition?.Coroutine == true && !Timing;
        private WorkbenchStage.Actor Current => stage.Actors.FirstOrDefault(a => a.Name == Actor);
        private IEnumerable<string> SpriteKeys => Current?.Config?.sprites?.Keys.OrderBy(k => k) ?? Enumerable.Empty<string>();
        private IEnumerable<string> MaterialKeys => Current?.Config?.material?.Keys.OrderBy(k => k) ?? Enumerable.Empty<string>();
        internal Object BoundAsset => SpriteAction && SpriteKeys.Contains(SpriteKey) ? Current.Config.sprites[SpriteKey] :
            Dark && MaterialKeys.Contains(MaterialKey) ? Current.Config.material[MaterialKey] : null;

        public CueFields(WorkbenchCatalog catalog, WorkbenchStage stage, Cue editing = null, int line = 1)
        {
            this.catalog = catalog;
            this.stage = stage;
            original = editing;
            this.line = original?.Source.Line ?? line;
            actors = stage.Actors.Select(a => a.Name).ToArray();
            characters = catalog.Speakers.Where(s => s != "narrator" && !actors.Contains(s)).ToArray();
            Actor = editing?.Receiver ?? actors.FirstOrDefault();
            if (editing != null) Action = editing.Operation;
            // Runtime configuration copies share their dictionaries. Freeze
            // this form's lookup before an asynchronous Odin or picker change.
            if (editing?.Operation == "setsprite" && Current?.Config?.sprites != null)
            {
                importRevision = WorkbenchImports.Revision;
                originalSprites = new Dictionary<string, Sprite>(Current.Config.sprites);
            }
            ResetValues();
        }

        internal void PickSprite(Sprite picked)
        {
            if (!SpriteAction || Current?.Config?.sprites == null)
                throw new System.IO.InvalidDataException("无法核对当前角色的立绘清单。");
            string id = WorkbenchSpriteReview.Id(picked);
            var keys = Current.Config.sprites.Where(pair => pair.Value)
                .Select(pair => new KeyValuePair<string, string>(pair.Key, WorkbenchSpriteReview.Id(pair.Value)));
            SpriteKey = WorkbenchSpriteReview.Pick(keys, id);
        }

        public void Choose(string key)
        {
            if (Editing || !Labels.ContainsKey(key) || Resolve(catalog, key) == null)
                throw new InvalidOperationException("此指令没有可用的注册配置。");
            Action = key;
            ResetValues();
        }

        private T Read<T>(string name)
        {
            var value = original?.Value(name)?.Value ?? Definition?.Arguments.FirstOrDefault(a => a.Name == name)?.DefaultValue;
            return value is T item ? item : default;
        }

        private void ResetValues()
        {
            Character = Read<string>("actor") ?? characters.FirstOrDefault();
            Panel = Read<string>("panel") ?? Panels[0];
            Layer = Read<int>("layer");
            Graphic = SetMedia ? original?.Asset : null;
            VideoAudio = Read<bool>("audio");
            string mask = Read<string>("blend");
            Mask = string.IsNullOrEmpty(mask) ? null : catalog.Resource<Texture2D>(FilePaths.resources_blendTextures + mask);
            SpriteKey = Read<string>("sprite");
            MaterialKey = Read<string>("material");
            Intensity = Read<float>("intensity");
            Position = new Vector2(Read<float>("x"), Read<float>("y"));
            Smooth = Read<bool>("smooth");
            Scale = Read<float>("scale");
            Priority = Read<int>("priority");
            Seconds = Read<float>("time");
            Target = Chapter && original?.Key != null
                ? catalog.Resource<TextAsset>(FilePaths.resources_dialogueFiles + original.Key) : null;
            Enqueue = Read<bool>("enqueue");
            Clip = Audio ? original?.Asset as AudioClip : null;
            if (StopSample && !string.IsNullOrEmpty(Read<string>("key")))
                Clip = catalog.Resource<AudioClip>(WorkbenchCatalog.AudioRoot(Action) + Read<string>("key"));
            Channel = Read<int>("channel");
            TrackKey = Read<string>("track");
            if (Has("track") && !int.TryParse(TrackKey, out Channel)) Channel = Read<int>("track");
            Volume = Read<float>("volume");
            StartVolume = Read<float>("startVolume");
            Pitch = Read<float>("pitch");
            Loop = Read<bool>("loop");
            Enabled = Read<bool>("enabled");
            Immediate = !SpeedForcesFade && Read<bool>("immediate");
            Speed = Read<float>("speed");
            Blocking = original?.Call.ExplicitWait ?? false;
        }

        private static string AssetKey(Object asset, string root)
        {
            if (!asset) throw new InvalidOperationException("请先选择项目资源。");
            string key = WorkbenchCatalog.Key(AssetDatabase.GetAssetPath(asset));
            if (!key.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Resources.Load(key, asset.GetType()) != asset)
                throw new InvalidOperationException("请选择对应资源目录下可唯一加载的文件 · " + root);
            return key.Substring(root.Length);
        }

        public string Build(string source)
        {
            if (Definition == null || !Labels.ContainsKey(Action)) throw new InvalidOperationException("找不到已注册的指令。");
            if (ActorAction && Current == null) throw new InvalidOperationException("此处尚未创建该角色，请检查分支和创建顺序。");
            if (HasSpeed && !(Speed > 0)) throw new InvalidOperationException("渐变或移动的速度须大于零。");
            if (HasLayer && Layer < (Action == "clearlayermedia" ? -1 : 0))
                throw new InvalidOperationException("请检查图层编号，清除全部图层时可使用 -1。");
            if (Timing && !(Seconds >= 0)) throw new InvalidOperationException("等待秒数不能为负。");
            var values = new Dictionary<string, object>();
            if (Media)
            {
                if (!Panels.Contains(Panel, StringComparer.OrdinalIgnoreCase)) throw new InvalidOperationException("请选择有效面板。");
                values["panel"] = Panel;
                if (SetMedia)
                {
                    if (Graphic is not Texture2D && Graphic is not VideoClip)
                        throw new InvalidOperationException("请选择背景贴图或视频。");
                    string key = AssetKey(Graphic, Video ? FilePaths.resources_backgroundVideos : FilePaths.resources_backgroundImages);
                    if (catalog.MediaPath(key) != AssetDatabase.GetAssetPath(Graphic))
                        throw new InvalidOperationException("资源键冲突，请重新选择。");
                    values["media"] = key;
                    if (Video) values["audio"] = VideoAudio;
                }
                if (Transition && Mask) values["blend"] = AssetKey(Mask, FilePaths.resources_blendTextures);
                else if (Transition && !string.IsNullOrEmpty(original?.Blend))
                    throw new InvalidOperationException("原文包含遮罩，请选择替换资源或在原文中明确移除。");
            }
            if (Create)
            {
                if (string.IsNullOrWhiteSpace(Character) || (!characters.Contains(Character) && Character != original?.Key))
                    throw new InvalidOperationException("请选择尚未创建的角色定义。");
                values["actor"] = Character;
            }
            if (Toggle) values["enabled"] = Enabled;
            if (HasLayer) values["layer"] = Layer;
            if (Placement)
            {
                values["x"] = Position.x;
                values["y"] = Position.y;
            }
            if (Smoothing) values["smooth"] = Smooth;
            if (Order) values["priority"] = Priority;
            if (Scaling) values["scale"] = Scale;
            if (SpriteAction)
            {
                if (Layer >= Current.Layers.Count || !BoundAsset) throw new InvalidOperationException("请核对角色立绘和可用图层。");
                if (originalSprites != null && original.Receiver == Actor && original.Key != SpriteKey &&
                    (importRevision != WorkbenchImports.Revision || !originalSprites.TryGetValue(SpriteKey, out var chosen) ||
                    !chosen || chosen != BoundAsset || string.IsNullOrEmpty(original.Key) ||
                    !originalSprites.TryGetValue(original.Key, out var from) || !from ||
                    !Current.Config.sprites.TryGetValue(original.Key, out var current) || current != from))
                    throw new InvalidOperationException("输入期间资源或角色绑定已变化，请刷新后重新选择立绘。");
                values["sprite"] = SpriteKey;
            }
            if (Dark)
            {
                if (Current.Layers.Count < 2 || !BoundAsset) throw new InvalidOperationException("角色缺少暗化材质或所需的两个图层。");
                values["material"] = MaterialKey;
                values["intensity"] = Intensity;
            }
            if (Timing) values["time"] = Seconds;
            if (Chapter)
            {
                string key = AssetKey(Target, FilePaths.resources_dialogueFiles);
                if (key.EndsWith("_eng", StringComparison.Ordinal) || catalog.LoadTarget(source, key) == null)
                    throw new InvalidOperationException("请选择基础剧本，并确认当前语言存在对应资源。");
                values["file"] = key;
                values["enqueue"] = Enqueue;
            }
            if (Audio)
            {
                if (!float.IsFinite(Volume) || Volume is < 0 or > 1 ||
                    HasStartVolume && (!float.IsFinite(StartVolume) || StartVolume is < 0 or > 1))
                    throw new InvalidOperationException("音量范围为 0–1。");
                if (!float.IsFinite(Pitch) || Pitch is < -3 or > 3)
                    throw new InvalidOperationException("音高倍率范围为 -3 到 3。");
                string field = Has("song") ? "song" : Has("ambience") ? "ambience" : "key";
                values[field] = AssetKey(Clip, WorkbenchCatalog.AudioRoot(Action));
                values["volume"] = Volume;
                values["pitch"] = Pitch;
                values["loop"] = Loop;
                if (HasStartVolume) values["startVolume"] = StartVolume;
            }
            if (StopSample)
            {
                _ = AssetKey(Clip, WorkbenchCatalog.AudioRoot(Action));
                string key = Read<string>("key");
                values["key"] = WorkbenchAudioTarget.SameName(key, Clip.name) ? key : Clip.name;
            }
            if (Has("channel")) values["channel"] = Channel;
            if (Has("track")) values["track"] = StopByKey ? (object)TrackKey : Channel;
            bool supplySpeed = HasSpeed && (!SpriteAction || !Editing || SpeedForcesFade ||
                !Equals(original.Get<float>("speed"), Speed));
            if (supplySpeed) values["speed"] = Speed;
            if (CanFade && !(SpriteAction && supplySpeed)) values["immediate"] = Immediate;
            return WorkbenchCommandEdit.Write(catalog.Commands, source, line, Definition, Actor, Blocking, values, original);
        }
    }
}
