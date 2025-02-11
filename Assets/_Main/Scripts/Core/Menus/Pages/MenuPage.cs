using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

public class MenuPage : MonoBehaviour
{
    public enum PageType { SaveAndLoad, Config, Gallery, Flowchart }
    public PageType pageType;

    private const string OPEN = "Open";
    private const string CLOSE = "Close";
    [SerializeField] public Animator anim;
    public virtual void Open()
    {
        anim.SetTrigger(OPEN);
    }

    public virtual void Close(bool closeAllMenus = false)
    {
        anim.SetTrigger(CLOSE);

        if (closeAllMenus)
        {
            VNMenuManager.instance.CloseRoot();
        }
    }
}
