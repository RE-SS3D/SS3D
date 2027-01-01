#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Health;
using SS3D.Systems.Navigation;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: the tiles that movable furniture covers where it stands now (npcs.md §8). A dragged tile object keeps its
    /// tile registration (<c>StructuralDamage/DraggedFurniture</c>), so the tile map can't say a locker was dragged into a
    /// corridor; walkers read this instead, as <c>TileNavGrid</c>'s extra blocked tiles. Brought up to date at most once a
    /// frame, and only when a walker asks: a piece that moved is measured again at once, the rest a few at a time, for a part of
    /// one can move by itself (a locker's door). Measuring them all each time took more of the server than its creatures did.
    /// </summary>
    public static class NpcFootprints
    {
        /// <summary>Bounds are shrunk by this (m) on each side, so a locker against a tile's edge covers only its own tile.</summary>
        private const float Inset = 0.15f;

        [RoundScoped]
        private static readonly Keeper Kept = new();

        [RoundScoped]
        private static readonly List<Collider> Colliders = new();
        private static int BuiltFrame = -1;

        /// <summary>Whether movable furniture that stops <paramref name="mode"/> stands on <paramref name="cell"/> right now.</summary>
        public static bool IsBlocked(TileCoord cell, NavMode mode)
        {
            if (BuiltFrame != Time.frameCount)
            {
                BuiltFrame = Time.frameCount;
                Kept.Refresh(SceneRegistry<Draggable>.All);
            }

            return Kept.Covers(cell, mode);
        }

        /// <summary>
        /// Whether <paramref name="draggable"/> stands in a walker's way. A creature never does: a living one is kept off
        /// by <c>NpcCrowd</c>, and a corpse blocks nothing (npcs.md §2). A tile object does when its asset says walkers
        /// can't pass it (an office chair they go under, but a roller doesn't); a loose one (crate, bomb, girder) always does.
        /// </summary>
        public static bool Blocks(Component draggable, NavMode mode = NavMode.Walker)
        {
            if (draggable == null || draggable.TryGetComponent(out ICreatureHealth _))
            {
                return false;
            }

            if (draggable.TryGetComponent(out PlacedTileObject placed))
            {
                // Lifted off its tile, it is in somebody's hands or on a MULEbot's bed.
                TileObjectSo asset = placed.tileObjectSO;
                return asset != null && (mode == NavMode.Roller ? asset.StopsRollers : asset.blocksWalkers) && !placed.IsLifted;
            }

            return true;
        }

        /// <summary>The tiles a box overlaps, after a small inset, and always the one under its centre.</summary>
        public static void AddCells(Bounds bounds, HashSet<TileCoord> into)
        {
            // Tile middles sit on whole metres (TileQueryService.TileToWorld), so a tile is the square within half a metre.
            Vector3 min = Vector3.Min(bounds.min + new Vector3(Inset, 0f, Inset), bounds.center);
            Vector3 max = Vector3.Max(bounds.max - new Vector3(Inset, 0f, Inset), bounds.center);
            int map = TileMapRegistry.StationId;
            int minX = Mathf.RoundToInt(min.x);
            int maxX = Mathf.RoundToInt(max.x);
            int minZ = Mathf.RoundToInt(min.z);
            int maxZ = Mathf.RoundToInt(max.z);
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    into.Add(new TileCoord(map, x, z));
                }
            }
        }

        private static Bounds BoundsOf(Draggable draggable)
        {
            draggable.GetComponentsInChildren(false, Colliders);
            Bounds bounds = new(draggable.transform.position, Vector3.zero);
            bool any = false;
            foreach (Collider collider in Colliders)
            {
                if (collider.isTrigger || !collider.enabled)
                {
                    continue;
                }

                if (!any)
                {
                    bounds = collider.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }

            // Scratch: held to the next walker, it kept a round's colliders alive past their station.
            Colliders.Clear();
            return bounds;
        }

        /// <summary>A frame's cache: what it holds is no leak, and the next walker's question builds it again.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Kept.Clear();
            Colliders.Clear();
            BuiltFrame = -1;
            return 0;
        }

        /// <summary>The tiles a list of pieces covers, kept from one ask to the next.</summary>
        internal sealed class Keeper
        {
            /// <summary>Asks in which every piece that lies still is measured once: about a second.</summary>
            public const int AsksPerRound = 30;

            private readonly HashSet<TileCoord> _walkerCells = new();

            /// <summary>Those, and what only a roller can't pass.</summary>
            private readonly HashSet<TileCoord> _rollerCells = new();

            /// <summary>What was measured, in the order of the list.</summary>
            private readonly List<Footprint> _measured = new();
            private int _next;

            public bool Covers(TileCoord cell, NavMode mode = NavMode.Walker) =>
                (mode == NavMode.Roller ? _rollerCells : _walkerCells).Contains(cell);

            public void Clear()
            {
                _walkerCells.Clear();
                _rollerCells.Clear();
                _measured.Clear();
                _next = 0;
            }

            public void Refresh(IReadOnlyList<Draggable> all)
            {
                bool changed = _measured.Count > all.Count;
                if (changed)
                {
                    _measured.RemoveRange(all.Count, _measured.Count - all.Count);
                }

                int from = _next < all.Count ? _next : 0;
                _next = from + ((all.Count + AsksPerRound - 1) / AsksPerRound);
                bool synced = false;
                for (int i = 0; i < all.Count; i++)
                {
                    if (i == _measured.Count)
                    {
                        _measured.Add(new Footprint());
                    }

                    changed |= _measured[i].Update(all[i], i >= from && i < _next, ref synced);
                }

                if (!changed)
                {
                    return;
                }

                _walkerCells.Clear();
                _rollerCells.Clear();
                foreach (Footprint piece in _measured)
                {
                    _rollerCells.UnionWith(piece.Cells);
                    if (piece.StopsWalkers)
                    {
                        _walkerCells.UnionWith(piece.Cells);
                    }
                }
            }
        }

        /// <summary>The tiles one piece covered where it was last measured.</summary>
        private sealed class Footprint
        {
            private readonly HashSet<TileCoord> _before = new();
            private Draggable _piece;
            private Transform _transform;
            private Vector3 _position;
            private Quaternion _rotation;

            public HashSet<TileCoord> Cells { get; } = new();

            /// <summary>It stops a walker too, not a roller alone.</summary>
            public bool StopsWalkers { get; private set; }

            /// <summary>
            /// Measures <paramref name="piece"/> if it is another one, moved, or is <paramref name="due"/>. True when its tiles changed.
            /// The first that moved has the colliders brought along (<paramref name="synced"/>): until a physics step they stand where
            /// it was, and that answer would be kept until its turn comes.
            /// </summary>
            public bool Update(Draggable piece, bool due, ref bool synced)
            {
                if (!ReferenceEquals(piece, _piece))
                {
                    _piece = piece;
                    _transform = piece != null ? piece.transform : null;
                    due = true;
                }

                if (_transform == null)
                {
                    bool had = Cells.Count > 0;
                    Cells.Clear();
                    return had;
                }

                _transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                bool moved = position != _position || rotation != _rotation;
                if (!due && !moved)
                {
                    return false;
                }

                if (moved && !synced)
                {
                    Physics.SyncTransforms();
                    synced = true;
                }

                _position = position;
                _rotation = rotation;
                _before.Clear();
                _before.UnionWith(Cells);
                Cells.Clear();
                bool stoppedWalkers = StopsWalkers;
                StopsWalkers = Blocks(piece);
                if (Blocks(piece, NavMode.Roller))
                {
                    AddCells(BoundsOf(piece), Cells);
                }

                return StopsWalkers != stoppedWalkers || !Cells.SetEquals(_before);
            }
        }
    }
}
