using System.Collections.Generic;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// How much of a smoke is gone and what that gives off (smoking.md §2a): what it holds burns away evenly along its length, and
    /// only what burns under a pull can reach the lungs. Pure, so EditMode tests it (<c>SmokeDoseTests</c>).
    /// </summary>
    public sealed class SmokeDose
    {
        /// <summary>A smoke soaked in this much that burns goes off when it is lit (/tg/ <c>spark_act</c>, which needs only a drop).</summary>
        public const float GoesOffFromMl = 5f;

        private float _given;
        private float _pulled;

        /// <summary>What burnt since the last <see cref="Take"/>.</summary>
        public readonly struct Burning
        {
            /// <summary>The share of what the smoke still held, 0 to 1.</summary>
            public readonly float OfContents;

            /// <summary>The share of that which burnt under a pull, 0 to 1.</summary>
            public readonly float Pulled;

            /// <summary>The share of the whole smoke that burnt under a pull.</summary>
            public readonly float PulledOfWhole;

            /// <summary>The share of the whole smoke that burnt, pulled on or not.</summary>
            public readonly float OfWhole;

            public Burning(float ofContents, float pulled, float pulledOfWhole, float ofWhole)
            {
                OfContents = ofContents;
                Pulled = pulled;
                PulledOfWhole = pulledOfWhole;
                OfWhole = ofWhole;
            }
        }

        /// <summary>The share of it that is gone, 0 to 1.</summary>
        public float Burnt { get; private set; }

        /// <summary><paramref name="share"/> of the whole burns, <paramref name="isPulled"/> while someone pulls on it.</summary>
        public void Burn(float share, bool isPulled)
        {
            float burns = Mathf.Min(share, 1f - Burnt);
            Burnt += burns;
            if (isPulled)
            {
                _pulled += burns;
            }
        }

        /// <summary>What burnt since this was last asked.</summary>
        public Burning Take()
        {
            float burnt = Burnt - _given;
            if (burnt <= 0f)
            {
                return default;
            }

            var burning = new Burning(Mathf.Clamp01(burnt / (1f - _given)), Mathf.Clamp01(_pulled / burnt), _pulled, burnt);
            _given = Burnt;
            _pulled = 0f;
            return burning;
        }

        /// <summary>The mL of <paramref name="contents"/> that catch fire.</summary>
        public static float FlammableMl(IReadOnlyList<MixtureEntry> contents, ReagentRegistry registry)
        {
            float flammable = 0f;
            for (int i = 0; registry != null && i < contents.Count; i++)
            {
                ReagentDefinition reagent = registry.Get(contents[i].Reagent);
                if (reagent != null && !float.IsPositiveInfinity(reagent.FlashPointKelvin))
                {
                    flammable += contents[i].VolumeMl;
                }
            }

            return flammable;
        }
    }
}
