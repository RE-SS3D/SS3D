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
        internal sealed class Member
        {
            public PlacedTileObject Placed;
            public IDynamicTileOccupant Door;
            public bool SeeThrough;
            public TileLayer Layer;

            public SightTileKind Kind => KindOf(Layer, Door != null && Door.IsOpen, SeeThrough);
        }

        private static readonly Dictionary<PlacedTileObject, Member> Members = new(ReferenceComparer<PlacedTileObject>.Instance);

        /// <summary>Counts up whenever a wall or door comes, goes or moves (<see cref="SightTileGrid"/>).</summary>
        internal static int Changes { get; private set; }

        internal static IReadOnlyCollection<Member> All => Members.Values;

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
            Changes++;
        }

        internal static void Remove(PlacedTileObject placed)
        {
            if (Members.Remove(placed))
                Changes++;
        }

        /// <summary>A placed object stands on another tile now (<see cref="TileRelocation"/>).</summary>
        internal static void Moved() => Changes++;

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Members.Count;
            Members.Clear();
            Changes++;
            return found;
        }
    }
}
