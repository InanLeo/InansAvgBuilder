using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using TMPro;
using CHARACTERS;


using UnityEngine.UI;


namespace DIALOGUE
{


    public class DialogueSystem : MonoBehaviour
    {
        [SerializeField] private DialogueSystemConfigurationSO _config;
        public DialogueSystemConfigurationSO config => _config;

        public DialogueContainer dialogueContainer = new DialogueContainer();
        public ConversationManager conversationManager { get; private set; }

        private TextArchitect architect;
        public bool ischaracter;
        public bool isnarrator;
        public AutoReader autoReader { get; private set; }

        [SerializeField] private CanvasGroup mainCanvas;
        [SerializeField] private CanvasGroup dialogueCanvas;
        [SerializeField] private RawImage narratorK;
        [SerializeField] private RawImage characterK;
        public static DialogueSystem instance { get; private set; }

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

        private void OnDestroy()
        {
            if (instance != this)
                return;

            onUserPrompt_Next = null;
            onClear = null;
            conversationManager?.Release();
            instance = null;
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
            if (autoReader != null)
            {
                autoReader.Initialize(conversationManager);
            }
        }

        internal InputRouter Inputs { get; } = new InputRouter();

        private void Update()
        {
            Inputs.CheckRelease();
        }

        public void OnUserPrompt_next()
        {
            if (instance != this || !Inputs.TryConfirm())
                return;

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
            CharacterConfigData config = character != null
                ? character.config
                : CharacterManager.instance.GetCharacterConfig(speakerName);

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
                if (speakerName == "Honda")
                {
                    CharacterHighlighter.Instance.DetectSpeakerAndHighlight("HondaL");
                }
                else
                {
                    CharacterHighlighter.Instance.DetectSpeakerAndHighlight(speakerName);
                }
                
                ischaracter = true;
                isnarrator = false;

            }
            else
            {
                ischaracter = false;
                isnarrator = true;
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

        public Coroutine Show(float speed = 1f, bool immediate = false) => CGController.Show(speed, immediate);


        public Coroutine Hide(float speed = 1f, bool immediate = false) => CGController.Hide(speed, immediate);


        public Coroutine ShowDL(float speed = 1f, bool immediate = false) => CGDGboxController.Show(speed, immediate);

        public Coroutine HideDL(float speed = 1f, bool immediate = false) => CGDGboxController.Hide(speed, immediate);

        public void SetSpacingOptions(string field, float number)
        {
            switch (field.ToLower())
            {
                case "character":
                    dialogueContainer.dialogueText.characterSpacing = number;
                    break;
                case "word":
                    dialogueContainer.dialogueText.wordSpacing = number;
                    break;
                case "line":
                    dialogueContainer.dialogueText.lineSpacing = number;
                    break;
                case "paragraph":
                    dialogueContainer.dialogueText.paragraphSpacing = number;
                    break;
                default:
                    Debug.LogWarning($"无效的 spacing 选项: {field}");
                    break;
            }
        }

        public void SetAlignment(int option)
        {
            if (option == 1)
            {
                dialogueContainer.dialogueText.alignment = TextAlignmentOptions.Center;
            }
            
            else if (option == 2)
            {
                dialogueContainer.dialogueText.alignment = TextAlignmentOptions.MidlineJustified;
            }
            else
            {
                dialogueContainer.dialogueText.alignment = TextAlignmentOptions.TopLeft;
            }
        }

        public void SetFontStyle(int styleCode, bool toggle = true)
        {
            FontStyles style = GetFontStyle(styleCode);

            if (style == FontStyles.Normal)
            {
                dialogueContainer.dialogueText.fontStyle = FontStyles.Normal;
            }
            else
            {
                if (toggle)
                {
                    dialogueContainer.dialogueText.fontStyle ^= style;
                }
                else
                {
                    dialogueContainer.dialogueText.fontStyle = style;
                }
            }
        }

        private FontStyles GetFontStyle(int code)
        {
            switch (code)
            {
                case 1: return FontStyles.Bold;
                case 2: return FontStyles.Italic;
                case 3: return FontStyles.Underline;
                case 4: return FontStyles.Strikethrough;
                case 5: return FontStyles.Normal;
                default:
                    return FontStyles.Normal;
            }
        }
    }
}
