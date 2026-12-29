using SS3D.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How far a swing reaches, by the rule the server lands it by (<c>MeleeHitInteraction</c>): the hand's own range, from the
    /// swinging arm's shoulder to the nearest point of what is struck. Measured any other way, a blow at the edge of reach lands and
    /// plays as a miss.
    /// </summary>
    public readonly struct SwingReach
    {
        private readonly Vector3 _shoulder;
        private readonly RangeLimit _range;

        public SwingReach(Vector3 shoulder, RangeLimit range)
        {
            _shoulder = shoulder;
            _range = range;
        }

        public static SwingReach Of(Hand hand) => new(hand.ReachOrigin, hand.GetInteractionRange());

        public bool Covers(Vector3 point) => _range.IsInRange(_shoulder, point);

        public bool Covers(Collider struck) => Covers(struck.NearestPoint(_shoulder));
    }
}
