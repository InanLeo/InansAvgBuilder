using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DIALOGUE;
using UnityEngine.Audio;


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
        // Restoring the authored slider minimum does not fire onValueChanged.
        SetTextSpeed();
        ui.autoreadSpeed.onValueChanged.AddListener(StoreAutoReadPreference);
    }

    private void OnDestroy()
    {
        if (ui.autoreadSpeed != null)
            ui.autoreadSpeed.onValueChanged.RemoveListener(StoreAutoReadPreference);
    }

    // Persist the slider independently of the existing quick-read timing callback.
    private void StoreAutoReadPreference(float value)
    {
        config.dialogueAutoReadSpeed = value;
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
        [Header("Button Sprites")]
        [SerializeField] private Sprite selectedSprite;  // Sprite for selected button
        [SerializeField] private Sprite unselectedSprite; // Sprite for unselected button

        [Header("Toggle Sprites")]
        [SerializeField] private Sprite TselectedSprite;  // Sprite for selected button
        [SerializeField] private Sprite TunselectedSprite; // Sprite for unselected button

        [Header("General")] 
        public Button Fullscreen;
        public Button windowed;

        public TMP_Dropdown resolution;
        public Toggle skipUnreadText;
        public Toggle StopSkipBeforeChoice;
        public Slider architectspeed, autoreadSpeed;

        [Header("Audio")]
        public Slider MasterVolume;
        public Slider musicVolume;
        public Slider SFXVolume;
        public Slider VoiceVolume;

        public void SetButtonColors(Button A, Button B, bool selectedA)
        {
            A.GetComponent<Image>().sprite = selectedA ? selectedSprite : unselectedSprite;
            B.GetComponent<Image>().sprite = !selectedA ? selectedSprite : unselectedSprite;
        }

        public void SetButtonColor(Button A, bool selectedA)
        {
           A.GetComponent<Image>().sprite = selectedA ? TselectedSprite : TunselectedSprite;
           

          // A.GetComponentInChildren<TextMeshProUGUI>().color = selectedA ? Text_selectedColor : Text_UnselectedColor;
            
        }

    }
    //ui Callable functions
    public void SetDisplayToFullscreen(bool fullscreen)
    {
        Screen.fullScreen = fullscreen;
        ui.SetButtonColors(ui.Fullscreen, ui.windowed, fullscreen);
    }

    public void SetDisplayResolution()
    {
        string resolution = ui.resolution.captionText.text;
        string[] values = resolution.Split('x');

        if (int.TryParse(values[0], out int width) && int.TryParse(values[1], out int height))
        {
            Screen.SetResolution(width,height, Screen.fullScreen);
            config.display_resolution = resolution;
        }
        else
        {
            Debug.LogError($"parsing error for screen resolution [{resolution}] could not be parsed into widthxHeight");
        }
    }

    public void SetSkipUnread()
    {
      
        config.skipUnreadText = !config.skipUnreadText;
        
        
    }

    public void SetContinueSkippingAfterChoice()
    {
        config.continueSkippingAfterChoice = !config.continueSkippingAfterChoice;


        
    }

    public void SetTextSpeed()
    {
        config.dialogueTextSpeed = ui.architectspeed.value;

        if (DialogueSystem.instance != null)
        {
            DialogueSystem.instance.conversationManager.architect.speedMultiplier = config.dialogueTextSpeed; // the speed is a multiplier
        }
        
    }

    public void SetAutoSpeed()
    {
        config.dialogueAutoReadSpeed = ui.autoreadSpeed.value;

        if (DialogueSystem.instance != null)
        {
            AutoReader autoReader = DialogueSystem.instance.autoReader;

            if (autoReader != null)
            {
                autoReader.speed = config.dialogueAutoReadSpeed; // the speed is the reversed.
            }
        }

       
    }

    public void SetMusicVolume()
    {
        config.musicVolume = ui.musicVolume.value;
        AudioMixerGroup mixer = AudioManager.instance.musicMixer;
        AnimationCurve audioFalloff = AudioManager.instance.audioFalloffCurve;

        mixer.audioMixer.SetFloat(AudioManager.MUSIC_VOLUME_PARAMETER_NAME, audioFalloff.Evaluate(config.musicVolume));

    }

    public void SetSoundVolume()
    {
        config.sfxVolume = ui.SFXVolume.value;
        AudioMixerGroup mixer = AudioManager.instance.sfxMixer;
        AnimationCurve audioFalloff = AudioManager.instance.audioFalloffCurve;

        mixer.audioMixer.SetFloat(AudioManager.SFX_VOLUME_PARAMETER_NAME, audioFalloff.Evaluate(config.sfxVolume));
    }

    public void SetVoiceVolume()
    {
        config.voicesVolume = ui.VoiceVolume.value;
        AudioMixerGroup mixer = AudioManager.instance.voiceMixer;
        AnimationCurve audioFalloff = AudioManager.instance.audioFalloffCurve;

        mixer.audioMixer.SetFloat(AudioManager.VOICES_VOLUME_PARAMETER_NAME, audioFalloff.Evaluate(config.voicesVolume));
    }

    public void SetMastVolume()
    {
        config.MasterVolume = ui.MasterVolume.value;
        AudioMixerGroup mixer = AudioManager.instance.masterMixer;
        AnimationCurve audioFalloff = AudioManager.instance.audioFalloffCurve;

        mixer.audioMixer.SetFloat(AudioManager.MASTER_VOLUME_PARAMETER_NAME, audioFalloff.Evaluate(config.MasterVolume));
    }
}
