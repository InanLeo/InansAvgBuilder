using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace History
{


    public class HistoryLogManager : MonoBehaviour
    {
        [Header("Logheights")]
        [SerializeField] private float startingLogHeight = 2f;
        [SerializeField] private float logHeightPerLine = 2f;
        [SerializeField] private float defaultLogHeight = 1f;

        private const string NAMETEXT_NAME = "NameText";
        private const string DIALOGUE_NAME = "DialogueText";

        [SerializeField] private float logScaling = 1f;
        [SerializeField] private float TextLogDefaultScaling = 1f;

        [Space(10)]

        [SerializeField] private Animator anim;
        [SerializeField] private GameObject logPrefab;

        public ScrollRect scrollRect;

        private HistoryManager manager => HistoryManager.instance;

        private List<HistoryLog> logs = new List<HistoryLog>();

        public bool isOpen { get; private set; } = false;

        [SerializeField] private Slider logScaleSlider;

        private float textScaling => logScaling * 3f;

        public void Open()
        {
            if (isOpen)
            {
                return;
            }

            anim.Play("Open");

            isOpen = true;
            ScrollToBottom();
        }

        public void Close()
        {
            if (!isOpen)
            {
                return;
            }

            anim.Play("Close");

            isOpen = false;
            DIALOGUE.InputRouter.MenuClosed();
        }

        public void AddLog(HistoryState state)
        {
            if (logs.Count >= HistoryManager.HISTORY_CACHE_LIMIT)
            {
                DestroyImmediate(logs[0].container);
                logs.RemoveAt(0);
            }

            CreateLog(state);
        }

        private void CreateLog(HistoryState state)
        {
            HistoryLog log = new HistoryLog();
            log.container = Instantiate(logPrefab, logPrefab.transform.parent);
            log.container.SetActive(true);

            log.nameText = log.container.transform.Find(NAMETEXT_NAME).GetComponent<TextMeshProUGUI>();
            log.dialogueText = log.container.transform.Find(DIALOGUE_NAME).GetComponent<TextMeshProUGUI>();

            if (state.dialogue.currentSpeaker == string.Empty)
            {
                log.nameText.text = string.Empty;
            }
            else
            {
                log.nameText.text = state.dialogue.currentSpeaker;
                log.nameText.font = HistoryCache.LoadFont(state.dialogue.speakerFont);
                log.nameText.color = state.dialogue.speakerColor;
                log.nameFontSize = TextLogDefaultScaling * state.dialogue.speakerFontSize;
                log.nameText.fontSize = log.nameFontSize + textScaling;
            }

            log.dialogueText.text = state.dialogue.currentDialogue;
            log.dialogueText.font = HistoryCache.LoadFont(state.dialogue.dialogueFont);
            log.dialogueText.color = state.dialogue.dialogueColor;
            log.dialogueFontSize = TextLogDefaultScaling * state.dialogue.dialogueFontSize;
            log.dialogueText.fontSize = log.dialogueFontSize + textScaling;

            FitLogToText(log);

            logs.Add(log);
        }

        private void FitLogToText(HistoryLog log)
        {
            RectTransform rect = log.dialogueText.GetComponent<RectTransform>();
            ContentSizeFitter textCSF = log.dialogueText.GetComponent<ContentSizeFitter>();

            textCSF.SetLayoutVertical();

            LayoutElement logLayout = log.container.GetComponent<LayoutElement>();
            float height = rect.rect.height;

            float perc = height / defaultLogHeight;
            float extraScale = (logHeightPerLine * perc) - logHeightPerLine;
            float scale = startingLogHeight + extraScale;

            logLayout.preferredHeight = scale + textScaling;

            logLayout.preferredHeight += 2f * logScaling;
        }

        internal void ApplyLogScaling(float value)
        {
            if (!logScaleSlider) return;
            logScaleSlider.SetValueWithoutNotify(value);
            SetLogScaling();
        }

        public void SetLogScaling()
        {
            logScaling = logScaleSlider.value;
            if (VN_Configuration.activeConfig != null)
                VN_Configuration.activeConfig.historyLogscale = logScaling;

            foreach (HistoryLog log in logs)
            {
                log.nameText.fontSize = log.nameFontSize + textScaling;
                log.dialogueText.fontSize = log.dialogueFontSize + textScaling;

                FitLogToText(log);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < logs.Count; i++)
            {
                DestroyImmediate(logs[i].container);
            }

            logs.Clear();
        }

        public void Rebuild()
        {
            foreach (var state in manager.history)
            {
                CreateLog(state);
            }
        }

        public void ScrollToBottom()
        {
            // 设置滚动视图的垂直位置到 0（最下方）
            Canvas.ForceUpdateCanvases();
            scrollRect.verticalNormalizedPosition = 0f;
        }
    }
}