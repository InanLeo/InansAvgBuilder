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
            if (save == null)
                return null;

            activeFile = save;

            if (activateOnLoad)
                save.Activate();

            return save;
        }

        public void Save()
        {
            newGame = false;
            activeState = HistoryState.Capture();
            historyLogs = HistoryManager.instance.history.ToArray();
            activeConversations = GetConversationData();
            variables = GetVariableData();

            timestamp = DateTime.Now.ToString("yy-MM-dd HH:mm:ss");

           

            string SaveJSON = JsonUtility.ToJson(this);
            FileManager.Save(filePath, SaveJSON, ENCRYPT);
            ScreenShotMaster.CaptureScreenshot(VNManager.instance.mainCamera, Screen.width, Screen.height, SCREENSHOT_DOWNSCALE, screenshotPath);
        }

        public void Activate()
        {
            if (activeState != null)
            {
                activeState.Load();
            }

            HistoryManager.instance.history = historyLogs.ToList();
            HistoryManager.instance.logManager.Clear();
            HistoryManager.instance.logManager.Rebuild();

            SetVariableData();

            SetConversationData();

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

        private void SetConversationData()
        {
            for (int i = 0; i < activeConversations.Length; i++)
            {
                try
                {
                    string data = activeConversations[i];
                    Conversation conversation = null;

                    //Debug.Log($"尝试加载对话 {i}: {data}");

                    var fullData = JsonUtility.FromJson<VN_ConversationData>(data);

                    if (fullData != null && fullData.conversation.Count >0 && fullData.conversation != null)
                    {
                        conversation = new Conversation(fullData.conversation, fullData.progress);
                       // Debug.Log($"加载了完整对话，共 {fullData.conversation.Count} 行。");
                    }
                    else
                    {
                        var compressedData = JsonUtility.FromJson<VN_ConversationdataCompressed>(data);
                        if (compressedData != null && compressedData.fileName != string.Empty)
                        {
                            TextAsset file = Resources.Load<TextAsset>(compressedData.fileName);
                            if (file == null)
                            {
                                Debug.LogError($"资源文件 {compressedData.fileName} 未找到。");
                                continue;
                            }

                            int count = compressedData.endIndex - compressedData.startIndex + 1;
                            List<string> lines = FileManager.ReadTextAsset(file)
                                .Skip(compressedData.startIndex)
                                .Take(count)
                                .ToList();

                           // Debug.Log($"加载了压缩对话，共 {lines.Count} 行。");

                            conversation = new Conversation(
                                lines,
                                compressedData.Compressedprogress,
                                compressedData.fileName,
                                compressedData.startIndex,
                                compressedData.endIndex
                            );
                        }
                        else
                        {
                            Debug.LogError($"未知的对话格式！无法从 VNGameSave 重新加载对话，数据：{data}");
                        }
                    }

                    if (conversation != null && conversation.GetLines().Count > 0)
                    {
                        if (i == 0)
                        {
                            DialogueSystem.instance.conversationManager.StartConversation(conversation);
                        }
                        else
                        {
                            DialogueSystem.instance.conversationManager.Enqueue(conversation);
                        }
                    }
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"在提取保存的对话数据时遇到错误: {e}");
                    continue;
                }
            }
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
