using SS3D.Core;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// The drop key held (the owner, 2026-11-30): after <see cref="HoldSeconds"/> the body readies toward the mouse, and
    /// letting go drops the item that way, a short gentle toss no further than <see cref="MaxDistance"/>, lobbed up in an
    /// arc when the aim is above the hand. A shorter press drops beside the body.
    /// </summary>
    public static class DropRules
    {
        /// <summary>The key held this long aims the drop, seconds.</summary>
        public const float HoldSeconds = 0.25f;

        /// <summary>An aimed drop lands at the aim point, kept between these distances from the feet along the floor, metres.</summary>
        public const float MinDistance = 0.45f;
        public const float MaxDistance = 1.6f;

        /// <summary>An aimed drop level with or below the hand is in the air this long, seconds: a lob, not a throw.</summary>
        public const float FlightSeconds = 0.4f;

        /// <summary>Up to an aim above the hand, the arc tops out this far over it, and this far under the ceiling, metres.</summary>
        public const float ArcClearance = 0.35f;
        public const float CeilingClearance = 0.15f;

        /// <summary>The arm and body start reaching up for an aim this high over the feet, fully this much higher, metres.</summary>
        public const float LiftFrom = 0.9f;
        public const float LiftRange = 0.8f;

        /// <summary>The owner's word on where the hand is holds only this close to the feet, and this high above them, metres.</summary>
        public const float HandReach = 1.1f;
        public const float HandMinHeight = 0.2f;
        public const float HandMaxHeight = 2f;

        /// <summary>The aim point can't be higher or lower than this from the feet: a locker's top, a step. Walls are 2 m: <see cref="IsOnWall"/>.</summary>
        public const float MaxHeightOffset = 2.1f;

        private const float ReleaseClearance = 0.08f;
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>
        /// Where a drop aimed at <paramref name="aim"/> lands for a body at <paramref name="feet"/>: along that heading, between
        /// <see cref="MinDistance"/> and <see cref="MaxDistance"/>. An aim at the body's own feet drops
        /// <paramref name="facing"/>.
        /// </summary>
        public static Vector3 Target(Vector3 feet, Vector3 aim, Vector3 facing)
        {
            Vector3 planar = aim - feet;
            planar.y = 0f;
            float distance = planar.magnitude;
            facing.y = 0f;
            Vector3 heading = distance > 0.05f ? planar / distance
                : facing.sqrMagnitude > 1e-6f ? facing.normalized : Vector3.forward;
            Vector3 target = feet + (heading * Mathf.Clamp(distance, MinDistance, MaxDistance));
            target.y = Mathf.Clamp(aim.y, feet.y - MaxHeightOffset, feet.y + MaxHeightOffset);
            return target;
        }

        /// <summary>How far up an aim <paramref name="height"/> over the feet asks the body to reach, 0 to 1.</summary>
        public static float Lift(float height) => Mathf.Clamp01((height - LiftFrom) / LiftRange);

        /// <summary>
        /// The velocity that lands an item from <paramref name="origin"/> on <paramref name="target"/>. An aim above the hand
        /// (<paramref name="aimHeight"/>, in the world; the target may be lower, past a drop's reach) is lobbed up and over:
        /// the arc tops out <see cref="ArcClearance"/> above the higher of the two, under the ceiling, so it comes down onto
        /// the spot.
        /// </summary>
        public static Vector3 LaunchVelocity(Vector3 origin, Vector3 target, float aimHeight, Vector3 gravity)
        {
            float highest = Mathf.Max(target.y, aimHeight);
            if (highest <= origin.y || gravity.y >= 0f)
            {
                return ThrowRules.LaunchVelocity(origin, target, gravity, FlightSeconds);
            }

            float top = Mathf.Min(highest + ArcClearance, StationBounds.CeilingHeight - CeilingClearance);
            top = Mathf.Max(top, Mathf.Max(origin.y, target.y) + 0.05f);
            // Up to the top of the arc, then down from it onto the target.
            float flight = Mathf.Sqrt(2f * (top - origin.y) / -gravity.y) + Mathf.Sqrt(2f * (top - target.y) / -gravity.y);
            return ThrowRules.LaunchVelocity(origin, target, gravity, flight);
        }

        /// <summary>Whether <paramref name="point"/> is somewhere a hand of a body at <paramref name="feet"/> could be.</summary>
        public static bool IsWithinReach(Vector3 feet, Vector3 point)
        {
            float height = point.y - feet.y;
            Vector2 flat = new(point.x - feet.x, point.z - feet.z);
            return flat.magnitude <= HandReach && height >= HandMinHeight && height <= HandMaxHeight;
        }

        /// <summary>
        /// <paramref name="target"/> set down on the floor or the surface under it (a table, a locker's top), ignoring
        /// <paramref name="body"/>; at the feet's height where there is none. Looked for from just above the aimed height (or
        /// table height), so a shelf over a lower spot is not taken for it.
        /// </summary>
        public static Vector3 OnSurface(Vector3 feet, Vector3 target, Transform body)
        {
            Vector3 above = new(target.x, Mathf.Max(target.y, feet.y + 1f) + 0.25f, target.z);
            int count = Physics.RaycastNonAlloc(above, Vector3.down, Hits, above.y - feet.y + 1.2f, LayerMask.GetMask("Default"),
                QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            target.y = feet.y;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].transform != null && !Hits[i].transform.IsChildOf(body) && Hits[i].distance < nearest)
                {
                    nearest = Hits[i].distance;
                    target.y = Hits[i].point.y;
                }
            }

            return target;
        }

        /// <summary>
        /// Where a drop aimed at <paramref name="aim"/> lands. Aimed onto a wall (<see cref="IsOnWall"/>), that is at the wall's
        /// foot, on this side. <paramref name="aimed"/> is the aim itself, within reach, whose height bends the arc.
        /// </summary>
        public static Vector3 Landing(Vector3 feet, Vector3 aim, Transform body, out Vector3 aimed)
        {
            aimed = Target(feet, aim, body.forward);
            Vector3 target = OnSurface(feet, aimed, body);
            if (!IsOnWall(target, feet.y))
            {
                return target;
            }

            aimed = ClearOfWalls(feet, new Vector3(aimed.x, feet.y + 1f, aimed.z), body);
            return OnSurface(feet, aimed, body);
        }

        /// <summary>
        /// Whether <paramref name="point"/> lies on top of a wall, window, glass pane, firelock or door frame, where nothing is put down: they fill
        /// their tile, as /tg/'s closed turfs do. Asks the collider under the point, not its tile, since a wall's trim hangs
        /// over the floor beside it. The floor a body with its feet at <paramref name="feetHeight"/> stands on never counts.
        /// </summary>
        public static bool IsOnWall(Vector3 point, float feetHeight)
        {
            if (DragPlaceRules.IsOnFloor(point.y, feetHeight)
                || !Physics.Raycast(point + (Vector3.up * 0.1f), Vector3.down, out RaycastHit under, 0.3f, LayerMask.GetMask("Default"),
                    QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            PlacedTileObject placed = under.collider.GetComponentInParent<PlacedTileObject>();
            return placed != null && placed.tileObjectSO != null
                && (placed.tileObjectSO.layer is TileLayer.GlassPane or TileLayer.Firelock || BuildChecker.IsSolidTurf(placed.tileObjectSO));
        }

        /// <summary>
        /// <paramref name="release"/> pulled back toward the chest when something other than <paramref name="body"/> stands in
        /// between, so nothing is dropped through a wall.
        /// </summary>
        public static Vector3 ClearOfWalls(Vector3 feet, Vector3 release, Transform body)
        {
            Vector3 chest = new(feet.x, release.y, feet.z);
            Vector3 toRelease = release - chest;
            float distance = toRelease.magnitude;
            if (distance < 0.001f)
            {
                return release;
            }

            Vector3 direction = toRelease / distance;
            int count = Physics.SphereCastNonAlloc(chest, ReleaseClearance, direction, Hits, distance, LayerMask.GetMask("Default"),
                QueryTriggerInteraction.Ignore);
            float clear = distance;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].transform != null && !Hits[i].transform.IsChildOf(body) && Hits[i].distance < clear)
                {
                    clear = Mathf.Max(0f, Hits[i].distance - 0.01f);
                }
            }

            return chest + (direction * clear);
        }
    }
}
