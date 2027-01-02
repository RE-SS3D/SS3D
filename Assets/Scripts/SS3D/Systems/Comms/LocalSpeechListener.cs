using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Computes a viewer's audibility tier for a speaker's local speech, per comms.md §3 and §8: each way of speaking has
    /// its own <see cref="SpeechRange"/>, and a grace distance lets something blocking at close range garble a line
    /// instead of cutting it. Only <see cref="SpeechBlockers"/> block. The door of a locker one of them is shut in makes
    /// everything sound further off.
    /// </summary>
    public class LocalSpeechListener
    {
        /// <summary>Through a locker's door a voice sounds this many times as far away: in full to 5 m when spoken, garbled to 7.5 m.</summary>
        private const float ThroughDoor = 2f;

        private readonly LocalSpeechConfig _config;

        public LocalSpeechListener(LocalSpeechConfig config)
        {
            _config = config;
        }

        public AudibilityTier ComputeTier(Entity viewer, Entity speaker, SpeechMode mode)
        {
            SpeechRange range = _config.RangeOf(mode);
            return TryMeasure(viewer, speaker, range.Reach, out float distance, out bool blocked)
                ? Classify(distance, blocked, range)
                : AudibilityTier.Inaudible;
        }

        /// <summary>The same for a line that comes from a place and not from a body.</summary>
        public AudibilityTier ComputeTier(Entity viewer, Vector3 source, SpeechMode mode)
        {
            if (viewer == null || viewer.ViewPoint == null) return AudibilityTier.Inaudible;
            Vector3 origin = viewer.ViewPoint.transform.position;
            SpeechRange range = _config.RangeOf(mode);
            float distance = Vector3.Distance(origin, source);
            if (distance > range.Reach) return AudibilityTier.Inaudible;
            bool blocked = !LineOfSight.HasLineOfSightIgnoring(origin, source, SpeechBlockers.Mask, viewer.transform, null, SpeechBlockers.Blocks);
            return Classify(distance, blocked, range);
        }

        /// <summary>
        /// How far off <paramref name="speaker"/> sounds to <paramref name="viewer"/> (eye to eye, <see cref="DistanceHeard"/>),
        /// and whether something blocks the sound between them. False when either has no eyes or that is further than
        /// <paramref name="reach"/>, which skips the ray.
        /// </summary>
        public bool TryMeasure(Entity viewer, Entity speaker, float reach, out float distance, out bool blocked)
        {
            distance = float.PositiveInfinity;
            blocked = false;
            if (viewer == null || speaker == null || viewer.ViewPoint == null || speaker.ViewPoint == null)
            {
                return false;
            }

            Vector3 origin = viewer.ViewPoint.transform.position;
            Vector3 target = speaker.ViewPoint.transform.position;
            distance = DistanceHeard(Vector3.Distance(origin, target), StowRegistry.IsDoorBetween(viewer.gameObject, speaker.gameObject));
            if (distance > reach)
            {
                return false;
            }

            blocked = IsBlocked(origin, target, viewer, speaker);
            return true;
        }

        /// <summary>How far off a voice sounds, <paramref name="throughDoor"/> of a locker or not.</summary>
        public static float DistanceHeard(float distance, bool throughDoor) => throughDoor ? distance * ThroughDoor : distance;

        /// <summary>The tier of a line said <paramref name="distance"/> away, <paramref name="blocked"/> or not.</summary>
        public static AudibilityTier Classify(float distance, bool blocked, SpeechRange range)
        {
            if (distance > range.Reach)
            {
                return AudibilityTier.Inaudible;
            }

            if (!blocked)
            {
                return distance <= range.Clear ? AudibilityTier.Clear : AudibilityTier.Muffled;
            }

            return distance <= range.Grace ? AudibilityTier.Muffled : AudibilityTier.Inaudible;
        }

        /// <summary>
        /// The best tier a listener in this health can hear: nothing while unconscious, dying or deafened, garbled while critical.
        /// </summary>
        public static AudibilityTier HearingCap(HealthSnapshot health)
        {
            if (health.State == HealthState.Dead || health.IsCardiacArrest || !health.IsConscious || Senses.IsDeaf(health))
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
        /// Raycasts from the viewer's ViewPoint toward the speaker's via shared <see cref="LineOfSight"/>. Neither body
        /// blocks its own speech or hearing (a head on the Default layer did, whenever either faced away), triggers don't
        /// (an open airlock's opening volume did), and nothing but <see cref="SpeechBlockers"/> does (a tank did).
        /// </summary>
        private static bool IsBlocked(Vector3 origin, Vector3 target, Entity viewer, Entity speaker)
        {
            return !LineOfSight.HasLineOfSightIgnoring(origin, target, SpeechBlockers.Mask, viewer.transform, speaker.transform,
                SpeechBlockers.Blocks);
        }
    }
}
