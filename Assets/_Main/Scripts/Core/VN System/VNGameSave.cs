using System.Collections;
using System.Collections.Generic;
using History;
using UnityEngine;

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
        public HistoryState[] historyLog;
    }
}