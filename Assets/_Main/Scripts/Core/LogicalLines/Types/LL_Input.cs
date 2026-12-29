using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DIALOGUE.LogicalLines
{
    public class LL_Input : ILogicalLine
    {

        public string keyword => "input";


        internal static string Prompt(DialogueLine line) => line.dialoguesData.rawData;

        public IEnumerator Execute(DialogueLine line)
        {
            string title = Prompt(line);
            InputPanel panel = InputPanel.instance;
            if (History.HistoryManager.instance) History.HistoryManager.instance.EndReviewRange();
            panel.Show(title);

            while (panel.isWaitingOnUserInput)
                yield return null;
        }

        public bool Matches(DialogueLine line)
        {
            return (line.hasSpeaker && line.speakerData.charName.ToLower() == keyword);
        }
    }
}