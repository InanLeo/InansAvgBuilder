using System.Collections;
using System.Collections.Generic;
using COMMANDS;
using UnityEngine;
using UnityEngine.Video;
using System;

using static COMMANDS.CommandLayout;

namespace COMMANDS
{
    public class CDM_DatabaseExtension_GraphicPanels : CMD_DatabaseExtension
    {
        private static string[] PARAM_PANEL => new string[] { "-p", "-panel" };
        private static string[] PARAM_LAYER => new string[] { "-l", "-layer" };
        private static string[] PARAM_MEDIA => new string[] { "-m", "-media" };
        private static string[] PARAM_SPEED => new string[] { "-spd", "-speed" };
        private static string[] PARAM_IMMEDIATE => new string[] { "-i", "-immediate" };
        private static string[] PARAM_BLENDTEX => new string[] { "-b", "-blend" };
        private static string[] PARAM_USEVIDEOAUDIO => new string[] { "-aud", "-audio" };


        // private static string HOMEDIRECTORY_SYMBOL = "~/";
        new public static void Extend(CommandDatabase database)
        {
            database.AddCommand("setlayermedia", new Func<string[], IEnumerator>(SetLayerMedia),
                new CommandLayout(StopEffect.ConditionalFinalizer, TargetKind.None, 0, 0,
                    Arg<string>("panel", PARAM_PANEL, null),
                    Arg("layer", PARAM_LAYER, 0, "layer index"),
                    Arg<string>("media", PARAM_MEDIA, null),
                    Arg("immediate", PARAM_IMMEDIATE, false),
                    Arg("speed", PARAM_SPEED, 1f),
                    Arg<string>("blend", PARAM_BLENDTEX, null),
                    Arg("audio", PARAM_USEVIDEOAUDIO, false)));
            database.AddCommand("clearlayermedia", new Func<string[], IEnumerator>(ClearLayerMedia),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg<string>("panel", PARAM_PANEL, null),
                    Arg("layer", PARAM_LAYER, -1, "layer index"),
                    Arg("immediate", PARAM_IMMEDIATE, false),
                    Arg("speed", PARAM_SPEED, 1f),
                    Arg<string>("blend", PARAM_BLENDTEX, null)));
        }
        private static IEnumerator ClearLayerMedia(string[] data)
        {
            string panelName = "";
            int layer = 0;
            float transitionSpeed = 0;
            bool immediate = false;
            string blendTexName = "";

            Texture blendTex = null;

            //now get the parameters
            var parameters = ConvertDataToParameters(data);

            //try to get the panel that this media is applied to
            parameters.TryGetValue(PARAM_PANEL, out panelName);
            GraphicPanel panel = GraphicPanelManager.instance.GetPanel(panelName);

            if (panel == null)
            {
                Debug.LogError($"unable to grap panel '{panelName}' because it is not a valid panel");
                yield break;
            }

            //try to get the layers that this media is applied to

            parameters.TryGetValue(PARAM_LAYER, out layer, defaultValue: -1);

            //try to get if this is an immediate effct or not
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            //try to get the speed of transition
            parameters.TryGetValue(PARAM_SPEED, out transitionSpeed, defaultValue: 1f);

            //try to get the blandTex
            parameters.TryGetValue(PARAM_BLENDTEX, out blendTexName);

            if (!immediate && blendTexName != string.Empty)
            {
                blendTex = Resources.Load<Texture>(FilePaths.resources_blendTextures + blendTexName);
            }

#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            // A panel owns its coroutines even after the command iterator exits. Keep
            // non-blocking clears addressable through replacement and fast-forward.
            if (VISUALNOVEL.VNManager.Session.Route != null && CommandManager.instance.ExecutingId != Guid.Empty)
            {
                var owner = GraphicPanelManager.instance;
                var clearing = new List<(GraphicLayer layer, GraphicObject graphic, Coroutine fade)>();
                bool found = layer == -1;
                foreach (var target in panel.layers)
                {
                    if (layer != -1 && target.layerDepth != layer) continue;
                    found = true;
                    var retiring = new List<GraphicObject>(target.oldGraphics);
                    if (target.currentGraphic != null) retiring.Add(target.currentGraphic);
                    foreach (var graphic in retiring)
                    {
                        if (immediate) graphic.Destory();
                        else clearing.Add((target, graphic, graphic.FadeOut(transitionSpeed, blendTex)));
                    }
                }
                if (!found) throw new InvalidOperationException($"找不到图层 {panelName}/{layer}。");
                if (clearing.Count == 0) yield break;
                CommandManager.instance.OnInterruption(_ =>
                {
                    foreach (var item in clearing)
                    {
                        if (item.graphic.renderer == null || (item.layer.currentGraphic != item.graphic &&
                            !item.layer.oldGraphics.Contains(item.graphic))) continue;
                        if (owner != null && item.fade != null) owner.StopCoroutine(item.fade);
                        // Retire the original image only. Never clear a successor's layer.
                        item.graphic.Destory();
                    }
                });
                while (clearing.Exists(item => item.graphic.renderer != null)) yield return null;
                yield break;
            }
#endif
            if(layer == -1)
            {
                panel.Clear(transitionSpeed,blendTex,immediate);
            }
            else
            {
                GraphicLayer graphicLayer = panel.GetLayer(layer);
                if(graphicLayer == null)
                {
                    Debug.LogError($"could not clear the layer '{layer}' on panel '{panel}'");
                    yield break;
                }

                graphicLayer.Clear(transitionSpeed, blendTex, immediate);
            }


        }

