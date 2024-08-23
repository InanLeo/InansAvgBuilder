using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DIALOGUE.LogicalLines
{
    public class LL_Choice : ILogicalLine
    {
        public string keyword => "choice";
        private const char ENCAPSULATION_START = '{';
        private const char ENCAPSULATION_END = '}';
        private const char CHOICE_IDENTIFIER = '-';
       

        public IEnumerator Execute(DialogueLine line)
        {
            RawChoiceData data = RipChoiceData();

            List<Choice> choices = GetChoiceFromData(data);

            string title = line.dialoguesData.rawData;
            ChoicePanel panel = ChoicePanel.instance;
            string[] ChoiceTitles = choices.Select(c => c.title).ToArray();

            panel.Show(title, ChoiceTitles);

            while (panel.isWaitingOnUserChoice)
            {
                yield return null;
            }

            Choice selectedChoice = choices[panel.lastDecision.answerIndex];

            Conversation newcConversation = new Conversation(selectedChoice.resultLines);
            DialogueSystem.instance.conversationManager.conversation.SetProgress(data.endingIndex);
            DialogueSystem.instance.conversationManager.EnqueuePriority(newcConversation);

            
        }


        public bool Matches(DialogueLine line)
        {
            return (line.hasSpeaker && line.speakerData.charName.ToLower() == keyword.ToLower());
        }

        private RawChoiceData RipChoiceData()
        {
            Conversation currentConversation = DialogueSystem.instance.conversationManager.conversation;
            int currentProgess = DialogueSystem.instance.conversationManager.conversationProgress;
            int encapsulationDepth = 0;

            RawChoiceData data = new RawChoiceData { lines = new List<string>(), endingIndex = 0};

            for (int i = currentProgess; i < currentConversation.Count ; i++)
            {
                string line = currentConversation.GetLines()[i];
                data.lines.Add(line);

                if (IsEncapsulationStart(line))
                {
                    encapsulationDepth++;
                    continue;
                }
                if (IsEncapsulationEnd(line))
                {
                    encapsulationDepth--;
                    if(encapsulationDepth == 0)
                    {
                        data.endingIndex = i;
                        break;
                    }
                }
            }

            return data;
        }

        private List<Choice> GetChoiceFromData(RawChoiceData data)
        {
            List<Choice> choices = new List<Choice>();
            int encapsulationDepth = 0;
            bool isFirstChoice = true;

            Choice choice = new Choice
            {
                title = String.Empty,
                resultLines = new List<string>(),
            };

            foreach (var line in data.lines.Skip(1))
            {
                if (IsChoiceStart(line) && encapsulationDepth == 1)
                {
                    if (!isFirstChoice)
                    {
                        choices.Add(choice);
                        choice = new Choice
                        {
                            title = String.Empty,
                            resultLines = new List<string>(),
                        };
                    }

                    choice.title = line.Trim().Substring(1);
                    isFirstChoice = false;
                    continue;
                }
                AddLineToResult(line, ref choice, ref encapsulationDepth);
            }

            if (!choices.Contains(choice))
            {
                choices.Add(choice);
            }
            return choices;
        }

        private void AddLineToResult(string line, ref Choice choice, ref int encapsulationDepth)
        {
            line.Trim();

            if (IsEncapsulationStart(line))
            {
                if (encapsulationDepth > 0)
                {
                    choice.resultLines.Add(line);
                }
                encapsulationDepth++;
                return;
            }

            if (IsEncapsulationEnd(line))
            {
                encapsulationDepth--;

                if (encapsulationDepth > 0)
                {
                    choice.resultLines.Add(line);
                }

                return;
            }

            choice.resultLines.Add(line);
        } 
        private bool IsEncapsulationStart(string line) => line.Trim().StartsWith(ENCAPSULATION_START);
        private bool IsEncapsulationEnd(string line) => line.Trim().StartsWith(ENCAPSULATION_END);
        private bool IsChoiceStart(string line) => line.Trim().StartsWith(CHOICE_IDENTIFIER);
        private struct RawChoiceData
        {
            public List<string> lines;
            public int endingIndex;

        }

        private struct Choice
        {
            public string title;
            public List<string> resultLines;
        }
    }
}
