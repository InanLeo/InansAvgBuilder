using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using History;
using UnityEngine;
using DIALOGUE;
using CHARACTERS;

namespace VISUALNOVEL
{


    [System.Serializable]
    public class VNGameSave
    {
        public static VNGameSave activeFile
        {
            get => VNManager.Session.File;
            set => VNManager.Session.File = value;
        }

        public const int MAX_FILES = 99;
        public const string FILE_TYPE = ".vns";
        public const string SCREENSHOT_FILT_TYPE = ".jpg";
        public const bool ENCRYPT = true;
        public const float SCREENSHOT_DOWNSCALE = 0.25f;

        public string filePath => $"{FilePaths.gameSaves}{slotNumber}{FILE_TYPE}";

        public string screenshotPath => $"{FilePaths.gameSaves}{slotNumber}{SCREENSHOT_FILT_TYPE}";

        public string playerName;
        public int slotNumber = 1;

        public bool newGame = true;
        public string[] activeConversations;
        public HistoryState activeState;
        public HistoryState[] historyLogs;
        public VN_VariableData[] variables;

        public Character character;

        public string timestamp;

        // Unversioned saves keep the original retype-on-load behavior.
        public int resumeVersion;
        public string locale;
        public int visiblePart;
        public bool memory;
        public float speechSpeed;
        public float speechModifier;
        public bool wasSkipped;
        public bool autoHighlight;

        internal static VNGameSave Read(string filePath)
        {
            try
            {
                VNGameSave save = FileManager.Load<VNGameSave>(filePath, ENCRYPT);
                if (save == null || save.resumeVersion < 0 || save.resumeVersion > 1 || save.newGame || save.activeState?.dialogue == null ||
                    save.historyLogs == null || save.variables == null ||
                    save.activeConversations == null || save.activeConversations.Length == 0)
                    return null;

                // A copied or renamed save must not redirect a later write to another slot.
                if (int.TryParse(Path.GetFileNameWithoutExtension(filePath), out int slot) && save.slotNumber != slot)
                    return null;

                return save;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning($"Cannot read save '{filePath}': {e.Message}");
                return null;
            }
        }

        public static VNGameSave Load(string filePath, bool activateOnLoad = false)
        {
            VNGameSave save = Read(filePath);
            if (save == null || !save.TryBeginLoad())
                return null;

            if (activateOnLoad)
                save.Activate();

            return save;
        }

        internal static bool LegacyWritesAllowed
        {
            get
            {
#if UNITY_EDITOR
                if (VNManager.StagingResume) return false;
#endif
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                if (VNManager.Session.Route != null) return false;
#endif
                return true;
            }
        }

        public void Save()
        {
            if (!LegacyWritesAllowed) return;
            TrySave(slotNumber, null);
        }

        internal enum SaveResult { Failed, Unstable, Saved, NoPreview }

        internal bool StablePoint()
        {
            var game = DialogueSystem.instance;
            if (WhiteScreenController.Blocking || !LegacyWritesAllowed || this != activeFile || !game || HistoryManager.instance.isViewHistory ||
                !game.conversationManager.StableSpeech || !game.PresentsDialogue ||
                COMMANDS.CommandManager.instance.HasPendingCommands ||
                !CharacterHighlighter.Instance.SpeechSettled ||
                (MemoryController.instance && !MemoryController.instance.StageReady))
                return false;

            foreach (var channel in AudioManager.instance.channels.Values)
            {
                var track = channel.activeTrack;
                if (channel.trackContainer.childCount != (track == null ? 0 : 1) ||
                    track != null && (!track.Exists || !Mathf.Approximately(track.volume, track.volumeCap)))
                    return false;
            }
            foreach (var actor in CharacterManager.instance.allCharacters)
            {
                if (!actor.root) continue;
                if (actor.isMoving || actor.isRevealing || actor.isHiding || actor.isFlipping ||
                    actor.isChangingColor || actor.isHighlighting || actor.isUnHighlighting ||
                    DG.Tweening.DOTween.IsTweening(actor.root) ||
                    DG.Tweening.DOTween.IsTweening(actor.root.GetComponent<CanvasGroup>())) return false;
                if (actor is Character_Sprite sprite && sprite.layers.Any(layer => layer.isChangingColor ||
                    layer.isTransitioningLayer || layer.isLevelingAlphas || layer.isFlipping)) return false;
            }
            foreach (var panel in GraphicPanelManager.instance.allPanels)
                foreach (var layer in panel.layers)
                {
                    var graphic = layer.currentGraphic;
                    if (layer.oldGraphics.Count > 0 || graphic != null &&
                        (!graphic.CanFinishFadeIn || !graphic.renderer.texture &&
                            (!graphic.renderer.material.HasProperty("_Alpha") ||
                             graphic.renderer.material.GetFloat("_Alpha") < 1f ||
                             graphic.renderer.material.GetFloat("_Blend") < 1f) ||
                         graphic.isVideo && !graphic.video.isPrepared)) return false;
                }
            return true;
        }

