using System.Collections.Generic;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Pure rules for damageable liquid containers and dispensers (welding fuel tanks, water tanks, and future
    /// chemical tanks): puncture and wear leakage rates, open-tap dispensing, rupture spray distribution, and
    /// generic reagent-driven flammability/explosion scaling.
    /// </summary>
    public static class LiquidLeakRules
    {
        public const int MaxHoles = 4;

        /// <summary>Casing integrity fraction below which structural wear begins leaking even without a puncture.</summary>
        public const float LeakStartIntegrity = 0.75f;

        /// <summary>Base leak rate per puncture hole in mL/s (scales upward as casing integrity deteriorates).</summary>
        public const float BaseHoleRateMlPerSecond = 45f;

        /// <summary>Additional structural seam leak rate in mL/s as integrity approaches zero.</summary>
        public const float MaxWearRateMlPerSecond = 120f;

        /// <summary>Continuous dispensing rate from an open tank tap in mL/s.</summary>
        public const float OpenTapRateMlPerSecond = 85f;

        /// <summary>Minimum horizontal travel distance (m) while leaking/open-tap before depositing another trail puddle.</summary>
        public const float MoveTrailDistanceMeters = 0.28f;

        /// <summary>Seconds between stationary leak pours onto the floor liquid simulation.</summary>
        public const float StationaryPourIntervalSeconds = 0.25f;

        /// <summary>Minimum flammable reagent volume (mL) required to trigger a fuel-driven explosion.</summary>
        public const float MinExplosiveFuelMl = 100f;

        /// <summary>Minimum share of flammable liquid (0–1) required so water-diluted fuel does not detonate.</summary>
        public const float MinFlammableShare = 0.3f;

        /// <summary>Reference full tank fuel volume (mL) that produces maximum fuel-tank explosion yield.</summary>
        public const float ReferenceFullFuelMl = 5000f;

        /// <summary>Share of remaining fuel splashed onto surrounding tiles during a fuel-tank blast (strictly conserved).</summary>
        public const float BlastSplashFuelShare = 0.15f;

        /// <summary>Total puncture + wear leak rate (mL/s), excluding the manual tap.</summary>
        public static float ComputeDamageLeakRateMlPerSecond(float integrityFraction, int holes)
        {
            float clamped = Mathf.Clamp01(integrityFraction);
            float wearRate = 0f;
            if (clamped < LeakStartIntegrity)
            {
                float wear = (LeakStartIntegrity - clamped) / LeakStartIntegrity;
                wearRate = MaxWearRateMlPerSecond * wear * wear;
            }

            float holeRate = 0f;
            if (holes > 0)
            {
                int count = Mathf.Min(holes, MaxHoles);
                float wearBoost = 1f + (1f - clamped) * 1.4f;
                holeRate = count * BaseHoleRateMlPerSecond * wearBoost;
            }

            return wearRate + holeRate;
        }

        /// <summary>Total active outflow rate (mL/s) across punctures, structural wear, and an open tap.</summary>
        public static float ComputeTotalRateMlPerSecond(float integrityFraction, int holes, bool tapOpen, bool ruptured)
        {
            if (ruptured)
                return 0f;

            float rate = ComputeDamageLeakRateMlPerSecond(integrityFraction, holes);
            if (tapOpen)
                rate += OpenTapRateMlPerSecond;

            return rate;
        }

        /// <summary>Initial ballistic velocity for a puncture jet based on tank fill level (hydrostatic head).</summary>
        public static Vector3 ComputePunctureVelocity(Vector3 worldNormal, float fillFraction)
        {
            Vector3 dir = worldNormal.sqrMagnitude > 0.0001f ? worldNormal.normalized : Vector3.forward;
            float head = Mathf.Clamp01(fillFraction);
            float speed = Mathf.Lerp(0.65f, 1.75f, head);
            Vector3 velocity = dir * speed;
            velocity.y = Mathf.Clamp(velocity.y, -0.35f, 0.45f) + 0.12f * head;
            return velocity;
        }

        /// <summary>Initial ballistic velocity for liquid flowing out of an open tap nozzle.</summary>
        public static Vector3 ComputeTapVelocity(Vector3 worldDirection, float fillFraction)
        {
            Vector3 dir = worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : Vector3.forward;
            float speed = Mathf.Lerp(0.35f, 0.65f, Mathf.Clamp01(fillFraction));
            Vector3 velocity = dir * speed;
            velocity.y = Mathf.Min(velocity.y, -0.15f);
            return velocity;
        }

        /// <summary>
        /// Splits a container's reagent mixture into <paramref name="count"/> radial rupture shares whose sum equals the
        /// original volumes exactly (zero liquid duplication or loss).
        /// </summary>
        public static float[] ComputeRuptureWeights(int count)
        {
            if (count <= 1)
                return new[] { 1f };

            float[] weights = new float[count];
            // Center puddle receives 30%; outer splash lobes share 70% evenly.
            weights[0] = 0.30f;
            float outer = 0.70f / (count - 1);
            for (int i = 1; i < count; i++)
                weights[i] = outer;

            return weights;
        }

        /// <summary>
        /// Inspects a container's actual reagent mixture using <paramref name="registry"/> and sums the volume of
        /// flammable reagents (those with a finite <see cref="ReagentDefinition.FlashPointKelvin"/>).
        /// </summary>
        public static float ComputeFlammableVolumeMl(IReadOnlyList<MixtureEntry> entries, ReagentRegistry registry,
            out float totalVolumeMl, out float lowestFlashPointK)
        {
            totalVolumeMl = 0f;
            lowestFlashPointK = float.PositiveInfinity;
            if (entries == null || entries.Count == 0)
                return 0f;

            float flammableMl = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                MixtureEntry entry = entries[i];
                if (entry.VolumeMl <= 0f || string.IsNullOrEmpty(entry.ReagentId))
                    continue;

                totalVolumeMl += entry.VolumeMl;
                if (registry != null && registry.TryGet(entry.ReagentId, out ReagentDefinition def)
                    && !float.IsPositiveInfinity(def.FlashPointKelvin))
                {
                    flammableMl += entry.VolumeMl;
                    if (def.FlashPointKelvin < lowestFlashPointK)
                        lowestFlashPointK = def.FlashPointKelvin;
                }
            }

            return flammableMl;
        }

        /// <summary>Whether the mixture holds enough undiluted flammable reagent to detonate when ignited.</summary>
        public static bool CanExplodeOnIgnition(float flammableMl, float totalVolumeMl) =>
            flammableMl >= MinExplosiveFuelMl
            && totalVolumeMl > 0f
            && (flammableMl / totalVolumeMl) >= MinFlammableShare;

        /// <summary>
        /// Blast yield and falloff for a flammable liquid tank explosion, scaled smoothly by remaining fuel volume
        /// (/tg/ <c>reagent_dispenser.dm</c> scales explosion radius with <c>reagents.total_volume</c>).
        /// </summary>
        public static void ComputeFuelBlast(float flammableMl, out float yield, out float falloff, out bool smallSound)
        {
            if (flammableMl < MinExplosiveFuelMl)
            {
                yield = 0f;
                falloff = 32f;
                smallSound = true;
                return;
            }

            // Sublinear scaling: small fuel remnants still pack a localized punch; full 5000 mL tanks cause major damage.
            float fillRatio = Mathf.Clamp01(flammableMl / ReferenceFullFuelMl);
            float scale = Mathf.Pow(fillRatio, 0.55f);
            yield = Mathf.Lerp(35f, 115f, scale);
            falloff = Mathf.Lerp(32f, 23f, scale);
            smallSound = yield < 65f;
        }
    }
}
