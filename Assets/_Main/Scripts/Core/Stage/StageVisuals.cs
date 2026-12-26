#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace VISUALNOVEL
{
    // A complete panel inventory. An absent depth removes the layer, an empty depth keeps its slot.
    internal sealed class StageVisuals
    {
        internal bool Memory { get; }
        internal bool Crt { get; }
        internal IReadOnlyList<StagePanel> Panels { get; }

        internal StageVisuals(bool memory, bool crt, params StagePanel[] panels)
        {
            if (panels == null || panels.Length == 0 || panels.Any(p => p == null) ||
                panels.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != panels.Length)
                throw new ArgumentException("Missing or duplicate stage panel.");
            Memory = memory;
            Crt = crt;
            Panels = Array.AsReadOnly((StagePanel[])panels.Clone());
        }
    }

    internal sealed class StagePanel
    {
        internal string Name { get; }
        internal IReadOnlyList<StageLayer> Layers { get; }

        internal StagePanel(string name, params StageLayer[] layers)
        {
            if (string.IsNullOrWhiteSpace(name) || layers == null || layers.Any(l => l == null) ||
                layers.Select(l => l.Depth).Distinct().Count() != layers.Length)
                throw new ArgumentException("Missing panel name or invalid layer set.");
            Name = name;
            Layers = Array.AsReadOnly(layers.OrderBy(l => l.Depth).ToArray());
        }
    }

    internal sealed class StageLayer
    {
        internal int Depth { get; }
        internal string Asset { get; }
        internal bool Video { get; }
        internal bool Audio { get; }
        internal bool Empty => Asset.Length == 0;

        internal StageLayer(int depth, string asset = "", bool video = false, bool audio = false)
        {
            if (depth < 0 || asset == null || (audio && !video) || (asset.Length == 0 && video) ||
                (asset.Length != 0 && !asset.StartsWith(video ? FilePaths.resources_backgroundVideos :
                    FilePaths.resources_backgroundImages, StringComparison.Ordinal)))
                throw new ArgumentException("Invalid depth, media key or video audio flag.");
            Depth = depth;
            Asset = asset;
            Video = video;
            Audio = audio;
        }
    }
}
#endif
