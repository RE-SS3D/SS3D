#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Core
{
    /// <summary>
    /// The vertical band everything on the station lives in: the deck is world y = 0 and the walls stop at about 2.5 m.
    /// Every floor tile carries a ceiling collider on <see cref="CeilingLayerName"/> that only items and bodies collide
    /// with, and the server moves anything it finds outside the band back onto the floor.
    /// </summary>
    public static class StationBounds
    {
        public const string CeilingLayerName = "StationCeiling";

        /// <summary>World height of the deck, the same on every tile.</summary>
        public const float DeckHeight = 0f;

        /// <summary>Underside of the ceiling on Plenum.prefab, just under the wall tops so nothing can rest on a wall.</summary>
        public const float CeilingHeight = 2.5f;

        /// <summary>
        /// Top of the lowest wall collider in play: the dual-grid walls and windows are 2 m, their glass panels 1.995 m and
        /// the grille 1.975 m, all under both the ceiling and the 2.585 m classic-tall walls. Anything that must stay in its
        /// room has to peak under this, not under the ceiling. <c>DualGridWallColliderTests</c> keeps every wall at or above it.
        /// </summary>
        public const float LowWallTop = 1.97f;

        /// <summary>
        /// A root higher than this is above the ceiling. Something that hits the ceiling fast sinks a little way into it
        /// for a physics step before it is pushed back out, which is not an escape.
        /// </summary>
        public const float EscapedAbove = CeilingHeight + 0.5f;

        /// <summary>A root lower than this has fallen through the deck.</summary>
        public const float FloorLimit = -0.5f;

        private static int _ceilingMask = -1;

        /// <summary>Layer mask of the ceiling. Must not be read from a field initializer or static constructor.</summary>
        public static int CeilingMask
        {
            get
            {
                if (_ceilingMask < 0)
                {
                    _ceilingMask = LayerMask.GetMask(CeilingLayerName);
                }

                return _ceilingMask;
            }
        }

        /// <summary>
        /// <paramref name="mask"/> without the ceiling. Gameplay queries (picking, aim, reach, floor probes) must never
        /// see it: from the top-down camera it covers everything on the station.
        /// </summary>
        public static int WithoutCeiling(int mask) => mask & ~CeilingMask;

        public static bool IsCeiling(Collider collider) =>
            collider != null && ((1 << collider.gameObject.layer) & CeilingMask) != 0;

        /// <summary>
        /// <paramref name="point"/> brought down to <paramref name="clearance"/> metres under the lowest wall top, if above it: a
        /// debris piece that starts over the walls flies over them and lands on top of one, however little it climbs after.
        /// </summary>
        public static Vector3 BelowWallTops(Vector3 point, float clearance = 0.1f)
        {
            point.y = Mathf.Min(point.y, LowWallTop - clearance);
            return point;
        }

        /// <summary>
        /// <paramref name="velocity"/> with its upward part cut so that a ballistic flight from <paramref name="from"/> under
        /// <paramref name="gravity"/> peaks <paramref name="clearance"/> metres under the lowest wall top
        /// (<see cref="LowWallTop"/>). For what must stay in its room: the ceiling collider sits above the dual-grid walls,
        /// and a ray or a trace for a look ignores it, so anything thrown above the walls would come down in the next room.
        /// </summary>
        public static Vector3 UnderWallTops(Vector3 from, Vector3 velocity, Vector3 gravity, float clearance = 0.1f)
        {
            float pull = -gravity.y;
            if (velocity.y <= 0f || pull <= 1e-3f)
            {
                return velocity;
            }

            float room = LowWallTop - clearance - from.y;
            velocity.y = Mathf.Min(velocity.y, room > 0f ? Mathf.Sqrt(2f * pull * room) : 0f);
            return velocity;
        }
    }
}
