using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

public class GraphicLayer
{
    public int layerDepth = 0;

    public const string LAYER_OBJECT_NAME_FORMAT = "Layer: {0}";

    public Transform panel;

    public GraphicObject currentGraphic = null;
    private List<GraphicObject> oldGraphics = new List<GraphicObject>();

    public Coroutine SetTexture(string filePath, float transitionSpeed = 1f, Texture blendingTexture = null, bool immediate = false)
    {
        Texture tex = Resources.Load<Texture>(filePath);

        if(tex == null)
        {
            Debug.LogError($"Could not load graphic texture form path '{filePath}'");
            return null;
        }

        return SetTexture(tex, transitionSpeed, blendingTexture, filePath);
    }

    public Coroutine SetTexture(Texture tex, float transitionSpeed = 1f, Texture blendingTexture = null, string filePath="", bool immediate = false)
    {
        return CreateGraphic(tex, transitionSpeed, filePath, blendingTexture: blendingTexture,immediate:immediate);
    }

    public Coroutine SetVideo(VideoClip video, float transitionSpeed = 1f,bool useAudio = true, Texture blendingTexture = null, string filePath = "", bool immediate = false)
    {
        return CreateGraphic(video, transitionSpeed, filePath, useAudio, blendingTexture: blendingTexture, immediate);
    }

    public Coroutine SetVideo(string filePath, float transitionSpeed = 1f,bool useAudio = true,Texture blendingTexture = null, bool immediate = false)
    {
        VideoClip clip = Resources.Load<VideoClip>(filePath);

        if (clip == null)
        {
            Debug.LogError($"Could not load graphic video form path '{filePath}'");
            return null;
        }

        return  SetVideo(clip, transitionSpeed, useAudio,blendingTexture, filePath);
    }

    private Coroutine CreateGraphic<T>(T graphicData,float transitionSpeed, string filePath, bool useAudioForVideo = false, Texture blendingTexture = null, bool immediate = false)
    {
        GraphicObject newGraphic = null;

        if (graphicData is Texture)
            newGraphic = new GraphicObject(this, filePath, graphicData as Texture, immediate);
        else if (graphicData is VideoClip)
            newGraphic = new GraphicObject(this, filePath, graphicData as VideoClip,useAudioForVideo,immediate);

        if(currentGraphic != null && !oldGraphics.Contains(currentGraphic))
        {
            oldGraphics.Add(currentGraphic);
        }

        currentGraphic = newGraphic;

        if (!immediate)
        {
            return currentGraphic.FadeIn(transitionSpeed, blendingTexture);
        }

        DestoryOldGraphics();
        return null;
    }

    public void DestoryOldGraphics()
    {
        foreach (var g in oldGraphics)
            Object.Destroy(g.renderer.gameObject);

        oldGraphics.Clear();
    }

    public void Clear(float transitionSpeed = 1, Texture blendTexture = null, bool immediate = false)
    {
        if(currentGraphic != null)
        {
            if (!immediate)
            {
                currentGraphic.FadeOut(transitionSpeed, blendTexture);
            }
            else
            {
                currentGraphic.Destory();
            }
        }
            

        foreach (var g in oldGraphics)
        {
            if (!immediate)
            {
                g.FadeOut(transitionSpeed, blendTexture);
            }
            else
            {
                g.Destory();
            }
        }
            
    }
}
