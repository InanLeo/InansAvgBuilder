using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using DG.Tweening;

public class FullNameTage : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{

    [SerializeField] private TMP_Text tmpText; // 引用 TextMeshPro 组件

    private bool didChange = false;

    // 名字和全名的映射表
    private Dictionary<string, string> nameMapping = new Dictionary<string, string>
    {
        { "Honda", "Honda Yuuichiro" },
        { "Oda", "Oda Takafumi" },
        { "Sugawa", "Sugawa Touko" }
    };

    private string originalName = ""; // 保存悬停前的名字
    [SerializeField] private CanvasGroup canvas;

    void Start()
    {
        if (tmpText == null)
        {
            tmpText = GetComponent<TMP_Text>();
            if (tmpText == null)
            {
                Debug.LogError("TMP_Text 组件未找到，请确保对象挂载了 TMP_Text 组件！");
                return;
            }
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (tmpText != null)
        {
            originalName = tmpText.text; // 保存原始名字
            if (nameMapping.TryGetValue(originalName, out string fullName))
            {
                tmpText.text = fullName; // 显示全名
                canvas.alpha = 0;
                canvas.DOFade(1, 2).SetEase(Ease.InOutQuad).SetLink(canvas.gameObject);
                
                didChange = true;
            }
            else
            {
                Debug.LogWarning($"未找到名字 {originalName} 对应的全名");
            }
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (tmpText != null && didChange && nameMapping.TryGetValue(originalName, out string expanded) &&
            tmpText.text == expanded)
        {
            tmpText.text = originalName; // 恢复原始名字

            if (didChange == true)
            {
                canvas.alpha = 0;
                canvas.DOFade(1, 2).SetEase(Ease.InOutQuad).SetLink(canvas.gameObject);
            }
           
        }
    }
}