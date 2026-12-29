using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace History
{

    [System.Serializable]
    public class AudioData
    {
        public int channel = 0;
        public string trackName;
        public string trackPath;
        public float trackVolume;
        public float trackPitch;
        public bool loop;
        public string bankEvent, bankSound;

        public AudioData(AudioChannel channel)
        {
            this.channel = channel.channelIndex;

            if(channel.activeTrack == null)
                return;

            var track = channel.activeTrack;
            if (track.fromBank && track.loop)
            {
                bankEvent = track.bankEvent;
                bankSound = JsonUtility.ToJson(track.definition);
            }

            trackName = track.name;
            trackVolume = track.volumeCap;
            trackPath = track.path;
            loop = track.loop;
            trackPitch = track.pitch;
        }

        public static List<AudioData> Capture()
        {
            List<AudioData> audioChannels = new List<AudioData>();

            foreach (var channel in AudioManager.instance.channels)
            {

                if (channel.Value.activeTrack == null)
                    continue;

                AudioData data = new AudioData(channel.Value);
                audioChannels.Add(data);
            }

            return audioChannels;
        }

        internal static bool CanRestore(List<AudioData> data)
        {
            if (data == null) return true;
            try
            {
                foreach (var item in data)
                {
                    if (item == null) return false;
                    if (string.IsNullOrEmpty(item.bankEvent) && string.IsNullOrEmpty(item.bankSound)) continue;
                    var sound = JsonUtility.FromJson<BankSound>(item.bankSound);
                    if (!BankCue.Identity(item.bankEvent, "evt_") || sound == null || !sound.Valid ||
                        !sound.loop || !sound.enabled || sound.Channel < 0 || sound.Channel != item.channel ||
                        sound.resource != item.trackPath || !BankAudioBinding.Resolve(sound)) return false;
                }
                return true;
            }
            catch (System.ArgumentException) { return false; }
        }

        private bool Matches(AudioTrack current) =>
            current != null && current.Exists && !current.fromBank && current.name == trackName &&
            current.path == trackPath && current.loop == loop && current.volumeCap == trackVolume &&
            current.pitch == trackPitch && (!loop || current.isPlaying);

        public static void Apply(List<AudioData> data)
        {
            if (data == null || !CanRestore(data)) return;
            List<int> cache = new List<int>();

            foreach (var channelData in data)
            {
                AudioChannel channel = AudioManager.instance.TryGetChannel(channelData.channel, true);
                if (!string.IsNullOrEmpty(channelData.bankEvent))
                    BankAudioPlayer.Restore(channelData.bankEvent, JsonUtility.FromJson<BankSound>(channelData.bankSound));
                else if (!channelData.Matches(channel.activeTrack))
                {
                    if (string.IsNullOrEmpty(channelData.trackPath))
                    {
                        Debug.LogWarning($"History state: missing audio path for '{channelData.trackName}'.");
                        cache.Add(channelData.channel);
                        continue;
                    }
                    AudioClip clip = HistoryCache.LoadAudio(channelData.trackPath);
                    if (clip != null)
                    {
                        channel.StopTrack(immediate:true);
                        var restored = channel.PlayTrack(clip, channelData.loop, channelData.trackVolume,
                            channelData.trackVolume, channelData.trackPitch, channelData.trackPath);
                        restored.volume = restored.volumeCap;
                    }
                    else
                    {
                        Debug.LogWarning($"History state: could not load audio track '{channelData.trackPath}'");
                    }
                }

                cache.Add(channelData.channel);
            }

            foreach (var channel in AudioManager.instance.channels)
            {
                if (!cache.Contains(channel.Value.channelIndex))
                {
                    channel.Value.StopTrack(immediate:true);
                }
            }
        }
    }
}
