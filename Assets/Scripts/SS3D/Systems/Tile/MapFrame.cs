using System.Collections.Generic;
using FishNet.Component.Transforming;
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

        /// <summary>The map's place, for drawing what is in its coordinates.</summary>
        public Matrix4x4 Matrix => IsWorld ? Matrix4x4.identity : Matrix4x4.TRS(Root.position, Root.rotation, Vector3.one);

        /// <summary>The box round a box of the map: larger on a turned one.</summary>
        public Bounds ToWorld(Bounds bounds) => IsWorld ? bounds : new Bounds(ToWorld(bounds.center), Turned(bounds.size));

        /// <summary>The box, in the map, round a box of the world.</summary>
        public Bounds ToMap(Bounds bounds) => IsWorld ? bounds : new Bounds(ToMap(bounds.center), Turned(bounds.size));

        public void ToWorld(List<Vector3> positions)
        {
            for (int i = 0; !IsWorld && i < positions.Count; i++)
                positions[i] = ToWorld(positions[i]);
        }

        /// <summary>Not exact on a turned map: round it to a tile before asking the map for a chunk.</summary>
        public Vector3 ToMap(Vector3 world) => IsWorld ? world : Quaternion.Inverse(Root.rotation) * (world - Root.position);

        /// <summary>Which way the map faces in the world, in degrees; 0 for the world.</summary>
        public float Heading => IsWorld ? 0f : Root.eulerAngles.y;

        /// <summary>A direction in the world, as the map has it.</summary>
        public Vector3 DirectionToMap(Vector3 direction) => IsWorld ? direction : Quaternion.Inverse(Root.rotation) * direction;

        /// <summary>A heading in the world (degrees), as the map has it.</summary>
        public float HeadingToMap(float yaw) => IsWorld ? yaw : yaw - Heading;

        public Quaternion ToWorld(Quaternion rotation) => IsWorld ? rotation : Root.rotation * rotation;

        public Quaternion ToMap(Quaternion rotation) => IsWorld ? rotation : Quaternion.Inverse(Root.rotation) * rotation;

        /// <summary>
        /// Stands a built part at a pose of the map. On a map that moves it goes under the root first, for good: its spawn then
        /// carries its parent and local pose, and it never has to be sent again.
        /// </summary>
        public void Place(Transform placed, Vector3 position, Quaternion rotation)
        {
            // FishNet sends only a parent it was told of.
            if (!IsWorld && placed.TryGetComponent(out NetworkObject part) && part.NetworkBehaviours.Count > 0 && Root.TryGetComponent(out IMapRoot root))
                Hang(part, root);
            else
                Adopt(placed);

            placed.SetPositionAndRotation(ToWorld(position), ToWorld(rotation));
        }

        /// <summary>
        /// Hangs a part that stood on another map under this one's root, or under nothing in the world's frame, where it is.
        /// A client gets here by itself, from the part's own synced tile: FishNet sends a parent only with the spawn, or with
        /// each pose of a part that moves (<see cref="Hang"/>).
        /// </summary>
        public void Take(Transform part)
        {
            bool sent = part.TryGetComponent(out NetworkObject networked) && networked.IsServerInitialized && networked.NetworkBehaviours.Count > 0;
            if (IsWorld && sent)
                networked.UnsetParent();
            else if (!IsWorld && sent && Root.TryGetComponent(out IMapRoot root))
                Hang(networked, root);
            else
                part.SetParent(Root);
        }

        /// <summary>
        /// Hangs an object under the root on this peer only, where it is; clients aren't told. Nothing in the world's frame.
        /// </summary>
        public void Adopt(Transform placed)
        {
            if (!IsWorld)
                placed.SetParent(Root);
        }

        /// <summary>
        /// Server: from now on the part's poses name what they are relative to. Not before: FishNet warns of every parent that
        /// isn't networked, and the station's parts hang under those.
        /// </summary>
        private static void Hang(NetworkObject part, IMapRoot root)
        {
            part.SetParent(root.AsParent);
            if (part.TryGetComponent(out NetworkTransform mover))
                mover.SetSynchronizeParent(true);
        }

        // The same either way round: a map only turns about the vertical.
        private Vector3 Turned(Vector3 size)
        {
            float radians = Heading * Mathf.Deg2Rad;
            float cos = Mathf.Abs(Mathf.Cos(radians));
            float sin = Mathf.Abs(Mathf.Sin(radians));
            return new Vector3((size.x * cos) + (size.z * sin), size.y, (size.x * sin) + (size.z * cos));
        }
    }
}
