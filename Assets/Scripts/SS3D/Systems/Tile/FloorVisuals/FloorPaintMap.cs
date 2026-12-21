#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// Floor paint on a <see cref="TileMap"/>'s chunks (<see cref="FloorPaint"/>). Floors and airlocks take paint; walls,
    /// windows and open space have no squares to show it. Paint belongs to the floor laid on the cell: removing the floor
    /// takes its paint with it (<see cref="FloorPaintEraser"/>), as an SS13 turf decal goes when its tile is pried up, so
    /// the next floor laid there starts unpainted. A door set over a floor keeps wearing that floor, and its paint
    /// (<see cref="KeepPaint"/>).
    /// </summary>
    public static class FloorPaintMap
    {
        // The open recording, if any: map editor undo puts back the paint its edit erased. Server main thread only.
        private static List<ErasedFloorPaint> Recording;
        // Open KeepPaint scopes: while any is, nothing is erased.
        private static int KeepDepth;

        public static bool TryGetFloorPaint(this TileMap map, Vector3 tileWorld, out ushort paint)
        {
            paint = 0;
            TileChunk chunk = map != null ? map.GetChunk(tileWorld) : null;
            if (chunk == null)
                return false;

            Vector2Int local = chunk.GetXY(tileWorld);
            paint = chunk.GetFloorPaint(local.x, local.y);
            return true;
        }

        public static bool TrySetFloorPaint(this TileMap map, Vector3 tileWorld, ushort paint)
        {
            TileChunk chunk = map != null ? map.GetChunk(tileWorld) : null;
            if (chunk == null)
                return false;

            Vector2Int local = chunk.GetXY(tileWorld);
            chunk.SetFloorPaint(local.x, local.y, paint);
            return true;
        }

        /// <summary>
        /// Whether the cell shows floor: a floor, or an airlock, whose two floor halves copy the floor beside them
        /// (<see cref="Connections.AirlockFloorVisual"/>) and so draw paint the same way. Walls and windows show none.
        /// </summary>
        public static bool CanPaint(this TileMap map, Vector3 tileWorld)
        {
            return map != null
                   && map.TryGetTileLocation(TileLayer.Turf, tileWorld, out ITileLocation turf)
                   && turf.TryGetPlacedObject(out PlacedTileObject placed)
                   && placed != null
                   && placed.tileObjectSO != null
                   && placed.tileObjectSO.genericType != TileObjectGenericType.Wall;
        }

        /// <summary>
        /// Erases the paint on every cell <paramref name="turf"/> covers, as it leaves them. True when any cell held paint.
        /// </summary>
        public static bool ErasePaintUnder(this TileMap map, PlacedTileObject turf)
        {
            if (map == null || turf == null || turf.tileObjectSO == null || KeepDepth > 0)
                return false;

            bool erased = false;
            foreach (Vector2Int cell in TileFootprint.WorldCells(turf))
            {
                Vector3 world = new(cell.x, 0f, cell.y);
                if (!map.TryGetFloorPaint(world, out ushort paint) || paint == 0)
                    continue;

                map.TrySetFloorPaint(world, 0);
                Recording?.Add(new ErasedFloorPaint(world, paint));
                erased = true;
            }

            return erased;
        }

        /// <summary>
        /// Records every paint <see cref="ErasePaintUnder"/> erases into <paramref name="into"/> until the scope is
        /// disposed, the way <see cref="TileMap.RecordRemovals"/> records the objects; null records nothing.
        /// </summary>
        public static RecordingScope RecordErasures(List<ErasedFloorPaint> into)
        {
            List<ErasedFloorPaint> previous = Recording;
            Recording = into;
            return new RecordingScope(previous);
        }

        public readonly struct RecordingScope : IDisposable
        {
            private readonly List<ErasedFloorPaint> _previous;

            internal RecordingScope(List<ErasedFloorPaint> previous) => _previous = previous;

            public void Dispose() => Recording = _previous;
        }

        /// <summary>
        /// Leaves the paint where it is while the scope is open, for a turf swap that keeps the floor: a door set over a
        /// floor keeps wearing it (<see cref="Connections.DoorAdjacencyConnector.KeepFloor"/>), and an undo that swaps
        /// the old object back in leaves the paint to the undo. <paramref name="keep"/> false opens a scope that does nothing.
        /// </summary>
        public static KeepPaintScope KeepPaint(bool keep = true)
        {
            if (keep)
                KeepDepth++;

            return new KeepPaintScope(keep);
        }

        public readonly struct KeepPaintScope : IDisposable
        {
            private readonly bool _active;

            internal KeepPaintScope(bool active) => _active = active;

            public void Dispose()
            {
                if (_active)
                    KeepDepth--;
            }
        }
    }

    /// <summary>A cell's paint as it was when its floor went (<see cref="FloorPaintMap.RecordErasures"/>).</summary>
    public readonly struct ErasedFloorPaint
    {
        public ErasedFloorPaint(Vector3 cell, ushort paint)
        {
            Cell = cell;
            Paint = paint;
        }

        public Vector3 Cell { get; }

        public ushort Paint { get; }
    }
}
