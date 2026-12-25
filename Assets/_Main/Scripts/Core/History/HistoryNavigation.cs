using System.Collections;
using System.Collections.Generic;
using DIALOGUE;
using History;
using TMPro;
using UnityEngine;

public class HistoryNavigation : MonoBehaviour
{

    public int progress = 0;

    [SerializeField] private TextMeshProUGUI statusText;

    HistoryManager manager => HistoryManager.instance;

    List<HistoryState> history => manager.history;

    HistoryState cachedState = null;
    private bool isOncacheState = false;

    public bool isViewingHistory = false;
    public bool disableHistory = false;
    public bool canNavigate => !DialogueSystem.instance.conversationManager.isOnLogicalLine;
    public void GoForward()
    {
        if(!isViewingHistory)
            return;

        HistoryState state = null;

        if (progress < history.Count - 1)
        {
            progress++;
            state = history[progress];
        }
        else
        {
            isOncacheState = true;
            state = cachedState;
        }

        DialogueSystem.instance.Inputs.WaitForRelease();
        state.Load();

        if (isOncacheState)
        {
            isViewingHistory = false;
            DialogueSystem.instance.onUserPrompt_Next -= GoForward;
            statusText.text = "";
            DialogueSystem.instance.OnStopViewingHistory();
        }
        else
        {
            UpdateStatusText();
        }
    }

    public void GoBack()
    {
        if((progress == 0 && isViewingHistory) || disableHistory || !canNavigate || history.Count == 0)
            return;

        progress = isViewingHistory ? progress - 1 : history.Count - 1;

        if (!isViewingHistory)
        {
            isViewingHistory = true;
            isOncacheState = false;
            cachedState = HistoryState.Capture();

            DialogueSystem.instance.onUserPrompt_Next += GoForward;
            DialogueSystem.instance.OnStartViewingHistory();
            
        }

        HistoryState state = history[progress];
        DialogueSystem.instance.Inputs.WaitForRelease();
        state.Load();
        UpdateStatusText();
    }

    public void UpdateStatusText()
    {
        statusText.text = $"{history.Count - progress }/{history.Count}";
    }
    
}
