using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using VISUALNOVEL;
using DG.Tweening;
using UnityEngine.UI;
using UnityEngine.Localization.Settings; // 引入 Unity Localization 组件

public class MainMenu : MonoBehaviour
{

    public const string MAIN_MENU_SCENE = "Main Menu";

    public static MainMenu instance { get; private set; }

    public bool pureNewGame = false;
    public bool FlowChartNewgame = false;
    private Sequence rotationSequence;

    public AudioClip menuMusic;
    public CanvasGroup mainPanel;
    private CanvasGroupController mainCG;

    public CanvasGroup startImage;
    private CanvasGroupController startImageCG;

    [SerializeField] private CanvasGroup bubbles;
    [SerializeField] private UIConfirmationMenu uiChiceMenu;

 
    private void Awake()
    {
        instance = this;
       
    }

    
    void Start()
    {
        mainCG = new CanvasGroupController(this, mainPanel);
        startImageCG = new CanvasGroupController(this, startImage);

        
        AudioManager.instance.PlayTrack(menuMusic,channel:1, startingVolume: 1, loop:true);
    }

    // Update is called once per frame
    public void ClickStartNewGame()
    {
        //string localizedText = LocalizationManager.Instance.GetLocalizedString("newGame");
        

       // uiChiceMenu.Show(localizedText, new UIConfirmationMenu.ConfirmationButton(StartNewGame),new UIConfirmationMenu.ConfirmationButton(null));
        StartNewGame();
    }



    private void StartNewGame()
    {
        pureNewGame = true;
        VNManager.BeginSession(new VNGameSave());
        StartCoroutine(StartingGame());
    }

    public void ContinueGame()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }

    public void LoadGame(VNGameSave file)
    {
        if (file == null || !file.TryBeginLoad())
            return;

        StartCoroutine(StartingGame());
    }

    public void StartGameOnflowChart()
    {
        FlowChartNewgame = true;
        VNManager.BeginSession(new VNGameSave());
        StartCoroutine(StartingGame());
    }

    private IEnumerator StartingGame()
    {


        mainPanel.DOFade(0, 2f).SetLink(mainPanel.gameObject);
        mainCG.SetInteractabelState(false);

        while (mainCG.isVisable)
        {
            yield return null;
        }

        
        
        VN_Configuration.activeConfig.Save();
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }



    private void OnDestroy()
    {
        if (rotationSequence != null)
        {
            rotationSequence.Kill();
        }
        if (instance == this)
        {
            instance = null;
            if (AudioManager.instance != null)
                AudioManager.instance.StopTrack(1);
        }
        // 如果对象销毁，确保相关动画被终止

    }
}
