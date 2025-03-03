using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class UIConfirmationMenu : MonoBehaviour
{
    [SerializeField] private CanvasGroup root;
    private CanvasGroupController rootCG;

    
    // Start is called before the first frame update
    void Start()
    {
        rootCG = new CanvasGroupController(this, root);
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void ShowConUI()
    {
        rootCG.Show(1.5f);
        rootCG.SetInteractabelState(true);
    }

    public void HideConUI()
    {
        rootCG.Hide();
        rootCG.SetInteractabelState(false);
    }
}
