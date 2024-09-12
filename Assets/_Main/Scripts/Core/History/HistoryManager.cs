using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace History
{
    [RequireComponent(typeof(HistoryNavigation))]

    public class HistoryManager : MonoBehaviour
    {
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

        }

        public void LogCurrentState()
        {
            HistoryState state = HistoryState.Capture();
            history.Add(state);
        }

        public void LoadState(HistoryState state)
        {
            state.Load();
        }
    }
}