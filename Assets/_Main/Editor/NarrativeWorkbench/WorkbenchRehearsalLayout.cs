using System;
using DIALOGUE;
using History;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Frame = Goldfish.Narrative.Editor.WorkbenchDialogueFrame;
using Request = Goldfish.Narrative.Editor.WorkbenchGameRoute.Request;

namespace Goldfish.Narrative.Editor
{
    // A disposable view over the live typewriter. No source, TMP text,
    // visibility count, timing, prompt, history or input is written here.
    internal sealed class WorkbenchRehearsalLayout : IDisposable
    {
        private readonly Request request;
        private readonly WorkbenchDialogueLayout cue;
        private readonly Action<string> warning;
        private TextMeshProUGUI label;
        private Image shade;
        private RawImage[] skins;
        private float[] alphas;
        private double began = -1;
        private bool moving, painted, fallback;
        private Vector2 viewport;
        private string lastText;
        internal bool Attached => label;
        internal bool Ready => painted && !fallback && lastText == request.prompt && Owns();
        internal bool Fallback => fallback;
        internal int Draws { get; private set; }

        internal WorkbenchRehearsalLayout(Request plan, Action<string> warn)
        {
            request = plan;
            cue = JsonUtility.FromJson<WorkbenchDialogueLayout>(plan.layout);
            cue.Validate();
            warning = warn;
            Canvas.preWillRenderCanvases += Update;
        }

        private bool Owns()
        {
            var game = DialogueSystem.instance;
            var manager = game ? game.conversationManager : null;
            var origin = manager?.conversation?.Origin;
            return origin != null && origin.ResourceKey == request.ActiveKey && origin.Version == request.ActiveVersion &&
                origin.Locale == request.locale && origin.Parent == null && origin.Branch == DialogueOrigin.Route.Root &&
                manager.CurrentSegment is DialogueSegmentSource segment && segment.Origin == origin &&
                segment.Line == request.line && manager.architect.tmpro == game.dialogueContainer.dialogueText &&
                (!HistoryManager.instance || !HistoryManager.instance.isViewHistory);
        }

        private void Update()
        {
            if (!Owns() || fallback)
            {
                if (label) Detach();
                return;
            }
            var game = DialogueSystem.instance;
            var target = game.dialogueContainer.dialogueText;
            if (!target || !target.isActiveAndEnabled || !target.canvas) return;
            if (target != label)
            {
                Detach();
                label = target;
                var parent = label.rectTransform.parent;
                skins = new[] { parent.Find("Narrator")?.GetComponent<RawImage>(), parent.Find("character")?.GetComponent<RawImage>() };
                if (!skins[0] || !skins[1] || label.enableAutoSizing || label.GetComponentInParent<RectMask2D>())
                { Reject(); return; }
                alphas = new[] { skins[0].canvasRenderer.GetAlpha(), skins[1].canvasRenderer.GetAlpha() };
                shade = new GameObject("本句底色", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                shade.gameObject.hideFlags = HideFlags.HideAndDontSave;
                shade.rectTransform.SetParent(parent, false);
                shade.rectTransform.SetSiblingIndex(label.rectTransform.GetSiblingIndex());
                shade.raycastTarget = false;
                shade.color = new Color(.03f, .045f, .065f, .86f);
                shade.enabled = false;
                label.OnPreRenderText += Place;
                // Looking back suspends display. Returning to this same
                // presentation must not replay its entrance.
                if (began < 0) began = Time.unscaledTimeAsDouble;
                moving = cue.entrance != 0 && Time.unscaledTimeAsDouble - began < cue.seconds;
            }
            if (!label) return;
            var rect = (RectTransform)label.canvas.rootCanvas.transform;
            if (rect.rect.size != viewport || lastText != label.text || moving || !painted)
            {
                viewport = rect.rect.size;
                // A graphic repaint alone can reuse TMP's mesh when history
                // restores an identical string or the reveal pauses mid-slide.
                // Force fresh base vertices before positioning them again.
                label.ForceMeshUpdate();
            }
            moving &= Time.unscaledTimeAsDouble - began < cue.seconds;
            if (painted && shade)
            {
                shade.enabled = true;
                foreach (var skin in skins) if (skin) skin.canvasRenderer.SetAlpha(0);
            }
        }

        private void Place(TMP_TextInfo info)
        {
            if (!Owns() || !label || fallback || !shade || info.characterCount == 0) return;
            string text = label.text;
            if (Frame.Unsafe(text) || info.characterCount != text.Length || label.isTextTruncated)
            { Reject(); return; }
            var root = (RectTransform)label.canvas.rootCanvas.transform;
            var area = root.rect;
            float scale = Mathf.Min(area.width / Frame.Width, area.height / Frame.Height);
            if (!(scale > 0)) { Reject(); return; }
            Vector3 Point(Vector2 p) => root.TransformPoint(area.center +
                new Vector2(p.x - Frame.Width / 2, Frame.Height / 2 - p.y) * scale);
            float em = label.rectTransform.lossyScale.x / (root.lossyScale.x * scale);
            if (label.fontSize * em > 45f) { Reject(); return; }
            float Advance(int i) => Mathf.Max(1, (info.characterInfo[i].xAdvance - info.characterInfo[i].origin) * em);
            var frame = new Frame(cue, text, false, Advance);
            if (frame.Overflow) { Reject(); return; }
            var offset = frame.Offset(cue, Time.unscaledTimeAsDouble - began);
            var backdrop = shade.rectTransform;
            backdrop.position = Point(frame.Box.center + offset);
            backdrop.sizeDelta = frame.Box.size * scale * root.lossyScale.x / backdrop.lossyScale.x;
            bool visible = false;
            for (int i = 0; i < info.characterCount; i++)
            {
                var letter = info.characterInfo[i];
                if (!letter.isVisible) continue;
                var vertices = info.meshInfo[letter.materialReferenceIndex].vertices;
                int first = letter.vertexIndex;
                if (vertices[first] == vertices[first + 2]) continue; // unrevealed
                Vector2 slot = frame.Centers[i] + offset;
                bool sideways = frame.Vertical && Frame.Rotate(letter.character);
                if (frame.Vertical && Frame.Raised(letter.character)) slot += new Vector2(18, -18);
                Vector3 target = label.rectTransform.InverseTransformPoint(Point(slot));
                Vector3 center = new((letter.origin + letter.xAdvance) / 2,
                    (letter.ascender + letter.descender) / 2, 0);
                for (int v = first; v < first + 4; v++)
                {
                    Vector3 delta = vertices[v] - center;
                    vertices[v] = target + (sideways ? new Vector3(delta.y, -delta.x, delta.z) : delta);
                }
                visible = true;
            }
            if (!visible) return;
            painted = true;
            lastText = text;
            ++Draws;
        }

        private void Reject()
        {
            fallback = true;
            warning("本句超出可用区域或字形不支持，已恢复底部原版");
        }

        private void Detach()
        {
            if (label)
            {
                label.OnPreRenderText -= Place;
                label.havePropertiesChanged = true;
                label.SetVerticesDirty();
            }
            if (alphas != null)
                for (int i = 0; i < skins.Length; i++) if (skins[i]) skins[i].canvasRenderer.SetAlpha(alphas[i]);
            if (shade) { shade.enabled = false; Object.Destroy(shade.gameObject); }
            label = null;
            shade = null;
            skins = null;
            alphas = null;
            painted = false;
            lastText = null;
        }

        public void Dispose()
        {
            Canvas.preWillRenderCanvases -= Update;
            Detach();
        }
    }
}
