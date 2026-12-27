using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using COMMANDS;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using Object = UnityEngine.Object;
using Transfer = Goldfish.Narrative.Editor.WorkbenchExchange.Ticket;

namespace Goldfish.Narrative.Editor
{
    internal static partial class WorkbenchGameRoute
    {
        private static WorkbenchSceneClip clip;
        private static TextAsset temporaryText;
        private static string[] clipLines;
        private static int lastStop = -1, nextImage;
        private static readonly List<Texture2D> ownedBoards = new();
        private static HistoryNavigation[] navigation;
        private static bool[] historyState;
        private static string sceneFailure;
        internal static int BoundImages => nextImage;

        internal static void StartScene(Transfer ticket)
        {
            if (Isolation() is string problem) throw new InvalidOperationException(problem);
            var menu = CheckMenu();
            Launch(new Request
            {
                key = ticket.source, locale = Locale, line = ticket.handoff, segment = 1, selected = ticket.selected,
                sourceVersion = ticket.candidate, id = ticket.id, runtime = ticket.runtime, modules = LoadedModules,
                sceneRequest = JsonUtility.ToJson(ticket)
            }, menu);
        }

        private static void EnterScene()
        {
            if (Isolation() is string error) throw new InvalidOperationException(error);
            var ticket = JsonUtility.FromJson<Transfer>(target.sceneRequest);
            if (target.id != ticket.id || target.sourceVersion != ticket.candidate || target.modules != LoadedModules ||
                target.runtime != ticket.runtime || target.locale != Locale || target.line != ticket.handoff ||
                !WorkbenchExchange.IsReceiver) throw new InvalidOperationException("场景选段的接收工程或程序版本不符。");
            clip = WorkbenchExchange.VerifyScene(ticket, true);
            clipLines = clip.Verify(ticket.id);
            sceneFailure = null;
            nextImage = 0;
            lastStop = -1;
            WorkbenchDraftPlay.Bind(target);
        }

        // Called by the existing sceneLoaded hook after Awake, before VNManager.Start.
        // No asset import, file lookup by placeholder name, origin or ledger binding.
        internal static TextAsset AttachScene(Request plan)
        {
            if (!ReferenceEquals(plan, target) || clip == null || temporaryText ||
                LocalizationSettings.SelectedLocale.Identifier.Code != Locale || !CommandManager.instance ||
                !clipLines.SequenceEqual(clip.Verify(plan.id)))
                throw new InvalidDataException("运行环境或镜头命令已变化，取消试演。");
            clip.CheckSaved(true);
            string scope = "director" + plan.id;
            var db = CommandManager.instance.CreateSubDataBase(scope);
            if (db.HasCommand("show")) throw new InvalidDataException("本次画面命令已使用。");
            db.AddCommand("show", new Func<string, IEnumerator>(ShowImage));
            navigation = Object.FindObjectsByType<HistoryNavigation>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            historyState = navigation.Select(n => n.disableHistory).ToArray();
            foreach (var n in navigation) n.disableHistory = true;
            temporaryText = new TextAsset(string.Join("\n", clipLines)) { name = scope, hideFlags = HideFlags.HideAndDontSave };
            if (Resources.Load<TextAsset>(FilePaths.resources_dialogueFiles + scope))
                throw new InvalidDataException("场景稿与已导入资源重名。");
            Debug.Log($"DIRECTOR_SCENE attached request={plan.id} commands={clipLines.Length} persisted=false");
            return temporaryText;
        }

