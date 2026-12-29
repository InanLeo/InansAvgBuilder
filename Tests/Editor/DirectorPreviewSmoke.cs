using System;
using System.Linq;
using DIALOGUE;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Users;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class DirectorPreviewSmoke
    {
        const string Probe = "DirectorSmoke.Pending";
        static DirectorPreviewSmoke()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(Probe, false)) return;
            WorkbenchLocalPreview.Observe += Observe;
            WorkbenchLocalPreview.Closed += () => EditorApplication.delayCall += () =>
            {
                bool pass = SessionState.GetBool(Probe + ".seen", false) && !WorkbenchLocalPreview.Active;
                Debug.Log("DIRECTOR_PREVIEW_EXIT " + pass);
                EditorApplication.Exit(pass ? 0 : 2);
            };
        }
        private static int last = -1;
        private static bool music, video, still, continued;
        internal static void Media()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException();
            var lines = WorkbenchNatashaSandbox.Sample(1, false);
            lines.AddRange(WorkbenchNatashaSandbox.Sample(1, true));
            lines.AddRange(WorkbenchNatashaSandbox.Sample(2, false));
            lines.AddRange(WorkbenchNatashaSandbox.Sample(2, true));
            SessionState.SetBool(Probe, true);
            WorkbenchLocalPreview.Start(lines, "media");
        }

        private static void MediaWait(DialogueSystem game, int row)
        {
            if (last == row) return;
            var active = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0).currentGraphic;
            var player = UnityEngine.Object.FindFirstObjectByType<UnityEngine.Video.VideoPlayer>();
            if (row == 6)
            {
                if (!player || !player.isPrepared || player.frame < 1) return;
                video = active.video == player && !active.useAudio && player.isLooping && player.clip.name == "ShotVedio01";
            }
            if (row == 14)
            {
                if (player) return;
                var image = active.renderer;
                var texture = image.texture ? image.texture : image.material.GetTexture("_MainTex");
                Debug.Log($"MEDIA_STILL row={row} current={active.graphicName} texture={texture?.name}");
                still = active.graphicName == "Shot74" && texture == Resources.Load<Texture>("Graphics/BG Images/Shot74");
            }
            if (row == 21) continued = AudioManager.instance.channels[1].activeTrack != null;
            if (row == 27)
            {
                bool fade = AudioManager.instance.channels[1].activeTrack == null;
                Debug.Log($"MEDIA_COMPARE video={video} still={still} music={music} control={continued} fade={fade}");
                SessionState.SetBool(Probe + ".seen", video && still && music && continued && fade);
                WorkbenchLocalPreview.Stop();
                return;
            }
            last = row;
            game.OnUserPrompt_next();
        }
        private static Keyboard keyboard;
        private static InputSettings previous;
        private static int pressed;
        private static void SendSpace(DialogueSystem game)
        {
            if (keyboard != null)
            {
                if (Time.frameCount > pressed && pressed >= 0)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    pressed = -1;
                }
                return;
            }
            previous = InputSystem.settings;
            InputSystem.settings = UnityEngine.Object.Instantiate(previous);
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            keyboard = InputSystem.AddDevice<Keyboard>();
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerInput>();
            InputUser.PerformPairingWithDevice(keyboard, player.user);
            player.actions.devices = new InputDevice[] { keyboard };
            game.onUserPrompt_Next += () =>
            {
                int count = SessionState.GetInt(Probe + ".count", 0) + 1;
                SessionState.SetInt(Probe + ".count", count);
                SessionState.SetBool(Probe + ".seen", count == 1);
                Debug.Log("DIRECTOR_GRIP_SPACE_COUNT " + count);
            };
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingPlayMode) return;
                if (keyboard.added) InputSystem.RemoveDevice(keyboard);
                var temporary = InputSystem.settings;
                InputSystem.settings = previous;
                UnityEngine.Object.DestroyImmediate(temporary);
            };
            pressed = Time.frameCount;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
        }

        internal static void Regression()
        {
            DirectorAuthoringSmoke.Run();
            Grip();
        }

        internal static void Grip()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException();
            var offset = WorkbenchNatashaSandbox.Offset(new Vector2(50, 0), .15f);
            if (offset.x != 5 || WorkbenchNatashaSandbox.Offset(Vector2.one, .55f) != Vector2.zero ||
                WorkbenchNatashaSandbox.Offset(Vector2.right * 100, .2f) != Vector2.zero ||
                WorkbenchNatashaSandbox.Sample(1, false).Contains(WorkbenchNatashaSandbox.Sample(1, true)[3]) ||
                !WorkbenchNatashaSandbox.Sample(2, true).Contains("stopsong()")) throw new Exception("Sandbox cases");
            SessionState.SetBool(Probe, true);
            WorkbenchLocalPreview.Start(WorkbenchNatashaSandbox.Sample(0, true), "grip");
        }

        internal static void Run()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException();
            var draft = WorkbenchDraft.Open("Assets/_Main/Resources/Dialogue Files/Yuri event DEMO.txt");
            try
            {
                var doc = WorkbenchManuscript.From(new WorkbenchScript(draft, new WorkbenchCatalog()));
                doc.lines[70].body += "！";
                var lines = WorkbenchLocalPreview.Select(doc, 71);
                SessionState.SetBool(Probe, true);
                WorkbenchLocalPreview.Start(lines, "draft");
            }
            finally { UnityEngine.Object.DestroyImmediate(draft); }
        }
        static void Observe(DialogueSystem game)
        {
            if (!FilePaths.gameSaves.StartsWith(FilePaths.DirectorRoot) || FilePaths.root != FilePaths.DirectorRoot)
                throw new Exception("Profile isolation");
            if (Time.realtimeSinceStartup > 45) throw new TimeoutException("Prompt");
            var manager = game.conversationManager;
            if (WorkbenchLocalPreview.Mode == "media" && AudioManager.instance.channels.TryGetValue(1, out var channel) &&
                channel.activeTrack?.name.Contains("Pale_Woman") == true) music = true;
            if (!game.prormpt.isShowing || manager.architect.isBuilding) return;
            if (WorkbenchLocalPreview.Mode == "media") { MediaWait(game, manager.conversationProgress); return; }
            string text = manager.architect.currentText;
            Debug.Log("DIRECTOR_PREVIEW_WAIT " + text + " " + manager.conversationProgress);
            if (WorkbenchLocalPreview.Mode == "grip")
            {
                if (SessionState.GetBool(Probe + ".seen", false)) return;
                if (!text.Contains("握住了我的手") || !game.prormpt.GetComponentInChildren<UnityEngine.UI.Image>())
                    throw new Exception("Grip source");
                SendSpace(game);
                return;
            }
            SessionState.SetBool(Probe + ".seen", text.Contains("来了") && text.EndsWith("！"));
            WorkbenchLocalPreview.Stop();
        }
    }
}
