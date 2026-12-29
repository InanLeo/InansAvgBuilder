using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class AudioManager : MonoBehaviour
{
    public const string MASTER_VOLUME_PARAMETER_NAME = "MasterVolume";
    public const string MUSIC_VOLUME_PARAMETER_NAME = "MusicVolume";
    public const string SFX_VOLUME_PARAMETER_NAME = "SFXVolume";
    public const string VOICES_VOLUME_PARAMETER_NAME = "VoicesVolume";

    private const string SFX_PARENT_NAME = "SFX";
    private const string SFX_NAME_FORMAT = "SFX - [{0}]";
    [SerializeField] public const float TRACK_TRANSITION_SPEED = 0.5f;

    
    public static AudioManager instance { get; private set; }

    public AudioMixerGroup masterMixer;
    public AudioMixerGroup musicMixer;
    public AudioMixerGroup sfxMixer;
    public AudioMixerGroup voiceMixer;

    public AnimationCurve audioFalloffCurve;
    private Transform sfxRoot;

    public Dictionary<int, AudioChannel> channels = new Dictionary<int, AudioChannel>();

#if UNITY_EDITOR
    internal object StageOwner { get; set; }
    internal event System.Action<AudioSource> StageCueStarted;
#endif

    private void Awake()
    {
        if (instance == null)
        {
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            instance = this;
        }
        else
        {
            DestroyImmediate(gameObject);
            return;
        }

        sfxRoot = new GameObject(SFX_PARENT_NAME).transform;
        sfxRoot.SetParent(transform);
    }


    internal void ApplyVolumes(VN_Configuration config)
    {
        ApplyVolume(masterMixer, MASTER_VOLUME_PARAMETER_NAME, config.MasterVolume, config.MasterMuted);
        // Both legacy ambience and bank ambience use the Music group.
        ApplyVolume(musicMixer, MUSIC_VOLUME_PARAMETER_NAME, config.musicVolume, config.musicMuted);
        ApplyVolume(sfxMixer, SFX_VOLUME_PARAMETER_NAME, config.sfxVolume, config.sfxMuted);
        ApplyVolume(voiceMixer, VOICES_VOLUME_PARAMETER_NAME, config.voicesVolume, config.voicesMuted);
    }

    private void ApplyVolume(AudioMixerGroup group, string parameter, float level, bool muted)
    {
        float db = muted || level <= 0 ? -80f : Mathf.Max(-80f, audioFalloffCurve.Evaluate(level));
        if (!group || !group.audioMixer.SetFloat(parameter, db))
            Debug.LogWarning($"Could not apply mixer parameter {parameter}.");
    }

    public AudioSource PlaySoundEffect(string filePath, AudioMixerGroup mixer = null, float volume = 1f, float pitch = 1, bool loop = false)
    {
        AudioClip clip = Resources.Load<AudioClip>(filePath);

        if(clip == null)
        {
            Debug.LogError($"the audioclip '{clip} is not founded'");
            return null;
        }

        return PlaySoundEffect(clip,mixer,volume,pitch,loop);
    }

    public AudioSource PlaySoundEffect(AudioClip clip, AudioMixerGroup mixer = null, float volume = 1f, float pitch = 1, bool loop = false)
    {
        AudioSource effectSource = new GameObject(string.Format(SFX_NAME_FORMAT, clip.name)).AddComponent<AudioSource>();
        effectSource.transform.SetParent(sfxRoot);
        effectSource.transform.position = sfxRoot.position;

        effectSource.clip = clip;

        if(mixer == null)
        {
            mixer = sfxMixer;
        }

        effectSource.outputAudioMixerGroup = mixer;
        effectSource.volume = volume;
        effectSource.spatialBlend = 0;
        effectSource.pitch = pitch;
        effectSource.loop = loop;

        effectSource.Play();
#if UNITY_EDITOR
        StageCueStarted?.Invoke(effectSource);
#endif

        if (!loop)
            Destroy(effectSource.gameObject, (clip.length/pitch) + 1);

        return effectSource;
    }

    public AudioSource PlayVoice(string filePath, float volume = 1f, float pitch = 1, bool loop = false)
    {
        return PlaySoundEffect(filePath, voiceMixer, volume, pitch, loop);
    }

    public AudioSource PlayVoice(AudioClip clip,float volume = 1f, float pitch = 1, bool loop = false)
    {
        return PlaySoundEffect(clip, voiceMixer, volume, pitch, loop);
        
    }

    public void StopSoundEffect(AudioClip clip) => StopSoundEffect(clip.name);


    public void StopSoundEffect(string soundName)
    {
        soundName = soundName.ToLower();

        AudioSource[] sources = sfxRoot.GetComponentsInChildren<AudioSource>();

        foreach(var source in sources)
        {
            if(source.clip.name.ToLower() == soundName)
            {
                Destroy(source.gameObject);
                return;
            }
        }
    }

    public AudioTrack PlayTrack(string filePath, int channel = 0,bool loop = true, float startingVolume = 0f, float volumeCap = 1f,float pitch =1)
    {
        AudioClip clip = Resources.Load<AudioClip>(filePath);

        if(clip == null)
        {
            Debug.LogError($"the audioclip '{clip} is not founded'");
            return null;
        }

        return PlayTrack(clip, channel, loop, startingVolume, volumeCap,pitch,filePath);
    }

    public AudioTrack PlayTrack(AudioClip clip, int channel = 0, bool loop = true, float startingVolume = 0f, float volumeCap = 1f, float pitch = 1f, string filePath = "")
    {
        AudioChannel audioChannel = TryGetChannel(channel, CreateIfDoesNotExist: true);
        AudioTrack track = audioChannel.PlayTrack(clip, loop, startingVolume, volumeCap, pitch,filePath);
        return track;
    }

    public void StopTrack(int channel)
    {
        AudioChannel c = TryGetChannel(channel, CreateIfDoesNotExist: false);

        if(c == null)
        {
            return;
        }

        c.StopTrack();
    }

    public void StopTrack(string trackName)
    {
        trackName = trackName.ToLower();

        foreach(var channel in channels.Values)
        {
            if(channel.activeTrack != null && channel.activeTrack.name.ToLower() == trackName)
            {
                channel.StopTrack();
                return;
            }
        }
    }

    public AudioChannel TryGetChannel(int channelNumber, bool CreateIfDoesNotExist = false)
    {
        AudioChannel channel = null;

        if(channels.TryGetValue(channelNumber,out channel))
        {
            return channel;
        }
        else if (CreateIfDoesNotExist)
        {
            channel = new AudioChannel(channelNumber);
            channels.Add(channelNumber, channel);
            return channel;
        }

        return null;
    }

}
