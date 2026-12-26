using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>
    /// Reads the maps, each where the <see cref="TileChart"/> has it, into a <see cref="SpaceExposureField"/>: a turf that blocks sight (a wall, a solid
    /// door) is <see cref="SpaceCell.Opaque"/>; any other turf, or a plating with no turf, is <see cref="SpaceCell.Passable"/>;
    /// nothing, a lattice or a catwalk is <see cref="SpaceCell.Open"/>. Walks the chunks' grids directly, two layers a tile,
    /// so a whole station takes a few milliseconds; classifications are cached per tile asset.
    /// </summary>
    public sealed class SpaceExposureBuilder
    {
        /// <summary>Open space kept around the map, so the outer hull's faces sample a lit cell.</summary>
        private const int Margin = 2;

        private readonly Dictionary<TileObjectSo, SpaceCell> _turfKinds = new();
        private readonly Dictionary<TileObjectSo, bool> _gratings = new();
        private readonly List<(TileChunk Chunk, Vector2Int Origin)> _chunks = new();

        public void Fill(TileMapRegistry maps, SpaceExposureField field, int range, float falloff)
        {
            int minX = int.MaxValue;
            int minZ = int.MaxValue;
            int maxX = int.MinValue;
            int maxZ = int.MinValue;
            FindChunks(maps);
            foreach ((TileChunk _, Vector2Int origin) in _chunks)
            {
                int x = origin.x;
                int z = origin.y;
                minX = Mathf.Min(minX, x);
                minZ = Mathf.Min(minZ, z);
                maxX = Mathf.Max(maxX, x + TileChunk.ChunkSize - 1);
                maxZ = Mathf.Max(maxZ, z + TileChunk.ChunkSize - 1);
            }

            if (minX > maxX)
            {
                field.Reset(0, 0, 1, 1);
                field.Propagate(range, falloff);
                return;
            }

            field.Reset(minX - Margin, minZ - Margin, maxX - minX + 1 + 2 * Margin, maxZ - minZ + 1 + 2 * Margin);
            foreach ((TileChunk chunk, Vector2Int origin) in _chunks)
            {
                for (int y = 0; y < TileChunk.ChunkSize; y++)
                {
                    for (int x = 0; x < TileChunk.ChunkSize; x++)
                    {
                        SpaceCell cell = Classify(chunk.GetTileLocation(TileLayer.Turf, x, y),
                            chunk.GetTileLocation(TileLayer.Plenum, x, y));
                        if (cell != SpaceCell.Open)
                        {
                            field.Set(origin.x + x, origin.y + y, cell);
                        }
                    }
                }
            }

            field.Propagate(range, falloff);
            _chunks.Clear();
        }

        private void FindChunks(TileMapRegistry maps)
        {
            _chunks.Clear();
            foreach (TileMap map in maps.All)
            {
                if (map == null)
                {
                    continue;
                }

                foreach (TileChunk chunk in map.GetAllChunks())
                {
                    Vector2Int own = new(Mathf.RoundToInt(chunk.OriginPosition.x), Mathf.RoundToInt(chunk.OriginPosition.z));
                    if (maps.Chart.TryPlaceChunk(map.MapId, own, out Vector2Int origin))
                    {
                        _chunks.Add((chunk, origin));
                    }
                }
            }
        }

        private SpaceCell Classify(ITileLocation turf, ITileLocation plenum)
        {
            if (turf != null && turf.TryGetPlacedObject(out PlacedTileObject turfObject) && turfObject != null)
            {
                TileObjectSo asset = turfObject.tileObjectSO;
                if (asset == null)
                {
                    return SpaceCell.Passable;
                }

                if (!_turfKinds.TryGetValue(asset, out SpaceCell kind))
                {
                    kind = BlocksStarlight(asset) ? SpaceCell.Opaque : SpaceCell.Passable;
                    _turfKinds[asset] = kind;
                }

                return kind;
            }

            if (plenum != null && plenum.TryGetPlacedObject(out PlacedTileObject plenumObject) && plenumObject != null)
            {
                TileObjectSo asset = plenumObject.tileObjectSO;
                if (asset == null)
                {
                    return SpaceCell.Passable;
                }

                if (!_gratings.TryGetValue(asset, out bool grating))
                {
                    grating = BuildChecker.IsGrating(asset.NameString);
                    _gratings[asset] = grating;
                }

                return grating ? SpaceCell.Open : SpaceCell.Passable;
            }

            return SpaceCell.Open;
        }

        /// <summary>Walls and doors that block sight block starlight; windows, girders and glass doors let it in.</summary>
        public static bool BlocksStarlight(TileObjectSo asset) =>
            asset.blocksVision
            && (asset.genericType == TileObjectGenericType.Wall || asset.genericType == TileObjectGenericType.Door);
    }
}
