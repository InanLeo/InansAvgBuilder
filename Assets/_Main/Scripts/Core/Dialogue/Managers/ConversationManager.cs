using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DIALOGUE
{



    public class ConversationManager
    {

        private DialogueSystem dialogueSystem => DialogueSystem.instance;

        private Coroutine process = null;
        public bool isRunning => process != null;

        private TextArchitect architect = null;

        public ConversationManager(TextArchitect architect)
        {
            this.architect = architect;
        }

        public void StartConversation(List<string> conversation)
        {
            StopConversation();

            process = dialogueSystem.StartCoroutine(RunningConversation(conversation));

        }

        public void StopConversation()
        {
            if (!isRunning)
            {
                return;
            }

            dialogueSystem.StopCoroutine(process);
                process = null;
        }

        IEnumerator RunningConversation(List<string> conversation)
        {
            for(int i = 0; i < conversation.Count; i++)
            {
                Debug.Log(i);
                Debug.Log(conversation.Count);
                if (string.IsNullOrWhiteSpace(conversation[i]))
                    continue;

                DialogueLine line = DialogueParser.Parse (conversation[i]);

                if (line.hasDialogue)
                    yield return Line_RunDialogue(line);
                

                if (line.hasComands)
                    yield return Line_RunCommands(line);


                yield return new WaitForSeconds(1);
            }

        }

        IEnumerator Line_RunDialogue(DialogueLine line)
        {
            if (line.hasSpeaker)
                dialogueSystem.ShowSpeakerName(line.speaker);
            else
                dialogueSystem.HideSpeakerName();

            //build dialogue
            architect.Build(line.dialogues);

            
                yield return null;
            
                

            

        }

        IEnumerator Line_RunCommands(DialogueLine line)
        {
            Debug.Log(line.commands);
            yield return null;
        }
    }

}
