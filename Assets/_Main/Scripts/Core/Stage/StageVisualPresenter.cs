#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DIALOGUE;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Video;

namespace VISUALNOVEL
{
    // Only installed on the isolated panel manager. The runner owns waits and publication.
    internal sealed class StageVisualPresenter : MonoBehaviour
    {
        internal sealed class Operation
        {
            internal StageVisuals Target { get; }
            internal Operation(StageVisuals target) => Target = target;
            internal readonly HashSet<GraphicLayer> Added = new HashSet<GraphicLayer>();
            internal readonly Dictionary<GraphicLayer, Surface> Next = new Dictionary<GraphicLayer, Surface>();
            internal readonly List<Surface> Created = new List<Surface>();
            internal readonly List<Surface> Clearing = new List<Surface>();
            internal float Speed, Progress, PriorAlpha;
            internal bool Immediate, PriorMemory;
            internal Texture Mask;
            internal string Error;
        }

        private sealed class Binding
        {
            internal GraphicPanel Panel;
            internal StageLayer Target;
            internal Texture Image;
            internal VideoClip Clip;
        }

        // Keep native resources independently of Unity's destruction order on scene unload.
        internal sealed class Surface
        {
            internal GraphicObject Graphic;
            internal Material Material;
            internal RenderTexture Target;
            internal VideoPlayer.ErrorEventHandler OnError;

            internal string Key;
            internal UnityEngine.UI.RawImage Renderer;
            internal Texture Expected;
            internal VideoClip Clip;
            internal VideoPlayer Player;
            internal AudioSource Output;

            // The resource path alone cannot identify what RawImage actually displays.
            internal bool Owned => Renderer != null && Graphic.renderer == Renderer &&
                Material != null && Renderer.material == Material && Graphic.graphicPath == Key && Expected != null &&
                (ReferenceEquals(Target, null) ? !Graphic.isVideo :
                    Target != null && Player != null && Player == Graphic.video && Output != null &&
                    Output == Graphic.audio && Clip != null && Player.clip == Clip &&
                    Player.targetTexture == Target && Player.GetTargetAudioSource(0) == Output);

            internal bool BoundTexture => Owned && Renderer.texture == Expected &&
                Material.GetTexture("_MainTex") == Expected;

            internal bool Ready => BoundTexture && Renderer.isActiveAndEnabled &&
                (ReferenceEquals(Target, null) || (Target.IsCreated() &&
                    Player.isPrepared && Player.isPlaying && Player.frame >= 0));

            internal void Rebind()
            {
                if (!Owned) throw new InvalidOperationException("Replaced stage surface.");
                if (Renderer.texture != Expected) Renderer.texture = Expected;
                if (Material.GetTexture("_MainTex") != Expected) Material.SetTexture("_MainTex", Expected);
            }

            internal void Opacity(float amount, Texture mask)
            {
                Material.SetTexture("_BlendTex", mask);
                Material.SetFloat("_Blend", mask == null ? 1 : amount);
                Material.SetFloat("_Alpha", mask == null ? amount : 1);
                if (Graphic.audio != null) Graphic.audio.volume = amount;
            }

            internal void Detach()
            {
                if (Player != null && OnError != null)
                    Player.errorReceived -= OnError;
                OnError = null;
            }

            internal void Release()
            {
                Detach();
                if (Output != null)
                {
                    Output.mute = true;
                    Output.Stop();
                }
                if (Player != null)
                {
                    Player.Stop();
                    Player.targetTexture = null;
                    Player.clip = null;
                }
                if (Renderer != null)
                {
                    Renderer.enabled = false;
                    Renderer.texture = null;
                    Renderer.material = null;
                    if (Graphic.renderer == Renderer) Graphic.Destory();
                    else Destroy(Renderer.gameObject);
                }
                if (Target != null)
                {
                    Target.Release();
                    Destroy(Target);
                }
                if (Material != null) Destroy(Material);
            }
        }

        private GraphicPanelManager manager;
        private MemoryController memory;
        private FullScreenPassRendererFeature crt;
        private bool priorCrt;
        private object session;
        private Operation pending;
        private Dictionary<GraphicLayer, Surface> current = new Dictionary<GraphicLayer, Surface>();

        private static bool Idle => DialogueSystem.instance != null && !DialogueSystem.instance.isRunningConversation &&
            DialogueSystem.instance.conversationManager.conversation == null;

        internal bool CanTransfer => Bound && pending == null;

        private bool Bound => this != null && isActiveAndEnabled && session == VNManager.PresentationSession.Presentation && Idle &&
            manager != null && manager == GraphicPanelManager.instance && memory != null &&
            memory == MemoryController.instance && memory.StageReady && crt != null;

