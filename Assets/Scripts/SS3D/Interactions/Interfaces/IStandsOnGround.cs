using UnityEngine;

namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// On a body that may stand on something that moves (a shuttle), and on what moves, for all that hangs under it. A step under way compares places relative to it, so the
    /// ground carrying the body along isn't the body moving.
    /// </summary>
    public interface IStandsOnGround
    {
        /// <summary>What moves under the body, or null on the station and in open space.</summary>
        Transform Ground { get; }
    }
}
