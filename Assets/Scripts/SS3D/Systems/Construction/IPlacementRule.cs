using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// A rule of its own for where something may be built, and what happens as it is. A component of the built thing's prefab
    /// has it, and is asked there before anything stands.
    /// </summary>
    internal interface IPlacementRule
    {
        /// <summary>Why it can't go on <paramref name="floor"/>, an action message key; null when it can.</summary>
        string RefusalOn(PlacedTileObject floor, Transform builder);

        /// <summary>Server: one was just built on <paramref name="floor"/>.</summary>
        void ServerBuiltOn(PlacedTileObject floor, Transform builder)
        {
        }
    }
}
