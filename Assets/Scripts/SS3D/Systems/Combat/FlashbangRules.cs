using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>What a flashbang does to one body.</summary>
    public readonly struct FlashbangHit
    {
        public readonly float Flash;
        public readonly float FlashSeconds;
        public readonly float Deafness;
        public readonly float DeafnessSeconds;
        /// <summary>0 when it stays on its feet.</summary>
        public readonly float KnockdownSeconds;
        /// <summary>0 when it doesn't stagger, or falls.</summary>
        public readonly float StaggerSeconds;

        public FlashbangHit(float flash, float flashSeconds, float deafness, float deafnessSeconds, float knockdownSeconds, float staggerSeconds)
        {
            Flash = flash;
            FlashSeconds = flashSeconds;
            Deafness = deafness;
            DeafnessSeconds = deafnessSeconds;
            KnockdownSeconds = knockdownSeconds;
            StaggerSeconds = staggerSeconds;
        }

        /// <summary>Neither the light nor the bang got through: it keeps its feet and what it holds.</summary>
        public bool IsNothing => Flash <= 0f && Deafness <= 0f;
    }

    /// <summary>
    /// A flashbang's reach (combat.md §5), after /tg/'s <c>flashbang.dm</c>: a flash that eye protection stops outright, a bang
    /// that ear protection only takes the edge off up close, and a fall within <see cref="KnockdownRange"/>. The falls are
    /// shorter than /tg/'s, to sit with our other stuns. Pure.
    /// </summary>
    public static class FlashbangRules
    {
        /// <summary>/tg/ <c>flashbang_range</c>, metres.</summary>
        public const float Range = 7f;

        /// <summary>/tg/'s sweet spot, a third of the range rounded up: within it a body goes down.</summary>
        public const float KnockdownRange = 3f;

        /// <summary>Lying on it is as bad as holding it.</summary>
        public const float HeldRange = 0.5f;

        private const float CloseRange = 1f;

        /// <summary>/tg/ <c>soundbang_act</c> intensities: held, within a metre, and beyond.</summary>
        private const float HeldLoudness = 4f;
        private const float CloseLoudness = 2f;
        private const float Loudness = 1f;

        private const float FlashSeconds = 5f;
        private const float FarFlash = 0.5f;
        private const float FarFlashSeconds = 2.5f;
        private const float DeafnessSeconds = 12f;
        private const float FarDeafness = 0.6f;
        private const float FarDeafnessSeconds = 4f;

        private const float LongestKnockdown = 5f;
        private const float ShortestKnockdown = 2f;
        private const float KnockdownMetreSeconds = 6f;
        private const float StaggerSeconds = 0.8f;

        /// <summary>A fall this short is a stagger.</summary>
        private const float LeastKnockdown = 1f;

        /// <param name="distance">Metres along the floor from the grenade to the body.</param>
        /// <param name="held">The body holds or carries it.</param>
        /// <param name="eyes">Eye protection worn; 1 stops the flash.</param>
        /// <param name="ears">Ear protection worn, against the loudness.</param>
        /// <param name="airCarries">There is air where it went off. Without, only its holder feels the bang.</param>
        public static FlashbangHit On(float distance, bool held, int eyes, int ears, bool airCarries)
        {
            held |= distance <= HeldRange;
            if (distance > Range && !held)
            {
                return default;
            }

            float far = held ? 0f : Mathf.InverseLerp(KnockdownRange, Range, distance);
            float seen = eyes > 0 ? 0f : 1f;
            float loudness = held ? HeldLoudness : distance <= CloseRange ? CloseLoudness : Loudness;
            float heard = airCarries || held ? Mathf.Max(0f, 1f - (ears / loudness)) : 0f;
            float worst = Mathf.Max(seen, heard);
            float knockdown = held || distance <= KnockdownRange
                ? worst * Mathf.Clamp(KnockdownMetreSeconds / Mathf.Max(distance, HeldRange), ShortestKnockdown, LongestKnockdown)
                : 0f;
            bool falls = knockdown >= LeastKnockdown;

            return new FlashbangHit(
                seen * Mathf.Lerp(1f, FarFlash, far),
                seen * Mathf.Lerp(FlashSeconds, FarFlashSeconds, far),
                heard * Mathf.Lerp(1f, FarDeafness, far),
                heard * Mathf.Lerp(DeafnessSeconds, FarDeafnessSeconds, far),
                falls ? knockdown : 0f,
                falls || worst <= 0f ? 0f : StaggerSeconds);
        }
    }
}
