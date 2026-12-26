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

        internal static VNGameSave Read(string filePath)
        {
            try
            {
                VNGameSave save = FileManager.Load<VNGameSave>(filePath, ENCRYPT);
                if (save == null || save.newGame || save.activeState?.dialogue == null ||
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
            newGame = false;
            activeState = HistoryState.Capture();
            historyLogs = HistoryManager.instance.history.ToArray();
            activeConversations = GetConversationData();
            variables = GetVariableData();

            timestamp = DateTime.Now.ToString("yy-MM-dd HH:mm:ss");

           

            string SaveJSON = JsonUtility.ToJson(this);
            bool paired = SlotPreview.Enabled;
            bool marked = paired && SlotPreview.Begin(filePath);
            try { FileManager.Save(filePath, SaveJSON, ENCRYPT); }
            catch
            {
                if (marked) SlotPreview.UndoMark(filePath);
                throw;
            }
            if (paired) SlotPreview.Capture(this, SaveJSON);
            else ScreenShotMaster.CaptureScreenshot(VNManager.instance.mainCamera, Screen.width, Screen.height, SCREENSHOT_DOWNSCALE, screenshotPath);
        }

        public void Activate()
        {
            if (!TryBeginLoad())
                return;

            var queue = VNManager.Session.PendingQueue;
            VNManager.Session.PendingQueue = null;
            if (activeState != null)
            {
                activeState.Load();
            }

            HistoryManager.instance.history = historyLogs.ToList();
            HistoryManager.instance.logManager.Clear();
            HistoryManager.instance.logManager.Rebuild();

            SetVariableData();

            var manager = DialogueSystem.instance.conversationManager;
            manager.StartConversation(queue[0]);
            for (int i = 1; i < queue.Count; i++)
                manager.Enqueue(queue[i]);

            DialogueSystem.instance.prormpt.Hide();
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
                    var fullData = new VN_ConversationData();
                    fullData.conversation = conversation.GetLines();
                    fullData.progress = conversation.GetProgress();
                    data = JsonUtility.ToJson(fullData);
                }

                retData.Add(data);
            }

            return retData.ToArray();
        }

        internal bool TryBeginLoad()
        {
            if (activeFile == this && VNManager.Session.PendingQueue != null)
                return true;

            if (newGame || activeState?.dialogue == null || historyLogs == null || variables == null ||
                activeConversations == null || activeConversations.Length == 0 ||
                historyLogs.Any(state => state?.dialogue == null) ||
                variables.Any(variable => string.IsNullOrWhiteSpace(variable?.name)))
                return false;

            // Resolve every queued conversation before changing the live file, bindings or scene.
            var queue = new List<Conversation>(activeConversations.Length);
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

            // Only an accepted load may cancel an in-flight Skip from the previous session.
            var reader = DialogueSystem.instance?.autoReader;
            if (reader != null && reader.skip)
                reader.Disable();
            VNManager.BeginSession(this, queue);
            return true;
        }

        private static Conversation ReadConversation(string data)
        {
            var full = JsonUtility.FromJson<VN_ConversationData>(data);
            if (full?.conversation != null && full.conversation.Count > 0)
                return new Conversation(full.conversation, full.progress);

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
                    string val = $"{variable.Value.Get()}";
                    variableData.value = val;
                   // variableData.type =
                    //    val == string.Empty ? "System.String" : variable.Value.Get().GetType().ToString();
                    retData.Add(variableData);
                }
            }

            return retData.ToArray();
        }

        private void SetVariableData()
        {
            foreach (var variable in variables)
            {
                // Legacy slots store strings. Keep the existing inference order.
                object value = variable.value;
                if (bool.TryParse(variable.value, out bool flag))
                    value = flag;
                else if (int.TryParse(variable.value, out int number))
                    value = number;
                else if (float.TryParse(variable.value, out float amount))
                    value = amount;

                if (!VariableStore.TrySetValue(variable.name, value))
                    VariableStore.CreateVariable(variable.name, value);
            }
        }
    }
}
