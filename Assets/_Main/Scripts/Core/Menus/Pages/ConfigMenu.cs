using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DIALOGUE;

// Apply the mixer in Start, after all Awake calls but before MainMenu starts its track.
[DefaultExecutionOrder(-100)]
public class ConfigMenu : MenuPage
{
    public static ConfigMenu instance { get; private set; }
    [SerializeField] private GameObject[] panels;
    private GameObject activePanel;
    [SerializeField] public UI_ITEMS ui;

    private VN_Configuration config => VN_Configuration.activeConfig;
    private Coroutine changingDisplay;
    private DisplayMode confirmed;
    private bool watchingDisplay;

    private void Awake()
    {
        instance = this;
        _ = VN_Configuration.Current;
    }

    private void Start()
    {
        for (int i = 0; i < panels.Length; i++)
            panels[i].SetActive(i == 0);

        activePanel = panels[0];
        ConfigureReadingRows();
        config.Load();
        ui.Fullscreen.onClick.AddListener(Fullscreen);
        ui.windowed.onClick.AddListener(Windowed);
        ui.resolution.onValueChanged.AddListener(SelectResolution);
        ui.autoreadSpeed.onValueChanged.AddListener(StoreAutoReadPreference);
        ui.skipUnreadText.onValueChanged.AddListener(StoreSkipUnread);
        ui.StopSkipBeforeChoice.onValueChanged.AddListener(StoreStopAtChoice);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (ui.Fullscreen) ui.Fullscreen.onClick.RemoveListener(Fullscreen);
        if (ui.windowed) ui.windowed.onClick.RemoveListener(Windowed);
        if (ui.resolution) ui.resolution.onValueChanged.RemoveListener(SelectResolution);
        if (ui.skipUnreadText) ui.skipUnreadText.onValueChanged.RemoveListener(StoreSkipUnread);
        if (ui.StopSkipBeforeChoice) ui.StopSkipBeforeChoice.onValueChanged.RemoveListener(StoreStopAtChoice);
        if (ui.autoreadSpeed) ui.autoreadSpeed.onValueChanged.RemoveListener(StoreAutoReadPreference);
    }

    private void ConfigureReadingRows()
    {
        // The shipped general panel has three legacy rows without a preference owner.
        // Skip timing is fixed, choice autosave is unavailable and manual input always cancels Auto.
        var general = ui.architectspeed.transform.parent.parent;
        foreach (var slider in general.GetComponentsInChildren<Slider>(true))
        {
            var callbacks = slider.onValueChanged;
            for (int i = 0; i < callbacks.GetPersistentEventCount(); i++)
                if (callbacks.GetPersistentTarget(i) == this && callbacks.GetPersistentMethodName(i) == nameof(SetAutoSpeed))
                    slider.transform.parent.gameObject.SetActive(false);
        }
        var cancel = general.Find("单击取消自动")?.GetComponentInChildren<Toggle>(true);
        if (cancel)
        {
            cancel.SetIsOnWithoutNotify(true);
            cancel.interactable = false;
        }
        var autosave = general.Find("Display")?.GetComponentInChildren<Toggle>(true);
        if (autosave)
        {
            autosave.SetIsOnWithoutNotify(false);
            autosave.interactable = false;
        }
    }

    internal void ApplyPreferences(VN_Configuration value)
    {
        ui.StopSkipBeforeChoice.SetIsOnWithoutNotify(!value.continueSkippingAfterChoice);
        ui.skipUnreadText.SetIsOnWithoutNotify(value.skipUnreadText);
        ui.architectspeed.SetValueWithoutNotify(value.dialogueTextSpeed);
        ui.autoreadSpeed.SetValueWithoutNotify(value.dialogueAutoReadSpeed);
        SetTextSpeed();
        var history = History.HistoryManager.instance;
        if (history && history.logManager) history.logManager.ApplyLogScaling(value.historyLogscale);
        ui.musicVolume.SetValueWithoutNotify(value.musicMuted ? 0 : value.musicVolume);
        ui.SFXVolume.SetValueWithoutNotify(value.sfxMuted ? 0 : value.sfxVolume);
        ui.VoiceVolume.SetValueWithoutNotify(value.voicesMuted ? 0 : value.voicesVolume);
        ui.MasterVolume.SetValueWithoutNotify(value.MasterMuted ? 0 : value.MasterVolume);
        if (AudioManager.instance) AudioManager.instance.ApplyVolumes(value);
        InitializeDisplay(value);
    }

