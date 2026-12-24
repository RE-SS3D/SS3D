using FishNet.Object;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Where a <see cref="TileMap"/>'s own coordinates lie in the world. The default is the world itself: the station never
    /// moves, so its coordinates are world positions and pass through untouched. Any other map lies under a root that may
    /// stand anywhere and turn freely (Documents/plans/shuttle-grids.plan.md).
    /// </summary>
    public readonly struct MapFrame
    {
        public MapFrame(Transform root)
        {
            Root = root;
        }

        /// <summary>What the map's objects hang under; null for the world.</summary>
        public Transform Root { get; }

        public bool IsWorld => ReferenceEquals(Root, null);

        public Vector3 ToWorld(Vector3 position) => IsWorld ? position : Root.position + (Root.rotation * position);

        /// <summary>Not exact on a turned map: round it to a tile before asking the map for a chunk.</summary>
        public Vector3 ToMap(Vector3 world) => IsWorld ? world : Quaternion.Inverse(Root.rotation) * (world - Root.position);

        public Quaternion ToWorld(Quaternion rotation) => IsWorld ? rotation : Root.rotation * rotation;

        /// <summary>
        /// Stands a built part at a pose of the map. On a map that moves it goes under the root first, for good: its spawn then
        /// carries its parent and local pose, and it never has to be sent again.
        /// </summary>
        public void Place(Transform placed, Vector3 position, Quaternion rotation)
        {
            // FishNet sends only a parent it was told of.
            if (!IsWorld && placed.TryGetComponent(out NetworkObject part) && part.NetworkBehaviours.Count > 0 && Root.TryGetComponent(out IMapRoot root))
                part.SetParent(root.AsParent);
            else
                Adopt(placed);

            placed.SetPositionAndRotation(ToWorld(position), ToWorld(rotation));
        }

        /// <summary>
        /// Hangs an object under the root on this peer only, where it is; clients aren't told. Nothing in the world's frame.
        /// </summary>
        public void Adopt(Transform placed)
        {
            if (!IsWorld)
                placed.SetParent(Root);
        }
    }
}
