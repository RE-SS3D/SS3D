using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>
    /// How a body gets into a locker once it is taken in, in the locker's space: a walk in through the mouth, turning to face out
    /// on the way, while the door waits (<see cref="LockerStow"/>). The feet follow by themselves. Pure, so EditMode can test it.
    /// </summary>
    public readonly struct LockerWayIn
    {
        private const float MetresPerSecond = 2.2f;
        private const float DegreesPerSecond = 360f;
        private const float Shortest = 0.35f;
        private const float Longest = 1f;

        /// <summary>Someone further from the locker than this may have who puts them in before them, and goes round, metres.</summary>
        private const float GoesRoundFrom = 1.25f;

        /// <summary>How far to the side that pulls the path; about 0.55 m of it is left where they pass.</summary>
        private const float RoundBy = 1.3f;

        /// <summary>The part of the way they turn on: before the sides of the locker are close, as a backpack is wider than it is.</summary>
        private const float TurnsFrom = 0.1f;
        private const float TurnsUntil = 0.75f;

        /// <summary>Pulls the path straight in, and someone already in it a step out of it to turn round.</summary>
        private static readonly Vector3 Mouth = new(0f, 0f, 0.57f);

        /// <summary>Someone in it who faces out within this many degrees, and stands this near its middle, only shuffles back.</summary>
        private const float FacesOut = 60f;
        private const float Middle = 0.12f;

        private readonly Vector3 _from;
        private readonly Vector3 _by;
        private readonly Vector3 _through;
        private readonly float _yaw;

        /// <param name="from">Where the body is, in the locker's space.</param>
        /// <param name="yaw">Which way it faces there, degrees; 0 is out through the door.</param>
        public LockerWayIn(Vector3 from, float yaw)
        {
            _from = from;
            float turn = Mathf.DeltaAngle(0f, yaw);
            bool shuffles = LockerHideRules.IsInTile(from) && Mathf.Abs(from.x) <= Middle && Mathf.Abs(turn) <= FacesOut;
            _by = shuffles ? Vector3.Lerp(from, LockerHideRules.Stand, 1f / 3f) : By(from);
            _through = shuffles ? Vector3.Lerp(from, LockerHideRules.Stand, 2f / 3f) : Mouth;
            // Facing the back, it turns with its back to the hinge's other side: a backpack would go through the open door.
            _yaw = turn < -135f ? turn + 360f : turn;
            Seconds = 0f;
            float length = 0f;
            const int Pieces = 8;
            for (int i = 0; i < Pieces; i++)
            {
                length += Vector3.Distance(Along(i / (float)Pieces), Along((i + 1) / (float)Pieces));
            }

            Seconds = Mathf.Clamp(Mathf.Max(length / MetresPerSecond, Mathf.Abs(_yaw) / DegreesPerSecond), Shortest, Longest);
        }

        /// <summary>What it takes them.</summary>
        public float Seconds { get; }

        /// <summary>Where they are after <paramref name="share"/> (0 to 1) of the time.</summary>
        public Vector3 At(float share) => Along(Mathf.SmoothStep(0f, 1f, share));

        /// <summary>Which way they face then, degrees; 0 is out through the door.</summary>
        public float YawAt(float share) => Mathf.SmoothStep(_yaw, 0f, Mathf.InverseLerp(TurnsFrom, TurnsUntil, Mathf.SmoothStep(0f, 1f, share)));

        private static Vector3 By(Vector3 from)
        {
            if (LockerHideRules.IsInTile(from))
            {
                return Mouth;
            }

            if (LockerHideRules.IsInFront(from) && from.z < GoesRoundFrom)
            {
                return Vector3.Lerp(from, Mouth, 0.5f);
            }

            // The door hangs open on the right.
            float side = from.x > 0.3f ? 1f : -1f;
            return new Vector3(side * Mathf.Max(RoundBy, Mathf.Abs(from.x)), 0f, Mathf.Max(1.2f, (from.z + Mouth.z) * 0.5f));
        }

        private Vector3 Along(float t)
        {
            float left = 1f - t;
            return (left * left * left * _from) + (3f * left * left * t * _by) + (3f * left * t * t * _through) + (t * t * t * LockerHideRules.Stand);
        }
    }
}
