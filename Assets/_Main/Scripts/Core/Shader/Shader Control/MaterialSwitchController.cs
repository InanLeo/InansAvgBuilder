using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class MaterialSwitchController : MonoBehaviour
{
    // 定义不同的 Renderer Feature
    public Renderer2DData Renderer2DData;

    [SerializeField] private FullScreenPassRendererFeature CRT;
    [SerializeField] private FullScreenPassRendererFeature XXX;

    private FullScreenPassRendererFeature activeFeature;

    void Start()
    {
        // 初始化时禁用所有特效
        CRT.SetActive(false);
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.O))
        {
            CRT.SetActive(!CRT.isActive);
        }
    }

    // 方法：启用指定的 Renderer Feature，禁用其他
    public void SetFeatureActive(FullScreenPassRendererFeature feature)
    {
        if (feature == activeFeature) return;

        // 禁用当前活动的 Feature
        if (activeFeature != null)
        {
            activeFeature.SetActive(false);
        }

        // 启用新 Feature
        if (feature != null)
        {
            feature.SetActive(true);
        }

        activeFeature = feature;
    }

    // 示例：启用 CRT 材质
    public void EnableCRTMaterial()
    {
        
    }

    // 示例：启用模糊材质
    public void EnableBlurMaterial()
    {
        
    }

    // 示例：禁用所有材质
    public void DisableAllMaterials()
    {
        SetFeatureActive(null);
    }

}

