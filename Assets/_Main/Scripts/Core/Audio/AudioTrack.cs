using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class AudioTrack
{
    private const string TRACK_NAME_FORMAT = "track - [{0}]";
    public string name { get; private set; }

    private AudioChannel channel;
    private AudioSource source;

    public bool loop => source.loop;
    public float volumeCap { get; private set; }

    public bool isPlaying => source.isPlaying;

    public AudioTrack(AudioClip clip, bool loop, float startingVolume, float volumeCap, AudioChannel channel, AudioMixerGroup Mixer)
    {
        name = clip.name;
        this.channel = channel;
        this.volumeCap = volumeCap;

        source = CreateSource();
        source.clip = clip;
        source.loop = loop;
        source.volume = startingVolume;

        source.outputAudioMixerGroup = Mixer;
    }

    private AudioSource CreateSource()
    {
        GameObject go = new GameObject(string.Format(TRACK_NAME_FORMAT, name));
        go.transform.SetParent(channel.trackContainer);
        AudioSource source = go.AddComponent<AudioSource>();

        return source;
    }

    public void play()
    {
        source.Play();
    }

    public void Stop()
    {
        source.Stop();
    }
}
