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
        private bool userPrompt = false;

        public ConversationManager(TextArchitect architect)
        {
            this.architect = architect;
            dialogueSystem.onUserPrompt_Next += Onuserprompt_Next;
        }

        private void Onuserprompt_Next()
        {
            userPrompt = true;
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
               //Debug.Log(i);
               // Debug.Log(conversation.Count);
                if (string.IsNullOrWhiteSpace(conversation[i]))
                    continue;

                DialogueLine line = DialogueParser.Parse (conversation[i]);

                if (line.hasDialogue)
                    yield return Line_RunDialogue(line);
                

                if (line.hasComands)
                    yield return Line_RunCommands(line);


                
            }

        }

        IEnumerator Line_RunDialogue(DialogueLine line)
        {
            if (line.hasSpeaker)
                dialogueSystem.ShowSpeakerName(line.speaker);
            else
                dialogueSystem.HideSpeakerName();

            yield return BuildDialogue(line.dialogues);

            yield return WaitForUserInput();

        }

        IEnumerator Line_RunCommands(DialogueLine line)
        {
            Debug.Log(line.commands);
            yield return null;
        }

        IEnumerator BuildDialogue(string dialogues)
        {
            //build dialogue
            architect.Build(dialogues);

            while (architect.isBuilding)
            {
                if (userPrompt)
                {
                    if (!architect.hurryUp)
                    {
                        architect.hurryUp = true;
                    }
                    else
                    {
                        architect.ForceComplete();
                    }

                    userPrompt = false;
                }
                // Debug.Log("Dialogue is still building...");
                yield return null;
            }
        }

        IEnumerator WaitForUserInput()
        {
            while (!userPrompt)
            {
                yield return null;
            }
            userPrompt = false;
        }
    }

}
