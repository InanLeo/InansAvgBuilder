
using UnityEngine;
using DIALOGUE;
using TMPro;

namespace History
{

    [System.Serializable]
    public class DialogueData
    {
        public string currentDialogue = "";
        public string currentSpeaker = "";

        // Optional for old snapshots. The live stage always uses currentDialogue alone.
        [SerializeField] private string reviewPrefix;
        internal string ReviewPrefix => reviewPrefix;
        internal string ReviewText => string.IsNullOrEmpty(reviewPrefix) ? currentDialogue : reviewPrefix + currentDialogue;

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
            data.reviewPrefix = ds.conversationManager.ReviewPrefix;
            data.dialogueFont =FilePaths.resources_Font + dialogueText.font.name;
            data.dialogueColor = dialogueText.color;
            data.dialogueFontSize = dialogueText.fontSize;

            data.currentSpeaker = nameText.gameObject.activeInHierarchy ? nameText.text : "";
            data.speakerFont = FilePaths.resources_Font + nameText.font.name;
            data.speakerColor = nameText.color;
            data.speakerFontSize = nameText.fontSize;
            return data;
        }

        public static void Apply(DialogueData data) => Apply(data, false);

        internal static void Apply(DialogueData data, bool review)
        {
            var ds = DialogueSystem.instance;
            var dialogueText = ds.dialogueContainer.dialogueText;
            var nameText = ds.dialogueContainer.nameContainer.nameText;


            dialogueText.text = review ? data.ReviewText : data.currentDialogue;
            dialogueText.color = data.dialogueColor;
            dialogueText.fontSize = data.dialogueFontSize;

            nameText.text = data.currentSpeaker;
            if (nameText.text != string.Empty)
            {
                ds.dialogueContainer.nameContainer.Show(data.currentSpeaker);
            }
            else
            {
                ds.dialogueContainer.nameContainer.Hide();
            }

            nameText.color = data.speakerColor;
            nameText.fontSize = data.speakerFontSize;

            if (!string.IsNullOrEmpty(data.dialogueFont) && data.dialogueFont != FilePaths.resources_Font + dialogueText.font.name)
            {
                TMP_FontAsset fontAsset = HistoryCache.LoadFont(data.dialogueFont);
                if (fontAsset != null)
                {
                    dialogueText.font = fontAsset;
                }
            }

            if (!string.IsNullOrEmpty(data.speakerFont) && data.speakerFont != FilePaths.resources_Font + nameText.font.name)
            {
                TMP_FontAsset fontAsset = HistoryCache.LoadFont(data.speakerFont);
                if (fontAsset != null)
                {
                    nameText.font = fontAsset;
                }
            }
        }
    }
}