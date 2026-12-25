using System;
using SS3D.Interactions;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The spot an interaction was aimed at, kept against the deck it is on: one that lands at its clip's contact frame lands
    /// on that spot, wherever the shuttle has flown since.
    /// </summary>
    public readonly struct GridHit
    {
        private readonly GridPoint _point;
        private readonly Vector3 _normal;

        private GridHit(GridPoint point, Vector3 normal)
        {
            _point = point;
            _normal = normal;
        }

        public static GridHit Of(InteractionEvent interactionEvent)
        {
            GridPoint point = interactionEvent.HasPoint ? GridPoint.At(interactionEvent.Point) : default;
            return new GridHit(point, ShuttleGrid.TryGet(point.Grid, out ShuttleGrid grid)
                ? grid.Shown.DirectionToLocal(interactionEvent.Normal)
                : interactionEvent.Normal);
        }

        /// <summary>A check that first moves the event's hit along, and fails when its shuttle is gone.</summary>
        public Func<bool> Following(InteractionEvent interactionEvent, Func<bool> stillValid)
        {
            GridHit hit = this;
            return () => hit.TryFollow(interactionEvent) && stillValid();
        }

        /// <summary>Moves the event's hit to where the spot is now. False when its shuttle is gone; off a shuttle nothing changes.</summary>
        private bool TryFollow(InteractionEvent interactionEvent)
        {
            if (_point.Grid == ShuttleGrid.NoGrid)
            {
                return true;
            }

            if (!ShuttleGrid.TryGet(_point.Grid, out ShuttleGrid grid))
            {
                return false;
            }

            interactionEvent.SetResolvedHit(_point.World, grid.Shown.DirectionToWorld(_normal));
            return true;
        }
    }
}
