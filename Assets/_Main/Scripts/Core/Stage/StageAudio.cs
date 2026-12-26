#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace VISUALNOVEL
{
    // The complete sustained mix. An empty collection means silence. No cues or transition samples.
    internal sealed class StageAudio
    {
        internal IReadOnlyList<StageTrack> Tracks { get; }

        internal StageAudio(params StageTrack[] tracks)
        {
            if (tracks == null || tracks.Any(t => t == null) ||
                tracks.Select(t => t.Channel).Distinct().Count() != tracks.Length)
                throw new ArgumentException("Invalid or duplicate stage channel.");
            Tracks = Array.AsReadOnly(tracks.OrderBy(t => t.Channel).ToArray());
        }
    }

    internal sealed class StageTrack
    {
        internal int Channel { get; }
        internal string Asset { get; }
        internal bool Loop { get; }
        internal float Gain { get; }
        internal float Pitch { get; }

        internal StageTrack(int channel, string asset, bool loop = true, float gain = 1, float pitch = 1)
        {
            if (channel < 0 || !(gain >= 0 && gain <= 1) || !(pitch > 0 && pitch <= 3) ||
                string.IsNullOrWhiteSpace(asset) || asset.Contains("\\") ||
                asset.Split('/').Any(p => string.IsNullOrWhiteSpace(p) || p == "." || p == "..") ||
                !(asset.StartsWith(FilePaths.resources_music, StringComparison.Ordinal) ||
                  asset.StartsWith(FilePaths.resources_ambience, StringComparison.Ordinal)))
                throw new ArgumentException("Invalid sustained stage track.");
            Channel = channel;
            Asset = asset;
            Loop = loop;
            Gain = gain;
            Pitch = pitch;
        }
    }
}
#endif
