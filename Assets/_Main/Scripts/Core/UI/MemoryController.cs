using COMMANDS;
using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting.Antlr3.Runtime;
using UnityEngine;
using static VariableStore;

public class MemoryController : MonoBehaviour
{
    public static MemoryController instance { get; private set; }
    // Start is called before the first frame update
    [SerializeField] private CanvasGroup Memory;
    private CanvasGroupController MemoryCG;

    private bool isOn = false;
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
        MemoryCG = new CanvasGroupController(this, Memory);
    }

    public void toggleMemory()
    {
        if (!isOn)
        {
            OpenRoot();
        }
        else
        {
            CloseRoot();
        }
    }

    public void OpenRoot()
    {
        MemoryCG.Show(1);
      
        isOn = true;
    }

    public void CloseRoot()
    {
        MemoryCG.Hide(1);

        isOn = false;
    }
}
