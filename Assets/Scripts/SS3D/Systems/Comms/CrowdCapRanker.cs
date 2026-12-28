using SS3D.Systems.Entities;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Ranks currently-active speakers for a viewer and splits them into the cap-sized "shown" set
    /// and the compressed overflow, per comms.md §4: by proximity. Shouts outranking speech (comms.md §8) is still
    /// a later slice; see the TODO below.
    /// </summary>
    public class CrowdCapRanker
    {
        public readonly struct Result
        {
            public readonly IReadOnlyList<Entity> Shown;
            public readonly int OverflowCount;

            public Result(IReadOnlyList<Entity> shown, int overflowCount)
            {
                Shown = shown;
                OverflowCount = overflowCount;
            }
        }

        /// <summary>Orders by tier (lower first), then distance, and splits off what exceeds the cap.</summary>
        public static List<T> RankByTier<T>(IEnumerable<T> items, System.Func<T, int> tier, System.Func<T, float> sqrDistance,
            int maxVisible, out int overflowCount)
        {
            List<T> ranked = items.OrderBy(tier).ThenBy(sqrDistance).ToList();
            List<T> shown = ranked.Take(Mathf.Max(0, maxVisible)).ToList();
            overflowCount = ranked.Count - shown.Count;
            return shown;
        }

        public Result Rank(Entity viewer, IReadOnlyCollection<Entity> activeSpeakers, int maxVisible)
        {
            if (viewer == null || activeSpeakers == null || activeSpeakers.Count == 0)
            {
                return new Result(System.Array.Empty<Entity>(), 0);
            }

            Vector3 viewerPosition = viewer.ViewPoint != null ? viewer.ViewPoint.transform.position : viewer.Position;

            // TODO(comms-shout-slice): shouts should bump a lower-priority speaker ahead of pure
            // proximity ordering here (comms.md §8) once SpeechMode.Shout is actually emitted.
            List<Entity> shown = RankByTier(
                activeSpeakers,
                _ => 0,
                speaker => SqrDistanceTo(speaker, viewerPosition),
                maxVisible,
                out int overflowCount);

            return new Result(shown, overflowCount);
        }

        private static float SqrDistanceTo(Entity speaker, Vector3 viewerPosition)
        {
            Vector3 speakerPosition = speaker.ViewPoint != null ? speaker.ViewPoint.transform.position : speaker.Position;
            return (speakerPosition - viewerPosition).sqrMagnitude;
        }
    }
}
