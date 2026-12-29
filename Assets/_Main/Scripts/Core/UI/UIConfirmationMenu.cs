using System;
using UnityEngine.Events;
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

    private UnityEngine.Localization.Components.LocalizeStringEvent defaultTitle;
    private UnityAction onYes;
    private UnityAction onNo;
    private int requestId;
    internal bool IsOpen { get; private set; }
    internal bool HasTitle(string expected) => title && title.text == expected;

    void Awake()
    {
        instance = this;
    }

    void Start()
    {
        rootCG = new CanvasGroupController(this, root);
        bannerCG = new CanvasGroupController(this, banner);
    }

    private void OnDisable()
    {
        IsOpen = false;
        ClearRequest();
    }

    private void ClearRequest()
    {
        requestId++;
        if (onYes != null && yesButton != null)
            yesButton.onClick.RemoveListener(onYes);
        if (onNo != null && noButton != null)
            noButton.onClick.RemoveListener(onNo);
        onYes = null;
        onNo = null;
    }

    public void Show(string title, params ConfirmationButton[] options)
    {
        ClearRequest();
        if (options.Length == 0)
        {
            Debug.LogError("Confirmation menu requires an option");
            Hide();
            return;
        }

        // The prefab's asynchronous default Quit translation must not overwrite a live request.
        var binding = this.title.GetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>();
        if (binding && binding.enabled)
        {
            defaultTitle = binding;
            binding.enabled = false;
        }
        this.title.text = title;
        int id = requestId;
        ConfirmationButton yes = options[0];
        ConfirmationButton no = options.Length > 1 ? options[1] : new ConfirmationButton(null);
        onYes = () => Resolve(id, yes);
        onNo = () => Resolve(id, no);
        yesButton.onClick.AddListener(onYes);
        noButton.onClick.AddListener(onNo);
        ShowPanel();
    }

    internal Action ShowCancelable(string title, Action confirm)
    {
        Show(title, new ConfirmationButton(confirm), new ConfirmationButton(null));
        int id = requestId;
        return () =>
        {
            if (this != null && requestId == id)
                Hide();
        };
    }

    private void Resolve(int id, ConfirmationButton option)
    {
        if (id != requestId)
            return;

        // Retire this request before the callback can open another dialog.
        if (option.autoCloseOnQuit)
            Hide();
        else
            ClearRequest();
        option.action?.Invoke();
    }

    public void Hide()
    {
        if (IsOpen)
            DIALOGUE.InputRouter.MenuClosed();
        IsOpen = false;
        ClearRequest();
        bannerCG.Hide(1, true);
        rootCG.Hide(4f);
        rootCG.SetInteractabelState(false);
    }

    public void ShowConUI()
    {
        ClearRequest();
        if (defaultTitle)
        {
            defaultTitle.enabled = true;
            defaultTitle = null;
        }
        ShowPanel();
    }

    private void ShowPanel()
    {
        IsOpen = true;
        bannerCG.Show(1, true);
        rootCG.Show(4f);
        rootCG.SetInteractabelState(true);
    }

    public void HideConUI()
    {
        // The prefab invokes this persistent No handler before runtime listeners.
        if (onNo != null)
            onNo();
        else
            Hide();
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
