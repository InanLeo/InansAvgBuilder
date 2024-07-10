using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DIALOGUE
{



    public class DialogueLine 
    {
        public DL_SPEAKER_DATA speaker;
        public DL_DIALOGUE_DATA dialogues;
        public string commands;

        public bool hasDialogue => dialogues.hasDialogue;// dialogues != string.Empty;

        public bool hasComands => commands != string.Empty;

        public bool hasSpeaker => speaker != null; //speaker != string.Empty;

        public DialogueLine(string speaker, string dialogues, string commands)
        {
            this.speaker = (string.IsNullOrWhiteSpace(speaker)? null :new DL_SPEAKER_DATA(speaker));
            this.dialogues = new DL_DIALOGUE_DATA(dialogues);
            this.commands = commands;
        }

    }
}
