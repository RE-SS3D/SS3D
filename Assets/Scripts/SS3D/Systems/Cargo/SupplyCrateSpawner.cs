using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Server: stands a new supply crate on a tile map, the cargo shuttle's (cargo.md §2), and what comes with it beside it. A
    /// crate is furniture, one to a tile, so it takes a free one.
    /// </summary>
    public static class SupplyCrateSpawner
    {
        /// <summary>Whether <paramref name="crate"/> can stand on <paramref name="tile"/> of <paramref name="map"/>, in its own coordinates.</summary>
        public static bool IsFree(ObjectAssetReference crate, TileMap map, Vector3 tile) =>
            TryResolve(crate, out TileObjectSo so) && map != null && FreeTile.IsFree(map, so, tile, Direction.North);

        /// <summary>Stands <paramref name="crate"/> on <paramref name="tile"/> of <paramref name="map"/>; null when it can't.</summary>
        public static SupplyCrate ServerStand(ObjectAssetReference crate, TileMap map, Vector3 tile)
        {
            if (map == null || !TryResolve(crate, out TileObjectSo so))
            {
                return null;
            }

            PlaceResult placed = On(map).TryPlaceTile(so, tile, Direction.North, replaceExisting: false);
            return placed.Success && placed.Instance != null ? placed.Instance.GetComponent<SupplyCrate>() : null;
        }

        /// <summary>Lays an order case on <paramref name="tile"/> of <paramref name="map"/>.</summary>
        public static OrderCase ServerLayCase(TileMap map, Vector3 tile)
        {
            if (map == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return null;
            }

            Vector2 aside = Random.insideUnitCircle * 0.3f;
            Item box = items.SpawnItemAtRest(Items.OrderCase, map.Frame.ToWorld(tile + new Vector3(aside.x, 0.05f, aside.y)), map.Frame.Heading);
            return box != null ? box.GetComponent<OrderCase>() : null;
        }

        /// <summary>Whether <paramref name="piece"/> is furniture, which stands on a tile, rather than an item.</summary>
        public static bool IsFurniture(ObjectAssetReference piece) => TryResolve(piece, out TileObjectSo _);

        /// <summary>
        /// Stands a pack's piece of furniture (a janitorial cart, an emitter) on the free tile nearest <paramref name="crate"/>,
        /// lengthways to it and with its bolts undone. False when <paramref name="piece"/> is an item, or nowhere is free.
        /// </summary>
        public static bool ServerStandBeside(ObjectAssetReference piece, Vector3 crate)
        {
            TileMap map = MapUnder(crate);
            if (map == null || !TryResolve(piece, out TileObjectSo tile)
                || !FreeTile.TryFindNear(map, tile, map.Frame.ToMap(crate), Direction.North, out Vector3 cell))
            {
                return false;
            }

            Vector3 off = cell - map.Frame.ToMap(crate);
            Direction dir = FreeTile.Facing((Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg) + 90f, out float _);
            PlaceResult placed = On(map).TryPlaceTile(tile, cell, dir, replaceExisting: false);
            if (placed.Success && placed.Instance != null && placed.Instance.TryGetComponent(out FloorBolts bolts))
            {
                bolts.ServerSetBolted(map, false);
            }

            return placed.Success;
        }

        /// <summary>Brings a pack's creature (a MULEbot) to life on the free tile nearest its crate, facing as the crate does.</summary>
        public static bool ServerSpawnBeside(string creature, SupplyCrate crate)
        {
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(creature, out NpcActor prefab)
                || !SubSystems.TryGet(out NpcSubSystem npcs))
            {
                return false;
            }

            Vector3 at = crate.transform.position;
            if (MapUnder(at) is { } map && crate.TryGetComponent(out PlacedTileObject placed)
                && FreeTile.TryFindNear(map, placed.tileObjectSO, map.Frame.ToMap(at), Direction.North, out Vector3 cell))
            {
                at = map.Frame.ToWorld(cell);
            }

            return npcs.ServerSpawn(prefab, at, Quaternion.Euler(0f, crate.transform.eulerAngles.y, 0f)) != null;
        }

        private static TileMap MapUnder(Vector3 world) => TileMaps.MapWithId(TileMaps.TileUnder(world).MapId);

        private static IConstructionService On(TileMap map) => SubSystems.Get<TileSubSystem>().Construction.On(map.MapId);

        private static bool TryResolve(ObjectAssetReference asset, out TileObjectSo tile)
        {
            tile = asset != null && SubSystems.TryGet(out TileSubSystem tiles) ? tiles.GetAsset(asset) as TileObjectSo : null;
            return tile != null;
        }
    }
}
