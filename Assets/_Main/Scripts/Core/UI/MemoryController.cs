using COMMANDS;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static VariableStore;

public class MemoryController : MonoBehaviour
{
    public MemoryController instance { get; private set; }
    // Start is called before the first frame update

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
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
