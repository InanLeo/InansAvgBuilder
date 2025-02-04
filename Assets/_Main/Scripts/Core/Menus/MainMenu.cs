using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using VISUALNOVEL;

public class MainMenu : MonoBehaviour
{

    public const string MAIN_MENU_SCENE = "Main Menu";

    public static MainMenu instance { get; private set; }

    public bool pureNewGame = false;
    public bool FlowChartNewgame = false;

    public AudioClip menuMusic;
    public CanvasGroup mainPanel;
    private CanvasGroupController mainCG;

    private void Awake()
    {
        instance = this;
    }

    
    void Start()
    {
        mainCG = new CanvasGroupController(this, mainPanel);
        AudioManager.instance.PlayTrack(menuMusic,channel:0, startingVolume: 1);
    }

    // Update is called once per frame
    public void StartNewGame()
    {
        pureNewGame = true;
        VNGameSave.activeFile = new VNGameSave();
        StartCoroutine(StartingGame());
        
    }

    public void ContinueGame()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }

    public void LoadGame(VNGameSave file)
    {
        VNGameSave.activeFile = file;
        StartCoroutine(StartingGame());
    }

    public void StartGameOnflowChart()
    {
        FlowChartNewgame = true;
        VNGameSave.activeFile = new VNGameSave();
        StartCoroutine(StartingGame());
    }

    private IEnumerator StartingGame()
    {
        mainCG.Hide(speed: 0.5f);
        AudioManager.instance.StopTrack(0);

        while (mainCG.isVisable)
        {
            yield return null;
        }

        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }
}
