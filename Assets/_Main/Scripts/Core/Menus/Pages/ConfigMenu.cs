using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;
using Slider = UnityEngine.UI.Slider;

public class ConfigMenu : MenuPage
{
    public static ConfigMenu instance { get; private set; }
    [SerializeField] private GameObject[] panels;

    private GameObject activePanel;

    [SerializeField] public UI_ITEMS ui;

    private VN_Configuration config => VN_Configuration.activeConfig;
    // Start is called before the first frame update

    private void Awake()
    {
        instance = this;
    }
    void Start()
    {
        for (int i = 0; i < panels.Length; i++)
        {
            panels[i].SetActive(i == 0);
        }

        activePanel = panels[0];

        SetAvailableResolutions();

        LoadConfig();

    }

    private void LoadConfig()
    {
        if (File.Exists(VN_Configuration.filePath))
        {
            VN_Configuration.activeConfig = FileManager.Load<VN_Configuration>(VN_Configuration.filePath, encrypt:VN_Configuration.ENCRYPT);
        }
        else
        {
            VN_Configuration.activeConfig = new VN_Configuration();
        }

        VN_Configuration.activeConfig.Load();
    }

    private void OnApplicationQuit()
    {
        VN_Configuration.activeConfig.Save(); // questionable 
    }

    public void OpenPanel(string panelName)
    {
        GameObject panel = panels.First(p => p.name.ToLower() == panelName.ToLower());

        if (panel == null)
        {
            Debug.LogWarning($"Did not find panel call {panelName} in config menu");
            return;
        }

        

        if (activePanel != null && activePanel != panel)
        {
            activePanel.SetActive(false);
        }

        panel.SetActive(true);
        activePanel = panel;
    }

    private void SetAvailableResolutions()
    {
        Resolution[] resolutions = Screen.resolutions;

        List<string> options = new List<string>();

        for (int i = resolutions.Length - 1; i >= 0; i--)
        {
            options.Add($"{resolutions[i].width}x{resolutions[i].height}");
        }

        ui.resolution.ClearOptions();
        ui.resolution.AddOptions(options);
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    [System.Serializable]
    public class UI_ITEMS
    {
        [SerializeField] private Color button_selectedColor;
        [SerializeField] private Color button_UnselectedColor;
        [SerializeField] private Color Text_selectedColor;
        [SerializeField] private Color Text_UnselectedColor;

        [Header("General")] 
        public Button Fullscreen;
        public Button windowed;

        public TMP_Dropdown resolution;
        public Button skipUnreadText;
        public Slider architectspeed, autoreadSpeed;

        [Header("Audio")]
        public Slider musicVolume;
        public Slider SFXVolume;
        public Slider VoiceVolume;

        public void SetButtonColors(Button A, Button B, bool selectedA)
        {
            A.GetComponent<Image>().color = selectedA ? button_selectedColor : button_UnselectedColor;
            A.GetComponent<Image>().color = !selectedA ? button_selectedColor : button_UnselectedColor;

            A.GetComponentInChildren<TextMeshProUGUI>().color = selectedA ? Text_selectedColor : Text_UnselectedColor;
            A.GetComponentInChildren<TextMeshProUGUI>().color = !selectedA ? Text_selectedColor : Text_UnselectedColor;
        }
    }
    //ui Callable functions
    public void SetDisplayToFullscreen(bool fullscreen)
    {
        Screen.fullScreen = fullscreen;
    }

    public void SetDisplayResolution()
    {
        string resolution = ui.resolution.captionText.text;
        string[] values = resolution.Split('x');

        if (int.TryParse(values[0], out int width) && int.TryParse(values[1], out int height))
        {
            Screen.SetResolution(width,height, Screen.fullScreen);
            VN_Configuration.activeConfig.display_resolution = resolution;
        }
        else
        {
            Debug.LogError($"parsing error for screen resolution [{resolution}] could not be parsed into widthxHeight");
        }
    }
}
