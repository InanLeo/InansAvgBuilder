using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace VISUALNOVEL
{
    [System.Serializable]
    public class VN_ConversationData
    {
        public List<string> conversation = new List<string>();
        public int progress;
    }

    [System.Serializable]
    internal sealed class VN_AudioConversationData : VN_ConversationData
    {
        public string audioSchedule;
        public string sourceKey;
        public string sourceLocale;
        public string sourceVersion;
    }
}
