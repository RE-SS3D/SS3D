using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>The map editor's load toast (<see cref="MapEditorSubSystem"/>): what a loaded map lost on the way in.</summary>
    public static class MapLoadSummary
    {
        /// <summary>The load toast when assets or settings didn't come through, or a newer version saved the map; null otherwise.</summary>
        public static string DescribeLoad(string mapName, string skipped, bool savedByNewerVersion)
        {
            if (skipped == null && !savedByNewerVersion)
                return null;

            string what = skipped != null ? $"this version doesn't have {skipped}. They were left out" : "it was saved by a newer version, so some settings may be missing";
            string also = skipped != null && savedByNewerVersion ? ". It was also saved by a newer version, so other settings may be missing" : "";
            return $"Loaded {mapName}, but {what}{also}. Saving over the map makes that permanent; save under a new name to keep the original.";
        }

        /// <summary>"3 × OldLamp, 1 × RemovedChair" for the load summary, or null when nothing was skipped.</summary>
        public static string DescribeSkipped(IReadOnlyDictionary<string, int> skipped)
        {
            if (skipped == null || skipped.Count == 0)
                return null;

            const int shown = 4;
            IEnumerable<string> parts = skipped
                .OrderByDescending(pair => pair.Value)
                .Take(shown)
                .Select(pair => $"{pair.Value} × {pair.Key}");
            string text = string.Join(", ", parts);
            return skipped.Count > shown ? $"{text} and {skipped.Count - shown} more kinds" : text;
        }
    }
}
