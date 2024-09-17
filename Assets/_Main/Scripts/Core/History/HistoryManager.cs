using System.Collections;
using System.Collections.Generic;
using DIALOGUE;
using UnityEngine;

namespace History
{
    [RequireComponent(typeof(HistoryNavigation))]

    public class HistoryManager : MonoBehaviour
    {
        [SerializeField] public int HISTORY_CACHE_LIMIT = 100;
        public static HistoryManager instance { get; private set; }
        public List<HistoryState> history = new List<HistoryState>();

        private HistoryNavigation navigation;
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
        }
        // Start is called before the first frame update
        void Start()
        {
            DialogueSystem.instance.onClear += LogCurrentState;
        }

        public void LogCurrentState()
        {
            HistoryState state = HistoryState.Capture();
            history.Add(state);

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