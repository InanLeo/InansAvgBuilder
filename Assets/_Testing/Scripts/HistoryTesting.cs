using System.Collections;
using System.Collections.Generic;
using History;
using JetBrains.Annotations;
using UnityEngine;

public class HistoryTesting : MonoBehaviour
{
    public HistoryState State = new HistoryState();
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.H))
        {
            State = HistoryState.Capture();
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            State.Load();
        }
    }
}