        internal SaveResult TrySave(int slot, Func<bool> stillCurrent)
        {
            if (slot < 1 || slot > MAX_FILES || !LegacyWritesAllowed) return SaveResult.Failed;
            try
            {
                if (!StablePoint()) return SaveResult.Unstable;
                var game = DialogueSystem.instance.conversationManager;
                int presentation = game.Presentation;
                // Do not publish a new slot number or snapshot to the active file until the commit.
                var draft = (VNGameSave)MemberwiseClone();
                draft.newGame = false;
                draft.slotNumber = slot;
                draft.resumeVersion = 1;
                draft.locale = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale.Identifier.Code;
                draft.visiblePart = game.VisiblePart;
                draft.memory = MemoryController.instance && MemoryController.instance.StageEnabled;
                draft.speechSpeed = game.architect.baseSpeed;
                draft.speechModifier = game.architect.CharacterMod;
                draft.wasSkipped = game.Skipped;
                draft.autoHighlight = CharacterHighlighter.Instance.isHighlightingEnabled;
                draft.activeState = HistoryState.Capture(true);
                draft.historyLogs = HistoryManager.instance.history.ToArray();
                draft.activeConversations = GetConversationData();
                draft.variables = GetVariableData();
                draft.timestamp = DateTime.Now.ToString("yy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

                byte[] bytes = FileManager.EncodeSlot(JsonUtility.ToJson(draft));
                string path = draft.filePath;
                string backup = path + ".bak";
                if (File.Exists(path) && Read(path) == null)
                    backup = path + ".damaged-" + Guid.NewGuid().ToString("N");
                FileManager.PublishSlotFile(path, bytes, backup, temp =>
                {
                    var check = Read(temp);
                    if (check == null || check.slotNumber != slot || !check.TryPrepare(out _) ||
                        game.Presentation != presentation || !StablePoint() || draft.filePath != path ||
                        stillCurrent != null && !stillCurrent())
                        throw new IOException("Slot or speech changed before publication.");
                });

                slotNumber = slot;
                newGame = false;
                timestamp = draft.timestamp;
                activeState = draft.activeState;
                historyLogs = draft.historyLogs;
                activeConversations = draft.activeConversations;
                variables = draft.variables;
                resumeVersion = draft.resumeVersion;
                locale = draft.locale;
                visiblePart = draft.visiblePart;
                memory = draft.memory;
                speechSpeed = draft.speechSpeed;
                speechModifier = draft.speechModifier;
                wasSkipped = draft.wasSkipped;
                autoHighlight = draft.autoHighlight;
                return SlotPreview.Capture(draft, bytes) ? SaveResult.Saved : SaveResult.NoPreview;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Slot {slot} save failed: {e.Message}");
                return SaveResult.Failed;
            }
        }

        public void Activate()
        {
            if (!TryBeginLoad() || VNManager.Session.MenuLoad == this)
                return;

            var queue = VNManager.Session.PendingQueue;
            VNManager.Session.PendingQueue = null;
            if (resumeVersion == 1)
            {
                CharacterManager.instance.RetireCast();
                foreach (var panel in GraphicPanelManager.instance.allPanels)
                {
                    var saved = activeState.graphics.Find(p => p.panelName == panel.panelName);
                    if (saved == null) continue;
                    foreach (var layer in panel.layers)
                        if (!saved.layers.Exists(item => item.depth == layer.layerDepth))
                            layer.Clear(immediate: true);
                }
                CharacterHighlighter.Instance.isHighlightingEnabled = autoHighlight;
            }
            if (activeState != null)
            {
                activeState.Load();
            }

            HistoryManager.instance.history = historyLogs.ToList();
            HistoryManager.instance.logManager.Clear();
            HistoryManager.instance.logManager.Rebuild();

            SetVariableData();

            var manager = DialogueSystem.instance.conversationManager;
            if (resumeVersion == 1 && MemoryController.instance)
                MemoryController.instance.RestoreMemory(memory);
            DialogueSystem.instance.prormpt.Hide();
            if (resumeVersion == 1)
            {
                var game = DialogueSystem.instance;
                game.ischaracter = !string.IsNullOrEmpty(activeState.dialogue.currentSpeaker);
                game.isnarrator = !game.ischaracter;
                game.dialogueContainer.RestoreVisible();
                var dialogue = activeState.dialogue;
                manager.ResumeSpeech(queue[0], new ConversationManager.SpeechWait(dialogue.ReviewPrefix,
                    dialogue.currentDialogue, visiblePart, wasSkipped, speechSpeed, speechModifier));
            }
            else manager.StartConversation(queue[0]);
            for (int i = 1; i < queue.Count; i++)
                manager.Enqueue(queue[i]);
        }

        private string[] GetConversationData()
        {
            List<string> retData = new List<string>();
            var conversations = DialogueSystem.instance.conversationManager.GetConversationQueue();

            for (int i = 0; i < conversations.Length; i++)
            {
                var conversation = conversations[i];
                string data = "";
                if (conversation.file != string.Empty)
                {
                    var compressedData = new VN_ConversationdataCompressed();
                    compressedData.fileName = conversation.file;
                    compressedData.Compressedprogress = conversation.GetProgress();
                    compressedData.startIndex = conversation.fileStartIndex;
                    compressedData.endIndex = conversation.fileEndIndex;
                    data = JsonUtility.ToJson(compressedData);
                }
                else
                {
                    var origin = conversation.Origin;
                    if (origin?.Parent != null) origin = null;
                    VN_ConversationData fullData = conversation.Audio == null && origin == null
                        ? new VN_ConversationData()
                        : new VN_AudioConversationData
                        {
                            audioSchedule = conversation.Audio == null ? null : JsonUtility.ToJson(conversation.Audio),
                            sourceKey = origin?.ResourceKey,
                            sourceLocale = origin?.Locale,
                            sourceVersion = origin?.Version
                        };
                    fullData.conversation = conversation.GetLines();
                    fullData.progress = conversation.GetProgress();
                    data = JsonUtility.ToJson(fullData);
                }

                retData.Add(data);
            }

            return retData.ToArray();
        }

        // Continue is an explicit load of a known, single-root speech wait. No guessed
        // identity for inline drafts, old saves or a queue missing its branch evidence.
        internal bool TryGetContinueLocation(out (string ChapterKey, int Line, int Part) location)
        {
            location = default;
            if (resumeVersion != 1 || activeConversations?.Length != 1 ||
                locale != UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale.Identifier.Code ||
                !DateTime.TryParseExact(timestamp, "yy-MM-dd HH:mm:ss",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _) ||
                !TryPrepare(out var queue)) return false;
            var head = queue[0];
            var origin = head.Origin;
            if (origin == null || origin.Parent != null || (locale != "en" && locale != "zh-Hans")) return false;
            var key = origin.ResourceKey;
            if (locale == "en")
            {
                if (!key.EndsWith("_eng", StringComparison.Ordinal)) return false;
                key = key.Substring(0, key.Length - 4);
            }
            string chapter = key switch
            {
                "Dialogue Files/Yuri event DEMO" => "readChapterYuri",
                "Dialogue Files/Tsumugi Dream DEMO" => "readChapterTsumugi",
                "Dialogue Files/Honda event DEMO" => "readChapterHonda",
                "Dialogue Files/Natasha Dream DEMO" => "readChapterNatasha",
                _ => null
            };
            if (chapter == null) return false;
            location = (chapter, head.GetProgress() + 1, visiblePart);
            return true;
        }

        internal bool TryBeginLoad()
        {
            if (VNManager.Session.MenuLoad == this || activeFile == this && VNManager.Session.PendingQueue != null)
                return true;

#if UNITY_EDITOR
            if (VNManager.StagingResume) return false;
#endif
            // An explicit legacy load may leave the opt-in route. Only writes are gated by Route.
            if (WhiteScreenController.Blocking || !TryPrepare(out var queue)) return false;
            if (VNManager.StageMenuLoad(this)) return true;
            if (DialogueSystem.instance) DialogueSystem.instance.RetireForLoad();
            VNManager.BeginSession(this, queue);
            return true;
        }

        internal bool TryActivateFromMenu()
        {
            // Menu preflight cannot verify scene-bound panels and sprite keys. Reuse the same
            // checks after Awake, before publishing stores, retiring actors or applying media.
            if (VNManager.Session.MenuLoad != this || !DialogueSystem.instance || !GraphicPanelManager.instance ||
                !CharacterManager.instance || !TryPrepare(out var queue)) return false;

            VNManager.BeginSession(this, queue);
            Activate();
            return true;
        }

        private bool TryPrepare(out List<Conversation> queue)
        {
            queue = null;
            try { return Prepare(out queue); }
            catch (Exception e)
            {
                Debug.LogWarning($"Slot {slotNumber} validation failed: {e.Message}");
                return false;
            }
        }

        private static bool CanRestoreStage(HistoryState state)
        {
            var panels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var panel in state.graphics)
            {
                if (!panels.Add(panel.panelName) || GraphicPanelManager.instance &&
                    GraphicPanelManager.instance.GetPanel(panel.panelName) == null) return false;
                var depths = new HashSet<int>();
                foreach (var layer in panel.layers)
                {
                    if (!depths.Add(layer.depth)) return false;
                    if (string.IsNullOrEmpty(layer.graphicPath))
                    {
                        if (!string.IsNullOrEmpty(layer.graphicName) || layer.isVideo || layer.useAudio) return false;
                        continue;
                    }
                    UnityEngine.Object resource = layer.isVideo
                        ? Resources.Load<UnityEngine.Video.VideoClip>(layer.graphicPath)
                        : Resources.Load<Texture2D>(layer.graphicPath);
                    if (!resource || resource.name != layer.graphicName) return false;
                }
            }
            if (state.audio == null) return false;
            var channels = new HashSet<int>();
            foreach (var track in state.audio)
            {
                if (!channels.Add(track.channel) || !Finite(track.trackPitch) || !Finite(track.trackVolume)) return false;
                if (!string.IsNullOrEmpty(track.bankEvent)) continue;
                if (string.IsNullOrEmpty(track.trackPath)) return false;
                var clip = Resources.Load<AudioClip>(track.trackPath);
                if (!clip || clip.name != track.trackName) return false;
            }
            return true;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private bool Prepare(out List<Conversation> queue)
        {
            queue = null;
            if (newGame || activeState?.dialogue == null || historyLogs == null || variables == null ||
                activeConversations == null || activeConversations.Length == 0 ||
                !AudioData.CanRestore(activeState.audio) ||
                historyLogs.Any(state => state?.dialogue == null || !AudioData.CanRestore(state.audio)) ||
                variables.Any(variable => string.IsNullOrWhiteSpace(variable?.name)))
                return false;

            // Resolve every queued conversation before changing the live file, bindings or scene.
            if (historyLogs.Length > HistoryManager.HISTORY_CACHE_LIMIT || activeConversations.Length > 128 ||
                resumeVersion < 0 || resumeVersion > 1 || activeState.characters == null ||
                activeState.graphics == null || !CharacterData.CanRestore(activeState.characters) ||
                activeState.graphics.Any(panel => panel == null || string.IsNullOrEmpty(panel.panelName) ||
                    panel.layers == null || panel.layers.Any(layer => layer == null)) ||
                variables.Any(v => !v.TryRead(out _))) return false;
            queue = new List<Conversation>(activeConversations.Length);
            try
            {
                foreach (string data in activeConversations)
                {
                    var conversation = ReadConversation(data);
                    // A parent at the end of its last branch can be queued behind that branch.
                    if (conversation == null || conversation.GetProgress() < 0 ||
                        conversation.GetProgress() > conversation.Count || (queue.Count == 0 && conversation.HasReachEnd()))
                    {
                        Debug.LogWarning($"Cannot restore conversation {queue.Count} in slot {slotNumber}.");
                        return false;
                    }
                    queue.Add(conversation);
                }
            }
            catch (Exception e) when (e is ArgumentException || e is UnityException || e is NullReferenceException)
            {
                Debug.LogWarning($"Cannot restore conversation {queue.Count} in slot {slotNumber}: {e.Message}");
                return false;
            }

            if (queue[0].Audio != null && !queue[0].Audio.MatchesActive(queue[0].GetProgress(), activeState.audio))
                return false;

            if (resumeVersion == 0) return true;
            if (!Finite(speechSpeed) || !Finite(speechModifier) ||
                activeState.characters.Any(character => !character.slotPose) ||
                !CanRestoreStage(activeState) || variables.Any(v => string.IsNullOrEmpty(v.type)) ||
                locale != UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale.Identifier.Code ||
                visiblePart < 1 || string.IsNullOrEmpty(queue[0].CurrentLine()) ||
                activeState.dialogue.currentDialogue == null) return false;
            var parts = new DL_DIALOGUE_DATA(DialogueParser.RipConent(queue[0].CurrentLine()).Item2).segments;
            if (visiblePart == parts.Count) return true;
            if (visiblePart > parts.Count) return false;
            var signal = parts[visiblePart].startSignal;
            return signal == DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal.A ||
                signal == DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal.C;
        }

        private static Conversation ReadConversation(string data)
        {
            var full = JsonUtility.FromJson<VN_AudioConversationData>(data);
            if (full?.conversation != null && full.conversation.Count > 0)
            {
                var restored = new Conversation(full.conversation, full.progress)
                {
                    Audio = PublishedAudio.Schedule.Restore(full.audioSchedule, full.conversation, full.progress)
                };
                if (!string.IsNullOrEmpty(full.sourceKey))
                {
                    var asset = Resources.Load<TextAsset>(full.sourceKey);
                    if (!asset || full.sourceLocale != UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale.Identifier.Code ||
                        full.sourceVersion != DialogueSegmentMap.Version(asset) ||
                        !FileManager.ReadLines(asset.text, true).SequenceEqual(full.conversation)) return null;
                    restored.SetOrigin(new DialogueOrigin(full.sourceKey, full.sourceLocale, full.sourceVersion, full.conversation));
                }
                return restored;
            }

            var saved = JsonUtility.FromJson<VN_ConversationdataCompressed>(data);
            if (string.IsNullOrEmpty(saved?.fileName) || saved.startIndex < 0 || saved.endIndex < saved.startIndex)
                return null;

            var file = Resources.Load<TextAsset>(saved.fileName);
            if (file == null)
                return null;

            var lines = FileManager.ReadTextAsset(file);
            if (lines == null || saved.endIndex >= lines.Count)
                return null;

            return new Conversation(lines.GetRange(saved.startIndex, saved.endIndex - saved.startIndex + 1),
                saved.Compressedprogress, saved.fileName, saved.startIndex, saved.endIndex);
        }

        private VN_VariableData[] GetVariableData()
        {
            List<VN_VariableData> retData = new List<VN_VariableData>();

            foreach (var database in VariableStore.databases.Values)
            {
                foreach (var variable in database.Variables)
                {
                    VN_VariableData variableData = new VN_VariableData();
                    variableData.name = $"{database.name}.{variable.Key}";
                    variableData.Write(variable.Value.Get());
                    retData.Add(variableData);
                }
            }

            return retData.ToArray();
        }

        private void SetVariableData()
        {
            foreach (var variable in variables)
            {
                if (!variable.TryRead(out object value)) throw new InvalidDataException("Invalid saved scalar.");
                if (!VariableStore.TrySetValue(variable.name, value))
                    VariableStore.CreateVariable(variable.name, value);
            }
        }
    }
}