    private void StoreAutoReadPreference(float value) => config.dialogueAutoReadSpeed = value;
    private void OnApplicationQuit() => config?.Save();

    public void OpenPanel(string panelName)
    {
        GameObject panel = panels.FirstOrDefault(p => string.Equals(p.name, panelName, System.StringComparison.OrdinalIgnoreCase));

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

    internal readonly struct DisplayMode
    {
        internal readonly int Width, Height;
        internal readonly bool Fullscreen;
        internal string Size => $"{Width}x{Height}";
        internal DisplayMode(int width, int height, bool fullscreen)
        {
            Width = width;
            Height = height;
            Fullscreen = fullscreen;
        }

        internal bool Matches(DisplayMode other) =>
            Width == other.Width && Height == other.Height && Fullscreen == other.Fullscreen;

        internal static DisplayMode Actual => new DisplayMode(Screen.width, Screen.height, Screen.fullScreen);

        internal static bool TryParse(string size, bool fullscreen, out DisplayMode result)
        {
            result = default;
            var parts = size?.Split('x');
            if (parts == null || parts.Length != 2 || !int.TryParse(parts[0], out int width) ||
                !int.TryParse(parts[1], out int height) || width <= 0 || height <= 0) return false;
            result = new DisplayMode(width, height, fullscreen);
            return result.Size == size;
        }

        internal static DisplayMode Restore(VN_Configuration value, List<string> supported, DisplayMode actual)
        {
            if (supported.Contains(value.display_resolution) &&
                TryParse(value.display_resolution, value.display_fullscreen, out var target))
                return target;
            return actual;
        }

        internal void Request() => Screen.SetResolution(Width, Height,
            Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }

    private readonly List<string> sizes = new List<string>();

    private void InitializeDisplay(VN_Configuration value)
    {
        confirmed = DisplayMode.Actual;
        sizes.Clear();
        foreach (var mode in Screen.resolutions.Reverse())
        {
            string size = $"{mode.width}x{mode.height}";
            if (mode.width > 0 && mode.height > 0 && !sizes.Contains(size)) sizes.Add(size);
        }

        // Game View dimensions belong to the editor and must never overwrite a player preference.
        watchingDisplay = !Application.isEditor && !Application.isBatchMode;
        ShowDisplay(confirmed);
        if (!watchingDisplay) return;
        var target = DisplayMode.Restore(value, sizes, confirmed);
        ChangeDisplay(target);
    }

    private void ShowDisplay(DisplayMode mode)
    {
        ui.SetButtonColors(ui.Fullscreen, ui.windowed, mode.Fullscreen);
        if (!sizes.Contains(mode.Size)) sizes.Add(mode.Size);
        ui.resolution.ClearOptions();
        ui.resolution.AddOptions(sizes);
        ui.resolution.SetValueWithoutNotify(sizes.IndexOf(mode.Size));
        ui.resolution.RefreshShownValue();
        ui.Fullscreen.interactable = ui.windowed.interactable = ui.resolution.interactable = watchingDisplay;
    }

    private void Fullscreen() => SetDisplayToFullscreen(true);
    private void Windowed() => SetDisplayToFullscreen(false);
    private void SelectResolution(int index) => SetDisplayResolution();

    public void SetDisplayToFullscreen(bool fullscreen)
    {
        var target = new DisplayMode(confirmed.Width, confirmed.Height, fullscreen);
        // A desktop-sized window may be clamped by the OS to accommodate the title bar.
        if (!fullscreen && confirmed.Fullscreen)
        {
            var desktop = Screen.currentResolution;
            if (target.Width >= desktop.width || target.Height >= desktop.height)
                foreach (string size in sizes)
                    if (DisplayMode.TryParse(size, false, out var smaller) &&
                        smaller.Width < desktop.width && smaller.Height <= desktop.height * .9f)
                    {
                        target = smaller;
                        break;
                    }
        }
        ChangeDisplay(target);
    }

    public void SetDisplayResolution()
    {
        int index = ui.resolution.value;
        if (index >= 0 && index < sizes.Count &&
            DisplayMode.TryParse(sizes[index], confirmed.Fullscreen, out var target))
            ChangeDisplay(target);
        else
            ShowDisplay(confirmed);
    }

    private void ChangeDisplay(DisplayMode target)
    {
        if (!watchingDisplay || changingDisplay != null) return;
        if (target.Matches(DisplayMode.Actual))
        {
            AcceptDisplay(target);
            return;
        }
        ui.Fullscreen.interactable = ui.windowed.interactable = ui.resolution.interactable = false;
        changingDisplay = StartCoroutine(CheckDisplay(target));
    }

    private IEnumerator CheckDisplay(DisplayMode target)
    {
        target.Request();
        // Unity applies display changes at the end of the frame. Give the window manager time
        // to settle, including a second frame for changes in fullscreen state.
        yield return WaitForDisplay(target);
        if (!target.Matches(DisplayMode.Actual))
        {
            Debug.LogWarning($"Display rejected {target.Size}. Restoring {confirmed.Size}.");
            confirmed.Request();
            yield return WaitForDisplay(confirmed);
        }
        changingDisplay = null;
        AcceptDisplay(DisplayMode.Actual);
    }

    private static IEnumerator WaitForDisplay(DisplayMode target)
    {
        float deadline = Time.realtimeSinceStartup + 1.5f;
        yield return null;
        do { yield return null; }
        while (!target.Matches(DisplayMode.Actual) && Time.realtimeSinceStartup < deadline);
    }

    private void AcceptDisplay(DisplayMode actual)
    {
        if (actual.Width <= 0 || actual.Height <= 0)
        {
            ShowDisplay(confirmed);
            return;
        }
        confirmed = actual;
        config.display_fullscreen = actual.Fullscreen;
        config.display_resolution = actual.Size;
        ShowDisplay(actual);
    }

    private void Update()
    {
        // Also reflect an OS fullscreen shortcut while the menu is closed.
        if (watchingDisplay && changingDisplay == null && Application.isFocused && !confirmed.Matches(DisplayMode.Actual))
            AcceptDisplay(DisplayMode.Actual);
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
    private void StoreSkipUnread(bool value) => config.skipUnreadText = value;
    private void StoreStopAtChoice(bool value) => config.continueSkippingAfterChoice = !value;

    // Retain the public button callbacks for callers that request a toggle.
    public void SetSkipUnread() => ui.skipUnreadText.isOn = !ui.skipUnreadText.isOn;
    public void SetContinueSkippingAfterChoice() => ui.StopSkipBeforeChoice.isOn = !ui.StopSkipBeforeChoice.isOn;

    public void SetTextSpeed()
    {
        config.dialogueTextSpeed = ui.architectspeed.value;

        if (DialogueSystem.instance != null)
        {
            DialogueSystem.instance.conversationManager.architect.speedMultiplier = config.dialogueTextSpeed; // the speed is a multiplier
        }
        
    }

    // Both scenes still reference this callback on Skip Speed. It owns no reading timer.
    public void SetAutoSpeed() { }

    public void SetMusicVolume()
    {
        config.musicVolume = ui.musicVolume.value;
        config.musicMuted = false;
        if (AudioManager.instance) AudioManager.instance.ApplyVolumes(config);
    }

    public void SetSoundVolume()
    {
        config.sfxVolume = ui.SFXVolume.value;
        config.sfxMuted = false;
        if (AudioManager.instance) AudioManager.instance.ApplyVolumes(config);
    }

    public void SetVoiceVolume()
    {
        config.voicesVolume = ui.VoiceVolume.value;
        config.voicesMuted = false;
        if (AudioManager.instance) AudioManager.instance.ApplyVolumes(config);
    }

    public void SetMastVolume()
    {
        config.MasterVolume = ui.MasterVolume.value;
        config.MasterMuted = false;
        if (AudioManager.instance) AudioManager.instance.ApplyVolumes(config);
    }
}
