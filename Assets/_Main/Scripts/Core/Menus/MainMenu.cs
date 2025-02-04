using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using VISUALNOVEL;

public class MainMenu : MonoBehaviour
{
    // Start is called before the first frame update
    public AudioClip menuMusic;
    void Start()
    {
        AudioManager.instance.PlayTrack(menuMusic, startingVolume: 1);
    }

    // Update is called once per frame
    public void StartNewGame()
    {
        VNGameSave.activeFile = new VNGameSave();
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }

    public void ContinueGame()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }

    public void StartGameOnSave()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }

    public void StartGameOnflowChart()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene("Game Scene");
    }
}
