using UnityEngine;

public class FilePaths
{
#if UNITY_EDITOR
    public static string DirectorRoot
    {
        get
        {
            string id = UnityEditor.SessionState.GetString("Goldfish.Director.Preview", "");
            if (id == "") return null;
            return System.IO.Path.GetFullPath("Library/DirectorPreview/" +
                System.Guid.ParseExact(id, "N").ToString("N")) + "/";
        }
    }
    public static string root => DirectorRoot ?? $"{Application.dataPath}/gameData/";
#else
    public static readonly string root = $"{Application.dataPath}/gameData/";
#endif

    private static string HOMEDIRECTORY_SYMBOL = "~/";

    //Runningtime paths

#if UNITY_EDITOR
    public static string gameSaves => $"{runtimePath}Save Files/";
#else
    public static readonly string gameSaves = $"{runtimePath}Save Files/";
#endif

    //Resources paths
    public static readonly string resources_Font = "Fonts/";


    public static readonly string resources_graphics = "Graphics/";
    public static readonly string resources_backgroundImages = $"{resources_graphics}BG Images/";
    public static readonly string resources_backgroundVideos = $"{resources_graphics}BG Videos/";
    public static readonly string resources_blendTextures = $"{resources_graphics}Transition Effects/";
    public static readonly string resources_gallery = $"{resources_graphics}Gallery/";
    public static readonly string resources_galleryIcon = $"{resources_graphics}GalleryIcon/";


    public static readonly string resources_audio = "Audio/";
    public static readonly string resources_SFX = $"{resources_audio}SFX/";
    public static readonly string resources_music = $"{resources_audio}Music/";
    public static readonly string resources_ambience = $"{resources_audio}Ambience/";
    public static readonly string resources_voices = $"{resources_audio}voices/";

    public static readonly string resources_dialogueFiles = $"Dialogue Files/";

    public static string GetPathToResources(string defaultPath, string graphicName)
    {
        if (graphicName.StartsWith(HOMEDIRECTORY_SYMBOL))
            return graphicName.Substring(HOMEDIRECTORY_SYMBOL.Length);
        return defaultPath + graphicName;
    }

    public static string runtimePath
    {
        get
        {
#if UNITY_EDITOR
            return DirectorRoot ?? "Assets/Appdata/";
#else
            return Application.persistentDataPath + "/appdata/";
#endif
        }

    }
}
