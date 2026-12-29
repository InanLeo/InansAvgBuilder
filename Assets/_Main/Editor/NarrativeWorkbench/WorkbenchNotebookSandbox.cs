using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // A review-only fixture, outside Assets and the authoring store. Never accept arbitrary script commands.
    [Serializable]
    internal sealed class NotebookFixture
    {
        public const string PathName = "Library/GoldfishNotebookReview/Honda-R3-PENDING.json";
        private const string Digest = "85E728AE5C8398842F0C38394F4CD9F911799CDAA6BFB360A7A131BE9FAA1C00";
        [Serializable]
        public sealed class Line
        {
            public string speaker = "", text = "", source = "", digest = "";
            public string Script => speaker + " \"" + text + "\"";
            public string Quote => (speaker switch { "Honda" => "本多", "Yuri" => "侑里",
                "Natasha" => "娜塔莎", "Touko" => "栖川", _ => "旁白" }) + "　" + text;
        }
        public string revision = "", status = "", d10 = "", addendum = "";
        public Line[] source = null, c = null;
        public Line a = null, b = null, listen = null, d = null, last = null, neutral = null, other = null;
        public string[] titles = null, notes = null, next = null;

        internal static NotebookFixture Read(byte[] bytes)
        {
            Require(WorkbenchExchange.Hash(bytes) == Digest, "待审数据已变化，请核对侑里与复诊原话及署名。");
            var f = JsonUtility.FromJson<NotebookFixture>(System.Text.Encoding.UTF8.GetString(bytes));
            Require(f.status == "NON-CANON / PENDING" && f.source.Length == 27 &&
                f.d10 == "2024-11-12T16:45:56.866Z", "样片来源版本不符。");
            for (int i = 21; i < 27; i++)
                Require(f.source[i].source.EndsWith(".P" + (136 + i), StringComparison.Ordinal) &&
                    f.source[i].speaker == (i % 2 == 1 ? "Honda" : "Natasha"), $"复诊第 {136 + i} 段签名不符。");
            return f;
        }

        internal string Quote(int entry)
        {
            int[][] rows = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 11, 12, 13, 14 }, new[] { 21, 22 },
                new[] { 22, 23, 24, 25, 26 } };
            return string.Join("\n\n", rows[entry].Select(i => source[i].Quote));
        }
    }

    internal sealed class NotebookRun
    {
        internal enum Route { Changed, Control, NoVisit }
        internal readonly Route route;
        internal readonly NotebookFixture data;
        internal readonly List<string> lines = new();
        internal readonly int yuri, a, b, c, pause, end;
        internal int at = -1, entry, epoch;
        internal bool open, quotes;
        internal bool HasVisit => route != Route.NoVisit && at >= a;
        internal bool Changed => HasVisit && route == Route.Changed && at >= b;
        internal bool Supplement => Changed && at == end;
        internal bool CheckingSource => Changed && (at == c + 2 || at == c + 3);
        internal bool Available => at >= yuri && (at <= 21 || at == a || at == b || CheckingSource || at == end);
        internal string Note => entry == 3 && Changed ? data.notes[3].Replace("我用", "她用") : data.notes[entry];

        internal NotebookRun(NotebookFixture fixture, Route version)
        {
            data = fixture;
            route = version;
            lines.Add("SetLayerMedia(Background Background05 -l 0 -i true)");
            lines.AddRange(data.source.Take(version == Route.NoVisit ? 21 : 27).Select(l => l.Script));
            yuri = 19;
            a = lines.Count;
            if (version == Route.NoVisit)
            {
                b = a;
                lines.Add(data.other.Script);
            }
            else
            {
                lines.Add(data.a.Script);
                // Neutral review boundary only. Keep the same gap in both versions.
                lines.Add("SetLayerMedia(Background Shot00 -l 0 -i true)");
                lines.Add("narrator \"评审样片 · 非正史　　场次间隔\"");
                lines.Add("narrator \"另一场会面前。\"");
                lines.Add(lines[0]);
                b = lines.Count;
                lines.Add(data.b.Script);
                if (version == Route.Changed) lines.AddRange(data.c.Select(l => l.Script));
                lines.Add(data.listen.Script);
                if (version == Route.Changed) lines.Add(data.d.Script);
                lines.Add((version == Route.Changed ? data.last : data.neutral).Script);
            }
            end = lines.Count - 1;
            c = Math.Min(b + 1, end);
            pause = version == Route.Changed ? end - 1 : end;
        }

        internal void Enter(int position, bool restore = false)
        {
            if (!restore && at == position) return;
            at = position;
            epoch++;
            open = quotes = false;
            entry = HasVisit ? 3 : 0;
        }

        internal bool Toggle(int expected, bool ready)
        {
            if (epoch != expected || !ready || !Available) return false;
            open = !open;
            quotes = false;
            epoch++;
            return true;
        }

        internal void Move(int expected, int to)
        {
            if (expected != epoch || !open || to < 0 || to >= (HasVisit ? 4 : 2)) return;
            entry = to;
            quotes = false;
            epoch++;
        }
    }

    internal sealed partial class WorkbenchNotebookSandbox : EditorWindow
    {
        internal const string Mode = "notebookR3";
        private const string Key = "Goldfish.Sandbox.Notebook";
        internal static NotebookRun run;
        private static NotebookRun.Route Version => (NotebookRun.Route)SessionState.GetInt(Key, 0);
        private int choice;
        private string message;
        private Vector2 scroll;
        private static bool Current => WorkbenchLocalPreview.Active && WorkbenchLocalPreview.Mode == Mode;

        [InitializeOnLoadMethod]
        private static void ConnectNotebook()
        {
            WorkbenchLocalPreview.Observe += Observe;
            WorkbenchLocalPreview.Closed += Cleanup;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode && Current) Cleanup();
            };
        }

        [MenuItem("工具/金鱼综合征/设计沙盒/本多的笔记（待审）")]
        private static void Open() => GetWindow<WorkbenchNotebookSandbox>("本多的笔记 · 非正史");

        private static NotebookRun Load(NotebookRun.Route version) =>
            new(NotebookFixture.Read(File.ReadAllBytes(NotebookFixture.PathName)), version);

        internal static void Launch(NotebookRun.Route version)
        {
            var sample = Load(version);
            SessionState.SetInt(Key, (int)version);
            WorkbenchLocalPreview.Start(sample.lines, Mode);
        }

        internal static void Restore(DialogueSystem game, int index, NotebookRun.Route route)
        {
            Require(Current && game && index > 0 && DialogueSystemInspector.Owner(game) is "对白" or "失去焦点", "隔离样片尚未启动。");
            var next = Load(route);
            Require(index <= next.end, "恢复点不属于此版本。");
            Release(game);
            if (game.autoReader.isOn) game.autoReader.Disable();
            game.conversationManager.architect.Stop();
            var history = History.HistoryManager.instance;
            if (history)
            {
                history.logManager.Close();
                history.history.Clear();
                history.logManager.Clear();
            }
            run = next;
            run.Enter(index, true);
            SessionState.SetInt(Key, (int)route);
            // A jump from the review interlude must not leave the black card over the restored shot.
            if (index <= run.a || index >= run.b)
                GraphicPanelManager.instance.GetPanel("Background").GetLayer(0, true)
                    .SetTexture(FilePaths.resources_backgroundImages + "Background05", immediate: true);
            game.Say(new Conversation(run.lines, index));
        }

        private void OnGUI()
        {
            using var pane = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = pane.scrollPosition;
            GUILayout.Label("本多的笔记   ·   NON-CANON / 待审", EditorStyles.boldLabel);
            GUILayout.Label("独立片段对照，使用中文原句；场次、速记和后续反应均为样例。只在本次预演中恢复，不读写玩家记录。", EditorStyles.wordWrappedLabel);
            if (Current && GUILayout.Button("停止预演")) { WorkbenchLocalPreview.Stop(); return; }
            try
            {
                if (!Current)
                {
                    if (!File.Exists(NotebookFixture.PathName))
                    {
                        GUILayout.Label("缺少独立评审数据。选择本次 Honda-R3-PENDING.json，核验后只写入 Library。", EditorStyles.helpBox);
                        if (GUILayout.Button("载入待审样例"))
                        {
                            string path = EditorUtility.OpenFilePanel("选择笔记评审数据", "", "json");
                            if (path != "")
                            {
                                byte[] bytes = WorkbenchLocaleJournal.Read(path, 65536);
                                NotebookFixture.Read(bytes);
                                Directory.CreateDirectory(Path.GetDirectoryName(NotebookFixture.PathName));
                                using var output = File.Open(NotebookFixture.PathName, FileMode.CreateNew);
                                output.Write(bytes, 0, bytes.Length);
                            }
                        }
                    }
                    else
                    {
                        choice = GUILayout.Toolbar(choice, new[] { "后期变化", "保留初记", "未经复诊" });
                        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || WorkbenchLocalPreview.Active))
                            if (GUILayout.Button("从头连续读", GUILayout.Height(30)))
                            {
                                message = null;
                                Launch((NotebookRun.Route)choice);
                            }
                    }
                }
                else if (run != null)
                {
                    var game = DialogueSystem.instance;
                    GUILayout.Label($"模拟点 · {run.at} / {run.end}  ·  " + new[] { "后期变化", "保留初记", "未经复诊" }[(int)run.route]);
                    void Point(string label, int pos)
                    {
                        if (GUILayout.Button(label)) Restore(game, pos, run.route);
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Point("重置", 1);
                        Point("侑里", run.yuri);
                        if (run.route != NotebookRun.Route.NoVisit)
                        {
                            Point("初记", run.a);
                            Point("再读", run.b);
                            Point("见面", run.c);
                            Point("落笔前", run.pause);
                        }
                        Point("回查", run.end);
                    }
                    if (GUILayout.Button("同段切换对照"))
                    {
                        var route = run.route == NotebookRun.Route.Changed ? NotebookRun.Route.Control : NotebookRun.Route.Changed;
                        var target = Load(route);
                        Restore(game, run.at == run.end ? target.end : Math.Max(1, Math.Min(run.at, target.c)), route);
                    }
                    if (GUILayout.Button("恢复到未经复诊的分支")) Restore(game, 22, NotebookRun.Route.NoVisit);
                }
                GUILayout.Label("普通等待时可单击或按 N 查阅，也可以全程不打开。Tab 切换人物，左右换则，Q 查看原话，上下滚动，Esc 合上。", EditorStyles.wordWrappedMiniLabel);
                GUILayout.Label("引文来自侑里咨询与报告、复诊 ¶157–162。英文章节未纳入样片。", EditorStyles.wordWrappedMiniLabel);
            }
            catch (Exception e) { message = e.Message; }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
        }
    }
}
