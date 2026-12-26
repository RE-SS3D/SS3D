using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Driving
{
    /// <summary>
    /// Which way a rider falls (cleaning.md §4a): off the side or the back, never over the vehicle in front of them, or they
    /// would land on it and get up standing there (owner, 2026-12-25).
    /// </summary>
    public static class VehicleFall
    {
        /// <summary>A push onto the vehicle goes this much backward for each metre sideways.</summary>
        private const float BackShare = 0.4f;

        /// <summary>Which way the vehicle lies from <paramref name="body"/>, riding it or getting on or off; false when it doesn't, or stands in its middle.</summary>
        public static bool TryGetAhead(GameObject body, out Vector3 ahead)
        {
            ahead = Vector3.zero;
            if (!SeatRegistry.TryGetSeatOf(body, out ISeat seat) || seat is not IVehicle vehicle)
            {
                return false;
            }

            ahead = seat.Facing * -vehicle.RiderOffset;
            ahead.y = 0f;
            if (ahead.sqrMagnitude < 0.01f)
            {
                return false;
            }

            ahead.Normalize();
            return true;
        }

        /// <summary><paramref name="push"/> turned off the vehicle that lies <paramref name="ahead"/>; one that already goes away from it stays. None goes backward.</summary>
        public static Vector3 Off(Vector3? push, Vector3 ahead)
        {
            Vector3 flat = push ?? Vector3.zero;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-6f)
            {
                return -ahead;
            }

            flat.Normalize();
            float along = Vector3.Dot(flat, ahead);
            if (along <= -BackShare)
            {
                return push.Value;
            }

            Vector3 side = flat - (ahead * along);
            side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.Cross(Vector3.up, ahead);
            return (side - (ahead * BackShare)).normalized;
        }
    }
}
