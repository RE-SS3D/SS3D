using FishNet;
using FishNet.Managing.Timing;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Being flashed and being deafened (health.md, "Senses"), on every peer: how much of a sense is gone right now, and what
    /// that does to the body. <see cref="SensesModifier"/> holds them on the server and <see cref="HealthSnapshot"/> carries
    /// them. Pure but for the clock (<see cref="Now"/>, <see cref="TickSeconds"/>).
    /// </summary>
    public static class Senses
    {
        /// <summary>How long before the end the sight starts to come back.</summary>
        public const float FlashFadeSeconds = 2f;

        /// <summary>How long before the end the hearing starts to come back.</summary>
        public const float DeafnessFadeSeconds = 4f;

        /// <summary>Above this level of deafness words can't be made out: no speech, no radio.</summary>
        public const float DeafFrom = 0.5f;

        /// <summary>Above this level of a flash the body walks unsteadily.</summary>
        public const float UnsteadyFrom = 0.5f;

        private const float FallbackTickSeconds = 1f / 60f;

        /// <summary>The network tick now, the server's on every peer. 0 with no network running.</summary>
        public static uint Now
        {
            get
            {
                TimeManager clock = Clock;
                return clock != null ? clock.Tick : 0;
            }
        }

        public static float TickSeconds
        {
            get
            {
                TimeManager clock = Clock;
                return clock != null ? (float)clock.TickDelta : FallbackTickSeconds;
            }
        }

        private static TimeManager Clock => InstanceFinder.NetworkManager != null ? InstanceFinder.NetworkManager.TimeManager : null;

        /// <summary>How much of the sense is gone, 0 to 1: its full strength, then an even fade over the last <paramref name="fadeSeconds"/>.</summary>
        public static float Level(SenseLoss loss, uint now, float tickSeconds, float fadeSeconds) =>
            loss.IsOver(now) ? 0f : Mathf.Clamp01(loss.Strength) * Mathf.Clamp01((loss.UntilTick - now) * tickSeconds / fadeSeconds);

        /// <summary>How blinded the body is now, 0 to 1.</summary>
        public static float FlashLevel(in HealthSnapshot snapshot) => Level(snapshot.Flash, Now, TickSeconds, FlashFadeSeconds);

        /// <summary>How deaf the body is now, 0 to 1.</summary>
        public static float DeafnessLevel(in HealthSnapshot snapshot) => Level(snapshot.Deafness, Now, TickSeconds, DeafnessFadeSeconds);

        /// <summary>Whether the body can make out no speech now.</summary>
        public static bool IsDeaf(in HealthSnapshot snapshot) => DeafnessLevel(snapshot) > DeafFrom;

        /// <summary>Whether <paramref name="body"/> can make out no speech now; one with no health hears.</summary>
        public static bool IsDeaf(GameObject body) =>
            body != null && body.TryGetComponent(out HumanHealthController health) && IsDeaf(health.Snapshot);

        /// <summary>Both at once: the later end and the higher strength, never the sum.</summary>
        public static SenseLoss Merge(SenseLoss a, SenseLoss b, uint now)
        {
            if (a.IsOver(now) || b.IsOver(now))
            {
                return a.IsOver(now) ? b.IsOver(now) ? default : b : a;
            }

            return new SenseLoss(Math.Max(a.UntilTick, b.UntilTick), Math.Max(a.Strength, b.Strength));
        }

        /// <summary><paramref name="snapshot"/> with the senses its body has lost; a dead body has none to lose.</summary>
        public static HealthSnapshot Apply(HealthSnapshot snapshot, List<IHealthEffectModifier> modifiers, uint now, float tickSeconds)
        {
            for (int i = 0; i < modifiers.Count && snapshot.State != HealthState.Dead; i++)
            {
                snapshot.Flash = Merge(snapshot.Flash, modifiers[i].Flash, now);
                snapshot.Deafness = Merge(snapshot.Deafness, modifiers[i].Deafness, now);
            }

            return !snapshot.IsUnsteady && Level(snapshot.Flash, now, tickSeconds, FlashFadeSeconds) > UnsteadyFrom
                ? HealthSimulation.ApplyUnsteady(snapshot, true)
                : snapshot;
        }
    }
}
