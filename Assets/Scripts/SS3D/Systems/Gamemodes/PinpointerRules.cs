using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Gamemodes
{
    /// <summary>How far the disk is, in SS14's pinpointer bands (<c>pinpointer.yml</c> TargetDistance).</summary>
    public enum PinpointerBand : byte
    {
        /// <summary>No disk to point at, or no reading yet.</summary>
        Unknown = 0,
        /// <summary>Within <see cref="PinpointerRules.ReachedMetres"/>, or carried by the holder.</summary>
        Reached = 1,
        Close = 2,
        Medium = 3,
        Far = 4,
        /// <summary>Switched off: client only, never sent.</summary>
        Off = 5,
    }

    /// <summary>
    /// Pure pinpointer rules (plan <c>disk-pinpointer.plan.md</c>, Decisions 1, 5, 7, 8, 15): planar bearing and
    /// band toward the nearest disk, and which holder message is stale. No Unity objects, so EditMode tests cover it.
    /// </summary>
    public static class PinpointerRules
    {
        // Feel numbers (owner question 3): first guesses, tuned at the hand test.
        public const float ReachedMetres = 1.5f;
        public const float CloseMetres = 8f;
        public const float MediumMetres = 25f;

        /// <summary>Server send rate to holders.</summary>
        public const float UpdatesPerSecond = 4f;

        /// <summary>World yaw from <paramref name="from"/> to <paramref name="to"/>, in degrees [0, 360), 0 = +Z, clockwise from above. Height is ignored.</summary>
        public static float PlanarYaw(Vector3 from, Vector3 to)
        {
            float yaw = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
            return Normalize(yaw);
        }

        /// <summary>Distance with height ignored (Decision 7: planar only).</summary>
        public static float PlanarDistance(Vector3 from, Vector3 to)
        {
            float dx = to.x - from.x;
            float dz = to.z - from.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The band for a disk at <paramref name="planarDistance"/>; a disk the holder carries is Reached wherever it reads.</summary>
        public static PinpointerBand Band(float planarDistance, bool carriedByHolder)
        {
            if (carriedByHolder || planarDistance <= ReachedMetres)
                return PinpointerBand.Reached;
            if (planarDistance <= CloseMetres)
                return PinpointerBand.Close;
            if (planarDistance <= MediumMetres)
                return PinpointerBand.Medium;
            return PinpointerBand.Far;
        }

        /// <summary>Index of the target nearest to <paramref name="from"/> on the plane, or -1 when there is none.</summary>
        public static int Nearest(Vector3 from, IReadOnlyList<Vector3> targets)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; targets != null && i < targets.Count; i++)
            {
                float distance = PlanarDistance(from, targets[i]);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// Clockwise screen rotation of the arrow, in degrees (-180, 180]: the world bearing seen from a camera
        /// whose forward has <paramref name="cameraYaw"/>. Screen up is the camera's forward on the plane.
        /// </summary>
        public static float ScreenAngle(float worldYaw, float cameraYaw)
        {
            float angle = Normalize(worldYaw - cameraYaw);
            return angle > 180f ? angle - 360f : angle;
        }

        /// <summary>
        /// Whether a message from holder session <paramref name="messageSession"/> applies on a client that last saw
        /// <paramref name="currentSession"/>. Each pick-up starts a newer session, so a bearing or stop from an
        /// earlier hold is dropped (Decision 15).
        /// </summary>
        public static bool Accepts(uint currentSession, uint messageSession) => messageSession >= currentSession;

        /// <summary>
        /// The reading the chip shows when the hands hold pinpointers: the first held one with a signal, else one that is
        /// on but has no reading yet (Unknown), else Off. Null when neither hand holds one, so the chip hides
        /// (Decision 3: one chip for two).
        /// </summary>
        public static PinpointerReading? ChipReading(IReadOnlyList<PinpointerReading?> heldPinpointers)
        {
            PinpointerReading? fallback = null;
            for (int i = 0; heldPinpointers != null && i < heldPinpointers.Count; i++)
            {
                PinpointerReading? reading = heldPinpointers[i];
                if (reading == null)
                    continue;

                PinpointerBand band = reading.Value.Band;
                if (band != PinpointerBand.Unknown && band != PinpointerBand.Off)
                    return reading;

                if (fallback == null || band == PinpointerBand.Unknown)
                    fallback = reading;
            }

            return fallback;
        }

        private static float Normalize(float degrees)
        {
            float result = degrees % 360f;
            if (result < 0f)
                result += 360f;
            return result;
        }
    }

    /// <summary>What one pinpointer currently shows its holder.</summary>
    public readonly struct PinpointerReading
    {
        public static readonly PinpointerReading Unknown = new(PinpointerBand.Unknown, 0f);
        public static readonly PinpointerReading Off = new(PinpointerBand.Off, 0f);

        public readonly PinpointerBand Band;
        /// <summary>World yaw toward the disk, degrees; meaningless for Unknown and Reached.</summary>
        public readonly float WorldYaw;

        public PinpointerReading(PinpointerBand band, float worldYaw)
        {
            Band = band;
            WorldYaw = worldYaw;
        }
    }
}
