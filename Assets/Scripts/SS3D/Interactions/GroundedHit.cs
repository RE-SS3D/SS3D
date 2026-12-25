using System;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>
    /// The spot an interaction was aimed at, kept against the moving ground it is on: one that lands later (at its clip's
    /// contact frame, at the end of its delay) lands on that spot and faces the same way, wherever the ground went since.
    /// </summary>
    public readonly struct GroundedHit
    {
        private readonly Transform _ground;
        private readonly GroundedPoint _point;
        private readonly Vector3 _normal;

        /// <param name="ground">What the spot is on; null for ground that doesn't move.</param>
        public GroundedHit(InteractionEvent interactionEvent, Transform ground)
        {
            _ground = interactionEvent.HasPoint && ground != null ? ground : null;
            _point = new GroundedPoint(_ground, interactionEvent.Point);
            _normal = _ground != null ? Quaternion.Inverse(_ground.rotation) * interactionEvent.Normal : interactionEvent.Normal;
        }

        /// <summary>A check that first moves the event's hit along, and fails when its ground is gone.</summary>
        public Func<bool> Following(InteractionEvent interactionEvent, Func<bool> stillValid)
        {
            GroundedHit hit = this;
            return () => hit.TryFollow(interactionEvent) && stillValid();
        }

        /// <summary>Moves the event's hit to where the spot is now. False when its ground is gone; on still ground nothing changes.</summary>
        public bool TryFollow(InteractionEvent interactionEvent)
        {
            if (ReferenceEquals(_ground, null))
            {
                return true;
            }

            if (_ground == null)
            {
                return false;
            }

            interactionEvent.SetResolvedHit(_point.World, _ground.rotation * _normal);
            return true;
        }
    }
}
