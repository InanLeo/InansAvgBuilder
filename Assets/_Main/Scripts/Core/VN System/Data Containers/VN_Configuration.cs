using System;
using System.IO;
using System.Text;
using UnityEngine;

[System.Serializable]
public class VN_Configuration
{
    public static VN_Configuration activeConfig;

    public static string filePath => $"{FilePaths.root}vnconfig.cfg";

    public const bool ENCRYPT = false;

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

    public string language;

    [NonSerialized] private string loadedPath;
    [NonSerialized] private bool protectOriginal;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => activeConfig = null;

    // The menu and game share the live preferences even when a write was denied.
    internal static VN_Configuration Current
    {
        get
        {
            string path = filePath;
            if (activeConfig == null || activeConfig.loadedPath != path)
                activeConfig = Read(path, Debug.LogWarning);
            return activeConfig;
        }
    }

    internal static VN_Configuration Read(string path, Action<string> warn)
    {
        var value = new VN_Configuration();
        try
        {
            string text = File.ReadAllText(path, new UTF8Encoding(false, true));
            if (!string.IsNullOrWhiteSpace(text))
            {
                // Populate an initialized object so older profiles retain defaults for absent fields.
                var json = Newtonsoft.Json.Linq.JObject.Parse(text);
                value = json.ToObject<VN_Configuration>() ?? new VN_Configuration();
            }
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
            e is System.Security.SecurityException || e is Newtonsoft.Json.JsonException || e is ArgumentException)
        {
            value.protectOriginal = true;
            warn($"Cannot read preferences. Keeping the original file. {e.Message}");
        }

        value.loadedPath = path;
        value.dialogueTextSpeed = Limit(value.dialogueTextSpeed, 0.5f, 0.3f, 0.7f);
        value.dialogueAutoReadSpeed = Limit(value.dialogueAutoReadSpeed, 0.5f);
        value.historyLogscale = Limit(value.historyLogscale, 1f);
        value.MasterVolume = Limit(value.MasterVolume, 1f);
        value.musicVolume = Limit(value.musicVolume, 1f);
        value.sfxVolume = Limit(value.sfxVolume, 1f);
        value.voicesVolume = Limit(value.voicesVolume, 1f);
        if (value.language != "en" && value.language != "zh-Hans") value.language = null;
        return value;
    }

    private static float Limit(float value, float fallback, float min = 0, float max = 1) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(max, value));

    public void Load() => ConfigMenu.instance.ApplyPreferences(this);

    public void Save()
    {
        // A preview may have ended before OnApplicationQuit. Never redirect a live object.
        if (protectOriginal || loadedPath != null && loadedPath != filePath) return;
        try
        {
            FileManager.PublishSlotFile(filePath, Encoding.UTF8.GetBytes(JsonUtility.ToJson(this)));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                                  e is System.Security.SecurityException)
        {
            // Preferences are optional on the way into or out of a scene. Story writes stay independent.
            Debug.LogWarning($"无法保存偏好设置，本次更改可能不会保留。{e.Message}");
        }
    }
}
