using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using DIALOGUE;

public class RawImageController : MonoBehaviour
{
    public RawImage Character;
    public RawImage narrator;

    private bool isCharacterVisible;
    private bool isnarratorVisible;

    public float fadeDuration = 0.5f; // 淡入淡出的持续时间

    void Start()
    {
        // 初始化时设置 RawImage 的透明度
        SetAlpha(Character, isCharacterVisible ? 1f : 0f);
        SetAlpha(narrator, isnarratorVisible ? 1f : 0f);
    }

    void Update()
    {
        isCharacterVisible = DialogueSystem.instance.ischaracter;
        isnarratorVisible = DialogueSystem.instance.isnarrator;
        // 根据 bool 值控制 Character
        if (isCharacterVisible && Character.color.a < 1f)
        {
            FadeIn(Character);
        }
        else if (!isCharacterVisible && Character.color.a > 0f)
        {
            FadeOut(Character);
        }

        // 根据 bool 值控制 narrator
        if (isnarratorVisible && narrator.color.a < 1f)
        {
            FadeIn(narrator);
        }
        else if (!isnarratorVisible && narrator.color.a > 0f)
        {
            FadeOut(narrator);
        }
    }

    /// <summary>
    /// 设置 RawImage 的透明度
    /// </summary>
    void SetAlpha(RawImage image, float alpha)
    {
        Color color = image.color;
        color.a = alpha;
        image.color = color;
    }

    /// <summary>
    /// 渐显 RawImage
    /// </summary>
    void FadeIn(RawImage image)
    {
        var fade = image.DOFade(1f, fadeDuration);
#if UNITY_EDITOR
        if (VISUALNOVEL.VNManager.PresentationSession.Trial?.StageTrial == true) fade.SetLink(image.gameObject);
#endif
    }

    /// <summary>
    /// 渐隐 RawImage
    /// </summary>
    void FadeOut(RawImage image)
    {
        var fade = image.DOFade(0f, fadeDuration);
#if UNITY_EDITOR
        if (VISUALNOVEL.VNManager.PresentationSession.Trial?.StageTrial == true) fade.SetLink(image.gameObject);
#endif
    }
}

