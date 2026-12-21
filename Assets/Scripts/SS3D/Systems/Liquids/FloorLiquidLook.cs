using SS3D.Systems.Substances;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// What a tile's mix looks like, blended from its kinds (<see cref="FloorLiquidTraits"/>). Each is ink in the mix, the
    /// stronger the more of the floor it hides on its own, so a little blood reddens a lot of water.
    /// </summary>
    internal struct FloorLiquidLook
    {
        // Of what has dried where it lies: how dark it is, and how much of its shine is left.
        private const float DriedShade = 0.42f;
        private const float DriedGloss = 0.1f;

        // How far a fizzy liquid dries before it starts to go flat: dried, a stain doesn't fizz.
        private const float FizzFlatFrom = 0.7f;

        // How far one that stains dries before its rim is as dark as it goes: the rest catches up as it dries on.
        private const float RingDarkAt = 0.35f;

        // How much of a stain's dried shade one that dries darkest (FloorLiquidTraits.DriesDarker) takes off.
        private const float DarkestDried = 0.65f;

        // How far a stain has dried when the floor starts to hold it, and when it holds it fast: high, as a tile has one dryness and
        // fresh liquid on an old stain should float.
        private const float HeldFrom = 0.65f;
        private const float HeldAt = 0.85f;

        // The most a liquid can hide, short of all: one that hides everything would colour a mix alone.
        private const float MostHidden = 0.98f;

        // A clear liquid is still this much ink, or it would have no colour of its own.
        private const float LeastInk = 0.02f;

        // The darkest a colour goes, for its logarithm.
        private const float LeastLight = 1e-4f;

        /// <summary>Its colour where deep and where thin: linear, and how much of the floor it hides.</summary>
        public float4 Deep;
        public float4 Thin;

        /// <summary>How it shines, how lumpy it is and how it glows; w is 1.</summary>
        public float4 Surface;

        /// <summary>How thick it lies, in times the catalog's.</summary>
        public float Thickness;

        /// <summary>How mixed the colours of its lumps are (<see cref="FloorLiquidTraits.Speckle"/>).</summary>
        public float Speckle;

        /// <summary>
        /// What marks it (<see cref="FloorLiquidTraits"/>): x its sheen, y its fizz (it fizzes while wet and goes flat as it dries, owner 2026-12-13), z its spatter, w how dark
        /// its rim has gone drying.
        /// </summary>
        public float4 Marks;

        /// <summary>How streaked it is, and how much it holds together as one sheet.</summary>
        public float2 Sheet;

        /// <summary>
        /// How much of it is frozen, how strongly it burns (<see cref="FloorLiquidHeat"/>), and how much of it has dried to a
        /// stain, 0 to 1.
        /// </summary>
        public float3 Heat;

        public static FloorLiquidLook Of(FloorLiquidKinds kinds, in FloorLiquidMix mix, float dryness, float frozen = 0f, float burning = 0f)
        {
            FloorLiquidLook look = new() { Heat = new float3(frozen, burning, 0f) };
            float total = math.max(mix.Total, 1e-6f);
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                ReagentDefinition reagent = kinds.Reagent(mix.Kinds[slot]);
                float share = mix.Litres[slot] / total;
                if (reagent == null || share <= 0f)
                {
                    continue;
                }

                FloorLiquidTraits traits = reagent.Floor;
                Color deep = traits.Deep(reagent.Color);
                Color thin = traits.Thin(reagent.Color);
                float dried = traits.Drying == FloorLiquidDrying.Stains ? dryness : 0f;
                float shade = math.lerp(1f, DriedShade * (1f - DarkestDried * traits.DriesDarker), dried);
                look.Deep += Ink(deep, shade) * share;
                look.Thin += Ink(thin, shade) * share;
                look.Surface += new float4(traits.Gloss * math.lerp(1f, DriedGloss, dried), traits.Lumps, traits.Glow, 0f) * share;
                look.Thickness += traits.Thickness * share;
                look.Speckle += traits.Speckle * share;
                float rim = math.saturate(dried / RingDarkAt);
                float wet = 1f - math.smoothstep(FizzFlatFrom, 1f, dryness);
                look.Marks += new float4(traits.Sheen, traits.Fizz * wet, traits.Spatter, traits.Ring * rim) * share;
                look.Sheet += new float2(traits.Streaks, traits.Cohesion) * share;
                look.Heat.z += dried * share;
            }

            look.Deep = Colour(look.Deep);
            look.Thin = Colour(look.Thin);
            look.Surface.w = 1f;
            look.Thickness = math.max(look.Thickness, 0.1f);
            return look;
        }

        /// <summary>How firmly the floor holds liquid of this <see cref="Heat"/>, frozen on or dried on, 0 to 1: held, it doesn't float.</summary>
        public static float Held(float3 heat) => math.max(heat.x, math.smoothstep(HeldFrom, HeldAt, heat.z));

        public static FloorLiquidLook Lerp(in FloorLiquidLook from, in FloorLiquidLook to, float share)
        {
            return new FloorLiquidLook
            {
                Deep = math.lerp(from.Deep, to.Deep, share),
                Thin = math.lerp(from.Thin, to.Thin, share),
                Surface = math.lerp(from.Surface, to.Surface, share),
                Thickness = math.lerp(from.Thickness, to.Thickness, share),
                Speckle = math.lerp(from.Speckle, to.Speckle, share),
                Marks = math.lerp(from.Marks, to.Marks, share),
                Sheet = math.lerp(from.Sheet, to.Sheet, share),
                Heat = math.lerp(from.Heat, to.Heat, share),
            };
        }

        /// <summary>How far apart two looks are: the biggest difference in any of it.</summary>
        public static float Difference(in FloorLiquidLook a, in FloorLiquidLook b)
        {
            float4 most = math.max(math.max(math.abs(a.Deep - b.Deep), math.abs(a.Thin - b.Thin)), math.abs(a.Surface - b.Surface));
            most = math.max(most, math.max(math.abs(a.Marks - b.Marks), new float4(math.abs(a.Sheet - b.Sheet), 0f, 0f)));
            return math.max(math.max(math.cmax(most), math.abs(a.Thickness - b.Thickness)), math.cmax(math.abs(a.Heat - b.Heat)));
        }

        // As much ink as hides what the liquid hides, and what it takes out of the light. Inks add up as paints do, so blood
        // in blue water is dark red, where an average of the two colours is violet.
        private static float4 Ink(Color color, float shade)
        {
            Color linear = color.linear;
            float3 kept = math.max(new float3(linear.r, linear.g, linear.b) * shade, LeastLight);
            float ink = math.max(-math.log(1f - color.a * MostHidden), LeastInk);
            return new float4(math.log(kept), 1f) * ink;
        }

        private static float4 Colour(float4 ink)
        {
            return new float4(math.exp(ink.xyz / math.max(ink.w, 1e-6f)), math.saturate((1f - math.exp(-ink.w)) / MostHidden));
        }
    }
}
