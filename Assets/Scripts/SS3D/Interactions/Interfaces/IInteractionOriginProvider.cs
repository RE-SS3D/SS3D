using UnityEngine;

namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// Represents the origin position of an interaction
    /// </summary>
    public interface IInteractionOriginProvider
    {
        /// <summary>Where the source acts from: swings and aim rays start here.</summary>
        Vector3 InteractionOrigin { get; }

        /// <summary>
        /// Where the source reaches from: <see cref="Extensions.InteractionExtensions.RangeCheck(InteractionEvent, float)"/>
        /// and the hand's reach to a container measure from here. A hand reaches from its shoulder, which stays with the body
        /// while the hand swings; a source with nothing to tell the two apart returns <see cref="InteractionOrigin"/>.
        /// </summary>
        Vector3 ReachOrigin { get; }
    }
}
