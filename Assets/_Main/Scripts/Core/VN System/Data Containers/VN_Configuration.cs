using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class VN_Configuration
{
    public static VN_Configuration activeConfig;

    public static string filePath => $"{FilePaths.root}vnconfig.cfg";

    public const bool ENCRYPT = false ;

    //General settings
    public bool display_fullscreen = true;
    public string display_resolution = "1920x1080";
    public bool continueSkippingAfterChoice = false;
    public bool skipUnreadText = false;
    public float dialogueTextSpeed = 0.5f;
    public float dialogueAutoReadSpeed = 0.5f;

    //Audio settings
    public float musicVolume = 1f;
    public float MasterVolume = 1f;
    public float sfxVolume = 1f;
    public float voicesVolume = 1f;

    public bool MasterMuted = false;
    public bool musicMuted = false;
    public bool sfxMuted = false;
    public bool voicesMuted = false;

    //other setting 
    public float historyLogscale = 1f;

    public void Load()
    {
        var ui = ConfigMenu.instance.ui;

        //Apply the general settings
        //set window size
        ConfigMenu.instance.SetDisplayToFullscreen(display_fullscreen);
        ui.SetButtonColors(ui.Fullscreen,ui.windowed,display_fullscreen);

        //set the screen resolution
        int res_index = 0;
        for (int i = 0; i < ui.resolution.options.Count; i++)
        {
            string resolution = ui.resolution.options[i].text;
            if (resolution == display_resolution)
            {
                res_index = i;
                break;
            }

        }
        ui.resolution.value = res_index;

        // Both localized labels ask whether to stop, while the stored field means continue.
        ui.StopSkipBeforeChoice.SetIsOnWithoutNotify(!continueSkippingAfterChoice);
        ui.skipUnreadText.SetIsOnWithoutNotify(skipUnreadText);

        //set the value of the architect and auto reader speed
        ui.architectspeed.value = dialogueTextSpeed;
        ui.autoreadSpeed.value = dialogueAutoReadSpeed;

        //set the audio mixer volumes
        ui.musicVolume.value = musicVolume;
        ui.SFXVolume.value = sfxVolume;
        ui.VoiceVolume.value = voicesVolume;
        ui.MasterVolume.value = MasterVolume;
    }

    public void Save()
    {
        string json = JsonUtility.ToJson(this);
        try
        {
            FileManager.Save(filePath, json, encrypt: ENCRYPT);
        }
        catch (System.Exception e) when (e is System.IO.IOException || e is System.UnauthorizedAccessException ||
                                         e is System.Security.SecurityException)
        {
            // Preferences are optional on the way into or out of a scene. Story writes stay independent.
            Debug.LogWarning($"无法保存偏好设置，本次更改可能不会保留。{e.Message}");
        }
    }
}
