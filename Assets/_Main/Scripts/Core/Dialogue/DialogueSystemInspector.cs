#if UNITY_EDITOR
using History;
using UnityEditor;
using UnityEngine;
using VISUALNOVEL;

namespace DIALOGUE
{
    [CustomEditor(typeof(DialogueSystem))]
    public sealed class DialogueSystemInspector : Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var game = (DialogueSystem)target;
            if (!Application.isPlaying || game != DialogueSystem.instance || game.conversationManager == null)
                return;

            var text = game.conversationManager.architect;
            var reader = game.autoReader;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("阅读状态（只读）", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("当前会话", VNManager.Session.GetHashCode().ToString("X8"));
            EditorGUILayout.LabelField("输入归属", Owner(game));
            EditorGUILayout.LabelField("等待原因", WaitReason(game));
            EditorGUILayout.LabelField("文字倍率（设置）", text.speedMultiplier.ToString("0.###"));
            EditorGUILayout.LabelField("角色基础速度 × 分段倍率", $"{text.baseSpeed:0.###} × {text.CharacterMod:0.###}");
            EditorGUILayout.LabelField("合成文字速度", $"{text.baseSpeed * text.speedMultiplier * text.CharacterMod:0.###}");
            if (reader == null)
                return;

            if (VN_Configuration.activeConfig != null)
                EditorGUILayout.LabelField("自动阅读偏好（设置）", VN_Configuration.activeConfig.dialogueAutoReadSpeed.ToString("0.###"));
            EditorGUILayout.LabelField("剧本快读倍率（固定）", reader.speed.ToString("0.###"));
            EditorGUILayout.LabelField("本次阅读等待", Interval(reader));
            EditorGUILayout.LabelField("下次自动阅读等待（秒）", reader.AutoDelay.ToString("0.###"));
            EditorGUILayout.HelpBox("显字结束后按当前设置计时。慢速 3 秒，默认 1.5 秒，快速 0.5 秒。快进间隔固定为 0.05 秒。", MessageType.None);
        }

        public static string Owner(DialogueSystem game)
        {
            if (!game.Inputs.HasFocus) return "失去焦点";
            if (UIConfirmationMenu.instance != null && UIConfirmationMenu.instance.IsOpen) return "确认框";
            if (VNMenuManager.instance != null && VNMenuManager.instance.IsOpen) return "菜单";
            var history = HistoryManager.instance;
            if (history != null && history.logManager != null && history.logManager.isOpen) return "历史日志";
            if (ChoicePanel.instance != null && ChoicePanel.instance.isWaitingOnUserChoice) return "选项";
            if (InputPanel.instance != null && InputPanel.instance.isWaitingOnUserInput) return "文本输入";
            return history != null && history.isViewHistory ? "历史回看" : "对白";
        }

        public static string WaitReason(DialogueSystem game)
        {
            var manager = game.conversationManager;
            if (game.Inputs.ReadingPaused) return Owner(game);
            if (game.Inputs.WaitingForRelease) return "等待确认键松开";
            if (HistoryManager.instance != null && HistoryManager.instance.isViewHistory) return "等待历史导航";
            if (manager.isWaitingOnAutuTimer) return "脚本延时";
            if (manager.architect.isBuilding) return "文字显示中";
            if (game.autoReader != null && game.autoReader.ScheduledDelay.HasValue) return "阅读计时";
            if (manager.isOnLogicalLine) return "逻辑行执行中";
            if (game.prormpt.isShowing) return "等待确认";
            return manager.isRunning ? "执行中" : "空闲";
        }

        public static string Interval(AutoReader reader)
        {
            if (!reader.ScheduledDelay.HasValue) return "暂无计时";
            string mode = reader.QuickDelay ? "快读" : "自动";
            float delay = reader.ScheduledDelay.Value;
            if (float.IsInfinity(delay)) return mode + "（无限等待）";
            return $"{mode} {delay:0.###} 秒";
        }
    }
}
#endif
