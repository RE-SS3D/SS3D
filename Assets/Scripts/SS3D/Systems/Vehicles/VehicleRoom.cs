using SS3D.Core;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Systems.Vehicles
{
    /// <summary>
    /// What a vehicle's circle doesn't cover: where its rider stands behind it, and its front corners. Counts those that stand
    /// in something fixed: walls, windows, shut doors, bolted furniture. Bodies, items and loose furniture don't count, for the
    /// owner and the server see those in different places and would disagree about the step.
    /// </summary>
    public sealed class VehicleRoom : IVehicleRoom
    {
        private const float CornerRadius = 0.03f;
        private const float CornerBottom = 0.2f;
        private const float CornerTop = 0.8f;

        /// <summary>Over the footplates' height, so a sill or a cable under them doesn't count.</summary>
        private const float RiderBottom = 0.35f;
        private const float RiderTop = 1.6f;

        /// <summary>How much the circle gives, metres: touching a wall is no reason to look for another way.</summary>
        private const float Slack = 0.02f;

        private readonly RiddenVehicle _vehicle;
        private readonly Collider[] _hits = new Collider[16];
        private int _mask = -1;

        public VehicleRoom(RiddenVehicle vehicle)
        {
            _vehicle = vehicle;
        }

        public int Blocked(Vector3 position, float yaw)
        {
            VehicleProfile profile = _vehicle.Profile;
            Vector2 corner = profile.Corners;
            return Count(position, yaw, _vehicle.RiderOffset, RiderBottom, RiderTop, profile.RiderRadius)
                + Count(position, yaw, new Vector3(-corner.x, 0f, corner.y), CornerBottom, CornerTop, CornerRadius)
                + Count(position, yaw, new Vector3(corner.x, 0f, corner.y), CornerBottom, CornerTop, CornerRadius);
        }

        public bool Clear(Vector3 position, float yaw) =>
            Count(position, yaw, Vector3.zero, CornerBottom, RiderTop, _vehicle.Profile.Radius - Slack) == 0 && Blocked(position, yaw) == 0;

        /// <summary>Whether <paramref name="hit"/> stands where it is: not part of the vehicle, not a belt it drives up onto, and not furniture
        /// someone can move.</summary>
        internal static bool IsFixed(Collider hit, Transform vehicle)
        {
            if (hit == null || hit.transform.IsChildOf(vehicle) || DeckSteps.IsStep(hit))
            {
                return false;
            }

            Draggable loose = hit.GetComponentInParent<Draggable>();
            return loose == null || loose.IsLocked;
        }

        internal static int FixedMask() => StationBounds.WithoutCeiling(LayerMask.GetMask("Default", "Walls"));

        private int Count(Vector3 position, float yaw, Vector3 spot, float bottom, float top, float radius)
        {
            if (_mask == -1)
            {
                _mask = FixedMask();
            }

            Vector3 at = position + (Quaternion.Euler(0f, yaw, 0f) * spot);
            int count = Physics.OverlapCapsuleNonAlloc(at + (Vector3.up * (bottom + radius)), at + (Vector3.up * (top - radius)), radius, _hits, _mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (IsFixed(_hits[i], _vehicle.transform))
                {
                    return 1;
                }
            }

            return 0;
        }
    }
}
