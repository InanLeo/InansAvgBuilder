using System.Collections;
using System.Collections.Generic;
using DIALOGUE;
using UnityEngine;

namespace History
{
    [RequireComponent(typeof(HistoryNavigation))]
    [RequireComponent(typeof(HistoryLogManager))]

    public class HistoryManager : MonoBehaviour
    {
        public const int HISTORY_CACHE_LIMIT = 100;
        public static HistoryManager instance { get; private set; }
        public List<HistoryState> history = new List<HistoryState>();

        public bool isViewHistory => navigation.isViewingHistory;

        private HistoryNavigation navigation;
        public HistoryLogManager logManager { get; private set; }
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

            navigation = GetComponent<HistoryNavigation>();
            logManager = GetComponent<HistoryLogManager>();
        }
        // Start is called before the first frame update
        void Start()
        {
            DialogueSystem.instance.onClear += LogCurrentState;
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        public void LogCurrentState()
        {
            HistoryState state = HistoryState.Capture();
            history.Add(state);
            logManager.AddLog(state);

            if (history.Count > HISTORY_CACHE_LIMIT)
            {
                history.RemoveAt(0);
            }
        }

        public void LoadState(HistoryState state)
        {
            state.Load();
            
        }

        public void GoForward() => navigation.GoForward();

        public void GoBack() => navigation.GoBack();
    }
}