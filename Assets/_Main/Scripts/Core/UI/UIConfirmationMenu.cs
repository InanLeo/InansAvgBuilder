using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

using UnityEngine.UI;

public class UIConfirmationMenu : MonoBehaviour
{
    public static UIConfirmationMenu instance;
    [SerializeField] private CanvasGroup root;
    private CanvasGroupController rootCG;

    [SerializeField] private CanvasGroup banner;
    private CanvasGroupController bannerCG;

    [SerializeField] private Button yesButton;
    [SerializeField] private Button noButton;

    [SerializeField] private TextMeshProUGUI title;

    private GameObject[] activeOptions;

    void Awake()
    {
        instance = this;
    }
    // Start is called before the first frame update
    void Start()
    {
        rootCG = new CanvasGroupController(this, root);
        bannerCG = new CanvasGroupController(this, banner);
    }

    // Update is called once per frame

    public void Show(string title, params ConfirmationButton[] options)
    {
        if (options.Length == 0)
        {
            Debug.LogError("Confirmation menu need more than 1 button");
        }

        this.title.text = title;

        CreateOptionButton(options);
        bannerCG.Show(1, true);
        rootCG.Show(4f);
        rootCG.SetInteractabelState(true);
    }

    public void Hide()
    {
        bannerCG.Hide(1, true);
        rootCG.Hide(4f);
        rootCG.SetInteractabelState(false);
    }

    public void ShowConUI()
    {
        bannerCG.Show(1,true);
        rootCG.Show(4f);
        rootCG.SetInteractabelState(true);
    }

    public void HideConUI()
    {
        bannerCG.Hide(1, true);
        rootCG.Hide(4f);
        rootCG.SetInteractabelState(false);
    }

    private void CreateOptionButton(ConfirmationButton[] options)
    {
        if (options.Length >= 2)
        {

            ConfirmationButton option1 = options[0];
            ConfirmationButton option2 = options[1];

            if (option1.action != null)
            {
                yesButton.onClick.AddListener(()=> option1.action.Invoke());
            }

            if (option2.action != null)
            {
                noButton.onClick.AddListener(() => option2.action.Invoke());
            }

            if(option2.autoCloseOnQuit)
                noButton.onClick.AddListener(() => Hide());
            if (option1.autoCloseOnQuit)
                yesButton.onClick.AddListener(() => Hide());
        }
        else if (options.Length == 1)
        {
            ConfirmationButton option1 = options[0];

            if (option1.action != null)
            {
                yesButton.onClick.AddListener(() => option1.action.Invoke());
            }
            Debug.LogError("Confirmation option is 1 ");
        }
        else
        {
            Debug.LogError("Confirmation menu need more than 1 button");
        }
        
    }

    public struct ConfirmationButton
    {
        
        public Action action;
        public bool autoCloseOnQuit;

        public ConfirmationButton(Action action, bool autoCloseOnClick = true)
        {
            
            this.action = action;
            this.autoCloseOnQuit = autoCloseOnClick;
        }
    }
}