        internal static StageVisualPresenter Bind(GraphicPanelManager panels, MemoryController overlay,
            MaterialSwitchController filters)
        {
            if (!Application.isBatchMode || !Idle || panels == null || panels != GraphicPanelManager.instance ||
                panels.GetComponent<StageVisualPresenter>() != null || panels.allPanels.Any(p => p.layers.Count != 0) ||
                overlay == null || overlay != MemoryController.instance || !overlay.StageReady ||
                filters == null || filters != MaterialSwitchController.instance || filters.StageCrt == null)
                throw new InvalidOperationException("Visual stage requires idle, empty batch scene bindings.");

            var presenter = panels.gameObject.AddComponent<StageVisualPresenter>();
            presenter.session = VNManager.PresentationSession.Presentation;
            presenter.manager = panels;
            presenter.memory = overlay;
            presenter.crt = filters.StageCrt;
            presenter.priorCrt = presenter.crt.isActive;
            return presenter;
        }

        private List<Binding> Prepare(StageVisuals target)
        {
            if (!Bound || pending != null || target == null || target.Panels.Count != manager.allPanels.Length)
                throw new InvalidOperationException("Incomplete visual stage or busy scene.");
            if (!OwnsLayers(null)) throw new InvalidOperationException("Foreign panel or graphic.");
            var material = Resources.Load<Material>("Materials/layerTransitionMaterial");
            if (material == null || !material.HasProperty("_BlendTex") || !material.HasProperty("_Alpha") ||
                !material.HasProperty("_Blend") || !material.HasProperty("_MainTex"))
                throw new InvalidOperationException("Missing transition material or shader property.");

            var result = new List<Binding>();
            foreach (var panel in target.Panels)
            {
                var live = manager.GetPanel(panel.Name);
                if (live == null || live.panelName != panel.Name || live.rootPanel == null)
                    throw new ArgumentException("Missing stage panel: " + panel.Name);

                foreach (var layer in panel.Layers)
                {
                    var binding = new Binding { Panel = live, Target = layer };
                    if (layer.Video) binding.Clip = Resources.Load<VideoClip>(layer.Asset);
                    else if (!layer.Empty) binding.Image = Resources.Load<Texture>(layer.Asset);
                    if (!layer.Empty && binding.Image == null && binding.Clip == null)
                        throw new ArgumentException("Missing stage media: " + layer.Asset);
                    result.Add(binding);
                }
            }
            return result;
        }

        // Never adopt or prune graphics created by another writer, including during a pending fade.
        private bool OwnsLayers(Operation op)
        {
            int expected = current.Count + (op?.Added.Count ?? 0);
            foreach (var panel in manager.allPanels)
            foreach (var layer in panel.layers)
            {
                if (!current.TryGetValue(layer, out var surface) && (op == null || !op.Added.Contains(layer)))
                    return false;
                if (layer.currentGraphic != surface?.Graphic || layer.oldGraphics.Count != 0 ||
                    layer.panel == null || (surface != null && !surface.Owned)) return false;
                expected--;
            }
            return expected == 0;
        }

        internal Operation Present(StageVisuals target, float speed = 1, string mask = null) =>
            Begin(target, false, speed, mask);

        // Video restore still needs a prepared, playing decoder. No transition or cue is replayed.
        internal Operation Restore(StageVisuals target) => Begin(target, true, 1, null);

        private Operation Begin(StageVisuals target, bool immediate, float speed, string mask)
        {
            var bindings = Prepare(target);
            if (!(speed > 0) || float.IsInfinity(speed)) throw new ArgumentException("Invalid transition speed.");
            var blend = mask == null ? null : Resources.Load<Texture>(FilePaths.resources_blendTextures + mask);
            if (mask != null && blend == null) throw new ArgumentException("Missing transition mask: " + mask);
            var op = pending = new Operation(target)
            {
                Immediate = immediate, Speed = speed, Mask = blend,
                PriorAlpha = memory.StageAlpha, PriorMemory = memory.StageEnabled
            };
            try
            {
                foreach (var binding in bindings)
                {
                    var spec = binding.Target;
                    var layer = binding.Panel.GetLayer(spec.Depth, true);
                    if (!current.TryGetValue(layer, out var prior)) op.Added.Add(layer);
                    if (spec.Empty) op.Next.Add(layer, null);
                    else if (prior != null && prior.Key == spec.Asset &&
                        (spec.Video ? prior.Clip == binding.Clip : prior.Expected == binding.Image))
                    {
                        if (immediate) prior.Rebind();
                        op.Next.Add(layer, prior);
                    }
                    else op.Next.Add(layer, Create(op, layer, binding));
                }
                foreach (var item in current)
                    if (item.Value != null && (!op.Next.TryGetValue(item.Key, out var next) || next == null))
                        op.Clearing.Add(item.Value);
                Advance(op, 0);
                return op;
            }
            catch
            {
                Cancel(op);
                throw;
            }
        }

