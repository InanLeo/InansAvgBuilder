// Compile in the editor assembly for the exclusive, muted Goldfish QA lease only.
// Invoke Run explicitly. The existing preview owns Play, scene restoration and temp cleanup.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE;
using History;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace Goldfish.Narrative.Editor
{
    [InitializeOnLoad]
    internal static class SettingsAudioPlay
    {
        const string Mode = "settingsAudioQA";
        static double deadline;
        static bool menu;
        static int phase;
        static int frame;

        static SettingsAudioPlay()
        {
            if (WorkbenchLocalPreview.Mode != Mode || !WorkbenchLocalPreview.Active) return;
            deadline = EditorApplication.timeSinceStartup + 55;
            EditorApplication.update += CheckMenu;
            WorkbenchLocalPreview.Observe += CheckGame;
            WorkbenchLocalPreview.Closed += () =>
            {
                EditorApplication.update -= CheckMenu;
                Debug.Log($"S2_QA_CLOSED passed={phase == 2 && !WorkbenchLocalPreview.Active}");
            };
        }

        internal static void Run()
        {
            WorkbenchLocalPreview.Start(new List<string> {
                "SetLayerMedia(Cinematic ShotVedio01 -l 0 -i true)",
                "narrator \"QA\""
            }, Mode);
            Require(FilePaths.DirectorRoot != null && FilePaths.root == FilePaths.DirectorRoot, "isolated root");
            using var writer = new StreamWriter(File.Open(VN_Configuration.filePath, FileMode.CreateNew));
            writer.Write(JsonUtility.ToJson(new VN_Configuration {
                language = "en", MasterVolume = 0, musicVolume = 0, voicesVolume = 0, sfxVolume = 0,
                dialogueTextSpeed = .3f, dialogueAutoReadSpeed = 0, historyLogscale = .25f
            }));
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("S2 " + message);
        }

        static void CheckMenu()
        {
            if (!EditorApplication.isPlaying || WorkbenchLocalPreview.Mode != Mode) return;
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "timeout");
                if (menu || !MainMenu.instance || Time.frameCount < 1 ||
                    !LocalizationSettings.InitializationOperation.IsDone ||
                    LocalizationSettings.SelectedLocale?.Identifier.Code != "en") return;
                Require(FilePaths.root == FilePaths.DirectorRoot && VN_Configuration.activeConfig.language == "en",
                    "cold language");
                CheckMix(-80);
                var selector = UnityEngine.Object.FindFirstObjectByType<LocalSelector>();
                selector.chineseButton.onClick.Invoke();
                selector.englishButton.onClick.Invoke();
                selector.chineseButton.onClick.Invoke();
                menu = true;
            }
            catch (Exception e) { Debug.LogException(e); WorkbenchLocalPreview.Stop(); }
        }

        static void CheckMix(float db)
        {
            var mixer = AudioManager.instance.masterMixer.audioMixer;
            foreach (string parameter in new[] { "MasterVolume", "MusicVolume", "SFXVolume", "VoicesVolume" })
                Require(mixer.GetFloat(parameter, out float value) && Mathf.Abs(value - db) < .02f, parameter + "=" + value);
        }

        static void CheckGame(DialogueSystem game)
        {
            Require(menu && VN_Configuration.activeConfig.language == "zh-Hans" && AudioListener.volume == 0 &&
                FilePaths.DirectorRoot != null && FilePaths.root == FilePaths.DirectorRoot, "last language / mute / root");
            if (!game.prormpt.isShowing || Time.frameCount == frame) return;
            frame = Time.frameCount;
            var layer = GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0);
            var movie = layer.currentGraphic;
            if (!movie.video.isPrepared || movie.video.frame < 1) return;
            var sound = AudioManager.instance;
            Require(!movie.useAudio && movie.audio.outputAudioMixerGroup == sound.masterMixer &&
                movie.video.GetTargetAudioSource(0) == movie.audio, "video mute and routing");
            if (phase == 1)
            {
                phase = 2;
                WorkbenchLocalPreview.Stop();
                return;
            }

            CheckMix(-80);
            var ui = ConfigMenu.instance.ui;
            foreach (float level in new[] { .25f, 1f, 0f })
            {
                ui.MasterVolume.value = ui.musicVolume.value = ui.SFXVolume.value = ui.VoiceVolume.value = level;
                CheckMix(level == 0 ? -80 : sound.audioFalloffCurve.Evaluate(level));
            }
            Require(game.conversationManager.architect.speedMultiplier == .3f && game.autoReader.AutoDelay == 3f, "reading");
            ui.autoreadSpeed.value = 1;
            Require(game.autoReader.AutoDelay == .5f && game.autoReader.speed == 1, "Auto / Quick");
            var logs = HistoryManager.instance.logManager;
            var scale = (Slider)new SerializedObject(logs).FindProperty("logScaleSlider").objectReferenceValue;
            Require(scale.value == .25f, "history scale");
            scale.value = .75f;
            VN_Configuration.activeConfig.Save();
            var saved = JsonUtility.FromJson<VN_Configuration>(File.ReadAllText(VN_Configuration.filePath));
            Require(saved.language == "zh-Hans" && saved.historyLogscale == .75f && saved.dialogueAutoReadSpeed == 1,
                "profile readback");

            var track = sound.PlayTrack("Audio/Music/The_Wake_maou_bgm_piano41", 1, startingVolume: 1);
            var clip = track.root.GetComponent<AudioSource>().clip;
            Require(sound.PlayTrack(clip, 1, startingVolume: 1) == track, "menu continuity");
            var rain = sound.PlayTrack("Audio/Ambience/RainyMood", 0, true, .25f, .25f, .8f);
            var audio = AudioData.Capture();
            var changed = sound.PlayTrack(rain.path, 0, false, .5f, .5f, 1.2f);
            Require(changed != rain && !changed.loop && changed.volumeCap == .5f &&
                sound.channels[0].TryGetTrack(changed.name, out var current) && current == changed &&
                changed.root.GetComponent<AudioSource>().outputAudioMixerGroup == sound.musicMixer, "ambience replacement");
            AudioData.Apply(audio);
            var restored = sound.channels[0].activeTrack;
            Require(restored.loop && restored.volumeCap == .25f && Mathf.Approximately(restored.pitch, .8f), "same-name restore");
            Require(sound.PlaySoundEffect("Audio/SFX/DemoNatashaVib3t").outputAudioMixerGroup == sound.sfxMixer &&
                sound.PlayVoice("Audio/Voices/wakeup").outputAudioMixerGroup == sound.voiceMixer, "SFX / voice");
            var graphics = GraphicData.Capture().Where(p => p.panelName == "Cinematic").ToList();
            var snapshot = graphics.Single().layers.Single(l => l.depth == 0);
            snapshot.useAudio = true;
            GraphicData.Apply(graphics);
            Require(layer.currentGraphic == movie && movie.useAudio, "same video unmute");
            snapshot.useAudio = false;
            GraphicData.Apply(graphics);
            Require(layer.currentGraphic == movie && !movie.useAudio, "same video mute");
            layer.Clear(immediate: true);
            GraphicData.Apply(graphics);
            phase = 1;
        }
    }
}
