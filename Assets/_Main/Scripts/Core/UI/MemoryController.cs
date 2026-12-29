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
        MemoryCG ??= new CanvasGroupController(this, Memory);
    }

    internal void RestoreMemory(bool enabled)
    {
        MemoryCG ??= new CanvasGroupController(this, Memory);
        MemoryCG.SetImmediate(enabled);
        isOn = enabled;
    }

    internal bool StageReady => Memory != null && MemoryCG != null && !MemoryCG.isShowing && !MemoryCG.isHiding;
    internal bool StageEnabled => isOn;
#if UNITY_EDITOR
    internal float StageAlpha => Memory.alpha;

    internal void SetStageMemory(bool enabled, float alpha)
    {
        isOn = enabled;
        MemoryCG.alpha = alpha;
    }
#endif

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
