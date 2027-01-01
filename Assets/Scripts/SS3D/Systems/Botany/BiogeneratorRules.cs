using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>The biogenerator's numbers (botany.md §7; /tg/ <c>biogenerator.dm</c> with its first parts).</summary>
    public static class BiogeneratorRules
    {
        /// <summary>Pieces of produce its hopper holds, and how many of them a grind takes.</summary>
        public const int HopperSize = 20;
        public const int PerGrind = 5;
        public const float GrindSeconds = 2f;

        /// <summary>What it makes, by reagent id, and the biomass a mL of it costs.</summary>
        public static readonly (string Id, float Cost)[] Products =
        {
            ("ez_nutriment", 0.1f),
            ("left_4_zed", 0.1f),
            ("robust_harvest", 0.2f),
            ("weed_killer", 0.2f),
            ("pest_killer", 0.4f),
        };

        /// <summary>Grinds the first pieces of <paramref name="hopper"/>, each the mL of nutriment in it. Returns the biomass: one a mL.</summary>
        public static float Grind(Queue<float> hopper)
        {
            float biomass = 0f;
            for (int i = 0; i < PerGrind && hopper.Count > 0; i++)
            {
                biomass += hopper.Dequeue();
            }

            return biomass;
        }

        /// <summary>mL it pours of <paramref name="wantedMl"/>: what the vessel has room for, or none when it can't pay for that.</summary>
        public static float PourMl(float wantedMl, float roomMl, float biomass, float cost)
        {
            float ml = Mathf.Min(wantedMl, roomMl);
            return ml > 0f && ml * cost <= biomass + 0.0001f ? ml : 0f;
        }
    }
}
