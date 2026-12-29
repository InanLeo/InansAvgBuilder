using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using TMPro;

namespace DIALOGUE
{



    [System.Serializable]

    public class DialogueContainer
    {
       
        
        public GameObject root;

        public NameContainer nameContainer;

        public TextMeshProUGUI dialogueText;

        private CanvasGroupController cgController;

        private ConversationManager conversationManager;
        public TextArchitect textArchitect => DialogueSystem.instance.conversationManager.architect;

        

        public void SetDialogueColor(Color color) => dialogueText.color = color;

        public void SetDialogueFont(TMP_FontAsset font) => dialogueText.font = font;

        public void SetDialogueFontSize(float size) => dialogueText.fontSize = size;

       

        public void SetDialogueCharacterBaseSpeakingSpeed(float C_baseSpeed) =>
            textArchitect.baseSpeed = C_baseSpeed;

        private bool initialized = false;

        public void Initialize()
        {
            if (initialized)
            {
                return;
            }

            cgController = new CanvasGroupController(DialogueSystem.instance, root.GetComponent<CanvasGroup>());
        }

        internal void RestoreVisible() => cgController.SetImmediate(true);
        public bool isVisable => cgController.isVisable;
        public Coroutine Show() => cgController.Show();
        public Coroutine Hide() => cgController.Hide();
        
    }
}
