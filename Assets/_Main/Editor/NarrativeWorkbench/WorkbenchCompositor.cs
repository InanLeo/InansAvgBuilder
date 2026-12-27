using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Owned by one window. Never instantiate a scene panel, access a shared renderer
    // or change the serialized material. Only live masked layers need GPU surfaces.
    internal sealed class WorkbenchCompositor : IDisposable
    {
        internal const string AssetPath = "Assets/_Main/Resources/Materials/layerTransitionMaterial.mat";
        private readonly Dictionary<(string, int), RenderTexture> targets = new();
        private const string Adapter = "Assets/_Main/Editor/NarrativeWorkbench/WorkbenchStraightAlpha.shader";
        private Material material, straight;

        internal static string CheckMaterial()
        {
            var asset = AssetDatabase.LoadAssetAtPath<Material>(AssetPath);
            if (!asset || !asset.shader || !asset.shader.isSupported || asset.passCount == 0 ||
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return "当前设备无法渲染项目的图层转场材质。";
            if (!asset.HasProperty("_MainTex") || !asset.HasProperty("_BlendTex") ||
                !asset.HasProperty("_Alpha") || !asset.HasProperty("_Blend"))
                return "图层材质缺少必要的遮罩参数。";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Adapter);
            if (!shader || !shader.isSupported) return "无法将遮罩结果转换为预览纹理。";
            return null;
        }

        internal RenderTexture Draw(WorkbenchStage.ImageTarget image, Texture source, int width)
        {
            if (!material)
            {
                var problem = CheckMaterial();
                if (problem != null) throw new InvalidOperationException(problem);
                straight = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Adapter))
                    { hideFlags = HideFlags.HideAndDontSave, name = "Workbench straight alpha (private)" };
                material = new Material(AssetDatabase.LoadAssetAtPath<Material>(AssetPath))
                    { hideFlags = HideFlags.HideAndDontSave, name = "Workbench layer (private)" };
            }
            int w = Mathf.Clamp((width + 31) / 32 * 32, 160, 1280);
            var slot = (image.Cue.Panel.ToLowerInvariant(), image.Cue.Layer);
            if (!targets.TryGetValue(slot, out var target) || !target || target.width != w || !target.IsCreated())
            {
                Free(target);
                target = new RenderTexture(w, w * 9 / 16, 0, RenderTextureFormat.ARGB32)
                {
                    hideFlags = HideFlags.HideAndDontSave, name = "Workbench mask (private)",
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                targets[slot] = target;
                if (!target.Create()) throw new InvalidOperationException("无法创建转场预览纹理。");
            }

            var previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            var layer = RenderTexture.GetTemporary(target.descriptor);
            try
            {
                RenderTexture.active = layer;
                GL.sRGBWrite = target.sRGB;
                GL.Clear(false, true, Color.clear);
                material.SetTexture("_MainTex", source);
                material.SetTexture("_BlendTex", image.Mask);
                material.SetFloat("_Blend", image.Opacity);
                material.SetFloat("_Alpha", 1);
                Graphics.Blit(source, layer, material, 0);
                Graphics.Blit(layer, target, straight, 0);
                return target;
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = srgb;
                RenderTexture.ReleaseTemporary(layer);
            }
        }

        private static void Free(RenderTexture target)
        {
            if (!target) return;
            target.Release();
            Object.DestroyImmediate(target);
        }

        public void Dispose()
        {
            foreach (var surface in targets.Values) Free(surface);
            targets.Clear();
            if (material) Object.DestroyImmediate(material);
            material = null;
            if (straight) Object.DestroyImmediate(straight);
            straight = null;
        }
    }
}
