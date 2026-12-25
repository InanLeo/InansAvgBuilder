using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace DIALOGUE
{
    public class AutoReader : MonoBehaviour
    {
        private const int DEFAULT_CHARACTER_READ_PER_SECOND = 18;
        private const float READ_TIME_PADDING = 0.5f;
        private const float MIN_READ_TIME = 1f;
        private const float MAX_READ_TIME = 99f;

        private const string STATUS_TEXT_AUTO = "AUTO";

        private const string STATUS_TEXT_SKIP = "SKIP";

        private ConversationManager conversationManager;

        private TextArchitect architect => conversationManager.architect;

        public bool skip { get; set; } = false;

        public float speed { get; set; } = 1f;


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

        public void Enable()
        {
            if (isOn)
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
            skip = false;
            co_running = null;
            StatusText.text = string.Empty;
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
                DialogueSystem.instance.OnSystemPrompt_next();
            }

            while (conversationManager.isRunning)
            {
                //read and wait
                if (!skip)
                {
                    while (!architect.isBuilding && !conversationManager.isWaitingOnAutuTimer)
                    {
                        yield return null;
                    }

                    float timeStart = Time.time;

                    while (architect.isBuilding || conversationManager.isWaitingOnAutuTimer)
                        yield return null;

                    float timeToRead = Mathf.Clamp((float)architect.tmpro.textInfo.characterCount/DEFAULT_CHARACTER_READ_PER_SECOND, MIN_READ_TIME, MAX_READ_TIME);
                    timeToRead = Mathf.Clamp(timeToRead - (Time.time - timeStart), MIN_READ_TIME, MAX_READ_TIME);

                    timeToRead = (timeToRead ) + READ_TIME_PADDING;

                    yield return new WaitForSeconds(timeToRead);
                }

                //skip
                else
                {
                    architect.ForceComplete();
                    yield return new WaitForSeconds(0.05f);
                }

                DialogueSystem.instance.OnSystemPrompt_next();
                
            }

            Disable();
        }

        public void Toggle_Auto()
        {
            if (!allowToggle)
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
            if (!allowToggle)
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
                while (!architect.isBuilding && !conversationManager.isWaitingOnAutuTimer)
                {
                    yield return null;
                }

                float timeStart = Time.time;

                while (architect.isBuilding || conversationManager.isWaitingOnAutuTimer)
                    yield return null;

                float timeToRead = Mathf.Clamp((float)architect.tmpro.textInfo.characterCount / (DEFAULT_CHARACTER_READ_PER_SECOND+80f), MIN_READ_TIME, MAX_READ_TIME);
                timeToRead = Mathf.Clamp(timeToRead - (Time.time - timeStart), MIN_READ_TIME, MAX_READ_TIME);

                timeToRead = (timeToRead / speed) - 0.5f;

                yield return new WaitForSeconds(timeToRead);
            }
            else
            {
                architect.ForceComplete();
                yield return new WaitForSeconds(0.05f);
            }

            DialogueSystem.instance.OnSystemPrompt_next();
            dialoguePrompt.CanShowPrormpt = true;
            co_running = null; // QuickAutoRead只运行一次
        }
    }
}