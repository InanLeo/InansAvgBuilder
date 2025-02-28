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

    [SerializeField] private Image Sun;
    private void Awake()
    {
        instance = this;
       
    }

    
    void Start()
    {
        mainCG = new CanvasGroupController(this, mainPanel);
        startImageCG = new CanvasGroupController(this, startImage);

        
        // AudioManager.instance.PlayTrack(menuMusic,channel:0, startingVolume: 1);
    }

    // Update is called once per frame
    public void StartNewGame()
    {
        pureNewGame = true;

       
            VNGameSave.activeFile = new VNGameSave();
        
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
        startImageCG.Hide(1f);
        AudioManager.instance.StopTrack(0);

        yield return bubbles.DOFade(0, 0.5f);
        yield return new WaitForSeconds(0.5f);

        SunRotate();

        yield return new WaitForSeconds(2f);
        DOTween.Kill(Sun.rectTransform);
        mainPanel.DOFade(0, 2f); 

        while (mainCG.isVisable)
        {
            yield return null;
        }

        
        
        VN_Configuration.activeConfig.Save();
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }

    private void SunRotate()
    {
        // 创建一个动画序列
        if (Sun == null || Sun.rectTransform == null)
        {
            Debug.LogWarning("Sun 或 RectTransform 引用为空，无法播放动画。");
            return;
        }

        rotationSequence = DOTween.Sequence();
        // 1. 缓慢的 Z 轴旋转
        rotationSequence.Append(Sun.rectTransform
            .DORotate(new Vector3(0, 0, -24.59f), 4f, RotateMode.LocalAxisAdd) // 10 秒缓慢转 360 度
            .SetEase(Ease.OutExpo)); // 缓慢启动然后加速，营造厚重感
            

        // 2. 添加轻微的抖动效果 (Shake)
        rotationSequence.Join(Sun.rectTransform
            .DOShakePosition(2f, 3f, 10, 90, false, true)  // 持续 10 秒抖动，幅度为 5f
            .SetEase(Ease.Linear));  // 匀速抖动

        // 启动序列
        rotationSequence.Play();
    }

    private void OnDestroy()
    {
        if (rotationSequence != null)
        {
            rotationSequence.Kill();
        }

        // 如果对象销毁，确保相关动画被终止
       
    }
}
