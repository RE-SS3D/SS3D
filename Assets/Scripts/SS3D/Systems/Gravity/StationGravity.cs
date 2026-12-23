using System.Collections.Generic;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Gravity
{
    /// <summary>
    /// Gravity as movement and floating read it, on any peer (design gravity.md §2 and §4). No state of its own: the
    /// station's from <see cref="GravitySubSystem"/>, the heavy fields from the generators each peer can see.
    /// </summary>
    public static class StationGravity
    {
        /// <summary>Whether the station has gravity. True with no <see cref="GravitySubSystem"/>, as in EditMode and before the hub spawns.</summary>
        public static bool IsOn => !SubSystems.TryGet(out GravitySubSystem gravity) || gravity.StationHasGravity;

        /// <summary>
        /// Share of its speed a body at <paramref name="position"/> keeps: <see cref="GravityGeneratorRules.FieldSpeedFactor"/>
        /// inside a running generator's heavy field, else 1.
        /// </summary>
        public static float SpeedFactorAt(Vector3 position) => InHeavyField(position) ? GravityGeneratorRules.FieldSpeedFactor : 1f;

        /// <summary>Whether <paramref name="position"/> is inside a running generator's heavy field, from its synced state.</summary>
        public static bool InHeavyField(Vector3 position)
        {
            IReadOnlyList<GravityGenerator> generators = SceneRegistry<GravityGenerator>.All;
            for (int i = 0; i < generators.Count; i++)
            {
                GravityGenerator generator = generators[i];
                if (generator != null && generator.ProducesGravity && GravityGeneratorRules.InField(generator.FieldCentre, position))
                    return true;
            }

            return false;
        }
    }
}
