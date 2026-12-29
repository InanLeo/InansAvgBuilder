using System.Collections;
using System.Collections.Generic;
using UnityEngine;


public class AudioChannel
{
    private const string TRACK_CONTAINER_NAME_FORMAT = "Channel - [{0}]";
    public int channelIndex { get; private set; }

    public Transform trackContainer { get; private set; } = null;

    public AudioTrack activeTrack { get; private set; } = null;

    private List<AudioTrack> tracks = new List<AudioTrack>();

    bool isLevelingVolume => co_volumeLeveling != null;
    Coroutine co_volumeLeveling = null;

#if UNITY_EDITOR
    internal bool StageIdle => !isLevelingVolume && tracks.Count == 0 && activeTrack == null &&
        trackContainer != null && trackContainer.childCount == 0;

    internal void SetStageTrack(object owner, AudioTrack track)
    {
        if (owner == null || AudioManager.instance.StageOwner != owner || isLevelingVolume)
            throw new System.InvalidOperationException("Stage does not own this channel.");
        tracks.Clear();
        activeTrack = track;
        if (track != null) tracks.Add(track);
    }

    private static void CheckLegacyOwner()
    {
        if (AudioManager.instance.StageOwner != null)
            throw new System.InvalidOperationException("Stage owns sustained playback.");
    }
#endif

    public AudioChannel(int channel)
    {
        channelIndex = channel;

        trackContainer = new GameObject(string.Format(TRACK_CONTAINER_NAME_FORMAT, channel)).transform;
        trackContainer.SetParent(AudioManager.instance.transform);
    }

    public AudioTrack PlayTrack(AudioClip clip, bool loop, float startingVolume, float volumeCap,float pitch, string filePath)
    {
#if UNITY_EDITOR
        CheckLegacyOwner();
#endif
        startingVolume = Mathf.Clamp01(startingVolume);
        volumeCap = Mathf.Clamp01(volumeCap);
        // Preserve playback position for an identical request (including menu music).
        // A changed resource or playback definition needs its own source and crossfade.
        bool Matches(AudioTrack candidate) => candidate != null && !candidate.fromBank && candidate.Exists &&
            candidate.name == clip.name && (string.IsNullOrEmpty(filePath) || candidate.path == filePath) &&
            candidate.loop == loop && candidate.volumeCap == volumeCap && candidate.pitch == pitch &&
            candidate.root.GetComponent<AudioSource>().clip == clip;
        // The menu references a clip directly. A fading predecessor can also match that request.
        var existingTrack = Matches(activeTrack) ? activeTrack : tracks.Find(Matches);
        if (existingTrack != null)
        {
            if (!existingTrack.isPlaying)
            {
                existingTrack.play();
            }

            SetAsActiveTrack(existingTrack);

            return existingTrack;
        }

        AudioTrack track = new AudioTrack(clip,loop,startingVolume,volumeCap,pitch,this,AudioManager.instance.musicMixer, filePath);
        track.play();

        SetAsActiveTrack(track);
        
        
        return track;
    }

    internal AudioTrack PlayBank(AudioClip clip, BankSound sound)
    {
#if UNITY_EDITOR
        CheckLegacyOwner();
#endif
        var track = new AudioTrack(clip, sound.loop, sound.Initial, sound.volume, sound.pitch,
            this, AudioManager.instance.musicMixer, sound.resource)
        {
            fromBank = true,
            attack = sound.fadeIn == 0 ? float.PositiveInfinity : Mathf.Abs(sound.volume - sound.Initial) / sound.fadeIn,
            release = sound.fadeOut == 0 ? float.PositiveInfinity : Mathf.Max(sound.Initial, sound.volume) / sound.fadeOut
        };
        track.play();
        SetAsActiveTrack(track);
        return track;
    }

    internal void ReleaseBank(AudioTrack track)
    {
        if (!track.fromBank || !tracks.Contains(track) || !track.Exists) return;
        if (activeTrack == track) activeTrack = null;
        track.Stop();
        DestoryTrack(track);
    }

    private void SetAsActiveTrack(AudioTrack track)
    {
        if (!tracks.Contains(track))
        {
            tracks.Add(track);
        }

        activeTrack = track;

        TryStartVolumeLeveling();
    }
    public bool TryGetTrack(string trackName, out AudioTrack value)
    {
        // Two sources can share a name while a replacement fades in.
        bool Matches(AudioTrack track) => track != null && !track.fromBank && track.Exists &&
            string.Equals(track.name, trackName, System.StringComparison.OrdinalIgnoreCase);
        value = Matches(activeTrack) ? activeTrack : tracks.Find(Matches);
        return value != null;
    }

    private void TryStartVolumeLeveling()
    {
        if (!isLevelingVolume && (tracks.Count > 1 || activeTrack == null && tracks.Count > 0 ||
            activeTrack != null && activeTrack.volume != activeTrack.volumeCap))
        {
            co_volumeLeveling = AudioManager.instance.StartCoroutine(VolumeLeveling());
        }
    }

    private IEnumerator VolumeLeveling()
    {
        while ((activeTrack != null && (tracks.Count>1|| activeTrack.volume != activeTrack.volumeCap))|| (activeTrack == null && tracks.Count >0))
        {
            for(int i = tracks.Count - 1; i >= 0; i--)
            {
                AudioTrack track = tracks[i];

                float targetVol = activeTrack == track ? track.volumeCap : 0;

                if (track == activeTrack && track.volume == targetVol)
                    continue;

                float speed = activeTrack == track ? track.attack : track.release;
                track.volume = float.IsInfinity(speed) ? targetVol :
                    Mathf.MoveTowards(track.volume, targetVol, speed * Time.deltaTime);

                if(track != activeTrack && track.volume == 0)
                {
                    DestoryTrack(track);
                }
            }
            yield return null;
        }

        co_volumeLeveling = null;
    }

    private void DestoryTrack(AudioTrack track)
    {
        if (tracks.Contains(track))
        {
            tracks.Remove(track);
        }

        Object.Destroy(track.root);
        
    }

    public void StopTrack(bool immediate = false)
    {
#if UNITY_EDITOR
        CheckLegacyOwner();
#endif
        if (activeTrack == null)
            return;

        if (immediate)
        {
            DestoryTrack(activeTrack);
            activeTrack = null;
        }
        else
        {
            activeTrack = null;
            TryStartVolumeLeveling();
        }
        
    }
}
