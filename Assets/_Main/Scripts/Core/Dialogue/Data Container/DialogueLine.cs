using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DIALOGUE
{



    public class DialogueLine 
    {
        public string speaker;
        public DL_DIALOGUE_DATA dialogues;
        public string commands;

        public bool hasDialogue => dialogues.hasDialogue;// dialogues != string.Empty;

        public bool hasComands => commands != string.Empty;

        public bool hasSpeaker => speaker != string.Empty;

        public DialogueLine(string speaker, string dialogues, string commands)
        {
            this.speaker = speaker;
            this.dialogues = new DL_DIALOGUE_DATA(dialogues);
            this.commands = commands;
        }

    }
}
