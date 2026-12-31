using UnityEngine;

namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// On a body that something pushes about without that counting as the body moving: a step under way, by it or on it, goes on
    /// (<see cref="GroundedPoint"/>).
    /// </summary>
    public interface IPushedAbout
    {
        /// <summary>All the ways it was pushed so far, added up, in the directions of the ground it stands on (<see cref="IStandsOnGround"/>).</summary>
        Vector3 Pushed { get; }
    }
}
