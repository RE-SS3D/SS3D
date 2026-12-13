using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Server: a placing under way (<see cref="DragPlaceInteraction"/>): the way the dragged body or object goes (round the
    /// dragger when it must, <see cref="DragPlaceRules.TryRoute"/>), how far along it it is, and for how long it has been
    /// going. While it is <see cref="Active"/> its owner (<see cref="RopeDrag"/>, <c>BodyDraggable</c>) moves the target toward
    /// <see cref="Waypoint"/> instead of trailing it on the rope.
    /// </summary>
    public sealed class DragPlacing
    {
        private readonly List<Vector3> _route = new();
        private int _next;
        private float _seconds;
        private float _limit;

        public bool Active { get; private set; }

        /// <summary>The tile's middle it ends on, at the target's own height.</summary>
        public Vector3 Destination => _route.Count > 0 ? _route[_route.Count - 1] : default;

        /// <summary>Where it heads now: the next corner of its way round the dragger, or the destination.</summary>
        public Vector3 Waypoint => _route.Count > 0 ? _route[_next] : default;

        private bool OnLastLeg => _next >= _route.Count - 1;

        /// <summary>Starts a placing from <paramref name="from"/> along <paramref name="route"/>, held at <paramref name="height"/>.</summary>
        public void Begin(Vector3 from, IReadOnlyList<Vector3> route, float height)
        {
            _route.Clear();
            foreach (Vector3 corner in route)
            {
                _route.Add(new Vector3(corner.x, height, corner.z));
            }

            _next = 0;
            _seconds = 0f;
            _limit = DragPlaceRules.TimeLimit(DragPlaceRules.RouteLength(from, _route));
            Active = _route.Count > 0;
        }

        public void Stop() => Active = false;

        /// <summary>This step's move from <paramref name="position"/>: at full speed round a corner, slowing into the destination.</summary>
        public Vector3 Step(Vector3 position, float seconds) => DragPlaceRules.Step(position, Waypoint, seconds, OnLastLeg);

        /// <summary>
        /// Advances the placing by <paramref name="seconds"/>: it turns for the next corner within
        /// <see cref="DragPlaceRules.PassDistance"/> of this one, and stops once <paramref name="position"/> is within
        /// <paramref name="arriveDistance"/> of the destination, or after <see cref="DragPlaceRules.TimeLimit"/>.
        /// </summary>
        public void Tick(Vector3 position, float seconds, float arriveDistance = DragPlaceRules.ArriveDistance)
        {
            if (!Active)
            {
                return;
            }

            _seconds += seconds;
            while (!OnLastLeg && DragPlaceRules.HasArrived(position, Waypoint, DragPlaceRules.PassDistance))
            {
                _next++;
            }

            if (_seconds >= _limit || (OnLastLeg && DragPlaceRules.HasArrived(position, Destination, arriveDistance)))
            {
                Active = false;
            }
        }
    }
}
