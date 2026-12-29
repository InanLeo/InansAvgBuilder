using System;
using System.Collections.Generic;
using System.IO;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal sealed class WorkbenchNatashaSandbox : EditorWindow
    {
        private const string Key = "Dialogue Files/Natasha Dream DEMO";
        private static Shadow shadow;
        private static bool touched, released;
        private static double start;
        private static int frame;
        private int tab;
        private bool sound;
        private string[] zh, en;
        private Texture2D background, arrow;
        private string error;

        static WorkbenchNatashaSandbox()
        {
            WorkbenchLocalPreview.Observe += Follow;
            WorkbenchLocalPreview.Closed += ResetShadow;
        }

        [MenuItem("工具/金鱼综合征/设计沙盒/娜塔莎对照")]
        private static void Open() => GetWindow<WorkbenchNatashaSandbox>("娜塔莎 · 设计沙盒");

        private static string[] Read(bool english)
        {
            string key = Key + (english ? "_eng" : "");
            var bytes = File.ReadAllBytes("Assets/_Main/Resources/" + key + ".txt");
            return DialogueSourceEdition.ReadReviewed(key, english ? "en" : "zh-Hans", bytes)
                .Text.Replace("\r\n", "\n").Split('\n');
        }

        private void OnEnable()
        {
            minSize = new Vector2(640, 390);
            try
            {
                zh = Read(false);
                en = Read(true);
                background = Resources.Load<Texture2D>("Graphics/BG Images/Background15");
                arrow = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Main/Graphics/UI/Arrow.png");
                error = null;
            }
            catch { error = "原始版本已改变，暂停对照。"; }
        }

        internal static List<string> Sample(int panel, bool b)
        {
            var c = Read(false);
            var e = Read(true);
            if (panel == 0)
                return new List<string> { c[331], "SetLayerMedia(Background Background15 -l 0 -i true)", c[482] };
            if (panel == 1)
                return new List<string> { c[283], c[289], c[290], b ? e[288] : "", c[292], c[295], c[296], c[297] };
            return new List<string> { c[31], c[58], "wait(2)", c[61], b ? e[62] : "", c[63] };
        }

        private void OnGUI()
        {
            if (error != null) { EditorGUILayout.HelpBox(error, MessageType.Warning); return; }
            if (WorkbenchLocalPreview.Active)
            {
                if (GUILayout.Button("结束对照并重置")) WorkbenchLocalPreview.Stop();
                return;
            }
            tab = GUILayout.Toolbar(tab, new[] { "回握", "借用眼睛", "手机振动" });
            string a = tab == 0 ? "原提示" : tab == 1 ? "静音视频继续" : "音乐继续";
            string b = tab == 0 ? "提示阴影回握" : tab == 1 ? "切回静帧" : "音乐淡出";
            if (tab == 0)
            {
                GUILayout.Label("第 483 行 · " + zh[482], EditorStyles.wordWrappedLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawComparison(false);
                    DrawComparison(true);
                }
                GUILayout.Label("静态示意放大了提示。试读中靠近箭头即可，也可忽略。单击、空格或回车按原规则推进并退出。", EditorStyles.wordWrappedLabel);
            }
            else
            {
                GUILayout.Label(tab == 1 ? zh[290] : zh[61], EditorStyles.wordWrappedLabel);
                GUILayout.Label(tab == 1 ? en[287] : en[61], EditorStyles.wordWrappedLabel);
                GUILayout.Label(tab == 1 ? "中文 292  ·  " + zh[291] : "中文 63  ·  " + zh[62]);
                GUILayout.Label(tab == 1 ? "英文 289  ·  " + en[288] : "英文 63  ·  " + en[62]);
                EditorGUILayout.HelpBox(tab == 1 ? "中文重复指定层，试读略过失败指令。推进后比较视频和静帧。" :
                    "中文停止指令未注册。先播放两秒现有配乐，再振动并对照。", MessageType.Info);
                if (tab == 2) sound = EditorGUILayout.ToggleLeft("本次对照启用项目原声", sound);
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            using (new EditorGUILayout.HorizontalScope())
            {
                void Play(bool second) => WorkbenchLocalPreview.Start(Sample(tab, second),
                    tab == 0 && second ? "grip" : tab == 2 && sound ? "listen" : "control");
                if (GUILayout.Button("A  ·  " + a)) Play(false);
                if (GUILayout.Button("B  ·  " + b)) Play(true);
                if (GUILayout.Button("重置")) { tab = 0; sound = false; ResetShadow(); }
            }
        }

        private void DrawComparison(bool grip)
        {
            var area = GUILayoutUtility.GetAspectRect(16f / 9, GUILayout.Width(position.width * .48f));
            if (background) GUI.DrawTexture(area, background, ScaleMode.ScaleAndCrop);
            EditorGUI.DrawRect(new Rect(area.x, area.yMax - 55, area.width, 55), new Color(0, 0, 0, .64f));
            GUI.Label(new Rect(area.x + 10, area.yMax - 45, area.width - 65, 40), "……娜塔莎握住了我的手都没注意到。", EditorStyles.whiteLabel);
            if (!arrow) return;
            var icon = new Rect(area.xMax - 44, area.yMax - 41, 29, 29);
            var tint = GUI.color;
            if (grip)
            {
                GUI.color = new Color(.5f, .82f, .92f, .55f);
                GUI.DrawTexture(new Rect(icon.x + 5, icon.y + 3, 29, 29), arrow);
            }
            GUI.color = tint;
            GUI.DrawTexture(icon, arrow);
        }

        internal static Vector2 Offset(Vector2 delta, float elapsed)
        {
            float weight = Mathf.SmoothStep(0, 1, elapsed / .1f) * Mathf.SmoothStep(1, 0, (elapsed - .26f) / .28f);
            return Vector2.ClampMagnitude(delta * .12f, 5) * weight * Mathf.Clamp01((100 - delta.magnitude) / 30);
        }

        private static void ResetShadow()
        {
            if (shadow) DestroyImmediate(shadow);
            shadow = null;
            touched = released = false;
            frame = -1;
        }

        private static void Follow(DialogueSystem game)
        {
            if (WorkbenchLocalPreview.Mode != "grip" || frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (!game.prormpt.isShowing || DialogueSystemInspector.Owner(game) != "对白" ||
                Mouse.current == null || !Application.isFocused)
            {
                ResetShadow();
                return;
            }
            if (released) return;
            var icon = game.prormpt.GetComponentInChildren<Image>();
            if (!icon) return;
            var box = game.conversationManager.architect.tmpro.rectTransform;
            var camera = icon.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : icon.canvas.worldCamera;
            var pointer = Mouse.current.position.ReadValue();
            bool inside = RectTransformUtility.RectangleContainsScreenPoint(box, pointer, camera);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(icon.rectTransform, pointer, camera, out var delta);
            if (!inside || delta.magnitude >= 100)
            {
                if (touched) { ResetShadow(); released = true; }
                return;
            }
            if (!touched)
            {
                touched = true;
                start = Time.unscaledTimeAsDouble;
                shadow = icon.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(.46f, .76f, .9f, .45f);
            }
            float elapsed = (float)(Time.unscaledTimeAsDouble - start);
            if (elapsed >= .54f) { ResetShadow(); released = true; return; }
            if (shadow) shadow.effectDistance = Offset(delta, elapsed);
        }
    }
}
