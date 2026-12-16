using SS3D.Attributes;
using System.Collections.Generic;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// What one sole, a shoe's or a bare foot's, has on it (cleaning.md §2): the liquid still wet enough to print, which a step
    /// in a pool fills and each print takes some of, and the dirt that stays on it after that. Water leaves no dirt and
    /// rinses off what is there.
    /// </summary>
    public struct Sole
    {
        // Of what prints, how much a step in a pool renews: the rest is still what was on it before.
        private const float Renewed = 0.75f;

        // How much of it stays on the sole at each print, and how little no longer prints: some 15 prints a step in a pool.
        private const float Kept = 0.87f;
        private const float LeastPrint = 0.12f;

        // How much a step in a pool dirties, 1 being as dirty as it gets, and how much of the dirt a step in water rinses off.
        private const float Dirtied = 0.5f;
        private const float Rinsed = 0.5f;

        [MatterCopy("how strong its prints are, in shares of a print, not litres")]
        private FloorLiquidMix _wet;
        [MatterCopy("how dirty it is, in shares, not litres")]
        private FloorLiquidMix _dirt;

        /// <summary>How strong its next print is, 0 to 1.</summary>
        public readonly float Wetness => math.csum(_wet.Litres);

        /// <summary>How dirty it is, 0 to 1.</summary>
        public readonly float Dirtiness => math.min(math.csum(_dirt.Litres), 1f);

        /// <summary>The foot lands in <paramref name="pool"/>.</summary>
        public void TreadIn(in FloorLiquidMix pool, IReadOnlyList<FloorLiquidTraits> kinds)
        {
            FloorLiquidMix wet = _wet.Share(Wetness * (1f - Renewed));
            wet.Blend(pool.Share(1f - wet.Total));
            wet.BlendTraces();
            _wet = wet;

            FloorLiquidMix part = pool.Share(1f);
            float water = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (kinds[part.Kinds[slot]].Drying == FloorLiquidDrying.DriesUp)
                {
                    water += part.Litres[slot];
                }
            }

            _dirt = _dirt.Share(Dirtiness * (1f - Rinsed * water));
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (kinds[part.Kinds[slot]].Drying != FloorLiquidDrying.DriesUp)
                {
                    _dirt.Blend(part.Kinds[slot], part.Litres[slot] * Dirtied);
                }
            }

            _dirt = _dirt.Share(Dirtiness);
        }

        /// <summary>The foot lands on a dry floor: what it prints there, and how strongly (0 to 1). False once it prints no more.</summary>
        public bool TryPrint(out FloorLiquidMix mix, out float strength)
        {
            mix = _wet;
            strength = Wetness;
            if (strength < LeastPrint)
            {
                _wet = default;
                return false;
            }

            _wet = _wet.Share(strength * Kept);
            return true;
        }

        /// <summary>Its dirt as a colour: sRGB, and how dirty it is in alpha; 0 for a clean one.</summary>
        internal readonly uint PackDirt(FloorLiquidKinds kinds)
        {
            float dirtiness = Dirtiness;
            if (dirtiness < 0.02f)
            {
                return 0u;
            }

            // Half dried: it is out of the pool.
            FloorLiquidLook look = FloorLiquidLook.Of(kinds, _dirt, 0.5f);
            Color32 colour = new Color(look.Deep.x, look.Deep.y, look.Deep.z, 1f).gamma;
            uint amount = (uint)Mathf.Clamp(Mathf.RoundToInt(dirtiness * 255f), 1, 255);
            return colour.r | ((uint)colour.g << 8) | ((uint)colour.b << 16) | (amount << 24);
        }
    }
}
