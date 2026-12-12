using System;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Something that swallows a hitscan shot whole instead of taking damage: the supermatter crystal (/tg/
    /// <c>eat_bullets</c>). The shot stops there.
    /// </summary>
    public interface IHitscanAbsorber
    {
        /// <summary>Server: a shot of <paramref name="damage"/> lands; <paramref name="ballistic"/> for a bullet.</summary>
        void ServerAbsorbHitscan(float damage, bool ballistic);
    }

    /// <summary>Finds an <see cref="IHitscanAbsorber"/> along a shot.</summary>
    public static class HitscanAbsorbers
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>The nearest absorber along <paramref name="ray"/> within <paramref name="maxDistance"/>, if any.</summary>
        public static bool TryFind(Ray ray, float maxDistance, out IHitscanAbsorber absorber, out RaycastHit hit)
        {
            absorber = null;
            hit = default;
            if (maxDistance <= 0f)
                return false;

            int count = Physics.RaycastNonAlloc(ray, Hits, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(Hits, 0, count, DistanceComparer.Instance);
            for (int i = 0; i < count; i++)
            {
                IHitscanAbsorber found = Hits[i].collider.GetComponentInParent<IHitscanAbsorber>();
                if (found == null)
                    continue;

                absorber = found;
                hit = Hits[i];
                return true;
            }

            return false;
        }

        private sealed class DistanceComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly DistanceComparer Instance = new();

            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
