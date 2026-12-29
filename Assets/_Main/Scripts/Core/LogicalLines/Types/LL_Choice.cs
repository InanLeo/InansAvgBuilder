using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;
namespace DIALOGUE.LogicalLines
{
    public class LL_Choice : ILogicalLine
    {
        public string keyword => "choice";
        
        private const char CHOICE_IDENTIFIER = '-';
       

        public IEnumerator Execute(DialogueLine line)
        {
            var currentConversation = DialogueSystem.instance.conversationManager.conversation;
            var progress = DialogueSystem.instance.conversationManager.conversationProgress;
            EncapsulatedData data = RipEncapsulationData(currentConversation,progress,ripHeaderAndEcapsulators:true, parentStartingIndex: currentConversation.fileStartIndex);

            List<Choice> choices = GetChoiceFromData(data);


            string title = string.IsNullOrWhiteSpace(line.dialoguesData?.rawData) ? string.Empty : line.dialoguesData.rawData;

            ChoicePanel panel = ChoicePanel.instance;
            string[] ChoiceTitles = choices.Select(c => c.title).ToArray();

            if (History.HistoryManager.instance) History.HistoryManager.instance.EndReviewRange();
            panel.Show(title, ChoiceTitles);

            while (panel.isWaitingOnUserChoice)
            {
                yield return null;
            }

            Choice selectedChoice = choices[panel.lastDecision.answerIndex];

            Conversation newcConversation = new Conversation(selectedChoice.resultLines, file: currentConversation.file, fileStartIndex: selectedChoice.startIndex, fileEndIndex: selectedChoice.endIndex);
            DialogueSystem.instance.conversationManager.conversation.SetProgress(data.endingIndex - currentConversation.fileStartIndex);
            newcConversation.SetOrigin(currentConversation.Origin?.Child(DialogueOrigin.Route.Choice,
                panel.lastDecision.answerIndex, progress, currentConversation.GetProgress() + 1,
                selectedChoice.resultLines, selectedChoice.parentIndices));
            DialogueSystem.instance.conversationManager.EnqueuePriority(newcConversation);

            AutoReader autoReader = DialogueSystem.instance.autoReader;
            if (autoReader != null && autoReader.isOn && autoReader.skip)
            {
                if (VN_Configuration.activeConfig != null && !VN_Configuration.activeConfig.continueSkippingAfterChoice)
                {
                    autoReader.Disable();
                }
            }
        }


        public bool Matches(DialogueLine line)
        {
            return (line.hasSpeaker && line.speakerData.charName.ToLower() == keyword.ToLower());
        }

        

        internal List<Choice> GetChoiceFromData(EncapsulatedData data)
        {
            List<Choice> choices = new List<Choice>();
            int encapsulationDepth = 0;
            bool isFirstChoice = true;

            Choice choice = new Choice
            {
                title = String.Empty,
                resultLines = new List<string>(),
            };

            int choiceIndex = 0, i = 0;

            for (i = 1; i < data.lines.Count; i++)
            {
                var line = data.lines[i];
                if (IsChoiceStart(line) && encapsulationDepth == 1)
                {
                    if (!isFirstChoice)
                    {
                        choice.startIndex = data.startingIndex + (choiceIndex + 1);
                        choice.endIndex = data.startingIndex + (i - 1);
                        choices.Add(choice);
                        choice = new Choice
                        {
                            title = String.Empty,
                            resultLines = new List<string>(),
                        };
                    }

                    choiceIndex = i; 
                    choice.title = line.Trim().Substring(1);
                    isFirstChoice = false;
                    continue;
                }
                int before = choice.resultLines.Count;
                AddLineToResult(line, ref choice, ref encapsulationDepth);
                if (choice.resultLines.Count > before && data.parentIndices != null)
                {
                    choice.parentIndices ??= new List<int>();
                    choice.parentIndices.Add(data.parentIndices[i]);
                }
            }

            if (!choices.Contains(choice))
            {
                choice.startIndex = data.startingIndex + (choiceIndex + 1);
                choice.endIndex = data.startingIndex + (i - 2);
                choices.Add(choice);

            }
            return choices;
        }

        // Keep the executor's choice type private to the parser boundary. Indices are zero based.
        internal static IEnumerable<(int marker, string title, List<int> body)> ProjectOptions(EncapsulatedData data)
        {
            foreach (var option in new LL_Choice().GetChoiceFromData(data))
                yield return (option.startIndex - 1, option.title, option.parentIndices ?? new List<int>());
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
        
        private bool IsChoiceStart(string line) => line.Trim().StartsWith(CHOICE_IDENTIFIER);
        

        internal struct Choice
        {
            public string title;
            public List<string> resultLines;
            public List<int> parentIndices;
            public int startIndex;
            public int endIndex;
        }
    }
}
