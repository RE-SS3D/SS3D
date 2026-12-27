using System;
using System.Collections.Generic;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// One tick's harm (positive) or healing (negative) to what only <see cref="HumanHealthController"/> writes: the zones'
    /// wounds and burns, the brain and the radiation load. A modifier reports it (<see cref="IHealthEffectModifier.Change"/>);
    /// writing the organs it is handed would be lost, as they are a copy.
    /// </summary>
    public struct BodyChange
    {
        public float Brute;
        public float Burn;

        /// <summary>% of the brain's function.</summary>
        public float Brain;

        /// <summary>% of both lungs' function worn off by smoke, which stops where thin air's damage does (<see cref="OrganSimulation.ApplyLungDamage"/>).</summary>
        public float Lungs;

        /// <summary>Of the radiation load, 0–1; <see cref="BodyReagents"/> hands it to <see cref="BodyRadiation"/>.</summary>
        public float Irradiation;

        /// <summary>
        /// Ticks <paramref name="modifier"/>, handing it <paramref name="organsCopy"/>, and applies what it did to the zones and
        /// organs, which only the health controller holds.
        /// </summary>
        public static void Tick(IHealthEffectModifier modifier, ref SystemicPools pools, OrganState[] organsCopy, ZoneDamageState[] zones,
            IList<OrganState> organs)
        {
            modifier.ApplyTick(ref pools, organsCopy);
            Apply(modifier.Change, zones, organs);
        }

        /// <summary>
        /// Applies it to a body (chemistry.md §8). Healing is shared over the zones still there by how hurt each is; it lowers a
        /// zone's bleeding but never raises it, so a bandaged wound stays shut. A stopped heart carries nothing to the brain.
        /// Reagents wound no zone, so harm to them is ignored. Returns whether anything changed.
        /// </summary>
        public static bool Apply(BodyChange change, ZoneDamageState[] zones, IList<OrganState> organs)
        {
            bool changed = HealZones(zones, -change.Brute, -change.Burn);
            if (change.Brain != 0f && !IsHeartStopped(organs))
            {
                changed |= MoveBrain(organs, -change.Brain);
            }

            if (change.Lungs > 0f)
            {
                OrganSimulation.ApplyLungDamage(organs, change.Lungs);
                changed = true;
            }

            return changed;
        }

        private static bool HealZones(ZoneDamageState[] zones, float brute, float burn)
        {
            float bruteTotal = 0f;
            float burnTotal = 0f;
            for (int i = 0; i < zones.Length; i++)
            {
                if (!zones[i].IsSevered)
                {
                    bruteTotal += zones[i].Brute;
                    burnTotal += zones[i].Burn;
                }
            }

            float bruteShare = bruteTotal > 0f ? Math.Clamp(brute / bruteTotal, 0f, 1f) : 0f;
            float burnShare = burnTotal > 0f ? Math.Clamp(burn / burnTotal, 0f, 1f) : 0f;
            if (bruteShare <= 0f && burnShare <= 0f)
            {
                return false;
            }

            for (int i = 0; i < zones.Length; i++)
            {
                ZoneDamageState zone = zones[i];
                if (zone.IsSevered)
                {
                    continue;
                }

                float bleeding = zone.BleedingRate;
                zone.Brute -= zone.Brute * bruteShare;
                zone.Burn -= zone.Burn * burnShare;
                HealthSimulation.RefreshZoneDerivedState(ref zone, (BodyZone)i);
                HealthSimulation.RefreshBleeding(ref zone, (BodyZone)i);
                zone.BleedingRate = Math.Min(bleeding, zone.BleedingRate);
                zones[i] = zone;
            }

            return true;
        }

        private static bool IsHeartStopped(IList<OrganState> organs)
        {
            for (int i = 0; i < organs.Count; i++)
            {
                if (organs[i].Type == OrganType.Heart)
                {
                    return organs[i].FunctionPercent <= 0f;
                }
            }

            return false;
        }

        private static bool MoveBrain(IList<OrganState> organs, float percent)
        {
            for (int i = 0; i < organs.Count; i++)
            {
                OrganState organ = organs[i];
                if (organ.Type != OrganType.Brain)
                {
                    continue;
                }

                float before = organ.FunctionPercent;
                organ.FunctionPercent = Math.Clamp(before + percent, 0f, 100f);
                organs[i] = organ;
                return organ.FunctionPercent != before;
            }

            return false;
        }
    }
}
