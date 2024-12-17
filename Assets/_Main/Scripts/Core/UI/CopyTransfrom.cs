using UnityEngine;

public class CopyRectTransform : MonoBehaviour
{
    // 目标UI对象的 RectTransform
    public RectTransform target;

    private RectTransform rectTransform;

    void Start()
    {
        // 获取当前对象的 RectTransform
        rectTransform = GetComponent<RectTransform>();

        if (target != null && rectTransform != null)
        {
            CopyProperties();
        }
        else
        {
            Debug.LogWarning("未找到 RectTransform 或目标对象未设置！");
        }
    }

    void CopyProperties()
    {
        
        // 复制锚点
        rectTransform.anchorMin = target.anchorMin;
        rectTransform.anchorMax = target.anchorMax;

        // 复制偏移量和大小
        rectTransform.anchoredPosition = new Vector2(target.anchoredPosition.x,target.anchoredPosition.y-363);
        rectTransform.sizeDelta = new Vector2(target.sizeDelta.x,target.sizeDelta.y);

        // 复制旋转和缩放
        rectTransform.rotation = target.rotation;
        rectTransform.localScale = target.localScale;

        // 复制 Pivot 点
        rectTransform.pivot = target.pivot;
    }

    void Update()
    {
        
         CopyProperties();
    }
}