        private static IEnumerator ShowImage(string token)
        {
            Coroutine fade = null;
            try
            {
                if (target == null || !target.Scene || clip == null || !temporaryText || Isolation() != null ||
                    !WorkbenchDraftPlay.MenusLocked) throw new InvalidOperationException("图片指令已过期。");
                var shot = clip.shots.Where(x => !x.Speech).ElementAt(nextImage);
                var story = DialogueSystem.instance.conversationManager;
                if (shot.Token != token || story.conversation?.Origin != null ||
                    !ReferenceEquals(clip.shots[story.conversationProgress], shot) ||
                    !story.conversation.GetLines().SequenceEqual(clipLines))
                    throw new InvalidOperationException("画面槽的会话、次序或执行身份已变化。");
                var s = shot.slots.Single();
                var manager = GraphicPanelManager.instance;
                var layer = manager.GetPanel(s.panel)?.GetLayer(s.layer, true);
                if (layer == null) throw new InvalidOperationException("找不到真实演出图层。");
                var image = shot.Resolve();
                if (s.image == "") ownedBoards.Add(image);
                string path = "Director/" + target.id + "/" + token;
                fade = layer.SetTexture(image, s.speed, shot.Mask(), path, s.immediate);
                var ownerImage = layer.currentGraphic;
                if (ownerImage == null || ownerImage.isVideo || ownerImage.graphicPath != path ||
                    !ownerImage.renderer || ownerImage.renderer.material.GetTexture("_MainTex") != image)
                    throw new InvalidOperationException("当前图片没有绑定到预期画面。");
                ++nextImage;
                var request = target;
                if (!s.immediate && fade != null)
                    CommandManager.instance.AddTerminationActionToCurrentProcess(() =>
                    {
                        if (target != request || !manager || layer.currentGraphic != ownerImage || !ownerImage.renderer ||
                            ownerImage.graphicPath != path || ownerImage.renderer.texture == image) return;
                        manager.StopCoroutine(fade);
                        layer.SetTexture(image, filePath: path, immediate: true);
                    });
                Debug.Log($"DIRECTOR_SCENE image line={shot.number} owner={path} plate={s.plate} real={s.image} speed={s.speed} immediate={s.immediate}");
            }
            catch (Exception ex) { sceneFailure = ex.Message; }
            if (fade != null) yield return fade;
        }

        private static void ObserveScene(DialogueSystem game, ConversationManager story)
        {
            if (sceneFailure != null) { Fail(sceneFailure); return; }
            if (story?.conversation == null)
            {
                if (loaded)
                {
                    if (lastStop == clip.shots.Length - 1) EditorApplication.ExitPlaymode();
                    else Fail("选段提前结束。");
                }
                return;
            }
            owner ??= story.conversation;
            int index = story.conversationProgress;
            if (clip == null || !temporaryText || story.conversation != owner || owner.Origin != null ||
                story.CurrentSegment.HasValue || story.isOnLogicalLine || !owner.GetLines().SequenceEqual(clipLines) ||
                LocalizationSettings.SelectedLocale.Identifier.Code != Locale || !WorkbenchDraftPlay.MenusLocked ||
                navigation.Any(n => !n || !n.disableHistory) || index < lastStop || index < 0 || index >= clip.shots.Length)
            { Fail("选段会话、语言、顺序或隔离状态已改变。"); return; }
            loaded = true;
            if (!Reached)
            {
                input ??= new WorkbenchInputFence();
                if (!input.Owned) { Fail("试演输入被接管。"); return; }
                if (input.Held) { WorkbenchDraftPlay.View.Label("请先松开确认键"); return; }
            }
            var shot = clip.shots[index];
            if (!shot.Speech || index == lastStop || !Presented(game, story)) return;
            if (story.architect.currentText != shot.body || clip.shots.Take(index).Count(x => !x.Speech) != nextImage ||
                clip.shots.Skip(lastStop + 1).Take(index - lastStop - 1).Any(x => x.Speech))
            { Fail("实际显示的正文或画面顺序不符，未核对本次选段。"); return; }
            if (Isolation() != null) { Fail("试演存储隔离已失效。"); return; }
            lastStop = index;
            WorkbenchExchange.SceneReached(target, shot.number);
            WorkbenchDraftPlay.View.Label($"第 {shot.number} 行 · 手动确认" + (index == clip.shots.Length - 1 ? "，再确认结束" : ""));
            Report($"场景稿第 {shot.number} 行已显示 · 无已读身份。请在游戏视图继续。");
            Debug.Log($"DIRECTOR_SCENE displayed line={shot.number} slotCount={nextImage} origin=none");
            deadline = EditorApplication.timeSinceStartup + 300;
            if (Reached) return;
            input.Dispose();
            input = null;
            SessionState.SetBool(Token + "Reached", true);
            if (!Application.isBatchMode && EditorApplication.isFocused) GameView(true);
        }

