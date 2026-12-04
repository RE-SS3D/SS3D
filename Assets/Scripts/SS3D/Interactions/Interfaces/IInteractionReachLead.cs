using UnityEngine;

namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A range-limited source whose reach origin the server may move forward for a moving client: how far ahead of the body
    /// the server draws its owner was when it asked (Documents/architecture/2026-12_body-network-state.md Phase 4, P4.8).
    /// <see cref="RangeLimit.InReach"/> tries the origin, then the origin plus this.
    /// </summary>
    public interface IInteractionReachLead
    {
        /// <summary>The lead on the floor now; zero off the server and for a body standing still.</summary>
        Vector3 ReachLead { get; }
    }
}
