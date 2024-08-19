using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DIALOGUE
{



    public class DialogueLine 
    {
        public string rawData { get; private set; } = string.Empty;
        public DL_SPEAKER_DATA speakerData;
        public DL_DIALOGUE_DATA dialoguesData;
        public DL_COMMAND_DATA commandData;

        public bool hasDialogue => dialoguesData != null;// dialogues != string.Empty;

        public bool hasComands => commandData != null;

        public bool hasSpeaker => speakerData != null; //speaker != string.Empty;

        public DialogueLine(string rawLine,string speaker, string dialogues, string commands)
        {
            rawData = rawLine;
            this.speakerData = (string.IsNullOrWhiteSpace(speaker)? null :new DL_SPEAKER_DATA(speaker));
            this.dialoguesData = (string.IsNullOrWhiteSpace(dialogues)? null:new DL_DIALOGUE_DATA(dialogues));
            this.commandData = (string.IsNullOrWhiteSpace(commands) ? null : new DL_COMMAND_DATA(commands));
        }

    }
}
