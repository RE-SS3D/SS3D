using SS3D.Systems.Combat;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Npc;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.Systems.Hallucinations
{
    /// <summary>A sound that isn't there: the clip, how loud, and how far off it seems.</summary>
    public readonly struct FalseSound
    {
        public readonly string Clip;
        public readonly float Volume;
        public readonly float Metres;

        /// <summary>Its pitch varies as the real sound's does (<see cref="Audio.SoundPitch"/>), so it can't be told from it.</summary>
        public readonly bool Varies;

        public FalseSound(string clip, float volume, float metres, bool varies = true)
        {
            Clip = clip;
            Volume = volume;
            Metres = metres;
            Varies = varies;
        }
    }

    /// <summary>
    /// What a tripping body hears and feels that isn't there, and how often (chemistry.md §8b), after /tg/'s
    /// <c>hallucination.dm</c>, <c>fake_sound.dm</c> and <c>fake_message.dm</c>. Pure.
    /// </summary>
    public static class HallucinationRules
    {
        /// <summary>/tg/'s <c>lower_tick_interval</c> and <c>upper_tick_interval</c>: seconds from one to the next.</summary>
        public const float SoonestSeconds = 20f;
        public const float LatestSeconds = 80f;

        /// <summary>A strong trip halves the wait, as /tg/'s does.</summary>
        public const float FullTripShare = 0.5f;

        /// <summary>Clips are heard out to this many metres; a wall between muffles them like any other sound.</summary>
        public const float HeardWithin = 40f;

        /// <summary>Keys in the Examine table's <c>action.</c> range; the words are /tg/'s.</summary>
        public static readonly string[] Lines =
        {
            "action.false_prick", "action.false_ducts", "action.false_itch_arm", "action.false_itch_back",
            "action.false_cold", "action.false_wet", "action.false_faint",
        };

        public static readonly FalseSound[] Sounds =
        {
            new(Data.Generated.Sounds.AirlockOpen, 0.6f, 7f),
            new(AirlockAudioTrackIds.AirlockForced, 0.6f, 9f),
            new(AirlockAudioTrackIds.BoltsDown, 0.6f, 6f, varies: false),
            new(StructuralAudioTrackIds.BlastFar, 0.6f, 25f),
            new(CombatAudioTrackIds.GunFire[0], 0.6f, 18f),
            new(CombatAudioTrackIds.LaserFire[0], 0.5f, 12f),
            new(StructuralAudioTrackIds.GlassBreak[0], 0.6f, 9f),
            new(HealthAudioTrackIds.BodyFall[0], 0.6f, 4f),
            new(NpcAudioTrackIds.MouseSqueak, 0.5f, 3f),
            new(Data.Generated.Sounds.BikeHorn, 0.4f, 10f, varies: false),
        };

        public static bool Hallucinates(HealthSnapshot body) =>
            body.IsConscious && body.State != HealthState.Dead && body.Trip >= Tripping.HallucinatesFrom;

        /// <summary>Seconds to the next one; <paramref name="roll"/> is 0–1.</summary>
        public static float Wait(float trip, float roll) =>
            Mathf.Lerp(SoonestSeconds, LatestSeconds, roll) * Mathf.Lerp(1f, FullTripShare, trip);
    }
}
