using UnityEngine;
using UnityEngine.EventSystems;
using System.Collections.Generic;

public class RaycastPriorityManager : MonoBehaviour
{
    public GameObject highPriorityObject; // 例如 name text 的对象

    void Update()
    {
        if (Input.GetMouseButtonDown(0)) // 检测鼠标点击
        {
            PointerEventData pointerEventData = new PointerEventData(EventSystem.current)
            {
                position = Input.mousePosition
            };

            // 存储所有 Raycast 结果
            List<RaycastResult> results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointerEventData, results);

            // 手动调整优先级：高优先级对象优先处理
            results.Sort((a, b) =>
            {
                if (a.gameObject == highPriorityObject) return -1; // 高优先级排前
                if (b.gameObject == highPriorityObject) return 1;
                return 0;
            });

            // 处理排序后的 Raycast 结果
            foreach (var result in results)
            {
                Debug.Log("Raycast hit: " + result.gameObject.name);
            }
        }
    }
}