        internal static void ReleaseScene()
        {
            if (clip == null) return;
            if (navigation != null)
                for (int i = 0; i < navigation.Length; i++) if (navigation[i]) navigation[i].disableHistory = historyState[i];
            navigation = null;
            historyState = null;
            clip = null;
            clipLines = null;
            foreach (var texture in ownedBoards) if (texture) Object.Destroy(texture);
            ownedBoards.Clear();
            if (temporaryText) Object.Destroy(temporaryText);
            temporaryText = null;
        }
    }

    internal sealed partial class WorkbenchSceneWindow
    {
        private bool narrator = true;
        private Transfer tracking;
        private WorkbenchExchange.Transfer transfer;
        private string transportError = "";
        private double refresh;

        internal Transfer SendSelection(int from, int to, bool temporary, bool confirm)
        {
            var ticket = WorkbenchExchange.SceneRequest(draft, from, to, temporary);
            if (confirm && !EditorUtility.DisplayDialog("确认独立试演", ticket.Summary, "发送选段", "取消")) return null;
            WorkbenchExchange.SendScene(ticket, draft);
            if (owner) owner.RestoreTracking();
            refresh = 0;
            notice = $"已发送 {ticket.id.Substring(0, 8)} · 请在独立工程点击「接收试演」。";
            return ticket;
        }

        private void OnInspectorUpdate()
        {
            if (!WorkbenchExchange.PairedProject || WorkbenchExchange.IsReceiver || EditorApplication.timeSinceStartup < refresh) return;
            refresh = EditorApplication.timeSinceStartup + .75;
            try
            {
                tracking = WorkbenchExchange.Tracked();
                transfer = tracking != null ? WorkbenchExchange.Progress(tracking) : WorkbenchExchange.Transfer.Missing;
                transportError = "";
            }
            catch (Exception ex) { transportError = ex.Message; }
            Repaint();
        }

        partial void DrawRehearsal()
        {
            if (!WorkbenchExchange.PairedProject)
            {
                EditorGUILayout.HelpBox(WorkbenchExchange.LocalOnly, MessageType.None);
                return;
            }
            GUILayout.Label("独立游戏试演 · 空舞台，单段对白及图片槽，最多 40 行", EditorStyles.wordWrappedMiniLabel);
            if (transportError != "") { EditorGUILayout.HelpBox(transportError, MessageType.Warning); return; }
            if (tracking == null)
            {
                narrator = GUILayout.Toggle(narrator, "未分角行临时按旁白演出（不写回）");
                using (new EditorGUI.DisabledScope(draft.Dirty))
                    if (GUILayout.Button($"在游戏中试演选段 {first}–{last}")) Act(() => SendSelection(first, last, narrator, true));
                if (draft.Dirty) GUILayout.Label("请先保存场景稿。", EditorStyles.miniLabel);
                return;
            }
            if (!tracking.Scene) { GUILayout.Label("请先在 Director 主窗口处理已有请求。"); return; }
            if (transfer == WorkbenchExchange.Transfer.Accepted) { GUILayout.Label("接收端试演中，结束后可核对。"); return; }
            bool waiting = transfer == WorkbenchExchange.Transfer.Waiting;
            if (transfer == WorkbenchExchange.Transfer.Returned && GUILayout.Button("核对本稿试演"))
                Act(() => notice = WorkbenchExchange.SceneReport(tracking, draft));
            if (GUILayout.Button(waiting ? "撤回待接收选段" : "结束跟踪")) Act(() =>
            {
                if (waiting) WorkbenchExchange.Withdraw(tracking);
                else WorkbenchExchange.EndTracking(tracking);
                if (owner) owner.RestoreTracking();
                refresh = 0; notice = "已结束跟踪。";
            });
        }
    }
}