        // Keep the route preflight and actual renderer on identical resource precedence.
        internal static UnityEngine.Object ResolveLayerMedia(string mediaName, out string path)
        {
            path = FilePaths.GetPathToResources(FilePaths.resources_backgroundImages, mediaName);
            var image = Resources.Load<Texture>(path);
            if (image != null) return image;
            path = FilePaths.GetPathToResources(FilePaths.resources_backgroundVideos, mediaName);
            return Resources.Load<VideoClip>(path);
        }

        private static IEnumerator SetLayerMedia(string[] data)
        {
            //parameters availabel to function
            string panelName = "";
            int layer = 0;
            string mediaName = "";
            float transitionSpeed = 0;
            bool immediate = false;
            string blendTexName = "";
            bool useAudio = false;

            string pathToGraphic = "";
            UnityEngine.Object graphic = null;
            Texture blendTex = null;

            //now get the parameters
            var parameters = ConvertDataToParameters(data);

            //try to get the panel that this media is applied to
            parameters.TryGetValue(PARAM_PANEL, out panelName);
            GraphicPanel panel = GraphicPanelManager.instance.GetPanel(panelName);

            if(panel == null)
            {
                Debug.LogError($"unable to grap panel '{panelName}' because it is not a valid panel");
                yield break;
            }

            //try to get the layers that this media is applied to

            parameters.TryGetValue(PARAM_LAYER, out layer, defaultValue: 0);

            //try to get the graphic
            parameters.TryGetValue(PARAM_MEDIA, out mediaName);

            //try to get if this is an immediate effct or not
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            //try to get the speed of transition
            parameters.TryGetValue(PARAM_SPEED, out transitionSpeed, defaultValue: 1f);

            //try to get the blandTex
            parameters.TryGetValue(PARAM_BLENDTEX, out blendTexName);

            //try to get the audio setting of video
            parameters.TryGetValue(PARAM_USEVIDEOAUDIO, out useAudio, defaultValue: false);

            //now run the logic
            graphic = ResolveLayerMedia(mediaName, out pathToGraphic);

            if(graphic == null)
            {
                Debug.LogError($"Could not find media file called '{mediaName}' in Resources dirrctories");
                yield break;
            }

            if(!immediate && blendTexName != string.Empty)
            {
                blendTex = Resources.Load<Texture>(FilePaths.resources_blendTextures + blendTexName);
            }

            // get the layer to apply the media to
            GraphicLayer graphicLayer = panel.GetLayer(layer, createIfDoesNotExist:true);

            if(graphic is Texture)
            {
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                if (CommandManager.instance.ExecutingId != System.Guid.Empty)
                {
                    // The fade belongs to the panel manager. Stopping the command alone leaves it alive.
                    var fade = graphicLayer.SetTexture(graphic as Texture, transitionSpeed, blendTex, pathToGraphic, immediate);
                    if (fade != null)
                    {
                        var owner = GraphicPanelManager.instance;
                        var target = graphicLayer.currentGraphic;
                        CommandManager.instance.OnInterruption(finish =>
                        {
                            if (owner != null) owner.StopCoroutine(fade);
                            if (finish && graphicLayer.currentGraphic == target)
                                graphicLayer.SetTexture(graphic as Texture, filePath: pathToGraphic, immediate: true);
                        });
                        yield return fade;
                    }
                    yield break;
                }
#endif
                var transition = graphicLayer.SetTexture(graphic as Texture, transitionSpeed, blendTex, pathToGraphic, immediate);
                var gallery = GalleryDisplay.Observe(panel, graphicLayer, pathToGraphic, graphic as Texture, data);
                if (!immediate)
                {
                    // A Load can leave the old command on the stack until a later prompt.
                    // Only the image created by this call can be completed by its callback.
                    var image = graphicLayer.currentGraphic;
                    CommandManager.instance.AddTerminationActionToCurrentProcess(() =>
                    {
                        if (image != null && image.CanFinishFadeIn)
                            graphicLayer.SetTexture(graphic as Texture, filePath: pathToGraphic, immediate: true);
                    });
                }
                yield return transition;
                if (gallery != null) gallery.Complete();
            }
            else
            {
                var transition = graphicLayer.SetVideo(graphic as VideoClip, transitionSpeed, useAudio, blendTex, pathToGraphic, immediate);
                if (!immediate)
                {
                    var image = graphicLayer.currentGraphic;
                    CommandManager.instance.AddTerminationActionToCurrentProcess(() =>
                    {
                        if (image != null && image.CanFinishFadeIn)
                            graphicLayer.SetVideo(graphic as VideoClip, useAudio: useAudio, filePath: pathToGraphic, immediate: true);
                    });
                }
                yield return transition;
            }
        }
        //
        
    }
}