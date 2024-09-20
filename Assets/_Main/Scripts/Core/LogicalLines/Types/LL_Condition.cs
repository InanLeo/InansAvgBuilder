using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Conditions;

namespace DIALOGUE.LogicalLines
{


    public class LL_Condition : ILogicalLine
    {

        public string keyword => "if";
        private const string ELSE = "else";
        private readonly string[] CONTAINERS = new string[] { "(", ")" };

        public bool Matches(DialogueLine line)
        {
            return line.rawData.Trim().StartsWith(keyword);
        }

        public IEnumerator Execute(DialogueLine line)
        {
            string rawCondition = ExtractConditon(line.rawData.Trim());
            bool conditionResult = EvaluateCondition(rawCondition);

            Conversation currentConversation = DialogueSystem.instance.conversationManager.conversation;
            int currentProgess = DialogueSystem.instance.conversationManager.conversationProgress;

            EncapsulatedData ifData = RipEncapsulationData(currentConversation, currentProgess, false, parentStartingIndex: currentConversation.fileStartIndex);
            EncapsulatedData elseData = new EncapsulatedData();

            if (ifData.endingIndex +1 < currentConversation.Count)
            {
                string nextLine = currentConversation.GetLines()[ifData.endingIndex + 1].Trim();
                if (nextLine == ELSE)
                {
                    elseData = RipEncapsulationData(currentConversation, ifData.endingIndex + 1, false, parentStartingIndex: currentConversation.fileStartIndex);
                    ifData.endingIndex = elseData.endingIndex;
                }
            }

            currentConversation.SetProgress(ifData.endingIndex);
            EncapsulatedData selData = conditionResult ? ifData : elseData;
            

            if (selData.lines != null && selData.lines.Count > 0)
            {
                Conversation newConversation = new Conversation(selData.lines, file: currentConversation.file, fileStartIndex:currentConversation.fileStartIndex, fileEndIndex: currentConversation.fileEndIndex);
                DialogueSystem.instance.conversationManager.EnqueuePriority(newConversation);
            }
          

            yield return null;
        }

        private string ExtractConditon(string line)
        {
            int startIndex = line.IndexOf(CONTAINERS[0]) + 1;
            int endIndex = line.IndexOf(CONTAINERS[1]);

            return line.Substring(startIndex, endIndex - startIndex).Trim();
        }
    }
}