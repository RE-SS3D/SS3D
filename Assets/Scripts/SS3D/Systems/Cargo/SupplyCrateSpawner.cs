using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Server: stands a new supply crate on the tile map. A crate is furniture, one to a tile, so a delivery takes a
    /// free tile: the nearest cargo pad with room, else one beside the nearest pad.
    /// </summary>
    public static class SupplyCrateSpawner
    {
        /// <summary>
        /// Stands <paramref name="crate"/> at the pad nearest <paramref name="from"/> (cargo.md §2), or around
        /// <paramref name="fallback"/> on a map without pads, turned to <paramref name="heading"/>. Null when nowhere is
        /// free: the order waits, and the next tick tries again.
        /// </summary>
        public static SupplyCrate ServerDeliver(ObjectAssetReference crate, Vector3 from, Vector3 fallback, float heading)
        {
            CargoPad nearest = CargoPad.Nearest(from);
            if (nearest != null)
            {
                fallback = nearest.transform.position;
                heading = nearest.transform.eulerAngles.y;
            }

            if (!TryResolve(crate, out TileMap map, out TileObjectSo tile))
            {
                return null;
            }

            Direction dir = FreeTile.Facing(heading, out float yaw);
            CargoPad best = null;
            foreach (CargoPad pad in SceneRegistry<CargoPad>.All)
            {
                if (pad != null && FreeTile.IsFree(map, tile, TileHelper.GetClosestPosition(pad.transform.position), dir)
                    && (best == null || (pad.transform.position - from).sqrMagnitude < (best.transform.position - from).sqrMagnitude))
                {
                    best = pad;
                }
            }

            if (best != null)
            {
                return Place(tile, TileHelper.GetClosestPosition(best.transform.position), dir, yaw);
            }

            return FreeTile.TryFindNear(map, tile, fallback, dir, out Vector3 cell) ? Place(tile, cell, dir, yaw) : null;
        }

        /// <summary>Stands <paramref name="crate"/> on the free tile nearest <paramref name="point"/>; null without one.</summary>
        public static SupplyCrate ServerSpawn(ObjectAssetReference crate, Vector3 point, float heading = 0f)
        {
            if (!TryResolve(crate, out TileMap map, out TileObjectSo tile))
            {
                return null;
            }

            Direction dir = FreeTile.Facing(heading, out float yaw);
            return FreeTile.TryFindNear(map, tile, point, dir, out Vector3 cell) ? Place(tile, cell, dir, yaw) : null;
        }

        /// <summary>
        /// Stands a pack's piece of furniture (a janitorial cart) on the free tile nearest <paramref name="crate"/>, lengthways to
        /// it. False when <paramref name="piece"/> is an item, which goes in the crate, or nowhere is free.
        /// </summary>
        public static bool ServerStandBeside(ObjectAssetReference piece, Vector3 crate)
        {
            if (!TryResolve(piece, out TileMap map, out TileObjectSo tile) || !FreeTile.TryFindNear(map, tile, crate, Direction.North, out Vector3 cell))
            {
                return false;
            }

            Vector3 off = cell - crate;
            Direction dir = FreeTile.Facing((Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg) + 90f, out float _);
            return SubSystems.Get<TileSubSystem>().Construction.TryPlaceTile(tile, cell, dir, replaceExisting: false).Success;
        }

        /// <summary>Brings a pack's creature (a MULEbot) to life on the free tile nearest its crate, facing as the crate does.</summary>
        public static bool ServerSpawnBeside(string creature, SupplyCrate crate)
        {
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(creature, out NpcActor prefab)
                || !SubSystems.TryGet(out NpcSubSystem npcs) || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                return false;
            }

            Vector3 at = crate.transform.position;
            if (crate.TryGetComponent(out PlacedTileObject placed)
                && FreeTile.TryFindNear(tiles.CurrentMap, placed.tileObjectSO, at, Direction.North, out Vector3 cell))
            {
                at = cell;
            }

            return npcs.ServerSpawn(prefab, at, Quaternion.Euler(0f, crate.transform.eulerAngles.y, 0f)) != null;
        }

        private static bool TryResolve(ObjectAssetReference crate, out TileMap map, out TileObjectSo tile)
        {
            map = null;
            tile = null;
            if (crate == null || !SubSystems.TryGet(out TileSubSystem tiles))
            {
                return false;
            }

            map = tiles.CurrentMap;
            tile = tiles.GetAsset(crate) as TileObjectSo;
            return map != null && tile != null;
        }

        private static SupplyCrate Place(TileObjectSo tile, Vector3 cell, Direction dir, float yaw)
        {
            PlaceResult placed = SubSystems.Get<TileSubSystem>().Construction
                .TryPlaceTile(tile, cell, dir, replaceExisting: false, yaw: yaw);
            return placed.Success && placed.Instance != null ? placed.Instance.GetComponent<SupplyCrate>() : null;
        }
    }
}
