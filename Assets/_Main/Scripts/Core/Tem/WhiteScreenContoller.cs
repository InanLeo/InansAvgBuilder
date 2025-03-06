using UnityEngine;
using System.Collections;

using DG.Tweening;
using DIALOGUE; // Make sure DoTween is installed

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

    // External method to trigger fade-in and fade-out effects
    public void TriggerFade()
    {
        StartCoroutine(FadeSequence());
    }

    // Coroutine to handle fade-in, pause, and fade-out
    private IEnumerator FadeSequence()
    {
        FadeIn();
        // Wait for 3 seconds using real-time (not affected by time scale)
        if (AutoReader.instance.isOn)
        {
            StopCoroutine(AutoReader.instance.co_running);
        }
        yield return new WaitForSecondsRealtime(3f);

        FadeOut();
    }

    // External method to manually trigger fade-in
    public void FadeIn()
    {
        // Block raycasts during the fade-in process
        canvasGroup.blocksRaycasts = true;

        // DoTween fade in effect
        canvasGroup.DOFade(1f, fadeInDuration);
    }

    // External method to manually trigger fade-out
    public void FadeOut()
    {
        // Unblock raycasts when fading out
        canvasGroup.blocksRaycasts = false;

        // DoTween fade out effect
        canvasGroup.DOFade(0f, fadeOutDuration);
    }
}