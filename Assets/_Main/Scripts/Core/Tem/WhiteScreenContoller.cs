using UnityEngine;
using System.Collections;

using DG.Tweening;
using DIALOGUE;

public class WhiteScreenController : MonoBehaviour
{
    public CanvasGroup canvasGroup; // Reference to the CanvasGroup component
    public float fadeInDuration = 0.1f; // Duration for fade in
    public float fadeOutDuration = 0.1f; // Duration for fade out
    public float blockRaycastTime = 5f; // Time to block raycasts

    // Singleton instance
    public static WhiteScreenController Instance;

    void Awake()
    {
        // Ensure only one instance exists
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }

        // Make sure canvasGroup is assigned
        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }
    }

    public static bool Blocking => Instance && Instance.active;
    private bool active;
    private Coroutine sequence;
    private Tween transition;

    // External method to trigger fade-in and fade-out effects
    public void TriggerFade()
    {
        if (!isActiveAndEnabled || !canvasGroup) return;
        if (sequence != null) StopCoroutine(sequence);
        sequence = StartCoroutine(FadeSequence());
    }

    private IEnumerator FadeSequence()
    {
        FadeIn();
        // Preserve the existing three real seconds, including fade-in.
        yield return new WaitForSecondsRealtime(3f);
        sequence = null;
        FadeOut();
    }

    public void FadeIn()
    {
        active = true;
        canvasGroup.blocksRaycasts = true;
        transition?.Kill();
        transition = canvasGroup.DOFade(1f, fadeInDuration).SetUpdate(true).SetLink(gameObject);
    }

    public void FadeOut()
    {
        transition?.Kill();
        transition = canvasGroup.DOFade(0f, fadeOutDuration).SetUpdate(true).SetLink(gameObject)
            .OnComplete(Release);
    }

    private void Release()
    {
        if (canvasGroup) canvasGroup.blocksRaycasts = false;
        if (active && DialogueSystem.instance) DialogueSystem.instance.Inputs.WaitForRelease();
        active = false;
    }

    internal void CancelForLoad()
    {
        if (sequence != null) StopCoroutine(sequence);
        sequence = null;
        transition?.Kill();
        transition = null;
        if (active && canvasGroup) canvasGroup.alpha = 0;
        Release();
    }

    private void OnDisable() => CancelForLoad();

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
