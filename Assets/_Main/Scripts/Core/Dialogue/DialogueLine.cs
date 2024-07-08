using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DIALOGUE
{



    public class DialogueLine 
    {
        public string speaker;
        public string dialogues;
        public string commands;

        public DialogueLine(string speaker, string dialogues, string commands)
        {
            this.speaker = speaker;
            this.dialogues = dialogues;
            this.commands = commands;
        }

    }
}
