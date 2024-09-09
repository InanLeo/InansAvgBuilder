using System.Collections;
using System.Collections.Generic;
using Palmmedia.ReportGenerator.Core.Reporting.Builders;
using UnityEngine;
using DIALOGUE;

namespace History
{

    [System.Serializable]
    public class DialogueData
    {
        public string currentDialogue = "";
        public string currentSpeaker = "";

        public string dialogueFont;
        public Color dialogueColor;
        public float dialogueFontSize;

        public string speakerFont;
        public Color speakerColor;
        public float speakerFontSize;

        public static DialogueData Capture()
        {
            DialogueData data = new DialogueData();

            var ds = DialogueSystem.instance;
            var dialogueText = ds.dialogueContainer.dialogueText;
            var nameText = ds.dialogueContainer.nameContainer.nameText;

            data.currentDialogue = dialogueText.text;
            data.dialogueFont =FilePaths.resources_Font + dialogueText.font.name;
            data.dialogueColor = dialogueText.color;
            data.dialogueFontSize = dialogueText.fontSize;

            data.currentSpeaker = nameText.text;
            data.speakerFont = FilePaths.resources_Font + nameText.font.name;
            data.speakerColor = nameText.color;
            data.speakerFontSize = nameText.fontSize;
            return data;
        }

        public void Apply()
        {
            var ds = DialogueSystem.instance;
            var dialogueText = ds.dialogueContainer.dialogueText;
            var nameText = ds.dialogueContainer.nameContainer.nameText;

            dialogueText.text = currentDialogue;
            dialogueText.color = dialogueColor;
            dialogueText.fontSize = dialogueFontSize;

            nameText.text = currentSpeaker;
            nameText.color = speakerColor;
            nameText.fontSize = speakerFontSize;
        }
    }
}