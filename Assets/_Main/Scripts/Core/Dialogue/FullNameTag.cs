using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class NameHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private TMP_Text tmpText; // Reference to the TextMeshPro component

    // 数据库：存储名字和全名的对应关系
    private Dictionary<string, string> nameMapping = new Dictionary<string, string>
    {
        { "Honda", "Honda Yuuichiro" },
        { "Oda", "Oda Takafumi" },
        { "Sugawa", "Sugawa Touko" }
    };

    

    private string currentFirstName = ""; // 当前显示的名字
    private string currentLastName = "";     // 默认没有显示姓氏

    void Start()
    {
        tmpText = GetComponent<TMP_Text>();
        if (tmpText != null)
        {
            // 初始化时显示名字
            tmpText.text = currentFirstName;
        }
    }
    

    // 鼠标悬停时显示全名
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (tmpText != null && nameMapping.ContainsKey(currentFirstName))
        {
            tmpText.text = nameMapping[currentFirstName]; // 显示全名
        }
    }

    // 鼠标离开后恢复名字
    public void OnPointerExit(PointerEventData eventData)
    {
        if (tmpText != null)
        {
            tmpText.text = currentFirstName; // 恢复显示名字
        }
    }

    // 方法：设置当前名字（在其他脚本中可以动态调用）
    public void SetName(string firstName, string lastName = "")
    {
        currentFirstName = firstName;
        currentLastName = lastName;

        // 更新映射表（如果需要）
        if (!string.IsNullOrEmpty(lastName))
        {
            nameMapping[firstName] = $"{firstName} {lastName}";
        }

        // 更新UI显示
        if (tmpText != null)
        {
            tmpText.text = currentFirstName;
        }
    }
}
