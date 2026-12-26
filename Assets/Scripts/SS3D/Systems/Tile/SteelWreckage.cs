using System;
using System.Collections.Generic;
using SS3D.Systems.StructuralDamage;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The wreckage on every map: which cells have some, and what clears it. <see cref="TileSubSystem"/> replicates the records
    /// and draws them; only the server changes them.
    /// </summary>
    public sealed class SteelWreckage : ITileMutationObserver
    {
        private readonly TileSubSystem _owner;
        private readonly IList<SteelWreckageRecord> _records;
        private int _keepDepth;

        internal SteelWreckage(TileSubSystem owner, IList<SteelWreckageRecord> records)
        {
            _owner = owner;
            _records = records;
        }

        internal bool Has(TileCoord coord, TileLayer layer)
        {
            for (int i = 0; i < _records.Count; i++)
                if (_records[i].Coord == coord && _records[i].Layer == layer)
                    return true;
            return false;
        }

        /// <summary>One record a cell and layer: a new one replaces the old.</summary>
        internal void Add(SteelWreckageRecord record)
        {
            Remove(record.Coord, record.Layer);
            _records.Add(record);
        }

        internal bool Remove(TileCoord coord, TileLayer layer) => RemoveWhere(record => record.Coord == coord && record.Layer == layer);

        internal KeepScope Keep() => new(this);

        /// <summary>Placing on wreckage clears it, outside a <see cref="TileSubSystem.KeepWreckage"/> scope.</summary>
        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
        {
            if (_owner.IsServerInitialized && _keepDepth == 0 && occupant is PlacedTileObject placed)
                _owner.RemoveWreckage(coord, placed.Layer);
        }

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer) { }

        public void OnChunkCreated(TileChunkRef chunk) { }

        public void OnTileStateChanged(TileCoord coord) { }

        /// <summary>A map that goes takes its wreckage along: a later one may get its id.</summary>
        public void OnMapRemoved(int mapId)
        {
            if (_owner.IsServerInitialized && RemoveWhere(record => record.Coord.MapId == mapId))
                _owner.RefreshWreckage();
        }

        private bool RemoveWhere(Predicate<SteelWreckageRecord> goes)
        {
            bool removed = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                if (goes(_records[i]))
                {
                    _records.RemoveAt(i);
                    removed = true;
                }
            }

            return removed;
        }

        /// <summary>While one is open, placing on wreckage leaves it.</summary>
        public readonly struct KeepScope : IDisposable
        {
            private readonly SteelWreckage _wreckage;

            internal KeepScope(SteelWreckage wreckage)
            {
                _wreckage = wreckage;
                _wreckage._keepDepth++;
            }

            public void Dispose()
            {
                if (_wreckage != null)
                    _wreckage._keepDepth--;
            }
        }
    }
}
