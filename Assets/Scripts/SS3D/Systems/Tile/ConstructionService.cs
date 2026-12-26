using FishNet;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.FloorVisuals;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Sole server-side entry point for tilemap placement, clearing, preview checks, and craft spawns.
    /// </summary>
    public sealed class ConstructionService : IConstructionService
    {
        private readonly TileMap _map;
        private readonly ITileQueryService _query;
        private readonly TileMapRegistry _maps;

        public ConstructionService(TileMap map, ITileQueryService query, TileMapRegistry maps = null)
        {
            _map = map;
            _query = query;
            _maps = maps;
        }

        public IConstructionService On(int mapId)
        {
            if (_map != null && _map.MapId == mapId)
                return this;

            return new ConstructionService(_maps != null && _maps.TryGet(mapId, out TileMap other) ? other : null, _query, _maps);
        }

        public PlaceResult TryPlaceTile(TileObjectSo tileObject, Vector3 worldPosition, Direction direction, bool replaceExisting,
            bool skipBuildCheck = false, IReadOnlyList<SavedSetupEntry> setup = null, float yaw = 0f)
        {
            if (_map == null || tileObject == null)
                return PlaceResult.Failed;

            Vector3 gridPosition = TileHelper.GetClosestPosition(worldPosition);

            // A door takes the turf slot, so a floor under it goes; the door remembers it and keeps wearing it, paint
            // and all.
            TileObjectSo replacedFloor = replaceExisting && tileObject.genericType == TileObjectGenericType.Door
                ? FloorAt(gridPosition)
                : null;
            GameObject instance;
            using (FloorPaintMap.KeepPaint(replacedFloor != null))
            {
                if (!_map.PlaceTileObject(tileObject, gridPosition, direction, skipBuildCheck, replaceExisting,
                        skipAdjacency: false, setup, null, yaw, out instance))
                {
                    return PlaceResult.Failed;
                }
            }

            if (replacedFloor != null && instance.TryGetComponent(out DoorAdjacencyConnector door))
                door.KeepFloor(replacedFloor);

            return new PlaceResult { Success = true, Instance = instance };
        }

        /// <summary>The floor standing in <paramref name="cell"/>, or null for none or a different turf (a wall, a door).</summary>
        private TileObjectSo FloorAt(Vector3 cell) =>
            _map.TryGetTileLocation(TileLayer.Turf, cell, out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject turf)
            && turf != null
            && turf.GenericType == TileObjectGenericType.Floor
                ? turf.tileObjectSO
                : null;

        public PlaceResult TryPlaceItem(ItemObjectSo itemObject, Vector3 worldPosition, Quaternion rotation, GameObject existingItem = null,
            IReadOnlyList<SavedSetupEntry> setup = null)
        {
            if (_map == null || itemObject == null)
                return PlaceResult.Failed;

            PlacedItemObject placed = _map.PlaceItemObject(worldPosition, rotation, itemObject, existingItem, setup, null);
            return new PlaceResult { Success = true, Instance = placed != null ? placed.gameObject : existingItem };
        }

        public ClearResult TryClearTile(Vector3 worldPosition, TileLayer layer, Direction direction)
        {
            if (_map == null)
                return ClearResult.Failed;

            _map.ClearTileObject(worldPosition, layer, direction);
            return new ClearResult { Success = true };
        }

        public ClearResult TryClearItem(Vector3 worldPosition, ItemObjectSo itemObject)
        {
            if (_map == null || itemObject == null)
                return ClearResult.Failed;

            // Success means an item was actually removed (the map editor's undo relies on it, tech-debt P2.4).
            bool cleared = _map.ClearItemObject(worldPosition, itemObject, out SavedSetupEntry[] setup);
            return new ClearResult { Success = cleared, Setup = setup };
        }

        public PreviewResult TryPreviewTile(TileObjectSo tileObject, Vector3 worldPosition, Direction direction, bool replaceExisting)
        {
            if (_map == null || tileObject == null)
                return PreviewResult.Failed();

            BuildFailReason[] failures = _map.EvaluateBuild(tileObject, worldPosition, direction, replaceExisting);
            if (failures.Length == 0)
                return PreviewResult.Ok;

            return PreviewResult.Failed(failures);
        }

        public SpawnResult SpawnIngredient(GameObject prefab, Vector3 nearWorldPosition, Direction direction = Direction.North,
            TileLayer freeTileLayer = TileLayer.Turf)
        {
            if (prefab == null || _map == null)
                return SpawnResult.Failed;

            if (prefab.TryGetComponent(out PlacedTileObject tileTemplate))
            {
                PlaceResult placed = TryPlaceTile(
                    tileTemplate.tileObjectSO,
                    TileHelper.GetClosestPosition(nearWorldPosition),
                    direction,
                    replaceExisting: false);

                return new SpawnResult { Success = placed.Success, Instance = placed.Instance };
            }

            Vector3 spawnPosition = ResolveSpawnPosition(nearWorldPosition, freeTileLayer);
            Quaternion rotation = Quaternion.Euler(0f, TileHelper.GetRotationAngle(direction), 0f);
            GameObject instance = Object.Instantiate(prefab, _map.Frame.ToWorld(spawnPosition), _map.Frame.ToWorld(rotation));
            InstanceFinder.ServerManager.Spawn(instance);
            instance.SetActive(true);

            return new SpawnResult { Success = true, Instance = instance };
        }

        public bool TryFindFreeAdjacentTile(TileCoord near, TileLayer layer, out TileCoord free)
        {
            if (_query != null && _query.TryFindFreeTile(near, layer, out free))
                return true;

            free = default;
            return false;
        }

        private Vector3 ResolveSpawnPosition(Vector3 nearWorldPosition, TileLayer freeTileLayer)
        {
            if (_query == null)
                return nearWorldPosition;

            TileCoord near = TileCoord.At(nearWorldPosition, _map.MapId);
            if (TryFindFreeAdjacentTile(near, freeTileLayer, out TileCoord free))
                return new Vector3(free.Grid.x, 0f, free.Grid.y);

            return nearWorldPosition;
        }
    }
}
