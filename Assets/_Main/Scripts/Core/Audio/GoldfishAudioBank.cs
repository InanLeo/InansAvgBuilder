using System;
using System.Collections.Generic;
using UnityEngine;

public enum BankKind { [InspectorName("音效")] Effect, [InspectorName("环境声")] Ambience,
    [InspectorName("音乐")] Music, [InspectorName("语音（兼容）")] Voice }
public enum BankAction { [InspectorName("启动")] Start, [InspectorName("停止")] Stop, [InspectorName("替换")] Replace }

[Serializable]
public sealed class BankSound
{
    public string id = "aud_" + Guid.NewGuid().ToString("N");
    public string title, tags, guid, resource, legacyKey;
    public long localId;
    public int revision = 1, layer, limit = 4;
    public BankKind kind;
    public bool enabled = true, loop;
    public float volume = 1, pitch = 1, startVolume, fadeIn, fadeOut;

    // The reserved binding is the persisted flag. Keep legacy sound snapshots byte-compatible.
    public const string PlaceholderPrefix = "PLACEHOLDER/";
    public bool ReplacementRequired => resource?.StartsWith(PlaceholderPrefix, StringComparison.Ordinal) == true;
    public int Channel => kind == BankKind.Music ? 1 : kind == BankKind.Ambience ? layer == 0 ? 0 : layer + 1 : -1;
    public float Initial => fadeIn == 0 ? volume : startVolume;
    public bool Valid => BankCue.Identity(id, "aud_") && !string.IsNullOrWhiteSpace(title) &&
        !string.IsNullOrWhiteSpace(resource) && !resource.Contains("..") && kind >= 0 && kind <= BankKind.Voice &&
        layer is >= 0 and <= 2 && limit is >= 1 and <= 16 && pitch is >= .1f and <= 3 &&
        volume is >= 0 and <= 1 && startVolume is >= 0 and <= 1 &&
        fadeIn is >= 0 and <= 120 && fadeOut is >= 0 and <= 120;
}

// One opaque command argument. Source locations and author intent stay in the manuscript.
[Serializable]
public sealed class BankCue
{
    public string id = NewId(), sound, target = "", continueTo = "";
    public BankKind kind;
    public BankAction action;
    public bool after;
    public int bankRevision, soundRevision;
    public string binding = "";
    public static string NewId() => "evt_" + Guid.NewGuid().ToString("N");
    public static bool Identity(string value, string prefix) => value != null &&
        value.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(value.Substring(prefix.Length), "N", out _);
    public bool Valid => Identity(id, "evt_") && Identity(sound, "aud_") && kind >= 0 && kind <= BankKind.Voice &&
        action >= 0 && action <= BankAction.Replace && (action == BankAction.Start ?
        string.IsNullOrEmpty(target) : Identity(target, "evt_") && id != target);
    public string Command() => "bankcue(" + Argument() + ")";
    public string Argument()
    {
        if (!Valid) throw new InvalidOperationException("声音事件身份或目标无效。");
        return $"{id}:{sound}:{(int)kind}:{(int)action}:{(action == BankAction.Start ? "none" : target)}";
    }

    public static BankCue Parse(string argument)
    {
        var parts = argument?.Split(':');
        if (parts == null || parts.Length != 5 || !int.TryParse(parts[2], out int k) ||
            !int.TryParse(parts[3], out int op)) return null;
        var result = new BankCue { id = parts[0], sound = parts[1], kind = (BankKind)k,
            action = (BankAction)op, target = parts[4] == "none" ? "" : parts[4] };
        return result.Valid ? result : null;
    }
}

public sealed class GoldfishAudioBank : ScriptableObject
{
    public const string Key = "GoldfishAudioBank";
    [HideInInspector] public int revision = 1;
    [HideInInspector] public List<BankSound> sounds = new();
    public BankSound Find(string id)
    {
        BankSound found = null;
        foreach (var sound in sounds)
        {
            if (sound.id != id) continue;
            if (found != null) return null;
            found = sound;
        }
        return found;
    }
}

internal static class BankAudioBinding
{
    internal static AudioClip Resolve(BankSound sound)
    {
        AudioClip clip;
        if (sound.ReplacementRequired)
        {
#if UNITY_EDITOR
            if (FilePaths.DirectorRoot == null) return null;
            var path = UnityEditor.AssetDatabase.GUIDToAssetPath(sound.guid);
            if (!path.StartsWith("Assets/_Main/Editor/GoldfishPlaceholderAudio/", System.StringComparison.Ordinal) ||
                sound.resource != BankSound.PlaceholderPrefix + sound.guid) return null;
            clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(path);
#else
            return null;
#endif
        }
        else clip = Resources.Load<AudioClip>(sound.resource);
#if UNITY_EDITOR
        if (clip && (!UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out string guid, out long file) ||
            guid != sound.guid || file != sound.localId)) return null;
#endif
        return clip;
    }
}
