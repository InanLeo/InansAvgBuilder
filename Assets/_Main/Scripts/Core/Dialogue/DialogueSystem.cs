using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using CHARACTERS;

namespace DIALOGUE
{


    public class DialogueSystem : MonoBehaviour
    {
        [SerializeField]private DialogueSystemConfigurationSO _config;
        public DialogueSystemConfigurationSO config => _config;

        public DialogueContainer dialogueContainer = new DialogueContainer();
        public ConversationManager conversationManager { get; private set; }

        private TextArchitect architect;
        public AutoReader autoReader { get; private set; }

        [SerializeField] private CanvasGroup mainCanvas;
        [SerializeField] private CanvasGroup dialogueCanvas;

        public static DialogueSystem instance { get; private set;}

        public delegate void DialoguesystemEvent();
        public event DialoguesystemEvent onUserPrompt_Next;
        public event DialoguesystemEvent onClear;

        public bool isRunningConversation => conversationManager.isRunning;

        public DialogueContinuePrormpt prormpt;

        private CanvasGroupController CGController;

        private CanvasGroupController CGDGboxController;

        private void Awake()
        {
            if (instance == null)
            {
                instance = this;
                Initialize();
            }
            else
            {
                DestroyImmediate(gameObject);
            }

        }

        bool _initialized = false;

        private void Initialize()
        {
            if (_initialized)
                return;

            architect = new TextArchitect(dialogueContainer.dialogueText);
            conversationManager = new ConversationManager(architect);

            CGController = new CanvasGroupController(this, mainCanvas);
            CGDGboxController = new CanvasGroupController(this, dialogueCanvas);

            dialogueContainer.Initialize();

            autoReader = GetComponent<AutoReader>();
            if(autoReader != null)
            {
                autoReader.Initialize(conversationManager);
            }
        }

        public void OnUserPrompt_next()
        {
            onUserPrompt_Next?.Invoke();

            if (autoReader != null && autoReader.isOn)
                autoReader.Disable();
        }

        public void OnSystemPrompt_next()
        {
            onUserPrompt_Next?.Invoke();
        }

        public void OnSystemPrompt_Clear()
        {
            onClear?.Invoke();
        }

        public void OnStartViewingHistory()
        {
            prormpt.Hide();
            autoReader.allowToggle = false;
            conversationManager.allowUserprompts = false;

            if (autoReader.isOn)
            {
                autoReader.Disable();
            }
        }

        public void OnStopViewingHistory()
        {
            prormpt.Show();
            autoReader.allowToggle = true;
            conversationManager.allowUserprompts = true;

        }
        public void ApplySpeakerDataToDialogueContainer(string speakerName)
        {
            Character character = CharacterManager.instance.GetCharacter(speakerName);
            CharacterConfigData config = character != null ? character.config : CharacterManager.instance.GetCharacterConfig(speakerName);

            ApplySpeakerDataToDialogueContainer(config);
        }

        public void ApplySpeakerDataToDialogueContainer(CharacterConfigData config)
        {
            dialogueContainer.SetDialogueColor(config.dialogueColor);
            dialogueContainer.SetDialogueFont(config.dialogueFont);
            dialogueContainer.SetDialogueFontSize(config.dialogueFontSize);
            dialogueContainer.SetDialogueCharacterBaseSpeakingSpeed(config.C_baseSpeed);

            dialogueContainer.nameContainer.SetNameColor(config.nameColor);
            dialogueContainer.nameContainer.SetNameFont(config.nameFont);
            dialogueContainer.nameContainer.SetNameFontSize(config.nameFontSize);


        }

        public void ShowSpeakerName(string speakerName = "")
        {
            if (speakerName.ToLower() != "narrator")
            {
                dialogueContainer.nameContainer.Show(speakerName);
            }
            else
            {
                HideSpeakerName();
                dialogueContainer.nameContainer.nameText.text = "";
            }
            
            
        }
        public void HideSpeakerName() => dialogueContainer.nameContainer.Hide();

        public Coroutine Say(string speaker, string dialogues)
        {
            List<string> conversation = new List<string> { $"{speaker}\"{dialogues}\"" };
            return Say(conversation);
        }

        public Coroutine Say(List<string> lines, string filePath = "")
        {
            Conversation conversation = new Conversation(lines, file: filePath);
            return conversationManager.StartConversation(conversation);
        }

        public Coroutine Say(Conversation conversation)
        {
            return conversationManager.StartConversation(conversation);
        }

        public bool isVisiable => CGController.isVisable;

        public Coroutine Show(float speed = 1f, bool immediate = false) => CGController.Show(speed,immediate);


        public Coroutine Hide(float speed = 1f, bool immediate = false) => CGController.Hide(speed,immediate);


        public Coroutine ShowDL(float speed = 1f, bool immediate = false) => CGDGboxController.Show(speed, immediate);

        public Coroutine HideDL(float speed = 1f, bool immediate = false) => CGDGboxController.Hide(speed, immediate);
    }
}
