using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchAudioAssets;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    [CustomEditor(typeof(GoldfishAudioBank))]
    internal sealed class AudioBankInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var bank = (GoldfishAudioBank)target;
            GUILayout.Label($"第 {bank.revision} 版 · {bank.sounds.Count} 条声音");
            if (GUILayout.Button("打开音频库")) WorkbenchAudioBankWindow.Open();
        }
    }

    internal sealed class WorkbenchAudioBankWindow : EditorWindow
    {
        [SerializeField] private GoldfishAudioBank copy;
        [SerializeField] private string fingerprint, selection;
        private string query = "", message = "";
        private int filter;
        private Vector2 left, right;
        private AudioClip addition;
        private string[] unregistered;
        private bool showMissing, placeholdersOnly;

        [MenuItem("工具/金鱼综合征/音频库")]
        private static void ShowBank() => Open();

        internal static void Open(string id = null)
        {
            var window = GetWindow<WorkbenchAudioBankWindow>();
            if (!string.IsNullOrEmpty(id))
            {
                window.selection = id;
                window.placeholdersOnly = window.showMissing = false;
                window.query = "";
                window.filter = 0;
            }
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("音频库");
            minSize = new Vector2(670, 435);
            saveChangesMessage = "是否仅保存音频库修改？不改剧本、素材和工作稿。";
            if (!copy && Saved) Reload();
            Undo.undoRedoPerformed += Changed;
        }

        private void OnDisable() => Undo.undoRedoPerformed -= Changed;
        private void OnDestroy()
        {
            if (WorkbenchLocalPreview.Active && WorkbenchLocalPreview.Mode == "bank") WorkbenchLocalPreview.Stop();
            if (copy) DestroyImmediate(copy);
        }

        private static string Fingerprint(string path = PathName) => WorkbenchExchange.Hash(File.ReadAllBytes(path));
        private void Reload()
        {
            if (copy) DestroyImmediate(copy);
            copy = Instantiate(Saved);
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.name = Saved.name;
            selection ??= copy.sounds.FirstOrDefault()?.id;
            fingerprint = Fingerprint();
            unregistered = null;
            hasUnsavedChanges = false;
        }

        private void Changed()
        {
            if (!copy) return;
            hasUnsavedChanges = !Saved || JsonUtility.ToJson(copy) != JsonUtility.ToJson(Saved);
            unregistered = null;
            Repaint();
        }

        private void Act(Action action)
        {
            try { action(); }
            catch (Exception error) { message = error.Message; }
        }

        private void Change(string label, Action edit)
        {
            Undo.RegisterCompleteObjectUndo(copy, label);
            edit();
            EditorUtility.SetDirty(copy);
            Changed();
        }

        internal static void Prepare(GoldfishAudioBank next, GoldfishAudioBank current)
        {
            var catalog = new WorkbenchCatalog();
            Require(current.sounds.All(s => next.Find(s.id) != null), "不能移除已有身份，可选择停用。");
            foreach (var s in next.sounds)
            {
                string error = Problem(s, catalog);
                Require(next.Find(s.id) != null && s.Valid && (!s.enabled || error == null),
                    s.title + " · " + (error ?? "资源身份重复"));
                var old = current.Find(s.id);
                s.revision = old?.revision ?? 1;
                if (old != null && JsonUtility.ToJson(old) != JsonUtility.ToJson(s)) s.revision++;
            }
            next.revision = current.revision + 1;
        }

        public override void SaveChanges()
        {
            fingerprint = SaveBank(Saved, copy, fingerprint);
            base.SaveChanges();
            message = "已仅保存音频库 · 第 " + copy.revision + " 版";
        }

        internal static string SaveBank(GoldfishAudioBank asset, GoldfishAudioBank copy, string expected)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            Require(!EditorApplication.isPlayingOrWillChangePlaymode && !WorkbenchExchange.IsReceiver && asset &&
                File.Exists(path) && expected == Fingerprint(path) && !EditorUtility.IsDirty(asset),
                "音频库已变化或不可写。请先核对磁盘版本。");
            var candidate = Instantiate(copy);
            var previous = JsonUtility.ToJson(asset);
            bool touched = false;
            try
            {
                Prepare(candidate, asset);
                Require(AssetDatabase.IsOpenForEdit(asset) && !new FileInfo(path).IsReadOnly && expected == Fingerprint(path),
                    "音频库只读或已更改。");
                touched = true;
                asset.sounds = candidate.sounds;
                asset.revision = candidate.revision;
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                string written = Fingerprint(path);
                Require(!EditorUtility.IsDirty(asset) && written != expected, "音频库未能保存。");
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(asset), copy);
                return written;
            }
            catch
            {
                if (touched && Fingerprint(path) == expected)
                {
                    JsonUtility.FromJsonOverwrite(previous, asset);
                    EditorUtility.ClearDirty(asset);
                }
                throw;
            }
            finally { DestroyImmediate(candidate); }
        }

        private void Register(BankSound sound)
        {
            Change("登记声音", () => copy.sounds.Add(sound));
            selection = sound.id;
            query = "";
            filter = 0;
            addition = null;
            showMissing = false;
        }

        internal static void Audition(BankSound sound)
        {
            string error = Problem(sound, new WorkbenchCatalog());
            Require(error == null && sound.enabled, error ?? "请先启用此声音。");
            var cue = new BankCue { kind = sound.kind, sound = sound.id };
            WorkbenchLocalPreview.Start(new List<string> { cue.Command(), "narrator \"试听中 · 继续或点击停止试听退出\"" }, "bank", sound);
        }

        private void OnGUI()
        {
            if (WorkbenchLocalPreview.Active)
            {
                if (GUILayout.Button("停止试听并返回编辑", GUILayout.Height(36))) WorkbenchLocalPreview.Stop();
                return;
            }
            if (!copy || WorkbenchExchange.IsReceiver || EditorApplication.isPlayingOrWillChangePlaymode)
            { GUILayout.Label("请在创作工程的编辑模式检查音频库。"); return; }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label($"第 {copy.revision} 版 · {copy.sounds.Count} 条", EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                    if (GUILayout.Button("仅保存音频库", EditorStyles.toolbarButton)) Act(SaveChanges);
                if (GUILayout.Button("撤销", EditorStyles.toolbarButton)) Undo.PerformUndo();
                if (GUILayout.Button("重做", EditorStyles.toolbarButton)) Undo.PerformRedo();
                if (GUILayout.Button("重新载入", EditorStyles.toolbarButton) && (!hasUnsavedChanges ||
                    EditorUtility.DisplayDialog("重新载入", "放弃音频库未保存的修改？", "放弃并载入", "取消"))) Reload();
                if (GUILayout.Button("核查声音", EditorStyles.toolbarButton)) Act(() => WorkbenchAudioReport.Open(copy));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Clamp(position.width * .35f, 230, 375))))
                {
                    placeholdersOnly = GUILayout.Toggle(placeholdersOnly,
                        $"只看待替换 · PLACEHOLDER  {copy.sounds.Count(s => s.ReplacementRequired)}", "Button");
                    query = EditorGUILayout.TextField(query, EditorStyles.toolbarSearchField);
                    filter = GUILayout.Toolbar(filter, new[] { "全部", "音效", "环境声", "音乐", "语音" });
                    using (var scroll = new EditorGUILayout.ScrollViewScope(left))
                    {
                        left = scroll.scrollPosition;
                        foreach (var s in copy.sounds.Where(s => (filter == 0 || filter == 1 + (int)s.kind) && (!placeholdersOnly || s.ReplacementRequired) && Matches(s, query)))
                        {
                            string label = (selection == s.id ? "▶ " : "") + (s.enabled ? "" : "已停用 · ") + Display(s);
                            if (GUILayout.Button(new GUIContent(label, s.resource), EditorStyles.wordWrappedLabel))
                            { selection = s.id; right = Vector2.zero; }
                        }
                    }
                    addition = (AudioClip)EditorGUILayout.ObjectField(addition, typeof(AudioClip), false);
                    using (new EditorGUI.DisabledScope(!addition))
                        if (GUILayout.Button("登记所选素材")) Act(() => Register(Create(addition)));
                    if (GUILayout.Button("扫描未登记资源")) Act(() =>
                    {
                        unregistered = Paths().Where(p => copy.sounds.All(s => s.guid != AssetDatabase.AssetPathToGUID(p))).ToArray();
                        showMissing = true;
                    });
                }
                using (var scroll = new EditorGUILayout.ScrollViewScope(right))
                {
                    right = scroll.scrollPosition;
                    if (showMissing && unregistered != null)
                    {
                        GUILayout.Label($"未登记资源 · {unregistered.Length}");
                        foreach (string path in unregistered)
                            if (GUILayout.Button("登记  " + WorkbenchCatalog.Key(path))) Act(() =>
                                Register(Create(AssetDatabase.LoadAssetAtPath<AudioClip>(path))));
                        if (GUILayout.Button("返回条目")) showMissing = false;
                    }
                    else if (copy.Find(selection) is BankSound sound) DrawEntry(sound);
                }
            }
            GUILayout.Label(message, EditorStyles.helpBox);
        }

        private void DrawEntry(BankSound sound)
        {
            GUILayout.Label("资源与默认播放", EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(sound.id, GUILayout.Height(18));
            GUILayout.Label("原键  " + sound.legacyKey + "   ·   第 " + sound.revision + " 版", EditorStyles.miniLabel);
            GUILayout.Label(sound.resource, EditorStyles.wordWrappedLabel);
            var old = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(sound.guid));
            if (!old) EditorGUILayout.HelpBox("原素材已丢失，可重新绑定或停用此记录。", MessageType.Warning);
            if (sound.ReplacementRequired)
                EditorGUILayout.HelpBox("PLACEHOLDER · 待替换，仅可在编辑器试听。将正式 Resources 素材拖至下方即可替换，保留身份和播放参数。保存库后请在工作稿重新核对版本。", MessageType.Warning);
            var clip = (AudioClip)EditorGUILayout.ObjectField(sound.ReplacementRequired ? "替换占位音" : "声音素材", old, typeof(AudioClip), false);
            if (clip && (clip != old || !sound.ReplacementRequired && WorkbenchCatalog.Key(AssetDatabase.GetAssetPath(clip)) != sound.resource &&
                GUILayout.Button("使用原素材的新路径")))
                Act(() => Change("重新绑定声音", () => Bind(sound, clip)));
            var next = JsonUtility.FromJson<BankSound>(JsonUtility.ToJson(sound));
            EditorGUI.BeginChangeCheck();
            next.title = EditorGUILayout.TextField("名称", next.title);
            next.tags = EditorGUILayout.TextField("标签", next.tags);
            next.enabled = EditorGUILayout.Toggle("启用", next.enabled);
            next.kind = (BankKind)EditorGUILayout.Popup("分类", (int)next.kind, Kinds);
            if (next.kind == BankKind.Ambience) next.layer = EditorGUILayout.Popup("环境层", next.layer, Layers);
            if (next.Channel < 0) next.limit = EditorGUILayout.IntSlider("最大并发", next.limit, 1, 16);
            next.loop = EditorGUILayout.Toggle("循环", next.loop);
            next.volume = EditorGUILayout.Slider("目标音量", next.volume, 0, 1);
            next.pitch = EditorGUILayout.Slider("音高", next.pitch, .1f, 3);
            next.fadeIn = EditorGUILayout.FloatField("淡入（秒）", next.fadeIn);
            if (next.fadeIn > 0) next.startVolume = EditorGUILayout.Slider("起始音量", next.startVolume, 0, 1);
            next.fadeOut = EditorGUILayout.FloatField("停止淡出（秒）", next.fadeOut);
            if (EditorGUI.EndChangeCheck()) Change("修改声音默认值", () => copy.sounds[copy.sounds.IndexOf(sound)] = next);
            GUILayout.Label("试听使用当前修改，启动独立试读。淡变范围 0 至 120 秒。旧指令保留原参数。", EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("试听")) Act(() => Audition(next));
                if (GUILayout.Button("引用与影响")) Act(() => WorkbenchAudioReport.Open(copy, null, next.id));
                if (GUILayout.Button("新建变体"))
                {
                    next = JsonUtility.FromJson<BankSound>(JsonUtility.ToJson(next));
                    next.id = "aud_" + Guid.NewGuid().ToString("N");
                    next.title += " · 变体";
                    next.legacyKey = "";
                    next.revision = 1;
                    Register(next);
                }
            }
        }
    }
}
