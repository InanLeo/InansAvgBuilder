using System.Collections;
using System.Collections.Generic;
using DIALOGUE;
using History;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

internal sealed class HistoryPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    internal int Direction;
    private int? pointer;

    public void OnPointerDown(PointerEventData data)
    {
        var game = DialogueSystem.instance;
        if (data.button != PointerEventData.InputButton.Left || pointer.HasValue ||
            !game || !game.Inputs.CanRoute || !HistoryManager.instance) return;
        pointer = data.pointerId;
        if (Direction == 0) game.ToggleUserView();
        else HistoryManager.instance.StartHold(Direction);
    }

    public void OnPointerUp(PointerEventData data)
    {
        if (pointer != data.pointerId) return;
        pointer = null;
        if (Direction != 0 && HistoryManager.instance) HistoryManager.instance.ReleaseHold(Direction);
    }

    public void OnPointerExit(PointerEventData data) => OnPointerUp(data);

    private void OnDisable()
    {
        if (pointer.HasValue && HistoryManager.instance) HistoryManager.instance.ReleaseHold(Direction);
        pointer = null;
    }
}

public class HistoryNavigation : MonoBehaviour
{

    public int progress = 0;

    [SerializeField] private TextMeshProUGUI statusText;

    HistoryManager manager => HistoryManager.instance;

    List<HistoryState> history => manager.history;

    private DialogueData live;
    private int shownPresentation;
    private object scope;
    private int direction;
    private int epoch;
    private double repeatAt;
    private UnityEngine.InputSystem.InputAction heldAction;
    private int first;

    public bool isViewingHistory = false;
    public bool disableHistory = false;
    public bool canNavigate => !DialogueSystem.instance.conversationManager.isOnLogicalLine;

    private TextMeshProUGUI previous, forward, hide;

    private TextMeshProUGUI Control(string name, int step, float x)
    {
        var button = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        var label = button.GetComponent<TextMeshProUGUI>();
        button.layer = statusText.gameObject.layer;
        label.rectTransform.SetParent(statusText.transform.parent, false);
        label.rectTransform.sizeDelta = new Vector2(step == 0 ? 144 : 100, 56);
        label.rectTransform.anchoredPosition = new Vector2(x, -22);
        label.font = DialogueSystem.instance.dialogueContainer.dialogueText.font;
        label.fontSize = 22;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = true;
        button.AddComponent<HistoryPress>().Direction = step;
        return label;
    }

    private void Start()
    {
        statusText.raycastTarget = false;
        statusText.fontSize = 24;
        statusText.alignment = TextAlignmentOptions.Center;
        statusText.rectTransform.anchoredPosition = new Vector2(-844, -69);
        statusText.text = "";
        previous = Control("HistoryBack", -1, -892);
        forward = Control("HistoryForward", 1, -784);
        hide = Control("ToggleDialogue", 0, 836);
        foreach (var press in statusText.canvas.rootCanvas.GetComponentsInChildren<DialoguePress>(true))
            press.readingControls = this;
    }

    internal bool HitsControl(Vector2 point, Camera camera)
    {
        bool Hits(TextMeshProUGUI label) => label && label.isActiveAndEnabled && label.raycastTarget &&
            !label.canvasRenderer.cull && RectTransformUtility.RectangleContainsScreenPoint(label.rectTransform, point, camera) &&
            label.Raycast(point, camera);
        return Hits(previous) || Hits(forward) || Hits(hide);
    }

    private void Update()
    {
        if (!DialogueSystem.instance || !manager || !previous) return;
        var game = DialogueSystem.instance;
        var strings = LocalizationManager.Instance;
        bool available = !disableHistory && game.Inputs.CanRoute;
        bool back = available && (isViewingHistory ? progress > first : game.conversationManager.CanAdvance &&
            history.Count > 0 && history[history.Count - 1].reviewScope == manager.ReviewScope);
        previous.text = strings.GetLocalizedString("readBack");
        forward.text = strings.GetLocalizedString("readForward");
        hide.text = strings.GetLocalizedString("readHide");
        previous.alpha = back ? 1f : 0.4f;
        forward.alpha = available && isViewingHistory ? 1f : 0.4f;
        hide.alpha = available && game.conversationManager.CanAdvance ? 1f : 0.4f;
    }

