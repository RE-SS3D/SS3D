using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// The push broom's numbers and tile arithmetic (cleaning.md §3, /tg/'s <c>/obj/item/pushbroom</c>), apart from
    /// <see cref="PushBroom"/> so they can be tested alone.
    /// </summary>
    public static class PushBroomRules
    {
        /// <summary>/tg/ <c>BROOM_PUSH_LIMIT</c>: the most things one sweep moves.</summary>
        public const int Limit = 20;

        /// <summary>How far (m) ahead of the feet the held broom pushes things to, standing nearly still.</summary>
        public const float Head = 0.9f;

        /// <summary>Half the width (m) it sweeps: a tile's.</summary>
        public const float HalfWidth = 0.5f;

        /// <summary>How far (m) behind the feet it still catches what lies there.</summary>
        public const float Behind = 0.3f;

        /// <summary>Walking slower than this (m/s) along the facing, or backwards, pushes nothing.</summary>
        public const float LeastSpeed = 0.3f;

        /// <summary>Seconds of the body's own way added to <see cref="Head"/>, so things stay in front at a run, and on a lagging screen.</summary>
        private const float LeadSeconds = 0.12f;

        /// <summary>How hard a thing short of the head is hurried on: m/s for each metre short, up to the most.</summary>
        private const float Hurry = 6f;
        private const float MostHurry = 2.5f;

        /// <summary>How far ahead (m) a body walking at <paramref name="bodySpeed"/> keeps what it pushes.</summary>
        public static float Reach(float bodySpeed) => Head + (LeadSeconds * bodySpeed);

        /// <summary>
        /// The speed (m/s) a thing <paramref name="along"/> metres ahead is pushed at: never slower than the body, so it can't
        /// fall behind, and none once it is at <see cref="Reach"/>. /tg/ moves things off a tile before the body steps on it.
        /// </summary>
        public static float PushSpeed(float along, float bodySpeed)
        {
            float gap = Reach(bodySpeed) - along;
            return bodySpeed < LeastSpeed || gap <= 0f ? 0f : bodySpeed + Mathf.Min(gap * Hurry, MostHurry);
        }

        public static Vector2Int TileOf(Vector3 position) => new(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));

        /// <summary>
        /// The neighbouring tile <paramref name="facing"/> points at, one of the eight, as a step. Zero for a facing with
        /// nothing flat in it.
        /// </summary>
        public static Vector2Int Step(Vector3 facing)
        {
            Vector2 flat = new(facing.x, facing.z);
            if (flat.sqrMagnitude < 0.0001f)
            {
                return Vector2Int.zero;
            }

            flat.Normalize();
            return new Vector2Int(Mathf.RoundToInt(flat.x), Mathf.RoundToInt(flat.y));
        }
    }
}
