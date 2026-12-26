using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace DIALOGUE
{
    public class AutoReader : MonoBehaviour
    {
        private const float QUICK_CHARACTERS_PER_SECOND = 98f;
        private const float MIN_READ_TIME = 1f;
        private const float MAX_READ_TIME = 99f;

        private const string STATUS_TEXT_AUTO = "AUTO";

        private const string STATUS_TEXT_SKIP = "SKIP";

        private ConversationManager conversationManager;

        private TextArchitect architect => conversationManager.architect;

        public bool skip { get; set; } = false;

        // Scripted next() keeps its original 1x timing independently of both sliders.
        public float speed => 1f;

        public float AutoDelay
        {
            get
            {
                float value = VN_Configuration.activeConfig?.dialogueAutoReadSpeed ?? 0.5f;
                if (float.IsNaN(value)) value = 0.5f;
                // Lerp clamps legacy values outside the normalized slider range.
                return value <= 0.5f
                    ? Mathf.Lerp(3f, 1.5f, value * 2f)
                    : Mathf.Lerp(1.5f, 0.5f, value * 2f - 1f);
            }
        }

        public bool isOn => co_running != null;
        public Coroutine co_running = null;

        public DialogueContinuePrormpt dialoguePrompt;

        [SerializeField] private TextMeshProUGUI StatusText;
        [HideInInspector] public bool allowToggle = true;
        public static AutoReader instance;

        void Awake()
        {
            // Ensure only one instance exists
            if (instance == null)
            {
                instance = this;
            }
            else
            {
                Destroy(gameObject);
            }

        }

        private void OnDestroy()
        {
            co_running = null;
            if (instance == this)
                instance = null;
        }

        public void Initialize(ConversationManager conversationManager)
        {
            this.conversationManager = conversationManager;
            StatusText.text = string.Empty;
        }

#if UNITY_EDITOR
        internal float? ScheduledDelay { get; private set; }
        internal bool QuickDelay { get; private set; }
#endif

        private bool ReadingPaused => DialogueSystem.instance.Inputs.ReadingPaused;

        public void Enable()
        {
            if (isOn || ReadingPaused)
            {
                return;
            }

            co_running = StartCoroutine(AutoRead());
        }

        public void Disable()
        {
            if (!isOn)
            {
                return;
            }

            StopCoroutine(co_running);
#if UNITY_EDITOR
            ScheduledDelay = null;
#endif
            dialoguePrompt.CanShowPrormpt = true;
            skip = false;
            co_running = null;
            StatusText.text = string.Empty;
        }

        private int timedPresentation;

        private IEnumerator WaitForReadingTime(bool quick)
        {
            while (!architect.isBuilding && !conversationManager.isWaitingOnAutuTimer)
                yield return null;

            timedPresentation = conversationManager.Presentation;
            float elapsed = 0f;
            while (architect.isBuilding || conversationManager.isWaitingOnAutuTimer)
            {
                yield return null;
                if (!ReadingPaused)
                    elapsed += Time.deltaTime;
            }

            float remaining = AutoDelay;
            if (quick)
            {
                float duration = Mathf.Clamp(architect.tmpro.textInfo.characterCount / QUICK_CHARACTERS_PER_SECOND,
                    MIN_READ_TIME, MAX_READ_TIME);
                remaining = Mathf.Clamp(duration - elapsed, MIN_READ_TIME, MAX_READ_TIME) - 0.5f;
            }
#if UNITY_EDITOR
            ScheduledDelay = remaining;
            QuickDelay = quick;
#endif

            // Keep the remaining delay in this coroutine so Disable also cancels a paused read.
            do
            {
                yield return null;
                if (!ReadingPaused)
                    remaining -= Time.deltaTime;
            }
            while (remaining > 0f || ReadingPaused);
#if UNITY_EDITOR
            ScheduledDelay = null;
#endif
        }

        private IEnumerator WaitForSkip()
        {
            while (ReadingPaused)
                yield return null;

            conversationManager.SkipPresentation();
            architect.ForceComplete();
            float remaining = 0.05f;
            do
            {
                yield return null;
                if (!ReadingPaused)
                    remaining -= Time.deltaTime;
            }
            while (remaining > 0f || ReadingPaused);
        }

        private IEnumerator AutoRead()
        {

            //do noting if there is no conersation to monitor
            if (!conversationManager.isRunning)
            {
                Disable();
                yield break;
            }

            if(!architect.isBuilding && architect.currentText != string.Empty)
            {
                DialogueSystem.instance.AutoPrompt(conversationManager.Presentation);
            }

            while (conversationManager.isRunning)
            {
                bool fast = skip;
                if (!fast)
                {
                    yield return WaitForReadingTime(false);
                }

                //skip
                else
                {
                    yield return WaitForSkip();
                }

                if (fast)
                    DialogueSystem.instance.OnSystemPrompt_next();
                else
                    DialogueSystem.instance.AutoPrompt(timedPresentation);

            }

            Disable();
        }

        public void Toggle_Auto()
        {
            if (!allowToggle || ReadingPaused)
            {
                // update needed on ui
                return;
            }
            
            if (skip)
            {
                Enable();
            }
            else
            {
                if (!isOn)
                    Enable();
                else
                    Disable();
            }

            if (isOn)
            {
                StatusText.text = STATUS_TEXT_AUTO;
            }
            skip = false;
        }

        public void Toggle_Skip()
        {
            if (!allowToggle || ReadingPaused)
            {
                // update needed on ui
                return;
            }
            
            if (!isOn || (isOn && !skip))
            {
                skip = true;
                Enable();
            }
              
            else
                Disable();

            if (isOn && skip)
            {
                StatusText.text = STATUS_TEXT_SKIP;
            }
            
  }

        public void ButtonTester()
        {
            Debug.Log("This button is functioning");
        }

        public void Enable_QuickAutoRead()
        {
            if (co_running != null)
            {
                StopCoroutine(co_running);
#if UNITY_EDITOR
                ScheduledDelay = null;
#endif
            }
            co_running = StartCoroutine(QuickAutoRead());
        }

        public IEnumerator QuickAutoRead()
        {
            if (!conversationManager.isRunning)
            {
                Disable();
                yield break;
            }

            dialoguePrompt.CanShowPrormpt = false;

            if (!skip)
            {
                yield return WaitForReadingTime(true);
            }
            else
            {
                yield return WaitForSkip();
            }

            DialogueSystem.instance.OnSystemPrompt_next();
            dialoguePrompt.CanShowPrormpt = true;
            co_running = null; // QuickAutoRead只运行一次
        }
    }
}