using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class AudioTrack
{
    private const string TRACK_NAME_FORMAT = "track - [{0}]";
    public string name { get; private set; }
    public string path { get; private set; }

    public GameObject root => source.gameObject;
    private AudioChannel channel;
    private AudioSource source;

    public bool loop => source.loop;
    public float volumeCap { get; private set; }
    public float pitch { get { return source.pitch; } set { source.pitch = value; } }

    public bool isPlaying => source.isPlaying;
    internal float attack = AudioManager.TRACK_TRANSITION_SPEED, release = AudioManager.TRACK_TRANSITION_SPEED;
    internal bool fromBank;
    internal string bankEvent;
    internal BankSound definition;
    internal bool Exists => source != null;

    public float volume { get { return source.volume; } set { source.volume = value; } }

    public AudioTrack(AudioClip clip, bool loop, float startingVolume, float volumeCap,float pitch, AudioChannel channel, AudioMixerGroup Mixer, string filePath)
    {
        name = clip.name;
        path = filePath;
        this.channel = channel;
        this.volumeCap = volumeCap;

        source = CreateSource();
        source.clip = clip;
        source.loop = loop;
        source.pitch = pitch;
        source.volume = startingVolume;

        source.outputAudioMixerGroup = Mixer;
        this.path = path;
    }

    private AudioSource CreateSource()
    {
        GameObject go = new GameObject(string.Format(TRACK_NAME_FORMAT, name));
        go.transform.SetParent(channel.trackContainer);
        AudioSource source = go.AddComponent<AudioSource>();

        return source;
    }

#if UNITY_EDITOR
    internal AudioSource StageSource => source;
    internal int StageStarts { get; private set; }

    internal void SetStageParameters(bool repeat, float gain, float speed)
    {
        source.loop = repeat;
        volumeCap = gain;
        source.pitch = speed;
    }
#endif

    public void play()
    {
        source.Play();
#if UNITY_EDITOR
        StageStarts++;
#endif
    }

    public void Stop()
    {
        source.Stop();
    }
}
