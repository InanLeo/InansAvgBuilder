using System.Collections;
using System.Collections.Generic;
using History;
using UnityEngine;
using DIALOGUE;

namespace VISUALNOVEL
{


    [System.Serializable]
    public class VNGameSave
    {
        public static VNGameSave activeFile = null;

        public const string FILE_TYPE = ".vns";
        public const string SCREENSHOT_FILT_TYPE = ".jpg";
        public const bool ENCRYPT_FILE = false;

        public string filePath => $"{FilePaths.gameSaves}{slotNumber}{FILE_TYPE}";

        public string screenshotPath => $"{FilePaths.gameSaves}{slotNumber}{screenshotPath}";

        public string playerName;
        public int slotNumber = 1;

        public string[] activeConversations;
        public HistoryState activeState;
        public HistoryState[] historyLogs;

        public void Save()
        {
            activeState = HistoryState.Capture();
            historyLogs = HistoryManager.instance.history.ToArray();
            activeConversations = GetConversationData();

            string SaveJSON = JsonUtility.ToJson(this);
            FileManager .Save(filePath,SaveJSON);
        }

        public void Load()
        {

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
                    compressedData.progress = conversation.GetProgress();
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
    }
}