using System.Collections.Generic;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A floor liquid test's cells (<see cref="IFloorLiquidGrid"/>), built from its <see cref="FakeFloorTerrain"/>: every
    /// tile the terrain names, and a ring of space round them, gets a cell the first time the count is asked for after it
    /// was named. Like atmos's, indices only grow. The wind is the terrain's; the air is <see cref="Air"/> everywhere, or
    /// none.
    /// </summary>
    internal sealed class FakeFloorLiquidGrid : IFloorLiquidGrid
    {
        private readonly FakeFloorTerrain _terrain;
        private readonly int _mapId;
        private readonly Dictionary<Vector2Int, int> _index = new();
        private readonly List<Vector2Int> _coords = new();
        private int _named;

        public FakeFloorLiquidGrid(FakeFloorTerrain terrain, int mapId = 0)
        {
            _terrain = terrain;
            _mapId = mapId;
        }

        /// <summary>The air over every cell: its temperature and heat capacity in J/K. Null for none (vacuum).</summary>
        public (float Kelvin, float HeatCapacity)? Air { get; set; }

        public object Source => this;

        public int CellCount
        {
            get
            {
                Grow();
                return _coords.Count;
            }
        }

        public bool TryGetIndex(TileCoord coord, out int cell)
        {
            Grow();
            return _index.TryGetValue(coord.Grid, out cell);
        }

        public TileCoord CoordOf(int cell) => new(_mapId, _coords[cell]);

        public int Beside(int cell, int side) =>
            _index.TryGetValue(FloorLiquidTiles.Beside(CoordOf(cell), side).Grid, out int next) ? next : -1;

        public Vector2 WindAt(int cell) => _terrain.WindAt(CoordOf(cell));

        public bool TryGetAir(int cell, out float kelvin, out float heatCapacity)
        {
            kelvin = Air?.Kelvin ?? 0f;
            heatCapacity = Air?.HeatCapacity ?? 0f;
            return Air.HasValue;
        }

        private void Grow()
        {
            if (_terrain.Kinds.Count == _named)
            {
                return;
            }

            _named = _terrain.Kinds.Count;
            foreach (Vector2Int tile in _terrain.Kinds.Keys)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        Vector2Int coord = new(tile.x + dx, tile.y + dy);
                        if (_index.TryAdd(coord, _coords.Count))
                        {
                            _coords.Add(coord);
                        }
                    }
                }
            }
        }
    }
}
