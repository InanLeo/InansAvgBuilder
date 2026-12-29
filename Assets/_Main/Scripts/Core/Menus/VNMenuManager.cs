using DG.Tweening;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class VNMenuManager : MonoBehaviour
{
    public static VNMenuManager instance;


    private MenuPage activePage = null;
    private bool isOpen = false;
    internal bool IsOpen => isOpen;
    
   
    [SerializeField] private CanvasGroup root;
    [SerializeField] private MenuPage[] pages;

    private CanvasGroupController rootCG;
    [SerializeField] private UIConfirmationMenu uiChiceMenu;
    internal UIConfirmationMenu ConfirmationMenu => uiChiceMenu;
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

        DOTween.SetTweensCapacity(5000, 500);
    }

    void Start()
    {
        rootCG = new CanvasGroupController(this, root);
    }

    private MenuPage GetPage(MenuPage.PageType pageType)
    {
        return pages.FirstOrDefault(page => page.pageType == pageType);

    }

    public void OpenSavePage()
    {
        if (WhiteScreenController.Blocking) return;
        var page = GetPage(MenuPage.PageType.SaveAndLoad);
        var slm = page.anim.GetComponentInParent<SaveAndLoadMenu>();
        slm.menuFunction = SaveAndLoadMenu.MenuFunction.save;
        OpenPage(page);
    }

    public void OpenLoadPage()
    {
        if (WhiteScreenController.Blocking) return;
        var page = GetPage(MenuPage.PageType.SaveAndLoad);
        var slm = page.anim.GetComponentInParent<SaveAndLoadMenu>();
        slm.menuFunction = SaveAndLoadMenu.MenuFunction.load;
        OpenPage(page);

    }


    public void OpenConfigPage()
    {
        var page = GetPage(MenuPage.PageType.Config);
        OpenPage(page);
    }

    public void OpenGarllyPage()
    {
        var page = GetPage(MenuPage.PageType.Gallery);
        OpenPage(page);
    }

    public void OpenFlowchartPage()
    {
        var page = GetPage(MenuPage.PageType.Flowchart);
        OpenPage(page);
    }


  

    private void OpenPage(MenuPage page)
    {
        if (page == null || WhiteScreenController.Blocking)
            return;

        if (activePage != null && activePage != page)
        {
            activePage.Close();
        }

        page.Open();
        activePage = page;

        if (!isOpen)
        {
            OpenRoot();
        }
    }

    private void OpenRoot()
    {
        rootCG.Show(immediate:true);
        rootCG.SetInteractabelState(true);
        isOpen = true;
    }

    public void CloseRoot()
    {
        if (activePage is SaveAndLoadMenu slots)
            slots.CancelConfirmation();

        rootCG.Hide(immediate: true);
        rootCG.SetInteractabelState(false);
        if (isOpen)
            DIALOGUE.InputRouter.MenuClosed();
        isOpen = false;
    }
    //
    public void Home()
    {
        VN_Configuration.activeConfig.Save();

        UnityEngine.SceneManagement.SceneManager.LoadScene(MainMenu.MAIN_MENU_SCENE);
    }
    public void ClickHome()
    {
        if (WhiteScreenController.Blocking) return;
        string localizedText = LocalizationManager.Instance.GetLocalizedString("mainMenu");
        

        uiChiceMenu.Show(localizedText, new UIConfirmationMenu.ConfirmationButton(Home), new UIConfirmationMenu.ConfirmationButton(null));

    }
    public void ClickQuit()
    {
        if (WhiteScreenController.Blocking) return;
        string localizedText = LocalizationManager.Instance.GetLocalizedString("quit");
        

        uiChiceMenu.Show(localizedText, new UIConfirmationMenu.ConfirmationButton(Quit), new UIConfirmationMenu.ConfirmationButton(null));

    }

    private void Quit()
    {
        Application.Quit();
    }

    public void OnDemoFinish()
    {
        string localizedText = LocalizationManager.Instance.GetLocalizedString("end");


        uiChiceMenu.Show(localizedText, new UIConfirmationMenu.ConfirmationButton(Home), new UIConfirmationMenu.ConfirmationButton(Quit));
    }
}
