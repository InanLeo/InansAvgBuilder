using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;
using COMMANDS;
using static VariableStore;

public class DarkenFaceController : MonoBehaviour
{
    public Material faceMaterial; // 角色的材质
    public float intensity = 0.0f; // 当前变黑程度 (0-1)
    private Coroutine fadeCoroutine; // 存储渐变 Coroutine

    public static DarkenFaceController instance { get; private set; }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;

        }
        else
        {
            DestroyImmediate(gameObject);
        }

    }

    private void Start()
    {
        if (faceMaterial == null)
        {
            Renderer renderer = GetComponent<Renderer>();
            if (renderer != null)
            {
                faceMaterial = renderer.material; // 自动获取材质
            }
            else
            {
                Debug.LogError("请手动指定角色的 Material！");
            }
        }
    }

    private void Update()
    {
        FadeToIntensity(0.90f, 1);
    }

    // **渐变到目标 Intensity**
    public void FadeToIntensity(float targetIntensity, float fadeSpeed)
    {
        // 如果已经有渐变过程，先停止
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
        }

        // 启动新的渐变 Coroutine
        fadeCoroutine = StartCoroutine(FadeCoroutine(targetIntensity, fadeSpeed));
    }

    // **Coroutine 让 Intensity 平滑变化**
    private IEnumerator FadeCoroutine(float target, float speed)
    {
        while (Mathf.Abs(intensity - target) > 0.01f) // 避免无限循环
        {
            intensity = Mathf.MoveTowards(intensity, target, speed * Time.deltaTime);
            UpdateIntensity();
            yield return null; // 等待下一帧
        }

        // 确保最终值完全等于目标值
        intensity = target;
        UpdateIntensity();
    }

    // **更新 Shader 中的 _Intensity 参数**
    private void UpdateIntensity()
    {
        if (faceMaterial != null)
        {
            #if UNITY_EDITOR
            if (FilePaths.DirectorRoot != null && UnityEditor.EditorUtility.IsPersistent(faceMaterial)) return;
            #endif
            faceMaterial.SetFloat("_Intensity", intensity);
        }
    }

    // **手动设置 Intensity（瞬间变化）**
    public void SetIntensity(float value)
    {
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine); // 停止渐变
        }
        intensity = Mathf.Clamp01(value);
        UpdateIntensity();
    }
}
