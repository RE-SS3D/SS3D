using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Computes a viewer's audibility tier for a speaker's local speech, per comms.md §3: distance
    /// thresholds plus a grace-distance rule so a thin obstruction at close range degrades to
    /// Muffled instead of cutting straight to Inaudible.
    /// </summary>
    public class LocalSpeechListener
    {
        private readonly LocalSpeechConfig _config;

        public LocalSpeechListener(LocalSpeechConfig config)
        {
            _config = config;
        }

        public AudibilityTier ComputeTier(Entity viewer, Entity speaker)
        {
            if (viewer == null || speaker == null || viewer.ViewPoint == null || speaker.ViewPoint == null)
            {
                return AudibilityTier.Inaudible;
            }

            Vector3 origin = viewer.ViewPoint.transform.position;
            Vector3 target = speaker.ViewPoint.transform.position;
            float distance = Vector3.Distance(origin, target);

            if (distance > _config.InaudibleDistance)
            {
                return AudibilityTier.Inaudible;
            }

            bool blocked = IsBlocked(origin, target, viewer, speaker);

            if (!blocked)
            {
                return distance <= _config.ClearDistance ? AudibilityTier.Clear : AudibilityTier.Muffled;
            }

            return distance <= _config.GraceDistance ? AudibilityTier.Muffled : AudibilityTier.Inaudible;
        }

        /// <summary>
        /// The best tier a listener in this health can hear: nothing while unconscious or dying, garbled while critical.
        /// </summary>
        public static AudibilityTier HearingCap(HealthSnapshot health)
        {
            if (health.State == HealthState.Dead || health.IsCardiacArrest || !health.IsConscious)
            {
                return AudibilityTier.Inaudible;
            }

            return health.State == HealthState.Critical ? AudibilityTier.Muffled : AudibilityTier.Clear;
        }

        /// <summary>The <see cref="HearingCap"/> of <paramref name="listener"/>'s body; clear for one with no health.</summary>
        public static AudibilityTier HearingCapOf(Entity listener)
        {
            return listener != null && listener.TryGetComponent(out HumanHealthController health)
                ? HearingCap(health.Snapshot)
                : AudibilityTier.Clear;
        }

        /// <summary>
        /// What a line shows now: the tier it was heard at, or worse if the listener has since moved out of range.
        /// Walking closer never un-garbles a line that was muffled when it was said.
        /// </summary>
        public static AudibilityTier Settle(AudibilityTier heard, AudibilityTier now)
        {
            return (AudibilityTier)Mathf.Min((int)heard, (int)now);
        }

        /// <summary>
        /// Raycasts from the viewer's ViewPoint toward the speaker's via shared
        /// <see cref="LineOfSight"/>. v1 treats all solid geometry the same
        /// (comms.md §13) — a single occlusion mask, not material-aware. Neither body blocks its own
        /// speech or hearing (a head on the Default layer did, whenever either faced away), and
        /// triggers don't block it (an open airlock's opening volume did).
        /// </summary>
        private bool IsBlocked(Vector3 origin, Vector3 target, Entity viewer, Entity speaker)
        {
            return !LineOfSight.HasLineOfSightIgnoring(origin, target, _config.OcclusionMask, viewer.transform, speaker.transform);
        }
    }
}
