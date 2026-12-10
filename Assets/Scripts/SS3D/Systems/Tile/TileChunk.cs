using Coimbra;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Logging;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Class for holding a 16x16 grid of TileObjects.
    /// </summary>
    public class TileChunk: NetworkBehaviour
    {
        /// <summary>
        /// Number of TileObjects that should go in a chunk. 16 x 16
        /// </summary>
        public const int ChunkSize = TileConstants.ChunkSize;

        /// <summary>
        /// Grid for grouping TileObjects per layer. Can be used for walking through objects on the same layer fast.
        /// </summary>
        private struct TileGrid
        {
            public TileLayer Layer;
            public ITileLocation[] TileObjectsGrid;
        }

        /// <summary>
        /// Unique key for each chunk
        /// </summary>
        private Vector2Int _chunkKey;
        private Vector3 _originPosition;
        private List<TileGrid> _tileGridList;
        private ushort[] _areaIds;
        private ushort[] _floorDecalIds;
        /// <summary>Floor paint per tile, four squares of 4 bits (<see cref="FloorVisuals.FloorPaint"/>); null until painted.</summary>
        private ushort[] _floorPaint;

        public Vector2Int ChunkKey => _chunkKey;

        public Vector3 OriginPosition => _originPosition;

        public static TileChunk Create(Vector2Int chunkKey, Vector3 originPosition)
        {
            GameObject chunkObject = new GameObject($"Chunk [{originPosition.x},{originPosition.z}]" );
            TileChunk chunk = chunkObject.AddComponent<TileChunk>();

            chunk.Setup(chunkKey, originPosition);

            if (InstanceFinder.ServerManager != null && chunkObject.GetComponent<NetworkObject>() != null)
            {
                InstanceFinder.ServerManager.Spawn(chunkObject);
            }

            return chunk;
        }

        private void Setup(Vector2Int chunkKey, Vector3 originPosition)
        {
            _chunkKey = chunkKey;
            _originPosition = originPosition;

            CreateAllGrids();
        }

        /// <summary>
        /// Create a new empty grid for a given layer.
        /// </summary>
        /// <param name="layer"></param>
        /// <returns></returns>
        private TileGrid CreateGrid(TileLayer layer)
        {
            TileGrid grid = new TileGrid { Layer = layer };

            int gridSize = ChunkSize * ChunkSize;
            grid.TileObjectsGrid = new ITileLocation[gridSize];


            for (int x = 0; x < ChunkSize; x++)
            {
                for (int y = 0; y < ChunkSize; y++)
                {
                    grid.TileObjectsGrid[y * ChunkSize + x] = TileHelper.CreateTileLocation(layer,x,y);
                }
            }

            return grid;
        }

        /// <summary>
        /// Create empty grids for all layers.
        /// </summary>
        private void CreateAllGrids()
        {
            _tileGridList = new List<TileGrid>();

            foreach (TileLayer layer in TileHelper.GetTileLayers())
            {
                _tileGridList.Add(CreateGrid(layer));
            }
        }

        /// <summary>
        /// Returns the worldposition for a given x and y offset.
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <returns></returns>
        public Vector3 GetWorldPosition(int x, int y)
        {
            return new Vector3(x, 0, y) + _originPosition;
        }

        /// <summary>
        /// Returns the x and y offset for a given chunk position.
        /// </summary>
        /// <param name="worldPosition"></param>
        /// <returns></returns>
        public Vector2Int GetXY(Vector3 worldPosition)
        {
            return new Vector2Int((int)Math.Round(worldPosition.x - _originPosition.x), (int)Math.Round(worldPosition.z - _originPosition.z));
        }


        public void SetTileObject(TileLayer layer, int x, int y, ITileLocation value)
        {
            if (x >= 0 && y >= 0 && x < ChunkSize && y < ChunkSize)
            {
                _tileGridList[(int)layer].TileObjectsGrid[y * ChunkSize + x] = value;
            }
            else
            {
                Log.Warning(SubSystems.Get<TileSubSystem>(), "Tried to set tile object outside of chunk boundary");
            }
        }

        public ITileLocation GetTileLocation(TileLayer layer, int x, int y)
        {
            if (x >= 0 && y >= 0 && x < ChunkSize && y < ChunkSize)
            {
                return _tileGridList[(int)layer].TileObjectsGrid[y * ChunkSize + x];
            }
            else
            {
                Log.Warning(SubSystems.Get<TileSubSystem>(), "Tried to get tile object outside of chunk boundary");
                return default;
            }
        }

        private void EnsureAreaIds()
        {
            if (_areaIds != null)
                return;

            _areaIds = new ushort[ChunkSize * ChunkSize];
        }

        public ushort GetAreaId(int localX, int localY)
        {
            if (_areaIds == null || localX < 0 || localY < 0 || localX >= ChunkSize || localY >= ChunkSize)
                return 0;

            return _areaIds[localY * ChunkSize + localX];
        }

        public void SetAreaId(int localX, int localY, ushort id)
        {
            if (localX < 0 || localY < 0 || localX >= ChunkSize || localY >= ChunkSize)
                return;

            EnsureAreaIds();
            _areaIds[localY * ChunkSize + localX] = id;
        }

        public void SetAreaIds(ushort[] ids)
        {
            if (ids == null || ids.Length != ChunkSize * ChunkSize)
                return;

            EnsureAreaIds();
            Array.Copy(ids, _areaIds, ids.Length);
        }

        public void ClearAreaIds()
        {
            if (_areaIds == null)
                return;

            Array.Clear(_areaIds, 0, _areaIds.Length);
        }

        public bool HasAnyAreaIds()
        {
            if (_areaIds == null)
                return false;

            foreach (ushort areaId in _areaIds)
            {
                if (areaId != 0)
                    return true;
            }

            return false;
        }

        public ushort[] CopyAreaIds()
        {
            if (_areaIds == null)
                return null;

            var copy = new ushort[_areaIds.Length];
            Array.Copy(_areaIds, copy, _areaIds.Length);
            return copy;
        }

        private void EnsureFloorDecalIds()
        {
            if (_floorDecalIds != null)
                return;

            _floorDecalIds = new ushort[ChunkSize * ChunkSize];
        }

        public ushort GetFloorDecalId(int localX, int localY)
        {
            if (_floorDecalIds == null || localX < 0 || localY < 0 || localX >= ChunkSize || localY >= ChunkSize)
                return 0;

            return _floorDecalIds[localY * ChunkSize + localX];
        }

        public void SetFloorDecalId(int localX, int localY, ushort id)
        {
            if (localX < 0 || localY < 0 || localX >= ChunkSize || localY >= ChunkSize)
                return;

            EnsureFloorDecalIds();
            _floorDecalIds[localY * ChunkSize + localX] = id;
        }

        public void SetFloorDecalIds(ushort[] ids)
        {
            if (ids == null || ids.Length != ChunkSize * ChunkSize)
                return;

            EnsureFloorDecalIds();
            Array.Copy(ids, _floorDecalIds, ids.Length);
        }

        public void ClearFloorDecalIds()
        {
            if (_floorDecalIds == null)
                return;

            Array.Clear(_floorDecalIds, 0, _floorDecalIds.Length);
        }

        public bool HasAnyFloorDecalIds()
        {
            if (_floorDecalIds == null)
                return false;

            foreach (ushort id in _floorDecalIds)
            {
                if (id != 0)
                    return true;
            }

            return false;
        }

        public ushort[] CopyFloorDecalIds()
        {
            if (_floorDecalIds == null)
                return null;

            var copy = new ushort[_floorDecalIds.Length];
            Array.Copy(_floorDecalIds, copy, _floorDecalIds.Length);
            return copy;
        }

        public ushort GetFloorPaint(int localX, int localY)
        {
            if (_floorPaint == null || localX < 0 || localY < 0 || localX >= ChunkSize || localY >= ChunkSize)
                return 0;

            return _floorPaint[localY * ChunkSize + localX];
        }

        public void SetFloorPaint(int localX, int localY, ushort paint)
        {
            if (localX < 0 || localY < 0 || localX >= ChunkSize || localY >= ChunkSize || (_floorPaint == null && paint == 0))
                return;

            _floorPaint ??= new ushort[ChunkSize * ChunkSize];
            _floorPaint[localY * ChunkSize + localX] = paint;
        }

        public void SetFloorPaint(ushort[] paint)
        {
            if (paint == null || paint.Length != ChunkSize * ChunkSize)
                return;

            _floorPaint ??= new ushort[ChunkSize * ChunkSize];
            Array.Copy(paint, _floorPaint, paint.Length);
        }

        /// <summary>A copy of the chunk's floor paint, or null when nothing in it is painted.</summary>
        public ushort[] CopyFloorPaint()
        {
            if (_floorPaint == null || Array.TrueForAll(_floorPaint, paint => paint == 0))
                return null;

            var copy = new ushort[_floorPaint.Length];
            Array.Copy(_floorPaint, copy, _floorPaint.Length);
            return copy;
        }

        public List<ITileLocation> GetTileLocations(int x, int y)
        {

            List<ITileLocation> AllLocationOnTile= new();

            foreach(TileLayer layer in TileHelper.GetTileLayers())
            {
                AllLocationOnTile.Add(GetTileLocation(layer, x, y));
            }

            return AllLocationOnTile;
        }

        public ITileLocation GetTileObject(TileLayer layer, Vector3 worldPosition)
        {
            Vector2Int vector = GetXY(worldPosition);
            return GetTileLocation(layer, vector.x, vector.y);
        }

        /// <summary>
        /// Clears the entire chunk of any PlacedTileObject.
        /// </summary>
        public void Clear()
        {
            IEnumerator steps = ClearSteps(int.MaxValue);
            while (steps.MoveNext())
            {
            }
        }

        /// <summary>
        /// <see cref="Clear"/>, yielding after every <paramref name="objectsPerStep"/> cells that held something, so a
        /// map clear can spread its despawns over frames (<see cref="TileMap.ClearRoutine"/>).
        /// </summary>
        public IEnumerator ClearSteps(int objectsPerStep)
        {
            int sinceYield = 0;
            foreach (TileLayer layer in TileHelper.GetTileLayers())
            {
                for (int x = 0; x < ChunkSize; x++)
                {
                    for (int y = 0; y < ChunkSize; y++)
                    {
                        ITileLocation tileLocation = GetTileLocation(layer, x, y);
                        bool heldSomething = !tileLocation.IsFullyEmpty();

                        // A multi-cell object sits in several cells, maybe several chunks: only its anchor's cell
                        // destroys it, or it would be despawned (and its contents deleted) once per cell.
                        if (tileLocation is SingleTileLocation { PlacedObject: { } placed }
                            && placed.tileObjectSO is { IsMultiTile: true }
                            && !TileFootprint.IsAnchor(placed, GetWorldPosition(x, y)))
                        {
                            tileLocation.TryForgetPlacedObject();
                            continue;
                        }

                        tileLocation.ClearAllPlacedObject();
                        if (heldSomething && ++sinceYield >= objectsPerStep)
                        {
                            sinceYield = 0;
                            yield return null;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Clears the chunk and destroys its game object, for a map dropping all its chunks: a chunk object left
        /// behind would pile up once per round reset.
        /// </summary>
        public void ClearAndDispose()
        {
            Clear();
            gameObject.Dispose(true);
        }

        /// <summary>
        /// Saves all the TileObjects in the chunk.
        /// </summary>
        /// <returns></returns>
        public SavedTileChunk Save()
        {
            List<ISavedTileLocation> SavedTiles = new();


            foreach (TileLayer layer in TileHelper.GetTileLayers())
            {
                for (int x = 0; x < ChunkSize; x++)
                {
                    for (int y = 0; y < ChunkSize; y++)
                    {
                        ITileLocation tileLocation = GetTileLocation(layer, x, y);
                        if (tileLocation.IsFullyEmpty())
                        {
                            continue;
                        }
                        // Null for the cells of a multi-cell object other than its anchor: it saves once.
                        ISavedTileLocation saved = tileLocation.Save();
                        if (saved != null)
                            SavedTiles.Add(saved);
                    }
                }
            }

            SavedTileChunk saveObject = new SavedTileChunk
            {
                savedTiles = SavedTiles.ToArray(),
                originPosition = _originPosition,
                chunkKey = _chunkKey,
                areaIds = HasAnyAreaIds() ? CopyAreaIds() : null,
                floorDecalIds = HasAnyFloorDecalIds() ? CopyFloorDecalIds() : null,
                floorPaint = CopyFloorPaint(),
            };

            return saveObject;
        }

        /// <summary>
        /// Get all placed tile objects on this chunk.
        /// </summary>
        public List<PlacedTileObject> GetAllTilePlacedObjects()
        {
            var list = new List<PlacedTileObject>();
            foreach(TileGrid grid in _tileGridList)
            {
                foreach(ITileLocation location in grid.TileObjectsGrid)
                {

                    if(location != null)
                    {
                        list.AddRange(location.GetAllPlacedObject());
                    }
                }
            }
            return list;
        }
    }
}