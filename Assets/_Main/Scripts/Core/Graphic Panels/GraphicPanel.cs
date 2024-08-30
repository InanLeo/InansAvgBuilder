using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;

[System.Serializable]

public class GraphicPanel
{
    public string panelName; // Name of the panel 面板名称

    public GameObject rootPanel; // Root GameObject for this panel 面板的根GameObject

    public List<GraphicLayer> layers { get; private set; } = new List<GraphicLayer>(); // List to hold graphic layers 存储图形层的列表

    public bool isClear => layers == null || layers.Count == 0 || layers.All(layer => layer.currentGraphic == null);

    // Get the specified layer by depth, with an option to create if it doesn't exist
    // 通过层深获取指定的层，如果不存在则可以选择创建
    public GraphicLayer GetLayer(int layerDepth, bool createIfDoesNotExist = false)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            if (layers[i].layerDepth == layerDepth) // Check if the layer exists by its depth 检查层深是否存在
            {
                return layers[i]; // Return the existing layer 返回已存在的层
            }
        }

        if (createIfDoesNotExist) // Create the layer if it doesn't exist 如果不存在则创建
        {
            return CreateLayer(layerDepth);
        }

        return null; // Return null if not found and not created 如果未找到且未创建，则返回null
    }

    // Create a new graphic layer with the specified depth
    // 创建一个具有指定层深的新图形层
    private GraphicLayer CreateLayer(int layerDepth)
    {
        GraphicLayer layer = new GraphicLayer(); // Create a new GraphicLayer object 创建一个新的GraphicLayer对象
        GameObject panel = new GameObject(string.Format(GraphicLayer.LAYER_OBJECT_NAME_FORMAT, layerDepth)); // Create a new GameObject for the layer 为该层创建一个新的GameObject
        RectTransform rect = panel.AddComponent<RectTransform>(); // Add a RectTransform component 添加RectTransform组件
        panel.AddComponent<CanvasGroup>(); // Add a CanvasGroup component 添加CanvasGroup组件
        panel.transform.SetParent(rootPanel.transform, false); // Set the parent of the panel to the root panel 将面板的父对象设置为根面板

        // Set the RectTransform to fill the parent panel
        // 设置RectTransform以填充父面板
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.one;

        layer.panel = panel.transform; // Assign the transform to the layer 将Transform分配给层
        layer.layerDepth = layerDepth; // Set the layer depth 设置层深

        int index = layers.FindIndex(l => l.layerDepth > layerDepth); // Find the correct index to insert the layer 找到插入该层的正确索引
        if (index == -1)
        {
            layers.Add(layer); // Add to the end if no greater depth is found 如果未找到更大的层深，则添加到末尾
        }
        else
        {
            layers.Insert(index, layer); // Insert at the correct index 按正确索引插入
        }

        // Set the sibling index for all layers based on their depth
        // 根据层深设置所有层的兄弟索引
        for (int i = 0; i < layers.Count; i++)
        {
            layers[i].panel.SetSiblingIndex(layers[i].layerDepth);
        }
        return layer; // Return the created layer 返回创建的层
    }

    // Clear all layers with optional transition and blend texture
    // 使用可选的过渡和混合纹理清除所有层
    public void Clear(float transitionSpeed = 1, Texture blendTexture = null, bool immediate = false)
    {
        foreach (var layer in layers)
        {
            layer.Clear(transitionSpeed, blendTexture, immediate); // Clear each layer with the specified settings 根据指定的设置清除每一层
        }
    }
}
