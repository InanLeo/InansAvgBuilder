using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

public class GraphicLayer
{
    public int layerDepth = 0; // Layer depth of this graphic layer 图形层的层深

    public const string LAYER_OBJECT_NAME_FORMAT = "Layer: {0}"; // Format for naming the layer object 层对象的命名格式

    public Transform panel; // Transform for this layer's panel 图形层面板的Transform

    public GraphicObject currentGraphic = null; // Currently active graphic object 当前激活的图形对象
    public List<GraphicObject> oldGraphics = new List<GraphicObject>(); // List to hold old graphics 存储旧图形的列表

    // Set a texture to the layer with an optional transition
    // 为图形层设置纹理，可选择过渡效果
    public Coroutine SetTexture(string filePath, float transitionSpeed = 1f, Texture blendingTexture = null, bool immediate = false)
    {
        Texture tex = Resources.Load<Texture>(filePath);

        if (tex == null)
        {
            Debug.LogError($"Could not load graphic texture from path '{filePath}'"); // 如果未能加载纹理，输出错误信息
            return null;
        }

        return SetTexture(tex, transitionSpeed, blendingTexture, filePath,immediate);
    }

    // Set a texture object to the layer
    // 为图形层设置纹理对象
    public Coroutine SetTexture(Texture tex, float transitionSpeed = 1f, Texture blendingTexture = null, string filePath = "", bool immediate = false)
    {
        return CreateGraphic(tex, transitionSpeed, filePath, blendingTexture: blendingTexture, immediate: immediate);
    }

    // Set a video clip to the layer with an optional transition
    // 为图形层设置视频剪辑，可选择过渡效果
    public Coroutine SetVideo(VideoClip video, float transitionSpeed = 1f, bool useAudio = true, Texture blendingTexture = null, string filePath = "", bool immediate = false)
    {
        return CreateGraphic(video, transitionSpeed, filePath, useAudio, blendingTexture: blendingTexture, immediate);
    }

    // Load and set a video clip to the layer by file path
    // 通过文件路径加载并设置视频剪辑到图形层
    public Coroutine SetVideo(string filePath, float transitionSpeed = 1f, bool useAudio = true, Texture blendingTexture = null, bool immediate = false)
    {
        VideoClip clip = Resources.Load<VideoClip>(filePath);

        if (clip == null)
        {
            Debug.LogError($"Could not load graphic video from path '{filePath}'"); // 如果未能加载视频，输出错误信息
            return null;
        }

        return SetVideo(clip, transitionSpeed, useAudio, blendingTexture, filePath);
    }

    // Create a new graphic object (texture or video) for this layer
    // 为图形层创建一个新的图形对象（纹理或视频）
    private Coroutine CreateGraphic<T>(T graphicData, float transitionSpeed, string filePath, bool useAudioForVideo = false, Texture blendingTexture = null, bool immediate = false)
    {
        GraphicObject newGraphic = null;

        if (graphicData is Texture) // 如果图形数据是纹理
            newGraphic = new GraphicObject(this, filePath, graphicData as Texture, immediate);
        else if (graphicData is VideoClip) // 如果图形数据是视频剪辑
            newGraphic = new GraphicObject(this, filePath, graphicData as VideoClip, useAudioForVideo, immediate);

        if (newGraphic != null && newGraphic.isVideo)
            newGraphic.TrackVideoSurface();

        if (currentGraphic != null && !oldGraphics.Contains(currentGraphic)) // 如果当前图形对象不为空且不在旧图形列表中
        {
            oldGraphics.Add(currentGraphic); // 将当前图形添加到旧图形列表
        }

        currentGraphic = newGraphic; // 更新当前图形对象

        if (!immediate) // 如果不是立即生效
        {
            return currentGraphic.FadeIn(transitionSpeed, blendingTexture); // 执行淡入效果
        }

        DestoryOldGraphics(); // 销毁旧的图形对象
        return null;
    }

    // Destroy old graphic objects
    // 销毁旧的图形对象
    public void DestoryOldGraphics()
    {
        // Each image unlinks itself and retires its own fade.
        foreach (var g in oldGraphics.ToArray())
            g.Destory();
    }

    // Clear the current and old graphic objects with an optional transition
    // 使用可选的过渡效果清除当前和旧的图形对象
    public void Clear(float transitionSpeed = 1, Texture blendTexture = null, bool immediate = false)
    {
        if (currentGraphic != null)
        {
            if (!immediate) // 如果不是立即生效
            {
                currentGraphic.FadeOut(transitionSpeed, blendTexture); // 执行淡出效果
            }
            else
            {
                currentGraphic.Destory(); // 立即销毁当前图形对象
            }
        }

        foreach (var g in oldGraphics.ToArray())
        {
            if (!immediate) // 如果不是立即生效
            {
                g.FadeOut(transitionSpeed, blendTexture); // 执行淡出效果
            }
            else
            {
                g.Destory(); // 立即销毁旧图形对象
            }
        }
    }
}
