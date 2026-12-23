using System;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.DualGrid;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// What muffles local speech (comms.md §3): what blocks sight (walls and closed solid doors, the
    /// <see cref="VisionOccluder"/> layer), plus the glass sight passes through: windows and closed glass doors. Tanks,
    /// lockers, machines and other furniture never do, so speech and the typing dots agree on who is behind a wall.
    /// </summary>
    public static class SpeechBlockers
    {
        /// <summary>Unity's built-in Default layer, where walls, windows and door leaves keep their colliders.</summary>
        private const int DefaultLayerMask = 1 << 0;

        /// <summary>The layers a speech ray tests; <see cref="Blocks"/> picks the blockers among what it hits.</summary>
        public static int Mask => DefaultLayerMask | VisionOccluder.Mask;

        /// <summary>Whether <paramref name="collider"/>, hit by a speech ray, stops the sound.</summary>
        public static readonly Func<Collider, bool> Blocks = collider =>
            collider.gameObject.layer == VisionOccluder.Layer
            || collider.GetComponentInParent<DualGridWallConnector>(true) != null
            || collider.GetComponentInParent<DoorAdjacencyConnector>(true) != null;
    }
}
