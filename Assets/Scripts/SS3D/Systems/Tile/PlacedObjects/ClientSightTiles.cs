#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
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

        // One entry for every tile of every wall and door, side by side: a station has thousands, and following each
        // object's references every frame cost more than all the sight worked out from them. A door's kind is
        // asked when stamped; a wall's never changes.
        private static readonly List<(TileCoord Cell, SightTileKind Wall, Member Door)> Tiles = new();
        private static bool OutOfDate;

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
        public static void Stamp(SightTileKind[] kinds, int size, TileCoord origin)
        {
            if (OutOfDate)
                Gather();

            for (int i = 0; i < Tiles.Count; i++)
            {
                (TileCoord cell, SightTileKind kind, Member door) = Tiles[i];
                int x = cell.Grid.x - origin.Grid.x;
                int y = cell.Grid.y - origin.Grid.y;
                if (cell.MapId != origin.MapId || x < 0 || y < 0 || x >= size || y >= size)
                    continue;

                if (door != null)
                {
                    if (door.Placed == null)
                        continue;

                    kind = door.Kind;
                }

                int index = x + (y * size);
                if (kind > kinds[index])
                    kinds[index] = kind;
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
            OutOfDate = true;
        }

        internal static void Remove(PlacedTileObject placed) => OutOfDate |= Members.Remove(placed);

        /// <summary>A placed object stands on another tile now (<see cref="TileRelocation"/>).</summary>
        internal static void Moved() => OutOfDate = true;

        private static void Gather()
        {
            Tiles.Clear();
            foreach (Member member in Members.Values)
            {
                PlacedTileObject placed = member.Placed;
                if (placed == null)
                    continue;

                Member door = member.Door != null ? member : null;
                SightTileKind wall = door == null ? member.Kind : SightTileKind.Clear;
                TileObjectSo tile = placed.tileObjectSO;
                TileCoord tileCoord = new(placed.MapId, placed.WorldOrigin);
                if (tile.width == 1 && tile.height == 1)
                {
                    Tiles.Add((tileCoord, wall, door));
                    continue;
                }

                List<Vector2Int> offsets = placed.GridOffsetList;
                for (int i = 0; i < offsets.Count; i++)
                    Tiles.Add((tileCoord.Offset(offsets[i]), wall, door));
            }

            OutOfDate = false;
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Members.Count; // Tiles is rebuilt from Members on the next read: a cache, not a leak.
            Members.Clear();
            Tiles.Clear();
            OutOfDate = false;
            return found;
        }
    }
}
