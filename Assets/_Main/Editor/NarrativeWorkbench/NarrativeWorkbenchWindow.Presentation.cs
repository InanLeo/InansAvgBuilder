#if GOLDFISH_PRESENTATION_KIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Goldfish.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Goldfish.Narrative.Editor
{
    // Optional, read-only Editor adapter. A source or destination reference
    // establishes asset relevance only. Never infer a live operation or its
    // owner from the script row, dialogue step, image name or preset scope.
    internal sealed class WorkbenchPresentation
    {
        private const string Folder = "Assets/GoldfishPresentation";
        internal readonly EffectSpec Spec;
        internal readonly Texture2D Source, Destination;
        internal readonly Material Template;
        internal readonly string Problem;

        private WorkbenchPresentation(string problem) => Problem = problem;

        private static Texture2D Image(WorkbenchCatalog catalog, string key)
        {
            string path = catalog.AssetPath<Texture2D>(FilePaths.resources_backgroundImages, key);
            return path == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private WorkbenchPresentation(WorkbenchCatalog catalog, EffectSpec spec)
        {
            Spec = spec;
            Source = Image(catalog, spec.Source);
            Destination = Image(catalog, spec.Destination);
            if (!Source || !Destination || Source.name != spec.Source || Destination.name != spec.Destination)
                throw new InvalidDataException("预设对应的画面缺失或引用不唯一。");

            var templates = AssetDatabase.FindAssets("t:Material", new[] { Folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetExtension(p) == ".mat" && AssetDatabase.GetMainAssetTypeAtPath(p) == typeof(Material))
                .Select(AssetDatabase.LoadAssetAtPath<Material>)
                .Where(m => m && m.shader && m.shader.name == spec.ShaderName).ToArray();
            if (templates.Length != 1) throw new InvalidDataException("预设材质缺失或不唯一。");
            Template = templates[0];
            var field = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{spec.Field}.png");
            if (!field || !Template.HasProperty("_Field") || Template.GetTexture("_Field") != field ||
                !Template.HasProperty("_Progress") || !Template.shader.isSupported || EditorUtility.IsDirty(Template) ||
                (Source != Destination && (!Template.HasProperty("_LitTex") || Template.GetTexture("_LitTex") != Destination)))
                throw new InvalidDataException("预设纹理、着色器或材质版本无法核对。");
            foreach (var key in spec.UnitFloats)
                if (!Template.HasProperty(key) || !Valid(Template.GetFloat(key)))
                    throw new InvalidDataException("参数值缺失或不在单位区间内。");
        }

        private static bool Valid(float value) => value >= 0 && value <= 1;

        internal static WorkbenchPresentation[] For(WorkbenchCatalog catalog, Cue cue)
        {
            if (cue == null || !cue.Supported || cue.Operation != "setlayermedia" || cue.Asset is not Texture2D selected)
                return Array.Empty<WorkbenchPresentation>();
            try
            {
                return PresentationDiscovery.Enumerate(EffectSpec.ProviderId)
                    .Where(s => s.Target == typeof(RawImage) &&
                        (Image(catalog, s.Source) == selected || Image(catalog, s.Destination) == selected))
                    .OrderBy(s => s.Id, StringComparer.Ordinal)
                    .Select(s => new WorkbenchPresentation(catalog, s)).ToArray();
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                return new[] { new WorkbenchPresentation(ex is InvalidDataException ? ex.Message : "可选效果标识无效或重复。") };
            }
        }

        internal static string Label(string key) => key switch
        {
            "_Intensity" => "强度", "_Width" => "宽度", "_Temperature" => "色温",
            "_Feather" => "羽化", "_Reverse" => "反向", "_Bubbles" => "气泡", "_Rise" => "上升",
            _ => key
        };

        internal void Draw()
        {
            if (Problem != null || !Template || EditorUtility.IsDirty(Template))
            {
                EditorGUILayout.HelpBox(Problem ?? "材质已改变，请重新导入后核对。", MessageType.Warning);
                return;
            }
            EditorGUILayout.LabelField("关联预设 · " + Spec.Id, "仅查看材质值", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(Spec.Source + " → " + Spec.Destination, EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("原始材质", Template, typeof(Material), false);
            foreach (var key in Spec.UnitFloats)
                EditorGUILayout.LabelField(new GUIContent(Label(key), key), new GUIContent(Template.GetFloat(key).ToString("0.###")));
            EditorGUILayout.HelpBox("仅按素材列出。未绑定游戏演出。实际应用还需核对媒体操作、遮罩和图层归属。",
                MessageType.None);
        }
    }

    public sealed partial class NarrativeWorkbenchWindow
    {
#if GOLDFISH_PLATE_SANDBOX
        // PlatePanel owns the sole sandbox, activation and phase. This surface
        // borrows its current output without advancing or recreating an effect.
        private void CheckPlate()
        {
            if (status == PlateScope && !AdjustingPlate) status = "";
            if (plates == null) return;
            if (!plates.Current || !draft.Current)
            {
                plates.Dispose();
                return;
            }
            if (plates.Active != null) PauseTimeline();
        }

        private bool DrawPlateStage(Rect area)
        {
            var panel = plates;
            var token = panel?.Active;
            if (token == null || !panel.Current || !token.Output) return false;
            Header(area, "");
            FitLabel(new Rect(area.x + 6, area.y, area.width - 88, Bar),
                "单层试调 · " + panel.Draft.Spec.Id, EditorStyles.boldLabel);
            if (Tool(new Rect(area.xMax - 76, area.y, 76, Bar), "取消预览", "释放单层预览，保留本次参数"))
                Queue(() => panel.Cancel(token));
            var canvas = new Rect(area.x, area.y + Bar, area.width, area.height - 2 * Bar);
            EditorGUI.DrawRect(canvas, new Color(.08f, .08f, .08f));
            GUI.DrawTexture(canvas, token.Output, ScaleMode.ScaleToFit, false);
            var spec = panel.Draft.Spec;
            FitLabel(new Rect(area.x + 6, area.yMax - Bar, area.width - 12, Bar),
                $"{spec.Source} → {spec.Destination}    ·    独立画面，未绑定游戏演出", EditorStyles.miniLabel);
            return true;
        }
#endif

        private Cue inspected;
        private ulong inspectedRevision;
        private WorkbenchPresentation[] information;

        private void DrawPresentation(Cue cue)
        {
            if (inspected != cue || inspectedRevision != WorkbenchImports.Revision)
            {
                information = WorkbenchPresentation.For(catalog, cue);
                inspected = cue;
                inspectedRevision = WorkbenchImports.Revision;
            }
            foreach (var detail in information) detail.Draw();
#if GOLDFISH_PLATE_SANDBOX
            DrawPlateControls(cue, information);
#endif
        }
    }
}
#endif