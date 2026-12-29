using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using TMPro;
using CHARACTERS;


using UnityEngine.UI;
using UnityEngine.EventSystems;


namespace DIALOGUE
{


    // uGUI sends Button.onClick on release. Keep the press time without changing the authored listener.
    internal sealed class DialoguePress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, ICanvasRaycastFilter
    {
        internal DialogueSystem owner;
        internal HistoryNavigation readingControls;

        // ScreenClick is drawn above the dialogue. Let uGUI dispatch to the visible controls below it.
        public bool IsRaycastLocationValid(Vector2 point, Camera camera) =>
            !readingControls || !owner || !owner.PresentsDialogue || !readingControls.HitsControl(point, camera);

        private readonly Dictionary<int, double> presses = new Dictionary<int, double>();

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left)
                presses[data.pointerId] = Time.realtimeSinceStartupAsDouble;
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || !presses.TryGetValue(data.pointerId, out double time))
                return;

            presses.Remove(data.pointerId);
            if (owner != null && data.eligibleForClick)
                owner.RecordRelease(time);
        }
    }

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
            foreach (var button in mainCanvas.GetComponentsInChildren<Button>(true))
            {
                for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                {
                    if (button.onClick.GetPersistentTarget(i) != this ||
                        button.onClick.GetPersistentMethodName(i) != nameof(OnUserPrompt_next))
                        continue;

                    button.gameObject.AddComponent<DialoguePress>().owner = this;
                    break;
                }
            }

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

        private void OnApplicationFocus(bool focused)
        {
            Inputs.SetFocus(focused);
        }

        private void Update()
        {
            Inputs.CheckRelease();
        }

        private int releaseFrame = -1;
        private double pressTime;

        internal void RecordRelease(double time)
        {
            releaseFrame = Time.frameCount;
            pressTime = time;
        }

        public void OnUserPrompt_next()
        {
            double time = releaseFrame == Time.frameCount ? pressTime : Time.realtimeSinceStartupAsDouble;
            releaseFrame = -1;
            ConfirmAt(time);
        }

        internal void ConfirmAt(double time)
        {
            if (instance != this || !Inputs.AllowsPress(time) || time < conversationManager.PromptStartedAt || !Inputs.TryConfirm())
                return;

            if (UserHidden)
            {
                RestoreUserView();
                return;
            }
#if UNITY_EDITOR
            // Only a fresh manual intent may drive the opening trial. Timers still use the legacy event.
            if (VISUALNOVEL.VNManager.Session.Trial is StoryRunner trial)
            {
                conversationManager.ConfirmTrial(trial);
                return;
            }
#endif
            DispatchPrompt(true);

            if (autoReader != null && autoReader.isOn)
                autoReader.Disable();
        }

        internal bool UserHidden { get; private set; }
        private float priorAlpha;
        private bool priorRaycasts;

        internal void ToggleUserView()
        {
            if (!Inputs.CanRoute) return;
            if (UserHidden) { RestoreUserView(); return; }
            if (!conversationManager.CanAdvance || !PresentsDialogue || CGDGboxController.isFading) return;
            priorAlpha = dialogueCanvas.alpha;
            priorRaycasts = dialogueCanvas.blocksRaycasts;
            UserHidden = true;
            dialogueCanvas.alpha = 0;
            dialogueCanvas.blocksRaycasts = false;
            Inputs.WaitForRelease();
        }

        internal void RestoreUserView()
        {
            if (!UserHidden) return;
            UserHidden = false;
            dialogueCanvas.alpha = priorAlpha;
            dialogueCanvas.blocksRaycasts = priorRaycasts;
            Inputs.WaitForRelease();
        }

        internal bool PresentsDialogue => mainCanvas.alpha > 0 && dialogueCanvas.alpha > 0 && dialogueContainer.isVisable;
        internal bool ReadPrompt { get; private set; }

        public void OnSystemPrompt_next()
        {
            if (instance == this && !Inputs.ReadingPaused && (conversationManager.allowUserprompts ||
                History.HistoryManager.instance && History.HistoryManager.instance.isViewHistory))
                DispatchPrompt(false);
        }

        internal void AutoPrompt(int presentation)
        {
            if (instance == this && presentation == conversationManager.Presentation &&
                conversationManager.CanAdvance && !Inputs.ReadingPaused)
                DispatchPrompt(true);
        }

        // Keep the legacy event and its order. Only the current dispatch carries attribution.
        private void DispatchPrompt(bool readPrompt)
        {
            bool previous = ReadPrompt;
            ReadPrompt = readPrompt;
            try { onUserPrompt_Next?.Invoke(); }
            finally { ReadPrompt = previous; }
        }

        public void OnSystemPrompt_Clear()
        {
            onClear?.Invoke();
        }

        internal void RetireForLoad()
        {
            RestoreUserView();
            if (WhiteScreenController.Instance) WhiteScreenController.Instance.CancelForLoad();
            autoReader.Disable();
            autoReader.allowToggle = true;
            conversationManager.StopConversation();
            conversationManager.allowUserprompts = true;
            architect.Stop();
            architect.hurryUp = false;
            if (COMMANDS.CommandManager.instance) COMMANDS.CommandManager.instance.CancelForLoad();
            if (ChoicePanel.instance) ChoicePanel.instance.CancelForLoad();
            if (InputPanel.instance && InputPanel.instance.isWaitingOnUserInput) InputPanel.instance.Hide();
            if (History.HistoryManager.instance)
            {
                History.HistoryManager.instance.EndReviewRange();
                History.HistoryManager.instance.logManager.Close();
            }
            if (SaveAndLoadMenu.instance) SaveAndLoadMenu.instance.CancelConfirmation();
            if (UIConfirmationMenu.instance && UIConfirmationMenu.instance.IsOpen) UIConfirmationMenu.instance.Hide();
            releaseFrame = -1;
            Inputs.WaitForRelease();
            prormpt.Hide();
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
