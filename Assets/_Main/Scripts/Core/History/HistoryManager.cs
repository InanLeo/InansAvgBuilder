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

        public bool isViewHistory =>
#if UNITY_EDITOR
            VISUALNOVEL.VNManager.Session.Trial?.Reviewing == true ||
#endif
            navigation.isViewingHistory;

        private HistoryNavigation navigation;
        private long nextVisit;
        internal object ReviewScope { get; private set; } = new object();

        internal void EndReviewRange()
        {
            navigation.CancelForLoad();
            ReviewScope = new object();
        }

        internal void StartHold(int direction, UnityEngine.InputSystem.InputAction action = null) =>
            navigation.StartHold(direction, action);
        internal void ReleaseHold(int direction = 0) => navigation.ReleaseHold(direction);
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
            if (isViewHistory) return;
            HistoryState state = HistoryState.Capture();
            state.reviewScope = ReviewScope;
            state.visit = ++nextVisit;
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

        public void GoForward()
        {
#if UNITY_EDITOR
            if (RouteReview(VISUALNOVEL.ReviewHistory.Direction.Forward)) return;
#endif
            navigation.GoForward();
        }

        public void GoBack()
        {
#if UNITY_EDITOR
            if (RouteReview(VISUALNOVEL.ReviewHistory.Direction.Back)) return;
#endif
            navigation.GoBack();
        }

#if UNITY_EDITOR
        private bool RouteReview(VISUALNOVEL.ReviewHistory.Direction direction)
        {
            var runner = VISUALNOVEL.VNManager.Session.Trial;
            if (runner?.ReviewBound != true) return false;
            if (instance == this && !navigation.disableHistory && DialogueSystem.instance.Inputs.CanRoute)
                runner.NavigateReview(runner.Current, runner.ReviewView, direction);
            return true;
        }
#endif
    }
}