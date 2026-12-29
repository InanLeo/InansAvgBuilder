using System;
using System.Linq;
using DIALOGUE;
using History;
using UnityEngine;
using UnityEngine.Rendering;
using VISUALNOVEL;

// Only the live legacy still-image handler supplies a display request.
// Restoration, history and command finalizers never issue one.
internal sealed class GalleryDisplay : MonoBehaviour
{
    private GameSession session;
    private Conversation conversation;
    private DialogueOrigin origin;
    private GraphicObject graphic;
    private GraphicPanel panel;
    private GraphicLayer layer;
    private Texture texture;
    private GalleryCatalog.Entry entry;
    private int visibleFrame = -1;
    private bool completed;

    internal static GalleryDisplay Observe(GraphicPanel panel, GraphicLayer layer, string path, Texture texture, string[] args)
    {
        var catalog = GalleryCatalog.Load();
        if (!catalog || catalog.entries == null || catalog.entries.Length == 0 ||
            !catalog.TryRead(out var entries) || !Eligible()) return null;
        var active = DialogueSystem.instance.conversationManager.conversation;
        var source = active?.Origin;
        var item = Array.Find(entries, e => e.Matches(source, path, panel.panelName, layer.layerDepth));
        if (item == null || !item.thumbnail || active.HasReachEnd() || layer.currentGraphic?.renderer == null ||
            GalleryConfig.ImageIsUnlocked(item.id)) return null;

        // A direct tool invocation in a live scene is not a script occurrence.
        string suffix = DialogueParser.CommandSource(active.CurrentLine());
        if (string.IsNullOrWhiteSpace(suffix)) return null;
        try
        {
            if (!new DL_COMMAND_DATA(suffix).commands.Exists(c =>
                string.Equals(c.name, "SetLayerMedia", StringComparison.OrdinalIgnoreCase) &&
                c.arguments.SequenceEqual(args))) return null;
        }
        catch (ArgumentException) { return null; }

        var watch = layer.currentGraphic.renderer.gameObject.AddComponent<GalleryDisplay>();
        watch.session = VNManager.Session;
        watch.conversation = active;
        watch.origin = source;
        watch.graphic = layer.currentGraphic;
        watch.panel = panel;
        watch.layer = layer;
        watch.texture = texture;
        watch.entry = item;
        return watch;
    }

    // A natural completion can synchronously reissue the image via the legacy finalizer.
    // Confirm the rendered frame while this operation still owns the exact graphic.
    internal void Complete()
    {
        completed = true;
        TryConfirm();
    }

    private static bool Eligible()
    {
#if UNITY_EDITOR
        if (FilePaths.DirectorRoot != null || VNManager.Session.Trial != null || VNManager.StagingResume) return false;
#endif
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
        if (VNManager.Session.Route != null) return false;
#endif
        return VNManager.instance != null && VNManager.Session.File != null && GraphicPanelManager.instance != null &&
            DialogueSystem.instance != null && HistoryManager.instance != null &&
            !HistoryManager.instance.isViewHistory && !DialogueSystem.instance.Inputs.ReadingPaused;
    }

    private void OnEnable() => RenderPipelineManager.endCameraRendering += ObserveCamera;
    private void OnDisable()
    {
        RenderPipelineManager.endCameraRendering -= ObserveCamera;
        session = null;
    }

    private bool Current() => session != null && session == VNManager.Session && Eligible() &&
        DialogueSystem.instance.conversationManager.isRunning &&
        DialogueSystem.instance.conversationManager.conversation == conversation &&
        graphic.CanFinishFadeIn && graphic.renderer.isActiveAndEnabled && texture;

    private bool Visible()
    {
        // An opaque successor on a higher full-screen layer can conceal the registered image.
        // Treat any overlapping media above it as ambiguous, even if partly transparent.
        bool above = false;
        foreach (var candidate in GraphicPanelManager.instance.allPanels)
        {
            if (!above && candidate != panel) continue;
            foreach (var other in candidate.layers)
                if ((above || other.layerDepth > layer.layerDepth) &&
                    (other.currentGraphic != null || other.oldGraphics.Count > 0)) return false;
            above = true;
        }
        var view = graphic.renderer;
        var canvas = view.canvas;
        if (!canvas || !canvas.isActiveAndEnabled || view.canvasRenderer.cull || view.depth < 0 ||
            view.canvasRenderer.GetInheritedAlpha() < 0.99f || view.color.a < 0.99f) return false;
        var camera = canvas.rootCanvas.worldCamera;
        if (!camera || !camera.isActiveAndEnabled || (camera.cullingMask & (1 << view.gameObject.layer)) == 0) return false;
        if (!RectTransformUtility.RectangleContainsScreenPoint(view.rectTransform,
            new Vector2(Screen.width, Screen.height) * 0.5f, camera)) return false;
        if (view.material == view.defaultMaterial) return view.texture == texture;
        // Immediate presentation keeps the transition material. A finished fade uses RawImage.texture.
        return view.material.GetTexture("_MainTex") == texture && view.material.GetFloat("_Alpha") >= 1f &&
            view.material.GetFloat("_Blend") >= 1f && (!view.texture || view.texture == texture);
    }

    private void ObserveCamera(ScriptableRenderContext context, Camera camera)
    {
        if (visibleFrame >= 0 || !Current() || !Visible()) return;
        if (graphic.renderer.canvas.rootCanvas.worldCamera == camera) visibleFrame = Time.frameCount;
    }

    private void LateUpdate()
    {
        if (!Current()) { enabled = false; Destroy(this); return; }
        if (completed) TryConfirm();
    }

    private void TryConfirm()
    {
        if (!Current() || visibleFrame < 0 || visibleFrame == Time.frameCount) return;
        if (Visible() && conversation.Origin == origin && entry.thumbnail &&
            Resources.Load<Texture2D>(entry.fullImage)) GalleryConfig.UnlockImage(entry.id);
        enabled = false;
        Destroy(this);
    }
}
