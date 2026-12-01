using System;
using System.Collections.Generic;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Picks which of a clip's samples become an action's keys: the first, the last and the pinned ones (the timing
    /// marks) always, then, one at a time, whichever sample the curve through the keys so far misses by the most, until
    /// every sample is within the tolerance. The caller measures the miss (for actions: how far the hands and the held
    /// item's far end land from the clip's, played along the same curve the body will use).
    /// </summary>
    public static class ActionKeyPicker
    {
        /// <param name="sampleCount">Samples in the clip, in time order.</param>
        /// <param name="pinned">Sample indices that must be keys.</param>
        /// <param name="tolerance">Largest miss allowed at any sample.</param>
        /// <param name="misses">For a set of key sample indices (rising), the miss at every sample.</param>
        /// <param name="worstMiss">The largest miss left with the keys returned.</param>
        /// <returns>The key sample indices, rising.</returns>
        public static List<int> Pick(int sampleCount, IEnumerable<int> pinned, float tolerance, Func<IReadOnlyList<int>, float[]> misses, out float worstMiss)
        {
            if (sampleCount <= 0)
            {
                throw new ArgumentException("No samples to pick from.");
            }

            SortedSet<int> keys = new() { 0, sampleCount - 1 };
            if (pinned != null)
            {
                foreach (int index in pinned)
                {
                    if (index >= 0 && index < sampleCount)
                    {
                        keys.Add(index);
                    }
                }
            }

            while (true)
            {
                List<int> current = new(keys);
                float[] miss = misses(current);
                int worst = -1;
                worstMiss = 0f;
                for (int i = 0; i < sampleCount; i++)
                {
                    if (!keys.Contains(i) && miss[i] > worstMiss)
                    {
                        worstMiss = miss[i];
                        worst = i;
                    }
                }

                if (worst < 0 || worstMiss <= tolerance)
                {
                    return current;
                }

                keys.Add(worst);
            }
        }
    }
}
