using System.Collections.Generic;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// What on a floor a cleaning bot takes for mess (bots.md §3): a liquid that stains the floor or stays on it. Water, which
    /// dries away, and lube make a wet floor rather than a mess, as on /tg/.
    /// </summary>
    public static class FloorMess
    {
        public static bool IsMess(FloorLiquidTraits traits) =>
            traits.Drying != FloorLiquidDrying.DriesUp && traits.Slip != FloorLiquidSlip.Lube;

        /// <summary>True if any of the mix is mess.</summary>
        /// <param name="kinds">Each kind's traits, by its byte (<see cref="FloorLiquidKinds.Traits"/>).</param>
        public static bool Any(IReadOnlyList<FloorLiquidTraits> kinds, in FloorLiquidMix mix)
        {
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (Holds(kinds, mix, slot) && IsMess(kinds[mix.Kinds[slot]]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True if the water and lube in the mix stand above a thin film: a flood, which a bot leaves alone so it can't pump
        /// one out.
        /// </summary>
        public static bool Flooded(IReadOnlyList<FloorLiquidTraits> kinds, in FloorLiquidMix mix, float filmLitres)
        {
            float clean = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (Holds(kinds, mix, slot) && !IsMess(kinds[mix.Kinds[slot]]))
                {
                    clean += mix.Litres[slot];
                }
            }

            return clean > filmLitres;
        }

        private static bool Holds(IReadOnlyList<FloorLiquidTraits> kinds, in FloorLiquidMix mix, int slot)
        {
            int kind = mix.Kinds[slot];
            return kind > 0 && kind < kinds.Count && mix.Litres[slot] > FloorLiquidMix.Trace;
        }
    }
}
