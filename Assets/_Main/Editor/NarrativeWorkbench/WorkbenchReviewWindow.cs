using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // Unity reports both positions in Editor points. A persisted container
    // may refer to an unplugged display. Keep the title bar and footer on
    // the main Editor, centering on the invoking pane when it is visible.
    internal static class WorkbenchWindowPlacement
    {
        private static bool Usable(Rect rect) =>
            float.IsFinite(rect.x) && float.IsFinite(rect.y) && float.IsFinite(rect.width) &&
            float.IsFinite(rect.height) && rect.width > 1 && rect.height > 1;

        internal static Rect Frame(Rect main, Rect owner, Vector2 desired)
        {
            if (!Usable(main)) main = Usable(owner) ? owner : new Rect(0, 0, 1024, 720);
            float x = Mathf.Min(16, main.width * .025f);
            float top = Mathf.Min(52, main.height * .08f);
            float bottom = Mathf.Min(40, main.height * .06f);
            var safe = Rect.MinMaxRect(main.xMin + x, main.yMin + top, main.xMax - x, main.yMax - bottom);
            Vector2 anchor = Usable(owner) && main.Contains(owner.center) ? owner.center : main.center;
            Vector2 size = Vector2.Min(safe.size, desired);
            return new Rect(Mathf.Clamp(anchor.x - size.x * .5f, safe.xMin, safe.xMax - size.x),
                Mathf.Clamp(anchor.y - size.y * .5f, safe.yMin, safe.yMax - size.y), size.x, size.y);
        }

        internal static void Reveal(EditorWindow window, Rect owner, Vector2 desired, bool utility = false)
        {
            Rect Target() => Frame(EditorGUIUtility.GetMainWindowPosition(), owner, desired);
            void Place()
            {
                Rect fit = Target();
                window.minSize = Vector2.Min(window.minSize, fit.size);
                window.position = fit;
            }

            // The first native Show can restore a completely different
            // display. Seed it, then place the created host as well.
            if (utility)
            {
                Place();
                window.ShowUtility();
            }
            if (window.docked) window.ShowTab();
            else if (!window.maximized) Place();
            window.Focus();
            window.Repaint();
            // Unity may finish restoring the layout one Editor tick later.
            // Never refocus, move a dock or follow a user's subsequent drag.
            EditorApplication.delayCall += () =>
            {
                if (!window || window.docked || window.maximized || EditorApplication.isPlayingOrWillChangePlaymode) return;
                Rect main = EditorGUIUtility.GetMainWindowPosition();
                Rect actual = window.position;
                if (!Usable(actual) || !main.Contains(actual.center) || actual.yMin < main.yMin ||
                    actual.xMin < main.xMin || actual.xMax > main.xMax || actual.yMax > main.yMax)
                    Place();
            };
        }
    }

    // Keep this utility separate from the draft and from the game's review tickets.
    // Even an Editor domain reload loses the ability to confirm an old snapshot.
    internal sealed partial class WorkbenchReviewWindow : EditorWindow
    {
        [NonSerialized] private WorkbenchDifference.Review review;
        [NonSerialized] private Action completed;
        [NonSerialized] private Action<int> locate;
        private Vector2 scroll;
        private string failure;
        private GUIStyle body;

        internal void Open(Rect parent, string title, Func<WorkbenchDifference.Review> start,
            Action completed, Action<int> locate)
        {
            this.completed = completed;
            this.locate = locate;
            titleContent = new GUIContent(title);
            minSize = new Vector2(440, 246);
            var size = new Vector2(Mathf.Clamp(parent.width - 64, minSize.x, 700),
                Mathf.Clamp(parent.height - 64, minSize.y, 510));
            try
            {
                review = start();
                if (review.LocalButton == null) titleContent = new GUIContent(title + " · 只读");
            }
            catch (Exception error) when (error is not ExitGUIException) { Fail(error); }
            WorkbenchWindowPlacement.Reveal(this, parent, size, true);
        }

        internal void Reveal(Rect parent) =>
            WorkbenchWindowPlacement.Reveal(this, parent, new Vector2(700, 510));

        private void OnDisable()
        {
            review?.Cancel();
            review = null;
            completed = null;
            locate = null;
        }

        private void Fail(Exception error)
        {
            review?.Cancel();
            review = null;
            scroll = Vector2.zero;
            failure = "未完成核对，草稿保留。\n" + WorkbenchReviewText.Problem(error);
            if (error is not (InvalidDataException or InvalidOperationException)) Debug.LogException(error);
        }

        private void ConfirmLastPage()
        {
            review.Finish();
            completed();
        }

        private void OnGUI()
        {
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                e.Use();
                Close();
                return;
            }
            body ??= new GUIStyle(EditorStyles.wordWrappedLabel) { richText = false };
            if (review == null)
            {
                scroll = GUILayout.BeginScrollView(scroll, false, true);
                Text(failure ?? "核对已中断，请从差异页重新打开。");
                GUILayout.EndScrollView();
                if (GUILayout.Button("返回差异")) Close();
                return;
            }

            var row = review.Current;
            GUILayout.BeginHorizontal(EditorStyles.toolbar);
            string title = row.Caption ?? (row.Line == 0 ? "片段映射" : $"第 {row.Line} 行");
            GUILayout.Label($"第 {review.Index + 1}/{review.Count} 项    {title}", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            GUILayout.Label(review.LocalButton == null ? "只读 · 不写入或送审" : "仅本机 · 不改原稿或送审", EditorStyles.miniLabel);
            GUILayout.EndHorizontal();

            scroll = GUILayout.BeginScrollView(scroll, false, true);
            foreach (var section in WorkbenchReviewText.Sections(review))
            {
                GUILayout.Space(5);
                GUILayout.Label(section.title, EditorStyles.boldLabel);
                Text(section.value);
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            bool cancel = GUILayout.Button("取消", GUILayout.Width(60));
            bool edit;
            using (new EditorGUI.DisabledScope(row.Line == 0))
                edit = GUILayout.Button(new GUIContent("返回此行", "退出核对，定位到本行属性。保留全部草稿。"),
                    GUILayout.Width(90));
            GUILayout.FlexibleSpace();
            bool previous;
            using (new EditorGUI.DisabledScope(review.Index == 0))
                previous = GUILayout.Button("上一项", GUILayout.Width(72));
            bool next = GUILayout.Button(review.Last ? review.LocalButton ?? "已核对全部差异" : "核对下一项", GUILayout.Width(125));
            GUILayout.EndHorizontal();

            if (cancel) { Close(); return; }
            if (!edit && !previous && !next) return;
            try
            {
                if (edit) locate(review.ReturnToLine());
                else if (next && review.Last)
                {
                    ConfirmLastPage();
                }
                else
                {
                    review.Move(previous ? -1 : 1);
                    scroll = Vector2.zero;
                    GUI.FocusControl(null);
                    Repaint();
                    return;
                }
                Close();
            }
            catch (Exception error) when (error is not ExitGUIException)
            {
                Fail(error);
                Repaint();
            }
        }

        // Never feed the entire document to one native text control. Keep exact
        // literal text (including tags) and allow lateral scrolling for long keys.
        private void Text(string text)
        {
            float available = Mathf.Max(1, position.width - 36);
            foreach (string part in WorkbenchReviewText.Blocks(text))
            {
                var content = new GUIContent(part);
                body.CalcMinMaxWidth(content, out float minimum, out _);
                float width = Mathf.Max(available, Mathf.Ceil(minimum) + 4);
                GUILayout.Label(content, body, GUILayout.Width(width),
                    GUILayout.Height(Mathf.Ceil(body.CalcHeight(content, width)) + 3));
            }
        }
    }

    internal static class WorkbenchReviewText
    {
        internal static string Problem(Exception error) => error switch
        {
            InvalidDataException or InvalidOperationException => error.Message,
            FileNotFoundException or DirectoryNotFoundException => "本机记录或依赖已缺失，请保留现有文件，重新打开预检。",
            UnauthorizedAccessException => "无法访问本机候选目录，请检查文件权限和只读状态。",
            IOException => "本机文件被占用或保存失败。请检查空间并关闭其他写入，再重新核对当前版本。",
            _ => "核验遇到异常，请保留文件并查看编辑器日志。"
        };

        internal static IEnumerable<(string title, string value)> Sections(WorkbenchDifference.Review review)
        {
            var row = review.Current;
            if (row.Pairs != null)
            {
                foreach (var pair in row.Pairs)
                {
                    yield return ("−  切换前", pair.before);
                    yield return ("+  切换后", pair.after);
                }
            }
            else
            {
                yield return (review.Switching ? "−  切换前" : "−  原稿", row.Before);
                yield return (review.Switching ? "+  切换后" : "+  草稿", row.After);
            }
            yield return ("改动与来源", row.Label);
            yield return ("范围与风险", review.Summary);
        }

        internal static IEnumerable<string> Blocks(string text)
        {
            const int limit = 1024;
            if (text.Length <= limit) { yield return text; yield break; }
            int start = 0;
            var chars = StringInfo.GetTextElementEnumerator(text);
            while (chars.MoveNext())
            {
                if (chars.ElementIndex - start < limit) continue;
                yield return text.Substring(start, chars.ElementIndex - start);
                start = chars.ElementIndex;
            }
            yield return text.Substring(start);
        }
    }
}
