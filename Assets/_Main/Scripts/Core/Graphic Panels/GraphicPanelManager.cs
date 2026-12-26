using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GraphicPanelManager : MonoBehaviour
{
    // Singleton pattern: Holds the single instance
    // 单例模式：保存唯一的实例
    public static GraphicPanelManager instance { get; private set; }

    // Set all graphic panels in the Unity editor
    // 在Unity编辑器中设置所有的图形面板
    [field:SerializeField] public GraphicPanel[] allPanels { get; private set; }

    // Default transition speed
    // 默认的过渡速度
    public const float DEFAULT_TRANSITION_SPEED = 0;

    // Initialize the singleton in the Awake function
    // 在Awake函数中初始化单例
    private void Awake()
    {
        // If the instance hasn't been created, set it to this object
        // 如果实例还没有被创建，设置为当前对象
        if (instance == null)
        {
            instance = this;
        }
        else
        {
            // If an instance already exists, immediately destroy this object
            // 如果已经有一个实例存在，立刻销毁当前对象
            DestroyImmediate(gameObject);
        }
    }

    private void OnDestroy()
    {
        // Unloading a scene can bypass a layer clear, including while a video fades out.
        if (allPanels == null) return;
        foreach (var panel in allPanels)
        {
            if (panel?.layers == null) continue;
            foreach (var layer in panel.layers)
            {
                layer.currentGraphic?.ReleaseVideoSurface();
                foreach (var outgoing in layer.oldGraphics)
                    outgoing.ReleaseVideoSurface();
            }
        }
    }

    // Get the specified graphic panel by name
    // 通过名字获取指定的图形面板
    public GraphicPanel GetPanel(string name)
    {
        name = name.ToLower();
        foreach (var panel in allPanels)
        {
            // Compare panel names, return the corresponding panel if matched
            // 比较面板的名字，如果匹配则返回对应的面板
            if (panel.panelName.ToLower() == name)
            {
                return panel;
            }
        }

        // Return null if no matching panel is found
        // 如果没有找到匹配的面板，返回null
        return null;
    }
}
