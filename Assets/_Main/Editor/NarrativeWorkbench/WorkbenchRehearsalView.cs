using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Play-only presentation. No camera, user setting, scene asset or source font is changed.
    internal sealed class WorkbenchRehearsalView : IDisposable
    {
        internal readonly WorkbenchRehearsalLayout Layout;
        private readonly Button[] locked;
        private readonly GameObject canvas;
        private readonly Font font;
        private readonly Text message;
        private readonly string version;
        private readonly RectTransform stripRect;
        private int lastWidth;
        internal bool Locked => canvas && message && locked.Length > 0 &&
            locked.All(button => button && !button.interactable && !button.gameObject.activeSelf);

        internal WorkbenchRehearsalView(Scene scene, WorkbenchGameRoute.Request request)
        {
            if (!Application.isPlaying || !scene.isLoaded || WorkbenchGameRoute.Isolation() != null)
                throw new InvalidOperationException("试演画面只能用于独立的运行场景。");
            var all = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Button>(true)).ToArray();
            string[] forbidden = { "OpenSavePage", "OpenLoadPage", "OpenConfigPage", "ClickHome",
                "Click_Home", "Click_Quit", "Toggle_Auto", "Toggle_Skip", "Save", "Load", "Delete" };
            bool Has(Button button, string name) => Enumerable.Range(0, button.onClick.GetPersistentEventCount())
                .Any(i => button.onClick.GetPersistentMethodName(i) == name);
            if (forbidden.Take(3).Any(item => !all.Any(button => Has(button, item))))
                throw new InvalidOperationException("无法确认存档、读档或设置入口。");
            locked = all.Where(button => forbidden.Any(method => Has(button, method))).ToArray();
            foreach (var button in locked)
            {
                button.interactable = false;
                button.gameObject.SetActive(false);
            }

            version = request.Scene ? $"场景选段 · {request.ActiveVersion.Substring(0, 8)} · 无历史回退" :
                (request.Draft ? "隔离草稿  " : "原稿隔离副本  ") + request.ActiveVersion.Substring(0, 12) +
                (request.selected != request.line ? $"     选中第 {request.selected} 行" : "") +
                "     第 " + request.line + " 行接手";
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 14);
            if (!font) throw new InvalidOperationException("无法创建试演标识字体。");
            canvas = new GameObject("隔离试演", typeof(RectTransform), typeof(Canvas));
            canvas.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(canvas, scene);
            var output = canvas.GetComponent<Canvas>();
            output.renderMode = RenderMode.ScreenSpaceOverlay;
            output.sortingOrder = short.MaxValue;
            var strip = new GameObject("试演状态", typeof(RectTransform), typeof(Image));
            var rect = stripRect = strip.GetComponent<RectTransform>();
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(6, -6);
            var back = strip.GetComponent<Image>();
            back.color = new Color(.075f, .09f, .11f, .9f);
            back.raycastTarget = false;
            message = new GameObject("当前版本", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            message.rectTransform.SetParent(rect, false);
            message.rectTransform.anchorMin = Vector2.zero;
            message.rectTransform.anchorMax = Vector2.one;
            message.rectTransform.offsetMin = new Vector2(8, 0);
            message.rectTransform.offsetMax = new Vector2(-4, 0);
            message.font = font;
            message.fontSize = 14;
            message.alignment = TextAnchor.MiddleLeft;
            message.raycastTarget = false;
            message.supportRichText = false;
            Label("自动回放中");
            Canvas.preWillRenderCanvases += Fit;
            if (!string.IsNullOrEmpty(request.layout)) Layout = new WorkbenchRehearsalLayout(request, Label);
        }

        internal void Label(string action)
        {
            if (!message) return;
            string caption = version + "     " + action + "     不保存进度";
            if (message.text == caption) return;
            message.text = caption;
            lastWidth = -1;
            Fit();
        }

        // A narrow dock or a longer status must not clip the no-progress notice.
        // Measure the actual UI font and allow the label to wrap inside the Game view.
        private void Fit()
        {
            if (!message || lastWidth == Screen.width) return;
            lastWidth = Screen.width;
            float width = Mathf.Clamp(Mathf.Ceil(message.preferredWidth) + 16, 40, Mathf.Max(40, lastWidth - 12));
            stripRect.sizeDelta = new Vector2(width, 26);
            stripRect.sizeDelta = new Vector2(width, Mathf.Max(26, Mathf.Ceil(message.preferredHeight) + 6));
        }

        public void Dispose()
        {
            Canvas.preWillRenderCanvases -= Fit;
            Layout?.Dispose();
            if (canvas) Object.Destroy(canvas);
            if (font) Object.Destroy(font);
        }
    }
}
