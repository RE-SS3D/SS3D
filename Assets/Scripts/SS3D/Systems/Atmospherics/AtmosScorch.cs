using System;
using System.Collections.Generic;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Server: how charred each cell is from fire, 0..1. It only grows: flame chars a cell quickly, and air left very hot
    /// after the burn keeps charring it slowly, so a long or hot fire blackens a room and a brief flash leaves soot.
    /// Cosmetic for now (owner, 2026-12-09): no floor state changes, and it lasts until the map resets or the cell
    /// goes away. /tg/ burns a floor tile outright where a hotspot fills it (<c>LINDA_fire.dm</c> <c>burn_tile</c>);
    /// SS3D builds the char with exposure instead.
    /// </summary>
    public sealed class AtmosScorch
    {
        /// <summary>
        /// Burn intensity that counts as full flame. The reaction's intensity peaks around 0.05 in a room of 2 mol plasma
        /// per cell, nowhere near its nominal 1, so char reads it against this instead.
        /// </summary>
        public const float FullFlameBurnIntensity = 0.1f;

        /// <summary>Seconds of full flame that char a cell completely.</summary>
        public const float SecondsToCharInFire = 4f;

        /// <summary>Air hotter than this keeps charring a cell after the flames are gone.</summary>
        public const float HeatCharStartKelvin = 600f;

        /// <summary>Air this hot chars at <see cref="SecondsToCharInHeat"/>.</summary>
        public const float HeatCharFullKelvin = 2000f;

        public const float SecondsToCharInHeat = 30f;

        /// <summary>Most charred cells kept; past it new cells don't char (one burnt-out wing of a station fits).</summary>
        public const int MaxCells = 8192;

        /// <summary>Levels are sent as bytes: a change smaller than one step isn't news.</summary>
        public const int LevelSteps = 255;

        private readonly Dictionary<TileCoord, float> _levels = new();
        private readonly List<TileCoord> _gone = new();
        // Cells still charring. A room that has evened out hot drops out of the simulation's active list, but its heat
        // keeps charring it, so cells stay here until they cool.
        private readonly HashSet<int> _hotCells = new();
        private readonly List<int> _cooled = new();
        private TileCoord[] _coordByCell = Array.Empty<TileCoord>();
        private int _mappedCellCount = -1;

        /// <summary>A level crossed a byte step, or a cell went away, since <see cref="TakeSnapshot"/>.</summary>
        public bool Dirty { get; private set; }

        public int Count => _levels.Count;

        public float LevelAt(TileCoord coord) => _levels.TryGetValue(coord, out float level) ? level : 0f;

        public static byte ToByte(float level) => (byte)Mathf.Clamp(Mathf.RoundToInt(level * LevelSteps), 0, LevelSteps);

        /// <summary>Char per second for a cell burning at <paramref name="burnIntensity"/> in air at <paramref name="kelvin"/>.</summary>
        public static float CharRate(float burnIntensity, float kelvin)
        {
            float flame = Mathf.Clamp01(burnIntensity / FullFlameBurnIntensity) / SecondsToCharInFire;
            float heat = Mathf.Clamp01((kelvin - HeatCharStartKelvin) / (HeatCharFullKelvin - HeatCharStartKelvin))
                / SecondsToCharInHeat;
            return flame + heat;
        }

        /// <summary>Adds <paramref name="seconds"/> of exposure to every burning or hot cell.</summary>
        public void Accumulate(AtmosSimulation simulation, float seconds)
        {
            NativeArray<int> active = simulation.ActiveCells;
            NativeArray<float>.ReadOnly burn = simulation.BurnIntensity;
            NativeArray<AtmosCellMeta>.ReadOnly meta = simulation.CellMeta;
            if (!meta.IsCreated)
                return;

            if (active.IsCreated)
            {
                for (int i = 0; i < active.Length; i++)
                {
                    int cell = active[i];
                    if (CharRate(burn.IsCreated ? burn[cell] : 0f, meta[cell].Temperature) > 0f)
                        _hotCells.Add(cell);
                }
            }

            _cooled.Clear();
            foreach (int cell in _hotCells)
            {
                float rate = cell < meta.Length
                    ? CharRate(burn.IsCreated && cell < burn.Length ? burn[cell] : 0f, meta[cell].Temperature)
                    : 0f;
                if (rate <= 0f)
                {
                    _cooled.Add(cell);
                    continue;
                }

                if (TryGetCoord(simulation, cell, out TileCoord coord))
                    Char(coord, rate * seconds);
            }

            foreach (int cell in _cooled)
                _hotCells.Remove(cell);
        }

        /// <summary>Drops cells the simulation no longer has (a cleared map, a removed floor).</summary>
        public void PruneMissing(AtmosSimulation simulation)
        {
            _gone.Clear();
            foreach (TileCoord coord in _levels.Keys)
            {
                if (!simulation.TryGetCellIndex(coord, out _))
                    _gone.Add(coord);
            }

            DropGone();
        }

        /// <summary>A map went out of play; the simulation keeps its cells, so <see cref="PruneMissing"/> wouldn't drop them.</summary>
        public void RemoveMap(int mapId)
        {
            _gone.Clear();
            foreach (TileCoord coord in _levels.Keys)
            {
                if (coord.MapId == mapId)
                    _gone.Add(coord);
            }

            DropGone();
        }

        private void DropGone()
        {
            foreach (TileCoord coord in _gone)
                _levels.Remove(coord);

            if (_gone.Count > 0)
                Dirty = true;
        }

        public void Clear()
        {
            Dirty |= _levels.Count > 0;
            _levels.Clear();
            _hotCells.Clear();
            _coordByCell = Array.Empty<TileCoord>();
            _mappedCellCount = -1;
        }

        /// <summary>Every charred cell and its level.</summary>
        public IEnumerable<KeyValuePair<TileCoord, float>> Levels => _levels;

        /// <summary>
        /// Chars a cell further by <paramref name="amount"/>: this simulation's own fire, or a fire it doesn't run, such as burning
        /// liquid on the floor. Past <see cref="MaxCells"/> a cell that isn't charred yet stays clean.
        /// </summary>
        public void Char(TileCoord coord, float amount)
        {
            bool known = _levels.TryGetValue(coord, out float level);
            if (amount <= 0f || level >= 1f || (!known && _levels.Count >= MaxCells))
                return;

            float next = Mathf.Min(1f, level + amount);
            _levels[coord] = next;
            if (ToByte(next) != ToByte(level))
                Dirty = true;
        }

        /// <summary>Chars a cell to <paramref name="level"/> outright (automation and tests).</summary>
        public void Set(TileCoord coord, float level)
        {
            _levels[coord] = Mathf.Clamp01(level);
            Dirty = true;
        }

        /// <summary>The current levels have been sent.</summary>
        public void MarkSent() => Dirty = false;

        /// <summary>Every charred cell, packed for the wire: x in the high 16 bits of each int, z in the low 16.</summary>
        public void TakeSnapshot(out int[] packedCoords, out byte[] levels)
        {
            packedCoords = new int[_levels.Count];
            levels = new byte[_levels.Count];
            int i = 0;
            foreach (KeyValuePair<TileCoord, float> pair in _levels)
            {
                packedCoords[i] = Pack(pair.Key.Grid.x, pair.Key.Grid.y);
                levels[i] = ToByte(pair.Value);
                i++;
            }

            Dirty = false;
        }

        public static int Pack(int x, int z) => (x << 16) | (z & 0xFFFF);

        /// <summary>A cell's name on the wire: its map above its packed tile, so the station's are the packed tile alone.</summary>
        public static long KeyOf(TileCoord coord) => ((long)coord.MapId << 32) | (uint)Pack(coord.Grid.x, coord.Grid.y);

        public static TileCoord FromKey(long key) => new((int)(key >> 32), Unpack((int)key));

        public static Vector2Int Unpack(int packed) => new(packed >> 16, (short)(packed & 0xFFFF));

        private bool TryGetCoord(AtmosSimulation simulation, int cell, out TileCoord coord)
        {
            if (_mappedCellCount != simulation.CellCount)
                MapCells(simulation);

            coord = cell < _coordByCell.Length ? _coordByCell[cell] : default;
            // Cells are re-indexed when chunks load; a stale map is caught here and rebuilt once.
            if (simulation.TryGetCellIndex(coord, out int mapped) && mapped == cell)
                return true;

            MapCells(simulation);
            coord = cell < _coordByCell.Length ? _coordByCell[cell] : default;
            return simulation.TryGetCellIndex(coord, out mapped) && mapped == cell;
        }

        private void MapCells(AtmosSimulation simulation)
        {
            if (_coordByCell.Length < simulation.CellCount)
                _coordByCell = new TileCoord[simulation.CellCount];

            TileCoord[] coords = _coordByCell;
            simulation.ForEachCell((coord, index) =>
            {
                if (index < coords.Length)
                    coords[index] = coord;
            });
            _mappedCellCount = simulation.CellCount;
        }
    }
}
