using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class UIConfirmationMenu : MonoBehaviour
{
    [SerializeField] private CanvasGroup root;
    private CanvasGroupController rootCG;

    [SerializeField] private CanvasGroup banner;
    private CanvasGroupController bannerCG;


    // Start is called before the first frame update
    void Start()
    {
        rootCG = new CanvasGroupController(this, root);
        bannerCG = new CanvasGroupController(this, banner);
    }

    // Update is called once per frame

    public void ShowConUI()
    {
        bannerCG.Show(1,true);
        rootCG.Show(3f);
        rootCG.SetInteractabelState(true);
    }

    public void HideConUI()
    {
        bannerCG.Hide(1, true);
        rootCG.Hide(3f);
        rootCG.SetInteractabelState(false);
    }
}
