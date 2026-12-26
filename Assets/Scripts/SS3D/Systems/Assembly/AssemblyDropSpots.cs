using System;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Server: where what a machine or frame lets go of lands when it is taken apart. It comes out on the side facing whoever
    /// did it, just clear of the footprint and side by side, each on the first spot with nothing on it yet, so nothing ends up
    /// inside or under the frame. What was already put down counts, so successive drops line up instead of piling into one.
    /// A side that is a wall, a hole or higher furniture is skipped for the next one round. A vendor stands goods nobody took
    /// in hand the same way, by their own size.
    /// </summary>
    public sealed class AssemblyDropSpots
    {
        private const float Clearance = 0.05f;
        private const float LoosePartHalfWidth = 0.1f;
        private const float ProbeHalfHeight = 0.15f;
        private const int Rows = 2;
        private const float LookFrom = 1f;
        private const float LookDown = 2.5f;
        private const float MaxRise = 0.3f;
        private const float PathHeight = 0.5f;

        // Nearest the middle first.
        private static readonly float[] PartColumns = { -0.5f, 0.5f, -1.5f, 1.5f };
        private static readonly float[] GoodsColumns = { 0f, -1f, 1f, -2f, 2f };

        [RoundScoped]
        private static readonly Collider[] Overlaps = new Collider[16];

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly Vector3[] Sides = new Vector3[4];

        private readonly Transform _source;
        private readonly Vector3 _center;
        private readonly Vector3 _extents;
        private readonly Vector3 _toward;
        private readonly float _gap;
        private readonly float _spacing;
        private readonly int _sideCount;
        private readonly float[] _columns;

        // Up to where a drop is let go of (AssemblyItemSpawner lifts it 0.15 m), so one still falling counts.
        private readonly Vector3 _probeHalfExtents;
        private readonly int _mask = LayerMask.GetMask("Default");

        // What a spot has to be clear of. Goods also keep clear of loose items and of whoever stands there; parts may land among them.
        private readonly int _occupiedMask;
        private readonly List<Vector3> _given = new();

        /// <param name="source">What is coming apart; its own colliders never block a spot.</param>
        /// <param name="actor">Where the one taking it apart stands; null puts things out in front of it.</param>
        /// <param name="minHalfExtent">Half the width that stays clear around its middle, for the frame left in its place.</param>
        public AssemblyDropSpots(Transform source, Vector3? actor, float minHalfExtent)
            : this(source, actor, minHalfExtent, LoosePartHalfWidth, PartColumns, Sides.Length, LayerMask.GetMask("Default"))
        {
        }

        private AssemblyDropSpots(Transform source, Vector3? actor, float minHalfExtent, float itemHalfWidth, float[] columns, int sideCount,
            int occupiedMask)
        {
            _source = source;
            _gap = itemHalfWidth + Clearance;
            _spacing = (2f * itemHalfWidth) + Clearance;
            _probeHalfExtents = new Vector3(itemHalfWidth, ProbeHalfHeight, itemHalfWidth);
            _columns = columns;
            _occupiedMask = occupiedMask;
            _sideCount = sideCount;
            Bounds bounds = FootprintBounds(source);
            _center = new Vector3(bounds.center.x, source.position.y, bounds.center.z);
            _extents = new Vector3(Mathf.Max(bounds.extents.x, minHalfExtent), 0f, Mathf.Max(bounds.extents.z, minHalfExtent));

            Vector3 toward = actor.HasValue ? actor.Value - _center : source.forward;
            toward.y = 0f;
            _toward = toward.sqrMagnitude > 0.0001f ? toward.normalized : Vector3.forward;
        }

        /// <summary>
        /// Where goods stand that a machine hands out at its <paramref name="front"/>, right before its middle first. Never behind
        /// it, which may be another room.
        /// </summary>
        /// <param name="itemHalfWidth">Half the width of one of them, which is what each spot has to have clear.</param>
        public static AssemblyDropSpots ForGoods(Transform machine, Vector3 front, float itemHalfWidth) =>
            new(machine, front, 0f, itemHalfWidth, GoodsColumns, Sides.Length - 1,
                LayerMask.GetMask("Default", "Items", "Characters", "BodyParts"));

        /// <summary>The next free spot, on the surface it rests on; the nearest one on the actor's side when none is free.</summary>
        public Vector3 Next() => TryNext(out Vector3 spot) ? spot : _center;

        /// <summary>As <see cref="Next"/>, but false when nothing can be put down on any side.</summary>
        public bool TryNext(out Vector3 spot)
        {
            // Whatever was just put down has to be where the probes look for it.
            Physics.SyncTransforms();

            Vector3 left = new(-_toward.z, 0f, _toward.x);
            Sides[0] = _toward;
            Sides[1] = left;
            Sides[2] = -left;
            Sides[3] = -_toward;

            Vector3? fallback = null;
            for (int i = 0; i < _sideCount; i++)
            {
                Vector3 side = Sides[i];
                float reach = (Mathf.Abs(side.x) * _extents.x) + (Mathf.Abs(side.z) * _extents.z) + _gap;
                Vector3 across = new(-side.z, 0f, side.x);
                Vector3 front = _center + (side * (reach - _gap + 0.02f));
                for (int row = 0; row < Rows; row++)
                {
                    foreach (float column in _columns)
                    {
                        Vector3 edge = front + (across * (column * _spacing));
                        Vector3 beyond = edge + (side * (_gap - 0.02f + (row * _spacing)));
                        if (!IsReachable(front, edge) || !IsReachable(edge, beyond) || !TryGround(beyond, out Vector3 ground))
                        {
                            continue;
                        }

                        fallback ??= ground;
                        if (!WasGiven(ground) && IsFree(ground))
                        {
                            _given.Add(ground);
                            spot = ground;
                            return true;
                        }
                    }
                }
            }

            spot = fallback ?? _center;
            return fallback.HasValue;
        }

        private static Bounds FootprintBounds(Transform source)
        {
            Bounds bounds = new(source.position, Vector3.zero);
            foreach (Collider collider in source.GetComponentsInChildren<Collider>())
            {
                if (collider.enabled && !collider.isTrigger)
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            return bounds;
        }

        // The floor or surface under the spot: none over a hole, and none when it is higher furniture or a wall top.
        private bool TryGround(Vector3 spot, out Vector3 ground)
        {
            ground = spot;
            Vector3 above = new(spot.x, _center.y + LookFrom, spot.z);
            int count = Physics.RaycastNonAlloc(above, Vector3.down, Hits, LookDown, _mask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (!IsSource(Hits[i].collider) && Hits[i].distance < nearest)
                {
                    nearest = Hits[i].distance;
                    ground = Hits[i].point;
                }
            }

            return nearest < float.MaxValue && ground.y <= _center.y + MaxRise;
        }

        // Nothing solid between its edge and the spot, so nothing goes through a wall or into the next machine. Looked at from
        // both ends, since a ray that starts inside a wall flush with the edge doesn't see it.
        private bool IsReachable(Vector3 edge, Vector3 spot) => IsOpen(edge, spot) && IsOpen(spot, edge);

        private bool IsOpen(Vector3 edge, Vector3 spot)
        {
            Vector3 from = new(edge.x, _center.y + PathHeight, edge.z);
            Vector3 path = new(spot.x - edge.x, 0f, spot.z - edge.z);
            float distance = path.magnitude;
            if (distance < 0.001f)
            {
                return true;
            }

            int count = Physics.RaycastNonAlloc(from, path / distance, Hits, distance, _mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!IsSource(Hits[i].collider))
                {
                    return false;
                }
            }

            return true;
        }

        private bool WasGiven(Vector3 ground)
        {
            foreach (Vector3 given in _given)
            {
                if (new Vector2(given.x - ground.x, given.z - ground.z).sqrMagnitude < _spacing * _spacing * 0.5f)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsFree(Vector3 ground)
        {
            Vector3 probe = ground + (Vector3.up * (_probeHalfExtents.y + 0.005f));
            int count = Physics.OverlapBoxNonAlloc(probe, _probeHalfExtents, Overlaps, Quaternion.LookRotation(_toward), _occupiedMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!IsSource(Overlaps[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsSource(Collider collider) => _source != null && collider.transform.IsChildOf(_source);

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Overlaps, 0, Overlaps.Length);
            return 0;
        }
    }
}