    internal void CancelForLoad()
    {
        ReleaseHold();
        var game = DialogueSystem.instance;
        if (game)
        {
            game.onUserPrompt_Next -= ReturnToLive;
            if (isViewingHistory) game.OnStopViewingHistory();
        }
        live = null;
        scope = null;
        isViewingHistory = false;
        progress = 0;
        if (statusText) statusText.text = "";
    }

    private bool Current => isViewingHistory && scope == manager.ReviewScope &&
        shownPresentation == DialogueSystem.instance.conversationManager.Presentation;

    public void GoForward()
    {
        if (!Current || !DialogueSystem.instance.Inputs.CanRoute) return;
        if (progress >= history.Count - 1) { ReturnToLive(); return; }
        Show(progress + 1);
    }

    private void ReturnToLive()
    {
        if (!Current) return;
        var game = DialogueSystem.instance;
        game.Inputs.WaitForRelease();
        Display(live);
        CancelForLoad();
    }

    public void GoBack()
    {
        var game = DialogueSystem.instance;
        if (disableHistory || !canNavigate || !game.Inputs.CanRoute || game.UserHidden ||
            history.Count == 0 || game.conversationManager.WaitingForCommand) return;
        if (!isViewingHistory)
        {
            if (!game.conversationManager.CanAdvance || game.conversationManager.architect.isBuilding ||
                game.conversationManager.isWaitingOnAutuTimer || !game.PresentsDialogue ||
                history[history.Count - 1].reviewScope != manager.ReviewScope) return;
            first = history.Count - 1;
            while (first > 0 && history[first - 1].reviewScope == manager.ReviewScope &&
                history[first - 1].visit + 1 == history[first].visit) first--;
            scope = manager.ReviewScope;
            shownPresentation = game.conversationManager.Presentation;
            live = DialogueData.Capture();
            progress = history.Count;
            isViewingHistory = true;
            game.onUserPrompt_Next += ReturnToLive;
            game.OnStartViewingHistory();
        }
        if (Current && progress > first) Show(progress - 1);
    }

    private void Show(int index)
    {
        progress = index;
        DialogueSystem.instance.Inputs.WaitForRelease();
        Display(history[index].dialogue, review: true);
        UpdateStatusText();
    }

    // A log entry is a text view, never a command to rebuild live actors, media or the queue.
    private static void Display(DialogueData data, bool review = false)
    {
        DialogueData.Apply(data, review);
        var text = DialogueSystem.instance.dialogueContainer.dialogueText;
        text.maxVisibleCharacters = int.MaxValue;
        text.ForceMeshUpdate();
    }

    public void UpdateStatusText() => statusText.text = $"{progress - first + 1} / {history.Count - first}";

    internal void ReleaseHold(int expected = 0)
    {
        if (expected != 0 && expected != direction) return;
        direction = 0;
        heldAction = null;
    }

    internal void StartHold(int step, UnityEngine.InputSystem.InputAction action)
    {
        ReleaseHold();
        if (step < 0) manager.GoBack();
        else manager.GoForward();
        if (!Current || step < 0 && progress == first) return;
        direction = step;
        heldAction = action;
        epoch = DialogueSystem.instance.Inputs.Epoch;
        repeatAt = Time.unscaledTimeAsDouble + 0.4;
    }

    private void LateUpdate()
    {
        if (direction == 0) return;
        var inputs = DialogueSystem.instance.Inputs;
        if (!Current || disableHistory || epoch != inputs.Epoch || inputs.ReadingPaused ||
            heldAction != null && !heldAction.IsPressed())
        {
            ReleaseHold();
            return;
        }
        if (Time.unscaledTimeAsDouble < repeatAt) return;
        if (!inputs.CanRoute) { ReleaseHold(); return; }
        int previous = progress;
        if (direction < 0) GoBack();
        else GoForward();
        if (!Current || progress == previous || direction < 0 && progress == first) ReleaseHold();
        epoch = inputs.Epoch;
        repeatAt = Time.unscaledTimeAsDouble + 0.12;
    }

    private void OnDisable() => ReleaseHold();
}
