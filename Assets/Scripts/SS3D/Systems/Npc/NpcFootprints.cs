#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: the tiles that movable furniture covers where it stands now (npcs.md §8). A dragged tile object keeps its
    /// tile registration (<c>StructuralDamage/DraggedFurniture</c>), so the tile map can't say a locker was dragged into a
    /// corridor; walkers read this instead, as <c>TileNavGrid</c>'s extra blocked tiles. Rebuilt at most once a frame,
    /// and only when a walker asks.
    /// </summary>
    public static class NpcFootprints
    {
        /// <summary>Bounds are shrunk by this (m) on each side, so a locker against a tile's edge covers only its own tile.</summary>
        private const float Inset = 0.15f;

        [RoundScoped]
        private static readonly HashSet<TileCoord> Cells = new();

        [RoundScoped]
        private static readonly List<Collider> Colliders = new();
        private static int BuiltFrame = -1;

        /// <summary>Whether movable furniture stands on <paramref name="cell"/> right now.</summary>
        public static bool IsBlocked(TileCoord cell)
        {
            if (BuiltFrame != Time.frameCount)
            {
                Rebuild();
            }

            return Cells.Contains(cell);
        }

        /// <summary>
        /// Whether <paramref name="draggable"/> stands in a walker's way. A creature never does: a living one is kept off
        /// by <c>NpcCrowd</c>, and a corpse blocks nothing (npcs.md §2). A tile object does when its asset says walkers
        /// can't pass it (an office chair they go under); a loose one (crate, bomb, girder) always does.
        /// </summary>
        public static bool Blocks(Component draggable)
        {
            if (draggable == null || draggable.TryGetComponent(out ICreatureHealth _))
            {
                return false;
            }

            if (draggable.TryGetComponent(out PlacedTileObject placed))
            {
                return placed.tileObjectSO != null && placed.tileObjectSO.blocksWalkers;
            }

            return true;
        }

        /// <summary>The tiles a box overlaps, after a small inset, and always the one under its centre.</summary>
        public static void AddCells(Bounds bounds, HashSet<TileCoord> into)
        {
            // Tile middles sit on whole metres (TileQueryService.TileToWorld), so a tile is the square within half a metre.
            Vector3 min = Vector3.Min(bounds.min + new Vector3(Inset, 0f, Inset), bounds.center);
            Vector3 max = Vector3.Max(bounds.max - new Vector3(Inset, 0f, Inset), bounds.center);
            int map = TileCoord.At(bounds.center).MapId;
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

        private static void Rebuild()
        {
            BuiltFrame = Time.frameCount;
            Cells.Clear();
            IReadOnlyList<Draggable> all = SceneRegistry<Draggable>.All;
            for (int i = 0; i < all.Count; i++)
            {
                Draggable draggable = all[i];
                if (!Blocks(draggable))
                {
                    continue;
                }

                AddCells(BoundsOf(draggable), Cells);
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
            Cells.Clear();
            Colliders.Clear();
            BuiltFrame = -1;
            return 0;
        }
    }
}
