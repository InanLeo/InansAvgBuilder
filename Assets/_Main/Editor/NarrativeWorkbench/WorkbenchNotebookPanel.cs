using System;
using DIALOGUE;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using PlayerInputManager = DIALOGUE.PlayerInputManager;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchNotebookSandbox
    {
        private static GameObject surface, priorFocus;
        private static PlayerInputManager inputs;
        private static ScrollRect scrollView;
        private static TMP_FontAsset typeface;
        private static float speed;
        private static bool held, large;
        private static int frame = -1, rendered = -1;
        private static bool visible;
        private static float? zoomPosition;
        private static readonly Color Paper = new(.08f, .085f, .1f, .98f);
        private static readonly Color Tan = new(.97f, .85f, .65f);
        private static readonly Color Plain = new(.94f, .93f, .89f);

        private static RectTransform RectUI(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(x, 1 - y - h);
            rect.anchorMax = new Vector2(x + w, 1 - y);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static TextMeshProUGUI Label(RectTransform rect, string value, float size, Color color)
        {
            var t = rect.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = typeface;
            t.richText = false;
            t.fontSize = size;
            t.color = color;
            t.text = value;
            t.alignment = TextAlignmentOptions.Midline;
            t.raycastTarget = false;
            return t;
        }

        private static void Command(Transform parent, string title, float x, float y, float w, float h, Action action, bool active = false)
        {
            var rect = RectUI(parent, title, x, y, w, h);
            var fill = rect.gameObject.AddComponent<Image>();
            fill.color = active ? new Color(.39f, .3f, .2f) : new Color(.16f, .17f, .2f, .98f);
            var button = rect.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.targetGraphic = fill;
            var source = run;
            int epoch = source.epoch;
            button.onClick.AddListener(() =>
            {
                if (run == source && epoch == run.epoch && Current && DialogueSystem.instance &&
                    DialogueSystemInspector.Owner(DialogueSystem.instance) == "对白") action();
            });
            Label(RectUI(rect, "Text", 0, 0, 1, 1), title, 25, active ? Tan : Plain);
        }

        private static void RemoveSurface()
        {
            if (surface)
            {
                surface.SetActive(false);
                Object.Destroy(surface);
            }
            surface = null;
            scrollView = null;
            rendered = -1;
        }

        private static void Show(DialogueSystem game)
        {
            RemoveSurface();
            rendered = run.epoch;
            typeface = game.dialogueContainer.dialogueText.font;
            surface = new GameObject("Notebook review", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            surface.hideFlags = HideFlags.DontSave;
            var canvas = surface.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            var scale = surface.GetComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1600, 900);
            scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            if (!run.open)
            {
                Command(surface.transform, "本多的笔记   N", .025f, .038f, .155f, .058f, () => OpenPage(game));
                return;
            }
            var veil = RectUI(surface.transform, "Modal", 0, 0, 1, 1);
            veil.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .68f);
            var page = RectUI(veil, "Page", .14f, .065f, .72f, .87f);
            page.gameObject.AddComponent<Image>().color = Paper;
            Label(RectUI(page, "Title", .03f, .03f, .2f, .07f), "本多的笔记", 32, Plain);
            Command(page, "侑里", .26f, .03f, .14f, .07f, () => run.Move(run.epoch, 0), run.entry < 2);
            if (run.HasVisit) Command(page, "娜塔莎", .41f, .03f, .14f, .07f, () => run.Move(run.epoch, 3), run.entry >= 2);
            Command(page, large ? "100%" : "150%", .68f, .03f, .11f, .07f, Zoom);
            Command(page, "合上  Esc", .8f, .03f, .17f, .07f, () => ClosePage(game));
            int i = run.entry;
            if (i % 2 == 1) Command(page, "上一则", .05f, .14f, .14f, .07f, () => run.Move(run.epoch, i - 1));
            if (i % 2 == 0) Command(page, "下一则", .81f, .14f, .14f, .07f, () => run.Move(run.epoch, i + 1));
            Label(RectUI(page, "Heading", .21f, .14f, .58f, .07f), run.data.titles[i], 36, Tan);
            bool compare = i == 3 && run.quotes;
            if (compare)
                Label(RectUI(page, "Note", .08f, .23f, .84f, .09f), "我记下的　" + run.Note, large ? 38 : 28, Tan);
            var viewport = RectUI(page, "Read", .08f, compare ? .34f : .26f, .84f, compare ? .49f : .57f);
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            scrollView = viewport.gameObject.AddComponent<ScrollRect>();
            scrollView.horizontal = false;
            scrollView.inertia = false;
            scrollView.movementType = ScrollRect.MovementType.Clamped;
            scrollView.scrollSensitivity = 45;
            scrollView.viewport = viewport;
            var content = RectUI(viewport, "Record", 0, 0, 1, 0);
            content.pivot = new Vector2(.5f, 1);
            string body = "我记下的\n" + run.Note + "\n\n下次\n" + run.data.next[i];
            if (i == 3 && run.Supplement) body += "\n\n补记\n" + run.data.addendum;
            if (compare) body = "当时的对话\n" + run.data.Quote(i).Replace("\n\n", "\n");
            else if (run.quotes) body += "\n\n当时的对话\n" + run.data.Quote(i);
            var text = Label(content, body, large ? 42 : 28, Plain);
            text.alignment = TextAlignmentOptions.TopLeft;
            text.lineSpacing = 9;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollView.content = content;
            Command(page, run.quotes ? "收起原话  Q" : "看原话  Q", .08f, .875f, .21f, .08f, Quotes, run.quotes);
            Label(RectUI(page, "Controls", .31f, .875f, .49f, .08f), "Tab 切换人物    ← → 翻则    ↑ ↓ 阅读", 22, Plain);
            Command(page, "上", .81f, .875f, .065f, .08f, () => Scroll(1));
            Command(page, "下", .89f, .875f, .065f, .08f, () => Scroll(-1));
            Canvas.ForceUpdateCanvases();
            scrollView.verticalNormalizedPosition = zoomPosition ?? 1;
            zoomPosition = null;
        }

        private static void Scroll(int direction)
        {
            if (!scrollView) return;
            float delta = scrollView.content.rect.height - scrollView.viewport.rect.height;
            if (delta > 0) scrollView.verticalNormalizedPosition = Mathf.Clamp01(
                scrollView.verticalNormalizedPosition + direction * 135f / delta);
        }

        private static void Quotes() { run.quotes = !run.quotes; run.epoch++; }
        private static void Zoom()
        {
            zoomPosition = scrollView && scrollView.content.rect.height > scrollView.viewport.rect.height ?
                Mathf.Clamp01(scrollView.verticalNormalizedPosition) : 1;
            large = !large;
            run.epoch++;
        }

        private static bool Ready(DialogueSystem game) =>
            DialogueSystemInspector.Owner(game) == "对白" && game.isVisiable &&
            game.conversationManager.conversationProgress == run.at && !game.conversationManager.architect.isBuilding &&
            game.dialogueContainer.isVisable && !game.autoReader.skip &&
            DialogueSystemInspector.WaitReason(game) is "等待确认" or "阅读计时";

        internal static void OpenPage(DialogueSystem game)
        {
            if (run.open || !Ready(game) || !game.conversationManager.allowUserprompts || !run.Toggle(run.epoch, true)) return;
            priorFocus = EventSystem.current?.currentSelectedGameObject;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            // Only the isolated Play session is frozen. Do not disable/restart the running Auto coroutine.
            speed = Time.timeScale;
            held = true;
            Time.timeScale = 0;
            game.conversationManager.allowUserprompts = false;
            inputs = Object.FindFirstObjectByType<PlayerInputManager>();
            if (inputs && inputs.enabled) inputs.enabled = false;
            else inputs = null;
            Show(game);
        }

        internal static void ClosePage(DialogueSystem game)
        {
            if (!run.open) return;
            run.Toggle(run.epoch, true);
            RemoveSurface();
            frame = Time.frameCount;
        }

        private static void Release(DialogueSystem game)
        {
            RemoveSurface();
            if (!held) return;
            held = false;
            zoomPosition = null;
            Time.timeScale = speed;
            if (game) game.conversationManager.allowUserprompts = true;
            if (inputs) inputs.enabled = true;
            if (EventSystem.current && priorFocus && priorFocus.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(priorFocus);
            priorFocus = null;
            inputs = null;
        }

        private static void Cleanup()
        {
            if (run == null) return;
            InputSystem.onAfterUpdate -= Keys;
            Release(DialogueSystem.instance);
            run = null;
            frame = -1;
            large = visible = false;
        }

        private static void Keys()
        {
            if (UnityEngine.InputSystem.LowLevel.InputState.currentUpdateType != UnityEngine.InputSystem.LowLevel.InputUpdateType.Dynamic ||
                !Current || run == null || !visible || held && !run.open) return;
            var game = DialogueSystem.instance;
            if (!game || DialogueSystemInspector.Owner(game) != "对白") return;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (!run.open)
                {
                    if (kb.nKey.wasPressedThisFrame) OpenPage(game);
                }
                else if (kb.escapeKey.wasPressedThisFrame || kb.nKey.wasPressedThisFrame) { ClosePage(game); return; }
                else if (kb.tabKey.wasPressedThisFrame && run.HasVisit) run.Move(run.epoch, run.entry < 2 ? 3 : 0);
                else if (kb.rightArrowKey.wasPressedThisFrame && run.entry % 2 == 0) run.Move(run.epoch, run.entry + 1);
                else if (kb.leftArrowKey.wasPressedThisFrame && run.entry % 2 == 1) run.Move(run.epoch, run.entry - 1);
                else if (kb.qKey.wasPressedThisFrame) Quotes();
                else if (kb.equalsKey.wasPressedThisFrame || kb.minusKey.wasPressedThisFrame) Zoom();
                else if (kb.downArrowKey.wasPressedThisFrame) Scroll(-1);
                else if (kb.upArrowKey.wasPressedThisFrame) Scroll(1);
            }
        }

        private static void Observe(DialogueSystem game)
        {
            if (!Current || frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (run == null)
            {
                run = Load(Version);
                InputSystem.onAfterUpdate += Keys;
            }
            int progress = game.conversationManager.conversationProgress;
            if (progress != run.at)
            {
                Release(game);
                run.Enter(progress);
            }
            var kb = Keyboard.current;
            if (held && !run.open)
            {
                if (kb != null && (kb.spaceKey.isPressed || kb.enterKey.isPressed || kb.escapeKey.isPressed) ||
                    Mouse.current?.leftButton.isPressed == true) return;
                Release(game);
                return;
            }
            string owner = DialogueSystemInspector.Owner(game);
            if (owner == "失去焦点") return;
            if (run.open && owner != "对白") { ClosePage(game); return; }
            visible = run.Available && (run.open || Ready(game));
            if (!visible) { if (surface) RemoveSurface(); return; }
            if (rendered != run.epoch) Show(game);
        }
    }
}
