using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using DIALOGUE;

public class ChoicePanel : MonoBehaviour
{
    public static ChoicePanel instance { get; private set; }

    [SerializeField] private const float BUTTON_MIN_WIDTH = 50;
    [SerializeField] private const float BUTTON_MAX_WIDTH = 1000;
    [SerializeField] private float BUTTON_WIDTH_PADDING = 25;

    [SerializeField] private float BUTTON_HEIGHT_PERLINE = 50f;
    [SerializeField] private float BUTTON_HEIGHT_PADDING = 20f;

    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private GameObject choiceButtonPrefab;
    [SerializeField] private VerticalLayoutGroup buttonLayoutGroup;

    private CanvasGroupController cg = null;
    private List<ChoiceButton> buttons = new List<ChoiceButton>();

    public ChoicePanelDecision lastDecision { get; private set; } = null;

    public bool isWaitingOnUserChoice { get; private set; } = false;



    private void Awake()
    {
        if (instance == null)
        {
            instance = this;


        }
        else
        {
            DestroyImmediate(gameObject);
        }
    }


    // Start is called before the first frame update
    void Start()
    {
       

        cg = new CanvasGroupController(this, canvasGroup);
        
        cg.alpha = 0;

        cg.SetInteractabelState(active: false);
    }

    public void Show(string question, string[] choices)
    {
        DialogueSystem.instance.HideDL();

        lastDecision = new ChoicePanelDecision(question, choices);

        isWaitingOnUserChoice = true;

        cg.Show();
        cg.SetInteractabelState(active: true);

        titleText.text = question;
        StartCoroutine(GenerateChoices(choices));
    }

    private IEnumerator GenerateChoices(string[] choices)
    {
        float maxWidth = 0;

        for (int i = 0; i < choices.Length; i++)
        {
            ChoiceButton choiceButton;
            if(i < buttons.Count)
            {
                choiceButton = buttons[i];
            }
            else
            {
                GameObject newButtonObject = Instantiate(choiceButtonPrefab, buttonLayoutGroup.transform);
                newButtonObject.SetActive(true);

                Button newButton = newButtonObject.GetComponent<Button>();
                TextMeshProUGUI newTitle = newButton.GetComponentInChildren<TextMeshProUGUI>();
                LayoutElement newLayout = newButton.GetComponent<LayoutElement>();

                choiceButton = new ChoiceButton { button = newButton, layout = newLayout, title = newTitle };

                buttons.Add(choiceButton);
            }

            choiceButton.button.onClick.RemoveAllListeners();
            int buttonIndex = i;
            choiceButton.button.onClick.AddListener(() => AcceptAnswer(buttonIndex));
            choiceButton.title.text = choices[i];

            float buttonWidth = Mathf.Clamp(BUTTON_WIDTH_PADDING + choiceButton.title.preferredWidth,BUTTON_MIN_WIDTH,BUTTON_MAX_WIDTH);
            maxWidth = Mathf.Max(maxWidth, buttonWidth);
        }

        foreach(var button in buttons)
        {
            button.layout.preferredWidth = maxWidth;
        }

        for(int i = 0; i < buttons.Count; i++)
        {
            bool show = i < choices.Length;
            buttons[i].button.gameObject.SetActive(show);
        }

        yield return new WaitForEndOfFrame();

        foreach(var button in buttons)
        {
            
            int lines = button.title.textInfo.lineCount;
            // Debug.Log(lines);
            button.layout.preferredHeight = (BUTTON_HEIGHT_PADDING) + (BUTTON_HEIGHT_PERLINE * lines);
        }
    }


    public void Hide()
    {
        DialogueSystem.instance.ShowDL();
        cg.Hide();
        cg.SetInteractabelState(false);
    }

#if UNITY_EDITOR
    internal void CancelTrialChoice(ChoicePanelDecision request)
    {
        if (!isWaitingOnUserChoice || request != lastDecision) return;
        isWaitingOnUserChoice = false;
        DialogueSystem.instance.Inputs.WaitForRelease();
        Hide();
    }
#endif

    private void AcceptAnswer(int index)
    {
        if (!isWaitingOnUserChoice || !DialogueSystem.instance.Inputs.CanSubmitPanel ||
            index < 0 || index >= lastDecision.choices.Length)
        {
            return;
        }

        lastDecision.answerIndex = index;
        isWaitingOnUserChoice = false;
        DialogueSystem.instance.Inputs.WaitForRelease();
        Hide();
    }

    public class ChoicePanelDecision
    {
        public string question = string.Empty;
        public int answerIndex = -1;
        public string[] choices = new string[0];

        public ChoicePanelDecision(string question, string[] choices)
        {
            this.question = question;
            this.choices = choices;
            answerIndex = -1;

        }
    }

    private struct ChoiceButton
    {
        public Button button;
        public TextMeshProUGUI title;
        public LayoutElement layout;
    }

}
