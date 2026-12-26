using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// What the blood does to a body's nerves, on every peer (smoking.md §2a, chemistry.md §8c): a stimulant gets it up sooner and
    /// keeps it still, and going without a drug it needs shakes it. Pure but for <see cref="KnockdownPaceOf"/>.
    /// </summary>
    public static class Nerves
    {
        /// <summary>
        /// How fast a knockdown passes with a stimulant in the blood. /tg/'s nicotine makes it about 3.5, on stuns far longer than
        /// ours; at that a baton would do nothing to a smoker.
        /// </summary>
        public const float StimulatedKnockdownPace = 1.5f;

        // The snapshot goes out when it changes, and nobody sees a finer step.
        private const float SnapshotSteps = 20f;

        /// <summary>How fast time passes for <paramref name="body"/>'s knockdown.</summary>
        public static float KnockdownPaceOf(Component body) =>
            body.TryGetComponent(out HumanHealthController health) && health.Snapshot.Stimulated ? StimulatedKnockdownPace : 1f;

        /// <summary>0–1: how hard a body shakes, with <paramref name="shock"/> left of an electric one.</summary>
        public static float ShakeOf(in HealthSnapshot snapshot, float shock) => snapshot.Stimulated ? 0f : Math.Max(shock, snapshot.Shake);

        /// <summary><paramref name="snapshot"/> with what the blood does to the nerves; a dead body has none.</summary>
        public static HealthSnapshot Apply(HealthSnapshot snapshot, List<IHealthEffectModifier> modifiers)
        {
            for (int i = 0; i < modifiers.Count && snapshot.State != HealthState.Dead; i++)
            {
                snapshot.Stimulated |= modifiers[i].Stimulates;
                snapshot.Withdrawal = Math.Max(snapshot.Withdrawal, modifiers[i].Withdrawal);
                snapshot.Shake = Math.Max(snapshot.Shake, (float)Math.Round(modifiers[i].Shake * SnapshotSteps) / SnapshotSteps);
            }

            return snapshot;
        }
    }
}
