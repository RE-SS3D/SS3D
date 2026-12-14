using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Utils
{
    /// <summary>
    /// The nearest collider along a ray whose parents carry a <typeparamref name="T"/> that passes a filter. Shot and swing
    /// resolvers share it. Main thread only: one shared hit buffer.
    /// </summary>
    public static class RayLookup<T>
        where T : class
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>
        /// The nearest <typeparamref name="T"/> along <paramref name="ray"/> within <paramref name="maxDistance"/> that
        /// <paramref name="accept"/> takes (all when null). A full buffer holds an arbitrary 32 of the hits, not the
        /// nearest, so the cast is redone with <see cref="Physics.RaycastAll(Ray, float, int, QueryTriggerInteraction)"/>.
        /// </summary>
        public static bool TryFindNearest(Ray ray, float maxDistance, Func<T, bool> accept, out T found, out RaycastHit hit)
        {
            found = null;
            hit = default;
            if (maxDistance <= 0f)
                return false;

            RaycastHit[] hits = Hits;
            int count = Physics.RaycastNonAlloc(ray, hits, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            Array.Sort(hits, 0, count, HitDistance.Instance);
            for (int i = 0; i < count; i++)
            {
                T candidate = hits[i].collider.GetComponentInParent<T>();
                if (candidate == null || (accept != null && !accept(candidate)))
                    continue;

                found = candidate;
                hit = hits[i];
                return true;
            }

            return false;
        }

        private sealed class HitDistance : IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new();

            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
