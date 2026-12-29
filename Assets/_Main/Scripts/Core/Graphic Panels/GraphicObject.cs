using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public class GraphicObject
{
    private const string NAME_FORMAT = "Graphic - [{0}]"; // 图形对象的命名格式
    private const string DEFAULT_UI_MATERIAL = "Default UI Material";
    private const string MATERIAL_PATH = "Materials/layerTransitionMaterial"; // 材质路径
    private const string MATERIAL_FIELD_COLOR = "_Color"; // 材质的颜色字段
    private const string MATERIAL_FIELD_MAINTEX = "_MainTex"; // 材质的主纹理字段
    private const string MATERIAL_FIELD_BLENDTEX = "_BlendTex"; // 材质的混合纹理字段
    private const string MATERIAL_FIELD_BLEND = "_Blend"; // 材质的混合值字段
    private const string MATERIAL_FIELD_ALPHA = "_Alpha"; // 材质的透明度字段

    public RawImage renderer; // 渲染器组件

    private GraphicLayer layer; // 图形层引用

    public bool isVideo { get { return video != null; } } // 判断是否为视频
    public bool useAudio => (audio != null ? !audio.mute : false);
    public VideoPlayer video = null; // 视频播放器组件
    public AudioSource audio = null; // 音频源组件

    public string graphicPath = ""; // 图形路径
    public string graphicName { get; private set; } // 图形名称

    // The independent stage presenter owns its own surfaces. Only GraphicLayer opts in here.
    private RenderTexture ownedVideo;
    private Material ownedVideoMaterial;
    private bool retired;
    internal bool CanFinishFadeIn => !retired && renderer != null && co_fadingOut == null &&
        ReferenceEquals(layer.currentGraphic, this);

    private Coroutine co_fadingIn = null; // 淡入协程
    private Coroutine co_fadingOut = null; // 淡出协程

    // 构造函数：创建一个基于纹理的图形对象
    public GraphicObject(GraphicLayer layer, string graphicPath, Texture tex, bool immediate)
    {
        this.graphicPath = graphicPath;
        this.layer = layer;

        GameObject ob = new GameObject(); // 创建新的游戏对象
        ob.transform.SetParent(layer.panel); // 将其设置为图形层的子对象
        renderer = ob.AddComponent<RawImage>(); // 添加RawImage组件用于渲染纹理

        graphicName = tex.name;

        InitGraphic(immediate); // 初始化图形对象

        renderer.name = string.Format(NAME_FORMAT, graphicName);
        renderer.material.SetTexture(MATERIAL_FIELD_MAINTEX, tex); // 设置材质的主纹理
    }

    // 构造函数：创建一个基于视频的图形对象
    public GraphicObject(GraphicLayer layer, string graphicPath, VideoClip clip, bool useAudio, bool immediate)
    {
        this.graphicPath = graphicPath;
        this.layer = layer;

        GameObject ob = new GameObject();
        ob.transform.SetParent(layer.panel);
        renderer = ob.AddComponent<RawImage>();

        graphicName = clip.name;
        renderer.name = string.Format(NAME_FORMAT, graphicName);

        InitGraphic(immediate);

        RenderTexture tex = new RenderTexture(Mathf.RoundToInt(clip.width), Mathf.RoundToInt(clip.height), 0);
        renderer.material.SetTexture(MATERIAL_FIELD_MAINTEX, tex);

        video = renderer.AddComponent<VideoPlayer>();
        video.playOnAwake = true;
        video.source = VideoSource.VideoClip;
        video.clip = clip;
        video.renderMode = VideoRenderMode.RenderTexture;
        video.targetTexture = tex;
        video.isLooping = true;

        video.audioOutputMode = VideoAudioOutputMode.AudioSource;
        audio = video.AddComponent<AudioSource>();

        audio.playOnAwake = false;
        audio.volume = immediate ? 1 : 0;
        SetVideoAudio(useAudio);
        video.SetTargetAudioSource(0, audio);

        video.frame = 0;
        video.Prepare(); // 准备视频播放
        video.Play();

        video.enabled = false; // 重启视频以确保显示正常
        video.enabled = true;
    }

    internal void SetVideoAudio(bool enabled)
    {
        if (!audio) return;
        audio.outputAudioMixerGroup = AudioManager.instance ? AudioManager.instance.masterMixer : null;
        // Never let an unbound source bypass the master volume.
        audio.mute = !enabled || !audio.outputAudioMixerGroup;
    }

    // 初始化图形对象的通用方法
    private void InitGraphic(bool immediate)
    {
        renderer.transform.localPosition = Vector3.zero;
        renderer.transform.localScale = Vector3.one;

        RectTransform rect = renderer.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.one;

        renderer.material = GetTransitionMaterial(); // 获取过渡材质

        float StartingOpacity = immediate ? 1.0f : 0.0f;
        renderer.material.SetFloat(MATERIAL_FIELD_BLEND, StartingOpacity);
        renderer.material.SetFloat(MATERIAL_FIELD_ALPHA, StartingOpacity);
    }

    // 获取用于过渡的材质
    private Material GetTransitionMaterial()
    {
        Material mat = Resources.Load<Material>(MATERIAL_PATH);
        if (mat != null)
        {
            return new Material(mat);
        }
        return null;
    }

    // 获取GraphicPanelManager实例
    GraphicPanelManager panelManager => GraphicPanelManager.instance;

    // 执行淡入效果
    public Coroutine FadeIn(float speed = 1f, Texture blend = null)
    {
        if (co_fadingOut != null)
        {
            panelManager.StopCoroutine(co_fadingOut); // 停止淡出协程
            co_fadingOut = null;
        }

        if (co_fadingIn != null)
        {
            return co_fadingIn;
        }

        co_fadingIn = panelManager.StartCoroutine(Fading(1f, speed, blend));
        return co_fadingIn;
    }

    // 执行淡出效果
    public Coroutine FadeOut(float speed = 1f, Texture blend = null)
    {
        if (co_fadingIn != null)
        {
            panelManager.StopCoroutine(co_fadingIn); // 停止淡入协程
            co_fadingIn = null;
        }

        if (co_fadingOut != null)
        {
            return co_fadingOut;
        }

        co_fadingOut = panelManager.StartCoroutine(Fading(0f, speed, blend));
        return co_fadingOut;
    }

    // 实现淡入淡出的协程
    private IEnumerator Fading(float target, float speed, Texture blend)
    {
        bool isBlending = blend != null;
        bool fadingIn = target > 0;

        if(renderer.material.name == DEFAULT_UI_MATERIAL)
        {
            Texture tex = renderer.material.GetTexture(MATERIAL_FIELD_MAINTEX);
            renderer.material = GetTransitionMaterial();
            renderer.material.SetTexture(MATERIAL_FIELD_MAINTEX, tex);
        }
        renderer.material.SetTexture(MATERIAL_FIELD_BLENDTEX, blend);
        renderer.material.SetFloat(MATERIAL_FIELD_ALPHA, isBlending ? 1 : fadingIn ? 0 : 1);
        renderer.material.SetFloat(MATERIAL_FIELD_BLEND, isBlending ? fadingIn ? 0 : 1 : 1);

        string opacityParam = isBlending ? MATERIAL_FIELD_BLEND : MATERIAL_FIELD_ALPHA;

        while (renderer.material.GetFloat(opacityParam) != target)
        {
            float opacity = Mathf.MoveTowards(renderer.material.GetFloat(opacityParam), target, speed * Time.deltaTime * 3); // 根据速度调整透明度
            renderer.material.SetFloat(opacityParam, opacity);

            if (isVideo)
            {
                audio.volume = opacity;
            }
            yield return null;
        }

        co_fadingIn = null;
        co_fadingOut = null;

        if (target == 0)
        {
            Destory(); // 如果淡出结束，销毁对象
        }
        else
        {
            // An outgoing image cannot retire the replacement's other graphics.
            if (ReferenceEquals(layer.currentGraphic, this)) DestoryBackGroundGraphicOnLayer();
            renderer.texture = renderer.material.GetTexture(MATERIAL_FIELD_MAINTEX);
            renderer.material = null;
        }
    }

    // 销毁图形对象
    public void Destory()
    {
        if (retired) return;
        retired = true;
        // The manager runs the fade independently of both the command and the RawImage.
        // Stop the exact source before Unity defers destruction to the end of the frame.
        if (panelManager != null)
        {
            if (co_fadingIn != null) panelManager.StopCoroutine(co_fadingIn);
            if (co_fadingOut != null) panelManager.StopCoroutine(co_fadingOut);
        }
        co_fadingIn = co_fadingOut = null;
        if (ReferenceEquals(layer.currentGraphic, this))
        {
            layer.currentGraphic = null;
        }

        if (layer.oldGraphics.Contains(this))
        {
            layer.oldGraphics.Remove(this);
        }

        ReleaseVideoSurface();
        if (renderer != null) Object.Destroy(renderer.gameObject);
    }

    internal void TrackVideoSurface()
    {
        ownedVideo = video.targetTexture;
        ownedVideoMaterial = renderer.material;
    }

    internal void ReleaseVideoSurface()
    {
        var surface = ownedVideo;
        if (surface == null) return;
        ownedVideo = null;
        if (video != null && video.targetTexture == surface)
        {
            if (audio != null) audio.Stop();
            video.Stop();
            video.targetTexture = null;
            video.clip = null;
        }
        if (renderer != null)
        {
            if (renderer.texture == surface) renderer.texture = null;
            if (renderer.material == ownedVideoMaterial) renderer.material = null;
        }
        surface.Release();
        Object.Destroy(surface);
        if (ownedVideoMaterial != null) Object.Destroy(ownedVideoMaterial);
        ownedVideoMaterial = null;
    }

    // 销毁图层上的旧图形对象
    private void DestoryBackGroundGraphicOnLayer()
    {
        layer.DestoryOldGraphics();
    }
}
