#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Throws debris away from a fresh blast instead of letting it drop where it broke. The server announces a blast
    /// (<see cref="Tile.TileSubSystem"/> blast-started RPC) before it resolves the damage, so a client knows the
    /// epicenter when the breaks arrive; <see cref="DebrisSpriteVfx.Burst"/> then asks <see cref="TryGetPush"/>.
    /// Client presentation only.
    /// </summary>
    public static class BlastDebrisPush
    {
        /// <summary>
        /// Breaks this long after the announcement, or after the blast's last break, still count as part of the blast. A
        /// big blast's breaks keep arriving for a second or two while the server takes its wreckage off the map a slice a
        /// frame (<see cref="StructuralDamageService.DefersBlastDemolition"/>), so each break holds the window open.
        /// </summary>
        public const float Window = 0.5f;

        /// <summary>No blast's window outlasts this from its announcement, however its breaks keep coming.</summary>
        public const float MaxSpan = 4f;

        /// <summary>Launch speed range, m/s: the epicenter's own tile gets the top, the blast's edge the bottom.</summary>
        public const float MinSpeed = 3.5f;
        public const float MaxSpeed = 9f;

        /// <summary>Cone half-angle for pushed debris, narrower than a free break so it reads as thrown.</summary>
        public const float Spread = 35f;

        /// <summary>Upward share of the launch direction, so fragments arc rather than skim the floor.</summary>
        public const float Lift = 0.55f;

        private const int Slots = 4;
        private static readonly Vector3[] Epicenters = new Vector3[Slots];
        private static readonly float[] Reaches = new float[Slots];
        private static readonly int[] Ids = new int[Slots];
        private static int LastId;
        private static readonly float[] Times = { float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity };
        private static readonly float[] LastBreaks = new float[Slots];
        private static int Next;

        /// <summary>Records a blast about to land. <paramref name="reach"/> is how far its force carries, in metres.</summary>
        public static void Begin(Vector3 epicenter, float reach) => Begin(epicenter, reach, Time.time);

        /// <summary><see cref="Begin(Vector3, float)"/> at <paramref name="now"/> (EditMode tests).</summary>
        internal static void Begin(Vector3 epicenter, float reach, float now)
        {
            Epicenters[Next] = epicenter;
            Reaches[Next] = Mathf.Max(1f, reach);
            Times[Next] = now;
            LastBreaks[Next] = now;
            Ids[Next] = ++LastId;
            Next = (Next + 1) % Slots;
        }

        /// <summary>
        /// The launch for debris at <paramref name="point"/> if a blast was announced within <see cref="Window"/> and
        /// reaches it: away from the nearest such epicenter, tilted up, faster closer in.
        /// </summary>
        public static bool TryGetPush(Vector3 point, out Vector3 direction, out float speed) =>
            TryGetPush(point, out direction, out speed, out _);

        /// <param name="blast">Which announced blast it is, so its debris can share one emitter.</param>
        public static bool TryGetPush(Vector3 point, out Vector3 direction, out float speed, out int blast) =>
            TryGetPush(point, Time.time, out direction, out speed, out blast);

        /// <summary><see cref="TryGetPush(Vector3, out Vector3, out float, out int)"/> at <paramref name="now"/> (EditMode tests).</summary>
        internal static bool TryGetPush(Vector3 point, float now, out Vector3 direction, out float speed, out int blast)
        {
            blast = 0;
            direction = default;
            speed = 0f;
            float best = float.PositiveInfinity;
            int bestSlot = -1;
            for (int i = 0; i < Slots; i++)
            {
                if (now - LastBreaks[i] > Window || now - Times[i] > MaxSpan)
                    continue;

                float distance = Horizontal(point - Epicenters[i]).magnitude;
                if (distance > Reaches[i] + 1f || distance >= best)
                    continue;

                best = distance;
                bestSlot = i;
                blast = Ids[i];
                Launch(Epicenters[i], Reaches[i], point, out direction, out speed);
            }

            if (bestSlot < 0)
                return false;

            LastBreaks[bestSlot] = Mathf.Max(LastBreaks[bestSlot], now);
            return true;
        }

        /// <summary>Pure launch rule (EditMode-tested): outward and up, straight up on the epicenter itself.</summary>
        public static void Launch(Vector3 epicenter, float reach, Vector3 point, out Vector3 direction, out float speed)
        {
            Vector3 outward = Horizontal(point - epicenter);
            float distance = outward.magnitude;
            direction = distance < 0.25f
                ? Vector3.up
                : (outward / distance + Vector3.up * Lift).normalized;
            float closeness = 1f - Mathf.Clamp01(distance / Mathf.Max(1f, reach));
            speed = Mathf.Lerp(MinSpeed, MaxSpeed, closeness);
        }

        /// <summary>Forgets every blast; for tests and session teardown.</summary>
        public static void Clear()
        {
            for (int i = 0; i < Slots; i++)
            {
                Times[i] = float.NegativeInfinity;
                LastBreaks[i] = float.NegativeInfinity;
            }
        }

        private static Vector3 Horizontal(Vector3 v) => new(v.x, 0f, v.z);
    }
}
