using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using System.Linq;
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

        internal static bool TryProjectExpression(string source, out string expression)
        {
            var rule = new LL_Condition();
            string raw = source.Trim();
            int open = raw.IndexOf('(');
            expression = null;
            if (open < 0 || raw.Substring(0, open).TrimEnd() != rule.keyword ||
                raw.LastIndexOf('(') != open || !raw.EndsWith(")") || raw.IndexOf(')') != raw.Length - 1)
                return false;
            expression = rule.ExtractConditon(raw);
            return expression.Length != 0;
        }

        public IEnumerator Execute(DialogueLine line)
        {
            string rawCondition = ExtractConditon(line.rawData.Trim());
            bool conditionResult = EvaluateCondition(rawCondition);

            Conversation currentConversation = DialogueSystem.instance.conversationManager.conversation;
            int currentProgess = DialogueSystem.instance.conversationManager.conversationProgress;

            EncapsulatedData ifData = RipEncapsulationData(currentConversation, currentProgess, false, parentStartingIndex: currentConversation.fileStartIndex);
            EncapsulatedData elseData = new EncapsulatedData();

            // Block bounds are physical offsets, while the queue and parent line list are local.
            int next = ifData.endingIndex - currentConversation.fileStartIndex + 1;
            if (next < currentConversation.Count)
            {
                string nextLine = currentConversation.GetLines()[next].Trim();
                if (nextLine == ELSE)
                {
                    elseData = RipEncapsulationData(currentConversation, next, false, parentStartingIndex: currentConversation.fileStartIndex);
                    
                }
            }

            int end = elseData.lines == null ? ifData.endingIndex : elseData.endingIndex;
            currentConversation.SetProgress(end - currentConversation.fileStartIndex);
            EncapsulatedData selData = conditionResult ? ifData : elseData;
            

            if (selData.lines != null && selData.lines.Count > 0)
            {
                // remove the header and encapulators line from the covertation indeexs
                selData.startingIndex += 2;
                selData.endingIndex -= 1;

                Conversation newConversation = new Conversation(selData.lines, file: currentConversation.file, fileStartIndex:selData.startingIndex, fileEndIndex:selData.endingIndex);
                var branch = conditionResult ? DialogueOrigin.Route.If : DialogueOrigin.Route.Else;
                newConversation.SetOrigin(currentConversation.Origin?.Child(branch, null, currentProgess,
                    currentConversation.GetProgress() + 1, selData.lines, selData.parentIndices));
                DialogueSystem.instance.conversationManager.EnqueuePriority(newConversation);
            }
          

            yield return null;
        }

        internal string ExtractConditon(string line)
        {
            int startIndex = line.IndexOf(CONTAINERS[0]) + 1;
            int endIndex = line.IndexOf(CONTAINERS[1]);

            return line.Substring(startIndex, endIndex - startIndex).Trim();
        }
    }
}