using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Pure rules for placing what a body drags (<see cref="DragPlaceInteraction"/>, after /tg/'s <c>Move_Pulled</c>): a click on
    /// a floor tile next to the dragger puts the dragged body or object on the middle of that tile, going round the dragger
    /// when it is on the other side, and the drag goes on. The deck's tiles are a metre wide and centred on whole numbers
    /// (<c>TileHelper.GetClosestPosition</c>). EditMode <c>DragPlaceRulesTests</c>.
    /// </summary>
    public static class DragPlaceRules
    {
        /// <summary>A click this far above or below the dragger's feet still lands on the floor it stands on, m.</summary>
        public const float FloorTolerance = 0.35f;

        /// <summary>
        /// The rope after a placing reaches the placed tile's middle, up to this: the middle of a tile diagonally next to the
        /// dragger's, from anywhere in its own (1.5 m × √2), so a placing is never pulled straight back.
        /// </summary>
        public const float MaxPlacedRope = 2.2f;

        /// <summary>The fastest a placing slides what it moves, m/s ...</summary>
        public const float Speed = 3f;

        /// <summary>... slowing into the tile's middle at this many metres a second per metre left ...</summary>
        public const float Ease = 10f;

        /// <summary>... but never slower than this, so it gets there.</summary>
        public const float MinSpeed = 0.5f;

        /// <summary>
        /// A placing that hasn't arrived this long after its way's length at <see cref="Speed"/> (something soft in the way, a
        /// corpse's friction) stops where it is (<see cref="TimeLimit"/>).
        /// </summary>
        public const float SlackSeconds = 0.75f;

        /// <summary>Within this of the destination, planar, a placing has arrived, m.</summary>
        public const float ArriveDistance = 0.01f;

        /// <summary>
        /// A body or object this close to the tile's middle, planar, has nowhere to go (m): a click on its own tile does
        /// nothing. A ragdoll is pulled no closer than this either (<see cref="DragRules.TryGetRagdollPullVelocity"/>).
        /// </summary>
        public const float NothingToDoDistance = 0.05f;

        /// <summary>
        /// After a dragged item is placed its rope keeps its length, so the item stays put, until the dragger walks off faster
        /// than this, m/s; then it reels in to a hand's length again (<see cref="DragRules.ItemRestDistance"/>).
        /// </summary>
        public const float WalkOffSpeed = 0.3f;

        /// <summary>Going round the dragger, what is placed keeps at least this far from them, planar, m, or as far as it already is.</summary>
        public const float DraggerClearance = 0.6f;

        /// <summary>A tile this close to a placing's line, either side, must be free for it to pass, m.</summary>
        public const float RouteHalfWidth = 0.25f;

        /// <summary>Going round the dragger, a placing turns for the next corner of its way this close to it, planar, m.</summary>
        public const float PassDistance = 0.3f;

        /// <summary>Metres between the points a placing's line is checked at, for free tiles.</summary>
        private const float RouteSampleSpacing = 0.1f;

        /// <summary>Tiles this far from the dragger's, either way, have their answer from the free-tile check kept for one route.</summary>
        private const int KnownRadius = 3;

        private const int KnownWidth = KnownRadius * 2 + 1;

        /// <summary>The start, the destination and the eight tiles round the dragger.</summary>
        private const int MaxNodes = 10;

        /// <summary>The tile <paramref name="position"/> stands on.</summary>
        public static Vector2Int TileOf(Vector3 position) => new(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));

        /// <summary>The middle of <paramref name="tile"/>, at <paramref name="height"/>.</summary>
        public static Vector3 TileMiddle(Vector2Int tile, float height) => new(tile.x, height, tile.y);

        /// <summary>Whether a click at <paramref name="clickHeight"/> lands on the floor a dragger with its feet at <paramref name="feetHeight"/> stands on.</summary>
        public static bool IsOnFloor(float clickHeight, float feetHeight) => Mathf.Abs(clickHeight - feetHeight) <= FloorTolerance;

        /// <summary>/tg/: the clicked tile is the dragger's own or one of the eight around it.</summary>
        public static bool IsWithinReach(Vector2Int draggerTile, Vector2Int clickedTile) =>
            Mathf.Abs(clickedTile.x - draggerTile.x) <= 1 && Mathf.Abs(clickedTile.y - draggerTile.y) <= 1;

        /// <summary>
        /// Whether a placing of something at <paramref name="target"/> to <paramref name="destination"/> goes ahead: something
        /// <paramref name="dense"/> (a body, furniture) is never put on the dragger's own tile, as /tg/ refuses it, though an item
        /// may lie at their feet; and something already in the tile's middle has nowhere to go.
        /// </summary>
        public static bool MayPlace(Vector2Int destinationTile, Vector2Int draggerTile, bool dense, Vector3 target, Vector3 destination)
        {
            if (dense && destinationTile == draggerTile)
            {
                return false;
            }

            return !HasArrived(target, destination, NothingToDoDistance);
        }

        /// <summary>
        /// The way a placing takes from <paramref name="from"/> (where the dragged thing is) to <paramref name="destination"/>
        /// (the clicked tile's middle), into <paramref name="route"/>: its corners, then the destination, at the destination's
        /// height. Straight when it can be; when the straight way passes closer to the dragger than
        /// <see cref="DraggerClearance"/>, round them through the middles of the tiles around them, the shorter way that is free.
        /// It never passes within <see cref="RouteHalfWidth"/> of a tile <paramref name="isOpen"/> calls taken (a wall, a closed
        /// door, furniture), apart from the dragger's own and the one it starts on. False when the destination is taken or no
        /// way is free.
        /// </summary>
        public static bool TryRoute(Vector3 from, Vector3 dragger, Vector3 destination, Func<Vector2Int, bool> isOpen, List<Vector3> route)
        {
            route.Clear();
            Span<sbyte> known = stackalloc sbyte[KnownWidth * KnownWidth];
            known.Clear();
            RouteArea area = new(from, dragger, isOpen);
            Vector2Int end = TileOf(destination);
            if (end != area.StartTile && !area.IsOpen(end, known))
            {
                return false;
            }

            Span<Vector3> nodes = stackalloc Vector3[MaxNodes];
            int count = 0;
            nodes[count++] = new Vector3(from.x, destination.y, from.z);
            nodes[count++] = destination;
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    Vector2Int tile = area.DraggerTile + new Vector2Int(x, z);
                    if ((x != 0 || z != 0) && tile != end && area.IsOpen(tile, known))
                    {
                        nodes[count++] = TileMiddle(tile, destination.y);
                    }
                }
            }

            // Shortest way over those points (Dijkstra), each leg checked only when it would be the best yet.
            Span<float> best = stackalloc float[MaxNodes];
            Span<int> previous = stackalloc int[MaxNodes];
            Span<bool> done = stackalloc bool[MaxNodes];
            for (int i = 0; i < count; i++)
            {
                best[i] = float.PositiveInfinity;
                previous[i] = -1;
                done[i] = false;
            }

            best[0] = 0f;
            while (true)
            {
                int current = -1;
                for (int i = 0; i < count; i++)
                {
                    if (!done[i] && !float.IsPositiveInfinity(best[i]) && (current < 0 || best[i] < best[current]))
                    {
                        current = i;
                    }
                }

                if (current < 0 || current == 1)
                {
                    break;
                }

                done[current] = true;
                for (int next = 0; next < count; next++)
                {
                    float length = best[current] + PlanarDistance(nodes[current], nodes[next]);
                    if (!done[next] && length < best[next] && area.CanPass(nodes[current], nodes[next], known))
                    {
                        best[next] = length;
                        previous[next] = current;
                    }
                }
            }

            if (float.IsPositiveInfinity(best[1]))
            {
                return false;
            }

            Span<int> path = stackalloc int[MaxNodes];
            int hops = 0;
            for (int at = 1; at != 0; at = previous[at])
            {
                path[hops++] = at;
            }

            for (int i = hops - 1; i >= 0; i--)
            {
                route.Add(nodes[path[i]]);
            }

            return true;
        }

        /// <summary>How far a placing goes from <paramref name="from"/> along <paramref name="route"/>, planar.</summary>
        public static float RouteLength(Vector3 from, IReadOnlyList<Vector3> route)
        {
            float length = 0f;
            Vector3 at = from;
            foreach (Vector3 corner in route)
            {
                length += PlanarDistance(at, corner);
                at = corner;
            }

            return length;
        }

        /// <summary>How long a placing of that <paramref name="length"/> may take before it stops where it is (<see cref="SlackSeconds"/>).</summary>
        public static float TimeLimit(float length) => SlackSeconds + length / Speed;

        /// <summary>
        /// One step of a placing: planar, toward <paramref name="destination"/>, at most <see cref="Speed"/>, never past it, and
        /// when it <paramref name="eases"/> (the last leg) slowing into it (<see cref="Ease"/>, <see cref="MinSpeed"/>).
        /// </summary>
        public static Vector3 Step(Vector3 position, Vector3 destination, float seconds, bool eases = true)
        {
            Vector3 left = destination - position;
            left.y = 0f;
            float speed = eases ? Mathf.Clamp(left.magnitude * Ease, MinSpeed, Speed) : Speed;
            return Vector3.ClampMagnitude(left, speed * Mathf.Max(0f, seconds));
        }

        /// <summary>Whether <paramref name="position"/> lies within <paramref name="distance"/> of <paramref name="destination"/>, planar.</summary>
        public static bool HasArrived(Vector3 position, Vector3 destination, float distance = ArriveDistance)
        {
            Vector3 left = destination - position;
            left.y = 0f;
            return left.sqrMagnitude <= distance * distance;
        }

        /// <summary>
        /// The rope's length after a placing to <paramref name="destination"/>: long enough to leave it there, up to
        /// <see cref="MaxPlacedRope"/>, and never shorter than it was, so a placing nearer the dragger leaves the rope slack.
        /// </summary>
        public static float RopeAfter(float rope, Vector3 dragger, Vector3 destination)
        {
            Vector3 apart = destination - dragger;
            apart.y = 0f;
            return Mathf.Max(rope, Mathf.Min(apart.magnitude, MaxPlacedRope));
        }

        private static float PlanarDistance(Vector3 a, Vector3 b) => new Vector2(b.x - a.x, b.z - a.z).magnitude;

        private static float PlanarDistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector2 start = new(a.x, a.z);
            Vector2 along = new Vector2(b.x, b.z) - start;
            Vector2 p = new(point.x, point.z);
            float lengthSquared = along.sqrMagnitude;
            float t = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(p - start, along) / lengthSquared) : 0f;
            return Vector2.Distance(p, start + along * t);
        }

        /// <summary>The dragger, where the placing starts, and the free-tile check, for the legs of one route.</summary>
        private readonly struct RouteArea
        {
            private readonly Vector3 _from;
            private readonly Vector3 _dragger;
            private readonly Func<Vector2Int, bool> _isOpen;

            public RouteArea(Vector3 from, Vector3 dragger, Func<Vector2Int, bool> isOpen)
            {
                _from = from;
                _dragger = dragger;
                _isOpen = isOpen;
                DraggerTile = TileOf(dragger);
                StartTile = TileOf(from);
            }

            public Vector2Int DraggerTile { get; }

            public Vector2Int StartTile { get; }

            /// <summary>
            /// Whether a leg from <paramref name="a"/> to <paramref name="b"/> keeps clear of the dragger (as far as
            /// <see cref="DraggerClearance"/>, or as either end already is) and of taken tiles.
            /// </summary>
            public bool CanPass(Vector3 a, Vector3 b, Span<sbyte> known)
            {
                float keep = Mathf.Min(DraggerClearance, Mathf.Min(PlanarDistance(a, _dragger), PlanarDistance(b, _dragger)));
                if (PlanarDistanceToSegment(_dragger, a, b) < keep - 0.001f)
                {
                    return false;
                }

                int samples = Mathf.Max(1, Mathf.CeilToInt(PlanarDistance(a, b) / RouteSampleSpacing));
                for (int i = 0; i <= samples; i++)
                {
                    Vector3 point = Vector3.Lerp(a, b, i / (float)samples);
                    if (PlanarDistance(point, _from) < RouteHalfWidth)
                    {
                        continue; // where it already is
                    }

                    for (int corner = 0; corner < 4; corner++)
                    {
                        Vector3 side = new((corner & 1) == 0 ? -RouteHalfWidth : RouteHalfWidth, 0f,
                            (corner & 2) == 0 ? -RouteHalfWidth : RouteHalfWidth);
                        Vector2Int tile = TileOf(point + side);
                        if (tile != DraggerTile && tile != StartTile && !IsOpen(tile, known))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            /// <summary>The free-tile check, asked once a tile near the dragger for one route.</summary>
            public bool IsOpen(Vector2Int tile, Span<sbyte> known)
            {
                int x = tile.x - DraggerTile.x + KnownRadius;
                int z = tile.y - DraggerTile.y + KnownRadius;
                if (x < 0 || z < 0 || x >= KnownWidth || z >= KnownWidth)
                {
                    return _isOpen(tile);
                }

                ref sbyte answer = ref known[z * KnownWidth + x];
                if (answer == 0)
                {
                    answer = _isOpen(tile) ? (sbyte)1 : (sbyte)-1;
                }

                return answer > 0;
            }
        }
    }
}
