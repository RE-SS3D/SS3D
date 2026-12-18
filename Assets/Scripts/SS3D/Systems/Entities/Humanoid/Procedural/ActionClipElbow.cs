using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The elbow as ELBOW keys keep it (<see cref="ActionClipKey.Point"/>): the side of the shoulder to wrist line it bends to,
    /// as a direction off the arm's reach that swings along with the line. Moving the wrist leaves it as it is, and a straight
    /// arm still has one, so the upper arm's roll, and the hand's with it, never flips. Between keys it turns about the line.
    /// </summary>
    public static class ActionClipElbow
    {
        /// <summary>How far off the middle of the line to the wrist the elbow's aim point sits, at rest size (metres).</summary>
        private const float AimOut = 0.2f;
        /// <summary>A point nearer the line than this says no side (metres).</summary>
        private const float NoSide = 0.01f;

        /// <summary>
        /// The side an elbow at <paramref name="point"/> bends to; false, and the side an elbow has when nothing says, for a
        /// point within <paramref name="noSide"/> of the line from <paramref name="pivot"/> to <paramref name="wrist"/>.
        /// </summary>
        public static bool TrySide(Vector3 point, Vector3 wrist, Vector3 pivot, Vector3 reach, out Vector3 side, float noSide = NoSide)
        {
            side = Rest(reach);
            Vector3 line = (wrist - pivot).normalized;
            Vector3 off = Vector3.ProjectOnPlane(point - pivot, line);
            if (line.sqrMagnitude < 0.5f || off.sqrMagnitude < noSide * noSide)
            {
                return false;
            }

            side = Quaternion.Inverse(Quaternion.FromToRotation(reach, line)) * off.normalized;
            return true;
        }

        /// <summary>The way the elbow bends to <paramref name="side"/> with the wrist out along <paramref name="line"/>.</summary>
        public static Vector3 Bend(Vector3 side, Vector3 line, Vector3 reach) => Quaternion.FromToRotation(reach, line.normalized) * side;

        /// <summary>A point the elbow bends toward for <paramref name="side"/>, well off the line, straight arm or bent.</summary>
        public static Vector3 Aim(Vector3 side, Vector3 wrist, Vector3 pivot, Vector3 reach)
        {
            return Vector3.Lerp(pivot, wrist, 0.5f) + (Bend(side, wrist - pivot, reach) * AimOut);
        }

        /// <summary><paramref name="side"/> as degrees about the reach, the turn nearest <paramref name="from"/> (the short way round).</summary>
        public static float Angle(float from, Vector3 side, Vector3 reach)
        {
            return from + Mathf.DeltaAngle(from, Vector3.SignedAngle(Rest(reach), Vector3.ProjectOnPlane(side, reach), reach));
        }

        /// <summary>The side at <paramref name="angle"/> degrees about the reach.</summary>
        public static Vector3 SideAt(float angle, Vector3 reach) => Quaternion.AngleAxis(angle, reach) * Rest(reach);

        /// <summary>Down, or out to the side for a reach straight up or down.</summary>
        private static Vector3 Rest(Vector3 reach)
        {
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, reach);
            return (down.sqrMagnitude > 1e-4f ? down : Vector3.ProjectOnPlane(Vector3.right, reach)).normalized;
        }
    }
}
