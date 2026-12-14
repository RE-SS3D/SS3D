using SS3D.Core;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Something that swallows a hitscan shot whole instead of taking damage: the supermatter crystal (/tg/
    /// <c>eat_bullets</c>). The shot stops there. Absorbers register in <see cref="SceneRegistry{T}"/> while spawned on
    /// the server, so shots skip the cast when there are none.
    /// </summary>
    public interface IHitscanAbsorber
    {
        /// <summary>Server: a shot of <paramref name="damage"/> lands; <paramref name="ballistic"/> for a bullet.</summary>
        void ServerAbsorbHitscan(float damage, bool ballistic);
    }

    /// <summary>Finds an <see cref="IHitscanAbsorber"/> along a shot.</summary>
    public static class HitscanAbsorbers
    {
        /// <summary>The nearest absorber along <paramref name="ray"/> within <paramref name="maxDistance"/>, if any.</summary>
        public static bool TryFind(Ray ray, float maxDistance, out IHitscanAbsorber absorber, out RaycastHit hit)
        {
            if (SceneRegistry<IHitscanAbsorber>.Count == 0)
            {
                absorber = null;
                hit = default;
                return false;
            }

            return RayLookup<IHitscanAbsorber>.TryFindNearest(ray, maxDistance, null, out absorber, out hit);
        }
    }
}
