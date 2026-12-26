using System.Collections.Generic;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using Unity.Mathematics;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// When liquid on a floor slips a body (cleaning.md §3): water and what behaves like it slip whoever moves faster than a
    /// walk, lube a walker too. Never by chance.
    /// </summary>
    public static class WetFloor
    {
        // Litres on the tile, and the share of them, that a slippery liquid must be.
        private const float LeastLitres = 0.04f;
        private const float LeastShare = 0.3f;

        // A stain dried this far holds a foot again.
        private const float Dry = 0.5f;

        // Faster than a walk: clear of a walk's own speed, so a nudge at a walk never counts as a run.
        private const float OverWalk = 1.2f;

        // Below this (m/s) not even lube slips: shuffling, as with a banana peel.
        private const float LeastSpeed = 0.6f;

        /// <summary>
        /// The worst of what slips in <paramref name="mix"/>. Where enough of it is <paramref name="frozen"/>, that is ice,
        /// whatever froze (/tg/'s <c>TURF_WET_ICE</c>).
        /// </summary>
        public static FloorLiquidSlip SlipOf(IReadOnlyList<FloorLiquidTraits> kinds, in FloorLiquidMix mix, float dryness, float frozen = 0f)
        {
            float litres = math.csum(mix.Litres);
            if (litres * frozen >= LeastLitres && frozen >= LeastShare)
            {
                return FloorLiquidSlip.Ice;
            }

            for (FloorLiquidSlip slip = FloorLiquidSlip.Ice; slip > FloorLiquidSlip.None; slip--)
            {
                float slippery = 0f;
                for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
                {
                    FloorLiquidTraits traits = kinds[mix.Kinds[slot]];
                    bool isDry = traits.Drying == FloorLiquidDrying.Stains && dryness > Dry;
                    slippery += mix.Kinds[slot] != 0 && traits.Slip >= slip && !isDry ? mix.Litres[slot] : 0f;
                }

                if (slippery >= LeastLitres && slippery >= litres * LeastShare)
                {
                    return slip;
                }
            }

            return FloorLiquidSlip.None;
        }

        /// <summary>
        /// Mainly water or lube: /tg/'s wet floor, which a floor buffer leaves as it is. Anything else that lies there is a mess
        /// (<c>decal/cleanable</c>), however much of it.
        /// </summary>
        public static bool IsOnlyWet(IReadOnlyList<FloorLiquidTraits> kinds, in FloorLiquidMix mix) =>
            mix.Total > 0f && kinds[mix.Main].Slip != FloorLiquidSlip.None;

        /// <summary>Whether a body moving at <paramref name="speed"/> slips on it, given how fast it walks.</summary>
        public static bool Slips(FloorLiquidSlip slip, float speed, float walkSpeed) => slip switch
        {
            FloorLiquidSlip.None => false,
            FloorLiquidSlip.Water => speed > walkSpeed * OverWalk,
            _ => speed >= LeastSpeed,
        };
    }
}
