using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// One thing riding the disposal network (design doc §5): an item, a rider, or only the air of a flush. Server-owned;
    /// not a MonoBehaviour, so many move independently without one object and Update each.
    /// </summary>
    public sealed class DisposalCapsule
    {
        private readonly List<Vector3> _waypoints;
        private readonly List<DisposalSegmentKey> _keys;

        public Item Item { get; }

        public GameObject Rider { get; }

        /// <summary>The flush's air, carried by one of its capsules; null for the others.</summary>
        public DisposalAir Air { get; }

        /// <summary>The terminal it is bound for; null when it is thrown out where its route ends (an open end, a break).</summary>
        public IDisposalElement Destination { get; private set; }

        public DisposalNetworkId NetworkId { get; }

        /// <summary>Ordered pipe segments from entry to the end of the route, world-space.</summary>
        public IReadOnlyList<Vector3> Waypoints => _waypoints;

        public IReadOnlyList<DisposalSegmentKey> SegmentPath => _keys;

        /// <summary>Index of the leg being travelled.</summary>
        public int CurrentSegmentIndex { get; private set; }

        /// <summary>Distance travelled along the current leg, in world units.</summary>
        public float DistanceIntoSegment { get; private set; }

        public bool HasArrived { get; private set; }

        public DisposalCapsule(
            Item item,
            GameObject rider,
            DisposalAir air,
            IDisposalElement destination,
            DisposalNetworkId networkId,
            IReadOnlyList<PlacedTileObject> segmentPath)
        {
            Item = item;
            Rider = rider;
            Air = air;
            Destination = destination;
            NetworkId = networkId;

            _waypoints = new List<Vector3>(segmentPath.Count);
            _keys = new List<DisposalSegmentKey>(segmentPath.Count);
            foreach (PlacedTileObject segment in segmentPath)
            {
                _waypoints.Add(segment.transform.position);
                _keys.Add(DisposalSegmentKey.From(segment));
            }
        }

        public Vector3 CurrentPosition
        {
            get
            {
                if (_waypoints.Count == 0)
                {
                    return Vector3.zero;
                }

                if (CurrentSegmentIndex >= _waypoints.Count - 1)
                {
                    return _waypoints[_waypoints.Count - 1];
                }

                Vector3 from = _waypoints[CurrentSegmentIndex];
                Vector3 to = _waypoints[CurrentSegmentIndex + 1];
                float segmentLength = Vector3.Distance(from, to);
                float t = segmentLength > 0f ? Mathf.Clamp01(DistanceIntoSegment / segmentLength) : 1f;
                return Vector3.Lerp(from, to, t);
            }
        }

        /// <summary>The way it is going along the floor at the end of its route.</summary>
        public Vector3 EndHeading
        {
            get
            {
                if (_waypoints.Count < 2)
                {
                    return Vector3.zero;
                }

                Vector3 heading = _waypoints[_waypoints.Count - 1] - _waypoints[_waypoints.Count - 2];
                heading.y = 0f;
                return heading.normalized;
            }
        }

        /// <summary>Advances by <paramref name="distance"/> world units. True once it has reached the end of its route.</summary>
        public bool Advance(float distance)
        {
            if (HasArrived || _waypoints.Count <= 1)
            {
                HasArrived = true;
                return true;
            }

            float remaining = distance;
            while (remaining > 0f && CurrentSegmentIndex < _waypoints.Count - 1)
            {
                float segmentLength = Vector3.Distance(_waypoints[CurrentSegmentIndex], _waypoints[CurrentSegmentIndex + 1]);
                float distanceLeftInSegment = segmentLength - DistanceIntoSegment;

                if (remaining < distanceLeftInSegment)
                {
                    DistanceIntoSegment += remaining;
                    remaining = 0f;
                }
                else
                {
                    remaining -= distanceLeftInSegment;
                    CurrentSegmentIndex++;
                    DistanceIntoSegment = 0f;
                }
            }

            if (CurrentSegmentIndex >= _waypoints.Count - 1)
            {
                HasArrived = true;
            }

            return HasArrived;
        }

        /// <summary>Where <paramref name="segment"/> lies on the route from here on, or -1 when it is behind or not on it.</summary>
        public int IndexAhead(DisposalSegmentKey segment)
        {
            for (int i = CurrentSegmentIndex; i < _keys.Count; i++)
            {
                if (_keys[i].Equals(segment))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The pipe was cut at <paramref name="index"/> ahead: the route now ends at the break.</summary>
        public void EndAt(int index)
        {
            if (index < 0 || index >= _keys.Count)
            {
                return;
            }

            _waypoints.RemoveRange(index + 1, _waypoints.Count - index - 1);
            _keys.RemoveRange(index + 1, _keys.Count - index - 1);
            Destination = null;
        }
    }
}