        private Surface Create(Operation op, GraphicLayer layer, Binding binding)
        {
            var key = binding.Target.Asset;
            // Reuse GraphicObject construction. Its legacy fade finalizer destroys every predecessor on
            // a layer, so this presenter drives the instance shader and retires only its own resources.
            var graphic = binding.Target.Video
                ? new GraphicObject(layer, key, binding.Clip, false, false)
                : new GraphicObject(layer, key, binding.Image, false);
            var item = new Surface
            {
                Graphic = graphic, Key = key, Renderer = graphic.renderer,
                Clip = binding.Clip, Player = graphic.video, Output = graphic.audio,
                Expected = graphic.isVideo ? graphic.video.targetTexture : binding.Image,
                Material = graphic.renderer.material,
                Target = graphic.isVideo ? graphic.video.targetTexture : null
            };
            op.Created.Add(item);
            item.Rebind();
            item.Opacity(0, op.Mask);
            if (graphic.isVideo)
            {
                item.OnError = (sender, message) =>
                {
                    if (pending == op && sender == graphic.video)
                        op.Error = key + ": " + message;
                };
                graphic.video.errorReceived += item.OnError;
            }
            return item;
        }

        private void Update()
        {
            if (pending != null && Bound) Advance(pending, Time.deltaTime);
        }

        private void Advance(Operation op, float delta)
        {
            if (op.Error != null) return;
            if (!OwnsLayers(op))
            {
                op.Error = "Stage layer ownership changed.";
                return;
            }
            if (op.Created.Any(item => !item.Ready)) return;
            op.Progress = op.Immediate || (op.Created.Count == 0 && op.Clearing.Count == 0)
                ? 1 : Mathf.MoveTowards(op.Progress, 1, 3 * op.Speed * delta);
            foreach (var item in op.Created) item.Opacity(op.Progress, op.Mask);
            foreach (var item in op.Clearing) item.Opacity(1 - op.Progress, op.Mask);
            float alpha = op.Target.Memory ? 1 : 0;
            memory.SetStageMemory(op.Target.Memory, op.Immediate ? alpha : Mathf.MoveTowards(memory.StageAlpha, alpha, delta));
        }

        internal bool FastForward(Operation op)
        {
            if (!Current(op)) return false;
            op.Immediate = true;
            Advance(op, 0);
            return op.Error == null;
        }

        internal bool Current(Operation op) => op != null && op == pending && Bound &&
            op.Error == null && OwnsLayers(op) && op.Next.Values.All(item => item == null || item.BoundTexture);

        internal bool Ready(Operation op) => Current(op) && op.Progress >= 1 &&
            memory.StageAlpha == (op.Target.Memory ? 1 : 0) &&
            op.Next.Values.All(item => item == null || item.Ready);

        internal bool TryConfirm(Operation op, out StageVisuals confirmed)
        {
            confirmed = null;
            if (!Ready(op)) return false;
            pending = null;
            foreach (var item in current)
                if (!op.Next.TryGetValue(item.Key, out var next) || item.Value != next)
                    item.Value?.Release();

            foreach (var panel in op.Target.Panels)
            {
                var live = manager.GetPanel(panel.Name);
                foreach (var spec in panel.Layers)
                {
                    var layer = live.GetLayer(spec.Depth);
                    var item = op.Next[layer];
                    layer.currentGraphic = item?.Graphic;
                    if (item == null) continue;
                    item.Detach();
                    item.Opacity(1, null);
                    if (spec.Video) item.Graphic.audio.mute = !spec.Audio;
                }
            }
            var previous = current;
            current = op.Next;
            Prune(previous.Keys.Where(layer => !current.ContainsKey(layer)));
            crt.SetActive(op.Target.Crt);
            confirmed = op.Target;
            return true;
        }

        private void Prune(IEnumerable<GraphicLayer> removed)
        {
            var retiring = new HashSet<GraphicLayer>(removed);
            foreach (var panel in manager.allPanels)
            {
                for (int index = panel.layers.Count - 1; index >= 0; index--)
                {
                    var layer = panel.layers[index];
                    if (!retiring.Contains(layer) || layer.currentGraphic != null || layer.oldGraphics.Count != 0) continue;
                    panel.layers.RemoveAt(index);
                    Destroy(layer.panel.gameObject);
                }
                // GraphicPanel sorts by depth. Sparse depths need contiguous sibling indices.
                foreach (var layer in panel.layers)
                    if (layer.panel != null && current.ContainsKey(layer))
                        layer.panel.SetAsLastSibling();
            }
        }

        internal bool Cancel(Operation op)
        {
            if (op == null || op != pending) return false;
            pending = null;
            foreach (var item in op.Created) item.Release();
            if (Bound)
            {
                foreach (var item in op.Clearing) item.Opacity(1, null);
                memory.SetStageMemory(op.PriorMemory, op.PriorAlpha);
                Prune(op.Added);
            }
            return true;
        }

        private void OnDestroy()
        {
            if (pending != null) Cancel(pending);
            foreach (var item in current.Values) item?.Release();
            current.Clear();
            if (crt != null) crt.SetActive(priorCrt);
        }
    }
}
#endif
