using SS3D.Systems.Tile;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The cells floor liquid is kept on: atmos's cell index (<see cref="AtmosFloorLiquidGrid"/>), or a test's own. Indices
    /// are append-only while <see cref="Source"/> stays the same: a grown <see cref="CellCount"/> adds cells and moves none. A
    /// new source numbers every cell afresh, and the liquid on it is moved over by its <see cref="TileCoord"/>
    /// (2026-12_matter-model.md, Decisions 46 and 47).
    /// </summary>
    public interface IFloorLiquidGrid
    {
        /// <summary>What numbers the cells: when it changes, every index may mean another tile.</summary>
        object Source { get; }

        int CellCount { get; }

        bool TryGetIndex(TileCoord coord, out int cell);

        TileCoord CoordOf(int cell);

        /// <summary>The cell on a side of <paramref name="cell"/> (0 +Z, 1 +X, 2 −Z, 3 −X), whatever stands between; −1 if it has none.</summary>
        int Beside(int cell, int side);

        /// <summary>The wind over a cell, in metres per second: x along +X, y along +Z. A floor drain's pull isn't in it.</summary>
        Vector2 WindAt(int cell);

        /// <summary>Writes <see cref="WindAt"/> of each of <paramref name="cells"/> into <paramref name="wind"/>, by cell.</summary>
        void FillWind(NativeList<int> cells, NativeArray<Vector2> wind);

        /// <summary>A cell's air: its temperature and its heat capacity in J/K. False where it has no gas.</summary>
        bool TryGetAir(int cell, out float kelvin, out float heatCapacity);
    }
}
