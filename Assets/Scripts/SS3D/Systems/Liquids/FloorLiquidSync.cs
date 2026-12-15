using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// What clients were last sent of each wet tile, and the tiles that changed since they were looked at for sending
    /// (<see cref="FloorLiquidTiles.TakeChanges"/>). Kept by tile rather than by cell, so a new grid numbering the cells
    /// afresh changes nothing that was sent.
    /// </summary>
    internal sealed class FloorLiquidSync
    {
        private readonly Dictionary<TileCoord, FloorLiquidTileSnapshot> _sent = new();
        private readonly HashSet<TileCoord> _touched = new();

        /// <summary>A wet tile as clients are sent it.</summary>
        public static FloorLiquidTileSnapshot SnapshotOf(TileCoord coord, in FloorLiquidCell tile, IFloorLiquidHeat heat)
        {
            FloorLiquidTileSnapshot snapshot = new()
            {
                Tile = coord.Grid,
                FloorY = tile.FloorY,
                Dryness = (byte)Mathf.RoundToInt(Mathf.Clamp01(tile.Dryness) * 255f),
                EntryX = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Entry.x * 2f, -1f, 1f) * 127f),
                EntryZ = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Entry.y * 2f, -1f, 1f) * 127f),
                Open = tile.Floors,
                Spill = tile.Spills,
                Solid = tile.Solids,
                RunX = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Run.x / FloorLiquidTiles.MostRun, -1f, 1f) * 127f),
                RunZ = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Run.y / FloorLiquidTiles.MostRun, -1f, 1f) * 127f),
                Frozen = heat == null ? (byte)0 : (byte)Mathf.CeilToInt(Mathf.Min(heat.FrozenLitres(coord) / Mathf.Max(tile.Litres, 1e-6f), 1f) * 255f),
                Burning = heat == null ? (byte)0 : heat.FireAt(coord),
            };
            snapshot.SetMix(tile.Mix);
            return snapshot;
        }

        public void Touch(TileCoord coord) => _touched.Add(coord);

        /// <summary>Every tile sent is looked at again: the cells moved, and some may have been dropped.</summary>
        public void TouchSent()
        {
            foreach (TileCoord coord in _sent.Keys)
            {
                _touched.Add(coord);
            }
        }

        public void Clear()
        {
            _sent.Clear();
            _touched.Clear();
        }

        /// <summary>
        /// Fills <paramref name="changes"/> with the touched tiles that changed enough to show since they were last sent, the
        /// dried ones with no litres. False if there are none.
        /// </summary>
        public bool TakeChanges(FloorLiquidTiles tiles, List<FloorLiquidTileSnapshot> changes)
        {
            changes.Clear();
            foreach (TileCoord coord in _touched)
            {
                bool wasSent = _sent.TryGetValue(coord, out FloorLiquidTileSnapshot sent);
                if (!tiles.TrySnapshot(coord, out FloorLiquidTileSnapshot now))
                {
                    if (wasSent)
                    {
                        _sent.Remove(coord);
                        changes.Add(new FloorLiquidTileSnapshot { Tile = coord.Grid });
                    }

                    continue;
                }

                if (wasSent && !now.IsNews(sent))
                {
                    continue;
                }

                _sent[coord] = now;
                changes.Add(now);
            }

            _touched.Clear();
            return changes.Count > 0;
        }
    }
}
