using System.Collections.Generic;
using SS3D.Rendering.URP;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>What a tile does to sight in the room view of the field of view (systems/fov.md Rooms).</summary>
    public enum SightTileKind : byte
    {
        /// <summary>Open floor, or space: a room runs on through it.</summary>
        Clear,

        /// <summary>An open glass door: lines pass as through the glass, and near enough the room behind shows whole.</summary>
        GlassDoorway,

        /// <summary>An open solid door: floor, but the tile view shows what is behind it as a whole room.</summary>
        Doorway,

        /// <summary>A window, glass door or bare girder: closes a room, but can be looked through.</summary>
        Pane,

        /// <summary>A wall or a shut door.</summary>
        Solid,
    }

    /// <summary>
    /// Walls and doors spawned on this client, which is what closes a room off (systems/fov.md Rooms).
    /// Main thread only.
    /// </summary>
    public static class ClientSightTiles
    {
        private sealed class Member
        {
            public PlacedTileObject Placed;
            public IDynamicTileOccupant Door;
            public bool SeeThrough;
            public TileLayer Layer;

            public SightTileKind Kind => KindOf(Layer, Door != null && Door.IsOpen, SeeThrough);
        }

        private static readonly Dictionary<PlacedTileObject, Member> Members = new(ReferenceComparer<PlacedTileObject>.Instance);

        /// <summary>
        /// What one wall or door does to sight. An open firelock is sunk in the floor and changes nothing, where an open
        /// airlock is a doorway, a glass one still looked through.
        /// </summary>
        internal static SightTileKind KindOf(TileLayer layer, bool open, bool seeThrough)
        {
            if (!open)
                return seeThrough ? SightTileKind.Pane : SightTileKind.Solid;

            if (layer == TileLayer.Firelock)
                return SightTileKind.Clear;

            return seeThrough ? SightTileKind.GlassDoorway : SightTileKind.Doorway;
        }

        /// <summary>
        /// Writes every wall and door into <paramref name="kinds"/>, a <paramref name="size"/> square whose entry 0 is
        /// the world tile <paramref name="origin"/>. A tile with more than one (a firelock around an airlock) takes
        /// the one that blocks most. The caller clears the grid first.
        /// </summary>
        public static void Stamp(SightTileKind[] kinds, int size, Vector2Int origin)
        {
            foreach (Member member in Members.Values)
            {
                PlacedTileObject placed = member.Placed;
                if (placed == null)
                    continue;

                SightTileKind kind = member.Kind;
                if (kind == SightTileKind.Clear)
                    continue;

                TileObjectSo tile = placed.tileObjectSO;
                if (tile.width == 1 && tile.height == 1)
                {
                    Stamp(kinds, size, placed.WorldOrigin - origin, kind);
                    continue;
                }

                List<Vector2Int> offsets = placed.GridOffsetList;
                for (int i = 0; i < offsets.Count; i++)
                    Stamp(kinds, size, placed.WorldOrigin + offsets[i] - origin, kind);
            }
        }

        internal static void Add(PlacedTileObject placed)
        {
            TileObjectSo tile = placed != null ? placed.tileObjectSO : null;
            if (tile == null || tile.genericType is not (TileObjectGenericType.Wall or TileObjectGenericType.Door))
                return;

            Members[placed] = new Member
            {
                Placed = placed,
                Layer = tile.layer,
                Door = tile.genericType == TileObjectGenericType.Door ? placed.GetComponent<IDynamicTileOccupant>() : null,
                SeeThrough = !tile.blocksVision || TileOccupancyEvaluator.IsWindowName(tile.NameString),
            };
        }

        internal static void Remove(PlacedTileObject placed) => Members.Remove(placed);

        private static void Stamp(SightTileKind[] kinds, int size, Vector2Int cell, SightTileKind kind)
        {
            if (cell.x < 0 || cell.y < 0 || cell.x >= size || cell.y >= size)
                return;

            int index = cell.x + (cell.y * size);
            if (kind > kinds[index])
                kinds[index] = kind;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Members.Clear();
    }
}
