using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Video;


namespace History
{

    [System.Serializable]
    public class GraphicData
    {
        public string panelName;
        public List<LayerData> layers;

        [System.Serializable]

        public class LayerData
        {
            public int depth = 0;
            public string graphicName;
            public string graphicPath;
            public bool isVideo;
            public bool useAudio;

            public LayerData(GraphicLayer layer)
            {
                depth = layer.layerDepth;

                if (layer.currentGraphic == null)
                {
                    return;
                }

                var graphic = layer.currentGraphic;

                graphicName = graphic.graphicName;
                graphicPath = graphic.graphicPath;
                isVideo = graphic.isVideo;
                useAudio = graphic.useAudio;
            }
        }

        public static List<GraphicData> Capture()
        {
            List<GraphicData> graphicPanels = new List<GraphicData>();

            foreach (var panel in GraphicPanelManager.instance.allPanels)
            {
                if (panel.isClear)
                    continue;

                GraphicData data = new GraphicData();
                data.panelName = panel.panelName;
                data.layers = new List<LayerData>();

                foreach (var layer in panel.layers)
                {
                    LayerData entry = new LayerData(layer);
                    data.layers.Add(entry);
                }

                graphicPanels.Add(data);
            }

            return graphicPanels;
        }
        public static void Apply(List<GraphicData> data)
        {
            List<string> cache = new List<string>();

            foreach (var panelData in data)
            {
                var panel = GraphicPanelManager.instance.GetPanel(panelData.panelName);

                foreach (var LayerData in panelData.layers)
                {
                    var layer = panel.GetLayer(LayerData.depth, createIfDoesNotExist: true);
                    // Capture retains every allocated depth on a nonempty panel. An empty depth
                    // has neither a name nor a path and must never reach the asset dictionary.
                    if (string.IsNullOrEmpty(LayerData.graphicPath))
                    {
                        if (string.IsNullOrEmpty(LayerData.graphicName) && !LayerData.isVideo && !LayerData.useAudio)
                            layer.Clear(immediate: true);
                        else
                            Debug.LogWarning($"History state: missing path for '{LayerData.graphicName}' on {panel.panelName} layer {LayerData.depth}");
                    }
                    else if (layer.currentGraphic == null || layer.currentGraphic.graphicName != LayerData.graphicName ||
                        layer.currentGraphic.isVideo != LayerData.isVideo ||
                        (LayerData.isVideo && layer.currentGraphic.graphicPath != LayerData.graphicPath))
                    {
                        if (!LayerData.isVideo)
                        {
                            Texture tex = HistoryCache.LoadImage(LayerData.graphicPath);
                            if (tex != null)
                            {
                                layer.SetTexture(tex, filePath: LayerData.graphicPath, immediate: true);
#if UNITY_EDITOR
                                if (VISUALNOVEL.VNManager.Session?.Route != null)
                                    VISUALNOVEL.OpeningResume.Bind(layer.currentGraphic, tex);
#endif
                            }
                            else
                            {
                                Debug.LogWarning($"History state: could not load image from path '{LayerData.graphicPath}'");
                            }
                        }
                        else
                        {
                            VideoClip clip = HistoryCache.LoadVideo(LayerData.graphicPath);
                            if (clip != null)
                            {
                                layer.SetVideo(clip, useAudio: LayerData.useAudio, filePath: LayerData.graphicPath, immediate: true);
                            }
                            else
                            {
                                Debug.LogWarning($"History state: could not load video from path '{LayerData.graphicPath}'");
                            }
                        }
                    }
                    else if (LayerData.isVideo)
                    {
                        layer.currentGraphic.SetVideoAudio(LayerData.useAudio);
                    }

                    cache.Add(panel.panelName);
                }
            }

            foreach (var panel in GraphicPanelManager.instance.allPanels)
            {
                if (!cache.Contains(panel.panelName))
                    panel.Clear(immediate: true);
            }
        }
    }

    
}